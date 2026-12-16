Imports System.IO
Imports System.Threading

''' <summary>
''' フォルダを再帰スキャンして容量ツリーとファイル一覧を作る。
''' - 非同期実行(ScanAsync)+進捗報告+キャンセルに対応
''' - シンボリックリンク/ジャンクション(再解析ポイント)は辿らない
'''   (無限ループと二重計上を防ぐ)
''' - OneDrive等のクラウドプレースホルダーは開かずにスキップする
'''   (ダウンロードを発生させず、論理サイズでローカル容量を誤認しない)
''' - アクセス拒否等は理由付きで記録して続行する(全体を止めない)
''' </summary>
Public Module DiskScanner

    ' Windowsのクラウドファイル属性(FileAttributes列挙に無いものを含む)
    Private Const AttrRecallOnOpen As Integer = &H40000
    Private Const AttrRecallOnDataAccess As Integer = &H400000

    ''' <summary>OneDrive等のプレースホルダー(実体がローカルに無い)か。</summary>
    Public Function IsCloudPlaceholder(attributes As FileAttributes) As Boolean
        Dim bits = CInt(attributes)
        If (bits And AttrRecallOnDataAccess) <> 0 Then Return True
        If (bits And AttrRecallOnOpen) <> 0 Then Return True
        ' Offline + 再解析ポイントはクラウドプレースホルダーの典型
        If (attributes And FileAttributes.Offline) <> 0 AndAlso
           (attributes And FileAttributes.ReparsePoint) <> 0 Then Return True
        Return False
    End Function

    Public Function IsReparsePoint(attributes As FileAttributes) As Boolean
        Return (attributes And FileAttributes.ReparsePoint) <> 0
    End Function

    ''' <summary>例外をスキップ理由へ分類する。</summary>
    Public Function ClassifySkip(ex As Exception) As SkipReason
        If TypeOf ex Is UnauthorizedAccessException Then Return SkipReason.AccessDenied
        If TypeOf ex Is DirectoryNotFoundException OrElse
           TypeOf ex Is FileNotFoundException Then Return SkipReason.NotFound
        Return SkipReason.IoError
    End Function

    ''' <summary>非同期スキャン。進捗は IProgress、キャンセルは token。</summary>
    Public Function ScanAsync(rootPath As String,
                              Optional progress As IProgress(Of ScanProgressInfo) = Nothing,
                              Optional token As CancellationToken = Nothing) As Task(Of ScanResult)
        Dim report As Action(Of ScanProgressInfo) = Nothing
        If progress IsNot Nothing Then
            report = Sub(info) progress.Report(info)
        End If
        Return Task.Run(Function() Scan(rootPath, report, token), token)
    End Function

    ''' <summary>同期スキャン(詳細進捗つき)。</summary>
    Public Function Scan(rootPath As String,
                         progress As Action(Of ScanProgressInfo),
                         Optional token As CancellationToken = Nothing) As ScanResult
        If String.IsNullOrWhiteSpace(rootPath) Then
            Throw New ArgumentException("スキャン対象フォルダが指定されていません。")
        End If
        If Not Directory.Exists(rootPath) Then
            Throw New DirectoryNotFoundException($"フォルダが見つかりません: {rootPath}")
        End If
        Dim result As New ScanResult With {
            .RootPath = Path.GetFullPath(rootPath),
            .ScannedAt = DateTime.Now}
        Dim state As New ScanState With {.Progress = progress}
        state.Watch.Start()
        result.RootNode = ScanFolder(New DirectoryInfo(result.RootPath), result, state, token)
        state.Report(result, result.RootPath, force:=True)
        Return result
    End Function

    ''' <summary>互換用: ファイル数だけの進捗報告。</summary>
    Public Function Scan(rootPath As String,
                         Optional progress As Action(Of Integer) = Nothing,
                         Optional token As CancellationToken = Nothing) As ScanResult
        Dim detailed As Action(Of ScanProgressInfo) = Nothing
        If progress IsNot Nothing Then
            detailed = Sub(info) progress(info.FilesScanned)
        End If
        Return Scan(rootPath, detailed, token)
    End Function

    Private Class ScanState
        Public Property Progress As Action(Of ScanProgressInfo)
        Public Property Watch As New Global.System.Diagnostics.Stopwatch()
        Public Property FoldersScanned As Integer
        Public Property BytesScanned As Long
        Private _lastReportMs As Long = -1000

        Public Sub Report(result As ScanResult, currentPath As String,
                          Optional force As Boolean = False)
            If Progress Is Nothing Then Return
            ' 画面更新が詰まらないよう100ms間隔に間引く(最終報告は必ず出す)
            If Not force AndAlso Watch.ElapsedMilliseconds - _lastReportMs < 100 Then Return
            _lastReportMs = Watch.ElapsedMilliseconds
            Progress.Invoke(New ScanProgressInfo With {
                .FilesScanned = result.Files.Count,
                .FoldersScanned = FoldersScanned,
                .BytesScanned = BytesScanned,
                .SkippedCount = result.Skipped.Count,
                .CurrentPath = currentPath,
                .Elapsed = Watch.Elapsed})
        End Sub
    End Class

    Private Sub AddSkip(result As ScanResult, path As String, reason As SkipReason,
                        detail As String, Optional logicalSize As Long = 0)
        Dim entry As New SkippedEntry With {
            .FullPath = path, .Reason = reason, .Detail = detail,
            .LogicalSizeBytes = logicalSize}
        result.Skipped.Add(entry)
        result.Warnings.Add($"スキップ({entry.ReasonLabel}): {path}")
    End Sub

    Private Function ScanFolder(dir As DirectoryInfo, result As ScanResult,
                                state As ScanState,
                                token As CancellationToken) As FolderNode
        token.ThrowIfCancellationRequested()
        state.FoldersScanned += 1
        Dim node As New FolderNode With {
            .Name = If(dir.Name = "", dir.FullName, dir.Name),
            .FullPath = dir.FullName}
        state.Report(result, dir.FullName)
        Try
            For Each fi In dir.EnumerateFiles()
                token.ThrowIfCancellationRequested()
                Try
                    Dim attrs = fi.Attributes
                    If IsCloudPlaceholder(attrs) Then
                        Dim logical As Long = 0
                        Try : logical = fi.Length : Catch : End Try
                        AddSkip(result, fi.FullName, SkipReason.CloudPlaceholder,
                                "実体がローカルに無いため開かずに除きました", logical)
                        Continue For
                    End If
                    If IsReparsePoint(attrs) Then
                        AddSkip(result, fi.FullName, SkipReason.ReparsePoint,
                                "リンクのため辿りません")
                        Continue For
                    End If
                    Dim entry = FileEntry.FromFileInfo(fi)
                    result.Files.Add(entry)
                    node.OwnSizeBytes += entry.SizeBytes
                    node.OwnFileCount += 1
                    state.BytesScanned += entry.SizeBytes
                    If result.Files.Count Mod 200 = 0 Then
                        state.Report(result, dir.FullName)
                    End If
                Catch ex As Exception When TypeOf ex Is IOException OrElse
                                           TypeOf ex Is UnauthorizedAccessException
                    AddSkip(result, fi.FullName, ClassifySkip(ex), ex.Message)
                End Try
            Next
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            AddSkip(result, dir.FullName, ClassifySkip(ex), ex.Message)
        End Try
        Try
            For Each subDir In dir.EnumerateDirectories()
                token.ThrowIfCancellationRequested()
                Dim attrs As FileAttributes
                Try
                    attrs = subDir.Attributes
                Catch ex As Exception When TypeOf ex Is IOException OrElse
                                           TypeOf ex Is UnauthorizedAccessException
                    AddSkip(result, subDir.FullName, ClassifySkip(ex), ex.Message)
                    Continue For
                End Try
                If IsCloudPlaceholder(attrs) Then
                    AddSkip(result, subDir.FullName, SkipReason.CloudPlaceholder,
                            "実体がローカルに無いため辿りません")
                    Continue For
                End If
                If IsReparsePoint(attrs) Then
                    AddSkip(result, subDir.FullName, SkipReason.ReparsePoint,
                            "ジャンクション/リンクのため辿りません")
                    Continue For
                End If
                node.Children.Add(ScanFolder(subDir, result, state, token))
            Next
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            AddSkip(result, dir.FullName, ClassifySkip(ex), ex.Message)
        End Try
        node.Children.Sort(Function(a, b) b.TotalSizeBytes.CompareTo(a.TotalSizeBytes))
        node.TotalSizeBytes = node.OwnSizeBytes +
            node.Children.Sum(Function(c) c.TotalSizeBytes)
        node.TotalFileCount = node.OwnFileCount +
            node.Children.Sum(Function(c) c.TotalFileCount)
        Return node
    End Function

    ''' <summary>理由別のスキップ件数(画面の要約表示用)。</summary>
    Public Function SkippedSummary(result As ScanResult) As Dictionary(Of SkipReason, Integer)
        Dim summary As New Dictionary(Of SkipReason, Integer)
        For Each s In result.Skipped
            Dim n As Integer = 0
            summary.TryGetValue(s.Reason, n)
            summary(s.Reason) = n + 1
        Next
        Return summary
    End Function

    ''' <summary>
    ''' ゴミ箱へ移動した等で消えたファイルを結果から除き、容量を再計算する。
    ''' </summary>
    Public Function RemoveFiles(result As ScanResult,
                                paths As IEnumerable(Of String)) As Integer
        Dim remove As New HashSet(Of String)(paths, StringComparer.OrdinalIgnoreCase)
        Dim before = result.Files.Count
        result.Files.RemoveAll(Function(f) remove.Contains(f.FullPath))
        RecalculateTotals(result)
        Return before - result.Files.Count
    End Function

    ''' <summary>ファイル一覧から各フォルダの直下/配下合計を再計算する。</summary>
    Public Sub RecalculateTotals(result As ScanResult)
        If result.RootNode Is Nothing Then Return
        Dim ownByDir As New Dictionary(Of String, Tuple(Of Long, Integer))(
            StringComparer.OrdinalIgnoreCase)
        For Each f In result.Files
            Dim dir = Path.GetDirectoryName(f.FullPath)
            If dir Is Nothing Then Continue For
            Dim cur As Tuple(Of Long, Integer) = Nothing
            If Not ownByDir.TryGetValue(dir, cur) Then cur = Tuple.Create(0L, 0)
            ownByDir(dir) = Tuple.Create(cur.Item1 + f.SizeBytes, cur.Item2 + 1)
        Next
        RecalculateNode(result.RootNode, ownByDir)
    End Sub

    Private Sub RecalculateNode(node As FolderNode,
                                ownByDir As Dictionary(Of String, Tuple(Of Long, Integer)))
        Dim own As Tuple(Of Long, Integer) = Nothing
        If ownByDir.TryGetValue(node.FullPath, own) Then
            node.OwnSizeBytes = own.Item1
            node.OwnFileCount = own.Item2
        Else
            node.OwnSizeBytes = 0
            node.OwnFileCount = 0
        End If
        For Each child In node.Children
            RecalculateNode(child, ownByDir)
        Next
        node.Children.Sort(Function(a, b) b.TotalSizeBytes.CompareTo(a.TotalSizeBytes))
        node.TotalSizeBytes = node.OwnSizeBytes +
            node.Children.Sum(Function(c) c.TotalSizeBytes)
        node.TotalFileCount = node.OwnFileCount +
            node.Children.Sum(Function(c) c.TotalFileCount)
    End Sub

    ''' <summary>大容量ファイル一覧(サイズ降順)。minSizeBytes以上、topN件まで(topN&lt;=0で全件)。</summary>
    Public Function LargeFiles(result As ScanResult, minSizeBytes As Long,
                               topN As Integer) As List(Of FileEntry)
        Dim query = result.Files.
            Where(Function(f) f.SizeBytes >= minSizeBytes).
            OrderByDescending(Function(f) f.SizeBytes).
            ThenBy(Function(f) f.FullPath, StringComparer.OrdinalIgnoreCase)
        If topN > 0 Then Return query.Take(topN).ToList()
        Return query.ToList()
    End Function

    ''' <summary>拡張子別集計(合計サイズ降順)。拡張子なしは「(なし)」。</summary>
    Public Function ExtensionStats(result As ScanResult) As List(Of ExtensionStat)
        Return result.Files.
            GroupBy(Function(f) If(f.Extension = "", "(なし)", f.Extension)).
            Select(Function(g) New ExtensionStat With {
                .Extension = g.Key,
                .FileCount = g.Count(),
                .TotalSizeBytes = g.Sum(Function(f) f.SizeBytes)}).
            OrderByDescending(Function(s) s.TotalSizeBytes).
            ThenBy(Function(s) s.Extension, StringComparer.Ordinal).
            ToList()
    End Function

    ''' <summary>フォルダ容量ランキング(配下合計の降順、ルート除く)。</summary>
    Public Function FolderRanking(result As ScanResult, topN As Integer) As List(Of FolderNode)
        Dim all As New List(Of FolderNode)
        CollectFolders(result.RootNode, all, isRoot:=True)
        Dim sorted = all.OrderByDescending(Function(n) n.TotalSizeBytes).
            ThenBy(Function(n) n.FullPath, StringComparer.OrdinalIgnoreCase)
        If topN > 0 Then Return sorted.Take(topN).ToList()
        Return sorted.ToList()
    End Function

    Private Sub CollectFolders(node As FolderNode, acc As List(Of FolderNode), isRoot As Boolean)
        If node Is Nothing Then Return
        If Not isRoot Then acc.Add(node)
        For Each child In node.Children
            CollectFolders(child, acc, isRoot:=False)
        Next
    End Sub

    ''' <summary>バイト数を人が読みやすい表記にする(例: 1.50 GB)。</summary>
    Public Function FormatSize(bytes As Long) As String
        If bytes < 0 Then Return "-" & FormatSize(-bytes)
        Dim units = {"B", "KB", "MB", "GB", "TB", "PB"}
        Dim value As Double = bytes
        Dim i As Integer = 0
        While value >= 1024 AndAlso i < units.Length - 1
            value /= 1024
            i += 1
        End While
        If i = 0 Then Return $"{bytes} B"
        Return $"{value:0.00} {units(i)}"
    End Function

End Module
