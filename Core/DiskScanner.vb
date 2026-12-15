Imports System.IO
Imports System.Threading

''' <summary>
''' フォルダを再帰スキャンして容量ツリーとファイル一覧を作る。
''' シンボリックリンク/ジャンクション(再解析ポイント)は辿らない
''' (無限ループと二重計上を防ぐ)。読めない場所は警告に記録して続行する。
''' </summary>
Public Module DiskScanner

    Public Function Scan(rootPath As String,
                         Optional progress As Action(Of Integer) = Nothing,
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
        result.RootNode = ScanFolder(New DirectoryInfo(result.RootPath), result, progress, token)
        Return result
    End Function

    Private Function ScanFolder(dir As DirectoryInfo, result As ScanResult,
                                progress As Action(Of Integer),
                                token As CancellationToken) As FolderNode
        token.ThrowIfCancellationRequested()
        Dim node As New FolderNode With {
            .Name = If(dir.Name = "", dir.FullName, dir.Name),
            .FullPath = dir.FullName}
        Try
            For Each fi In dir.EnumerateFiles()
                token.ThrowIfCancellationRequested()
                Try
                    If (fi.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For
                    Dim entry = FileEntry.FromFileInfo(fi)
                    result.Files.Add(entry)
                    node.OwnSizeBytes += entry.SizeBytes
                    node.OwnFileCount += 1
                    If progress IsNot Nothing AndAlso result.Files.Count Mod 500 = 0 Then
                        progress(result.Files.Count)
                    End If
                Catch ex As Exception When TypeOf ex Is IOException OrElse
                                           TypeOf ex Is UnauthorizedAccessException
                    result.Warnings.Add($"読めませんでした: {fi.FullName} ({ex.Message})")
                End Try
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            result.Warnings.Add($"読めませんでした: {dir.FullName} ({ex.Message})")
        End Try
        Try
            For Each subDir In dir.EnumerateDirectories()
                token.ThrowIfCancellationRequested()
                If (subDir.Attributes And FileAttributes.ReparsePoint) <> 0 Then
                    result.Warnings.Add($"リンクのため辿りません: {subDir.FullName}")
                    Continue For
                End If
                node.Children.Add(ScanFolder(subDir, result, progress, token))
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            result.Warnings.Add($"読めませんでした: {dir.FullName} ({ex.Message})")
        End Try
        node.Children.Sort(Function(a, b) b.TotalSizeBytes.CompareTo(a.TotalSizeBytes))
        node.TotalSizeBytes = node.OwnSizeBytes +
            node.Children.Sum(Function(c) c.TotalSizeBytes)
        node.TotalFileCount = node.OwnFileCount +
            node.Children.Sum(Function(c) c.TotalFileCount)
        Return node
    End Function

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
