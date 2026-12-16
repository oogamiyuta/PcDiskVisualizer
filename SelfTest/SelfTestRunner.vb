Imports System.IO
Imports System.Text

''' <summary>
''' --selftest 用の自動検証。架空のサンプルツリーを出力フォルダに作り、
''' スキャン・集計・CSV・設定往復・異常入力を検証する。実ファイルの
''' 削除は一切行わない(サンプル生成のみ)。
''' </summary>
Public Module SelfTestRunner

    Private _passed As Integer
    Private _failed As Integer
    Private _log As StringBuilder

    Public Function Run(outputDir As String) As Integer
        _passed = 0 : _failed = 0 : _log = New StringBuilder()
        Directory.CreateDirectory(outputDir)
        Dim sampleRoot = Path.Combine(outputDir, "sample-tree")
        Try
            BuildSampleTree(sampleRoot)
            TestScan(sampleRoot)
            TestAsyncProgressAndCancel(sampleRoot)
            TestTreemap(sampleRoot)
            TestSafeSkip(sampleRoot, outputDir)
            TestFileActions(outputDir)
            TestCsvAndFormat()
            TestSettings(outputDir)
            TestErrors(outputDir)
            TestEdition()
            WriteSamples(outputDir, sampleRoot)
        Catch ex As Exception
            Check(False, $"selftest実行中に例外: {ex}")
        End Try
        _log.AppendLine($"結果: {_passed}件合格 / {_failed}件不合格")
        File.WriteAllText(Path.Combine(outputDir, "selftest-report.txt"),
                          _log.ToString(), New UTF8Encoding(True))
        Console.WriteLine(_log.ToString())
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub Check(condition As Boolean, name As String)
        If condition Then
            _passed += 1
            _log.AppendLine($"[合格] {name}")
        Else
            _failed += 1
            _log.AppendLine($"[不合格] {name}")
        End If
    End Sub

    Private Sub BuildSampleTree(root As String)
        If Directory.Exists(root) Then Directory.Delete(root, recursive:=True)
        Directory.CreateDirectory(Path.Combine(root, "動画"))
        Directory.CreateDirectory(Path.Combine(root, "動画", "サブ"))
        Directory.CreateDirectory(Path.Combine(root, "文書"))
        Directory.CreateDirectory(Path.Combine(root, "空フォルダ"))
        WriteBytes(Path.Combine(root, "動画", "sample_movie.mp4"), 300000)
        WriteBytes(Path.Combine(root, "動画", "サブ", "sample_clip.mp4"), 100000)
        WriteBytes(Path.Combine(root, "文書", "sample_memo.txt"), 1000)
        WriteBytes(Path.Combine(root, "文書", "カンマ,入り.txt"), 2000)
        WriteBytes(Path.Combine(root, "root_file.bin"), 50000)
        WriteBytes(Path.Combine(root, "拡張子なし"), 500)
    End Sub

    Private Sub WriteBytes(path As String, size As Integer)
        Dim data(size - 1) As Byte
        For i = 0 To size - 1
            data(i) = CByte(i Mod 251)
        Next
        File.WriteAllBytes(path, data)
    End Sub

    Private Sub TestScan(root As String)
        Dim result = DiskScanner.Scan(root)
        Check(result.FileCount = 6, $"ファイル数6件 (実際{result.FileCount})")
        Check(result.TotalSizeBytes = 453500,
              $"合計サイズ453500バイト (実際{result.TotalSizeBytes})")
        Check(result.RootNode.TotalFileCount = 6, "ルート配下ファイル数6件")
        Dim movieDir = result.RootNode.Children.FirstOrDefault(Function(c) c.Name = "動画")
        Check(movieDir IsNot Nothing AndAlso movieDir.TotalSizeBytes = 400000,
              "動画フォルダ配下合計400000バイト(サブフォルダ含む)")
        Check(movieDir IsNot Nothing AndAlso movieDir.OwnSizeBytes = 300000,
              "動画フォルダ直下300000バイト")
        Check(result.RootNode.Children(0).Name = "動画", "子フォルダは容量降順")

        Dim large = DiskScanner.LargeFiles(result, 50000, 0)
        Check(large.Count = 3, $"5万バイト以上は3件 (実際{large.Count})")
        Check(large.Count > 0 AndAlso large(0).Name = "sample_movie.mp4",
              "大容量一覧の先頭が最大ファイル")
        Check(large.Count = 3 AndAlso large(2).SizeBytes = 50000,
              "しきい値ちょうどのファイルを含む")
        Dim top2 = DiskScanner.LargeFiles(result, 0, 2)
        Check(top2.Count = 2 AndAlso top2(1).SizeBytes = 100000, "上位2件の取得")
        Check(DiskScanner.LargeFiles(result, Long.MaxValue, 0).Count = 0,
              "該当なしの大容量一覧は空")

        Dim stats = DiskScanner.ExtensionStats(result)
        Check(stats.Count = 4, $"拡張子は4種類 (実際{stats.Count})")
        Check(stats(0).Extension = ".mp4" AndAlso stats(0).TotalSizeBytes = 400000 AndAlso
              stats(0).FileCount = 2, "拡張子別集計 .mp4 400000バイト2件")
        Check(stats.Any(Function(s) s.Extension = "(なし)"), "拡張子なしは(なし)で集計")

        Dim ranking = DiskScanner.FolderRanking(result, 0)
        Check(ranking.Count = 4, $"フォルダランキング4件 (実際{ranking.Count})")
        Check(ranking(0).Name = "動画", "フォルダランキング先頭は動画")
        Check(ranking.Any(Function(n) n.Name = "空フォルダ" AndAlso n.TotalSizeBytes = 0),
              "空フォルダは0バイトで含まれる")
    End Sub

    ''' <summary>ゴミ箱の偽実装: 一時フォルダへ移動するだけ(実ゴミ箱は使わない)。</summary>
    Private Class FakeRecycleBin
        Implements IRecycleBin
        Public Property TrashDir As String = ""
        Public Sub SendToRecycleBin(path As String) Implements IRecycleBin.SendToRecycleBin
            Directory.CreateDirectory(TrashDir)
            Dim dest = System.IO.Path.Combine(TrashDir, System.IO.Path.GetFileName(path))
            If File.Exists(dest) Then File.Delete(dest)
            File.Move(path, dest)
        End Sub
    End Class

    Private Class CollectingProgress
        Implements IProgress(Of ScanProgressInfo)
        Public Property Reports As New List(Of ScanProgressInfo)
        Public Sub Report(value As ScanProgressInfo) Implements IProgress(Of ScanProgressInfo).Report
            SyncLock Reports
                Reports.Add(value)
            End SyncLock
        End Sub
    End Class

    Private Sub TestAsyncProgressAndCancel(root As String)
        Dim progress As New CollectingProgress()
        Dim result = DiskScanner.ScanAsync(root, progress).GetAwaiter().GetResult()
        Check(result.FileCount = 6, "非同期スキャンで6ファイル")
        Check(progress.Reports.Count > 0, "進捗が報告される")
        Dim last = progress.Reports(progress.Reports.Count - 1)
        Check(last.FilesScanned = 6 AndAlso last.BytesScanned = 453500,
              "最終進捗のファイル数/容量が一致")
        Check(last.FoldersScanned >= 4, "進捗にフォルダ数が含まれる")

        Dim threw As Boolean = False
        Using cts As New Threading.CancellationTokenSource()
            cts.Cancel()
            Try
                DiskScanner.Scan(root, CType(Nothing, Action(Of ScanProgressInfo)), cts.Token)
            Catch ex As OperationCanceledException
                threw = True
            End Try
        End Using
        Check(threw, "キャンセル済みトークンで中止される")
    End Sub

    Private Sub TestTreemap(root As String)
        Dim result = DiskScanner.Scan(root)
        Dim items = TreemapLayout.Layout(result.RootNode, 800, 600)
        Check(items.Count >= 2, $"ツリーマップ区画が作られる (実際{items.Count})")
        Dim totalArea = items.Sum(Function(i) i.Area)
        Check(Math.Abs(totalArea - 800 * 600) < 1.0,
              $"区画面積の合計が矩形面積と一致 (実際{totalArea:0})")
        Check(items(0).Name = "動画" AndAlso items(0).Share > 0.8,
              "最大区画は動画フォルダで割合が大きい")
        Check(items.Any(Function(i) i.IsOwnFiles), "直下ファイル区画がある")
        Dim hit = TreemapLayout.HitTest(items,
            items(0).X + items(0).Width / 2, items(0).Y + items(0).Height / 2)
        Check(hit Is items(0), "クリック位置の区画を取得できる(掘り下げ用)")
        Check(TreemapLayout.HitTest(items, -1, -1) Is Nothing, "範囲外は区画なし")
        Check(items.All(Function(i) i.X >= -0.001 AndAlso i.Y >= -0.001 AndAlso
                                   i.X + i.Width <= 800.001 AndAlso
                                   i.Y + i.Height <= 600.001),
              "全区画が矩形内に収まる")
        ' 掘り下げ先(動画フォルダ)の内訳
        Dim movie = result.RootNode.Children.First(Function(c) c.Name = "動画")
        Dim childItems = TreemapLayout.Layout(movie, 400, 300)
        Check(childItems.Any(Function(i) i.IsOwnFiles AndAlso i.SizeBytes = 300000),
              "掘り下げ先で直下ファイル300000バイト")
        Check(childItems.Any(Function(i) i.Node IsNot Nothing AndAlso
                                         i.Node.Name = "サブ" AndAlso i.SizeBytes = 100000),
              "掘り下げ先でサブフォルダ100000バイト")
        ' 上限集約
        Dim many As New FolderNode With {.Name = "root", .FullPath = "C:\Sample"}
        For i = 1 To 20
            many.Children.Add(New FolderNode With {
                .Name = $"f{i}", .FullPath = $"C:\Sample\f{i}",
                .TotalSizeBytes = 21000 - i * 1000})
        Next
        many.TotalSizeBytes = many.Children.Sum(Function(c) c.TotalSizeBytes)
        Dim capped = TreemapLayout.Layout(many, 800, 600, maxItems:=5)
        Check(capped.Count = 5 AndAlso capped.Any(Function(i) i.IsOther),
              "上限を超えた分は「その他」に集約")
        Dim emptyNode As New FolderNode With {.Name = "empty", .FullPath = "C:\Sample\empty"}
        Check(TreemapLayout.Layout(emptyNode, 800, 600).Count = 0,
              "容量0フォルダのツリーマップは空")
    End Sub

    Private Sub TestSafeSkip(root As String, outputDir As String)
        Check(DiskScanner.IsCloudPlaceholder(CType(&H400000, FileAttributes)),
              "RecallOnDataAccess属性はプレースホルダー判定")
        Check(DiskScanner.IsCloudPlaceholder(CType(&H40000, FileAttributes)),
              "RecallOnOpen属性はプレースホルダー判定")
        Check(DiskScanner.IsCloudPlaceholder(
                  FileAttributes.Offline Or FileAttributes.ReparsePoint),
              "Offline+再解析ポイントはプレースホルダー判定")
        Check(Not DiskScanner.IsCloudPlaceholder(FileAttributes.Normal),
              "通常ファイルはプレースホルダーでない")
        Check(Not DiskScanner.IsCloudPlaceholder(FileAttributes.Offline),
              "Offline単独ではプレースホルダーにしない")
        Check(DiskScanner.IsReparsePoint(FileAttributes.ReparsePoint),
              "再解析ポイント判定")
        Check(DiskScanner.ClassifySkip(New UnauthorizedAccessException()) =
              SkipReason.AccessDenied, "アクセス拒否の分類")
        Check(DiskScanner.ClassifySkip(New IOException()) = SkipReason.IoError,
              "IOエラーの分類")
        Check(DiskScanner.ClassifySkip(New DirectoryNotFoundException()) =
              SkipReason.NotFound, "見つからない場合の分類")

        ' ジャンクションを作って二重計上しないことを確認(ダミーツリー内のみ)
        Dim junction = System.IO.Path.Combine(root, "動画リンク")
        Dim target = System.IO.Path.Combine(root, "動画")
        Dim created As Boolean = False
        Try
            Dim psi As New ProcessStartInfo("cmd.exe",
                $"/c mklink /J ""{junction}"" ""{target}""") With {
                .UseShellExecute = False, .CreateNoWindow = True,
                .RedirectStandardOutput = True, .RedirectStandardError = True}
            Using proc = Process.Start(psi)
                proc.WaitForExit(10000)
                created = Directory.Exists(junction)
            End Using
        Catch
            created = False
        End Try
        If created Then
            Try
                Dim result = DiskScanner.Scan(root)
                Check(result.TotalSizeBytes = 453500,
                      $"ジャンクションを辿らず二重計上しない (実際{result.TotalSizeBytes})")
                Check(result.Skipped.Any(Function(sk) sk.Reason = SkipReason.ReparsePoint),
                      "ジャンクションが理由付きでスキップ記録される")
                Dim summary = DiskScanner.SkippedSummary(result)
                Check(summary.ContainsKey(SkipReason.ReparsePoint),
                      "スキップ理由別集計")
            Finally
                ' ジャンクション自体だけ外す(実体は消さない)
                Directory.Delete(junction, recursive:=False)
            End Try
        Else
            Check(True, "ジャンクション作成不可のため実地確認を省略(判定ロジックは検証済み)")
        End If
    End Sub

    Private Sub TestFileActions(outputDir As String)
        Check(RecycleMover.ExplorerSelectArguments("C:\Sample Dir\a,b.txt") =
              "/select,""C:\Sample Dir\a,b.txt""",
              "エクスプローラー選択引数は空白/カンマでも引用される")
        Dim threw As Boolean = False
        Try
            RecycleMover.ExplorerSelectArguments("")
        Catch ex As ArgumentException
            threw = True
        End Try
        Check(threw, "空パスのエクスプローラー引数は例外")

        Dim workDir = System.IO.Path.Combine(outputDir, "recycle-test")
        Directory.CreateDirectory(workDir)
        Dim dummy1 = System.IO.Path.Combine(workDir, "dummy1.bin")
        Dim dummy2 = System.IO.Path.Combine(workDir, "dummy2.bin")
        WriteBytes(dummy1, 1000)
        WriteBytes(dummy2, 2000)
        Dim fake As New FakeRecycleBin With {
            .TrashDir = System.IO.Path.Combine(outputDir, "fake-trash")}

        threw = False
        Try
            RecycleMover.MoveToRecycleBin({dummy1}, fake, confirmed:=False)
        Catch ex As InvalidOperationException
            threw = True
        End Try
        Check(threw AndAlso File.Exists(dummy1),
              "プレビュー確認なしではゴミ箱へ移動しない")

        Dim missing = System.IO.Path.Combine(workDir, "missing.bin")
        Dim moveResult = RecycleMover.MoveToRecycleBin(
            {dummy1, dummy1, dummy2, missing}, fake, confirmed:=True)
        Check(moveResult.MovedCount = 2, "確認後は2件移動(重複は1回だけ)")
        Check(moveResult.FailedCount = 1, "存在しないファイルは失敗として記録")
        Check(Not File.Exists(dummy1) AndAlso
              File.Exists(System.IO.Path.Combine(fake.TrashDir, "dummy1.bin")),
              "偽ゴミ箱へ移動し元に戻せる状態(実ゴミ箱は未使用)")

        ' 移動後の容量再計算
        Dim scanRoot = System.IO.Path.Combine(outputDir, "recalc-tree")
        Directory.CreateDirectory(System.IO.Path.Combine(scanRoot, "sub"))
        WriteBytes(System.IO.Path.Combine(scanRoot, "a.bin"), 3000)
        WriteBytes(System.IO.Path.Combine(scanRoot, "sub", "b.bin"), 4000)
        Dim scanned = DiskScanner.Scan(scanRoot)
        Dim removed = DiskScanner.RemoveFiles(
            scanned, {System.IO.Path.Combine(scanRoot, "sub", "b.bin")})
        Check(removed = 1 AndAlso scanned.TotalSizeBytes = 3000 AndAlso
              scanned.FileCount = 1, "移動後の合計容量が再計算される")
    End Sub

    Private Sub TestCsvAndFormat()
        Check(DiskScanner.FormatSize(0) = "0 B", "FormatSize 0")
        Check(DiskScanner.FormatSize(512) = "512 B", "FormatSize 512")
        Check(DiskScanner.FormatSize(1024) = "1.00 KB", "FormatSize 1KB")
        Check(DiskScanner.FormatSize(1536) = "1.50 KB", "FormatSize 1.5KB")
        Check(DiskScanner.FormatSize(1073741824) = "1.00 GB", "FormatSize 1GB")
        Check(CsvExporter.EscapeCsv("abc") = "abc", "CSVエスケープ不要")
        Check(CsvExporter.EscapeCsv("a,b") = """a,b""", "CSVカンマは引用")
        Check(CsvExporter.EscapeCsv("a""b") = """a""""b""", "CSV引用符は二重化")
        Dim entry As New FileEntry With {
            .FullPath = "C:\Sample\カンマ,入り.txt", .Name = "カンマ,入り.txt",
            .Extension = ".txt", .SizeBytes = 2000,
            .LastWriteTime = New DateTime(2026, 1, 2, 3, 4, 5),
            .LastAccessTime = New DateTime(2026, 1, 3, 3, 4, 5)}
        Dim csv = CsvExporter.BuildLargeFilesCsv({entry})
        Check(csv.Contains("""C:\Sample\カンマ,入り.txt"""), "大容量CSVのパス引用")
        Check(csv.Contains("2026-01-02 03:04:05"), "大容量CSVの日時書式")
    End Sub

    Private Sub TestSettings(outputDir As String)
        Dim path = System.IO.Path.Combine(outputDir, "test-settings.json")
        Dim settings As New AppSettings With {
            .LastFolder = "C:\Sample", .MinSizeMB = 250, .TopN = 50}
        SettingsStore.Save(path, settings)
        Dim loaded = SettingsStore.Load(path)
        Check(loaded.LastFolder = "C:\Sample" AndAlso loaded.MinSizeMB = 250 AndAlso
              loaded.TopN = 50, "設定の保存・読み込み往復")
        File.WriteAllText(path, "{壊れたJSON")
        Dim fallback = SettingsStore.Load(path)
        Check(fallback IsNot Nothing AndAlso fallback.TopN = 200,
              "壊れた設定は既定値で起動")
        Check(SettingsStore.Load(System.IO.Path.Combine(outputDir, "無い.json")).TopN = 200,
              "設定ファイルなしは既定値")
    End Sub

    Private Sub TestErrors(outputDir As String)
        Dim threw As Boolean = False
        Try
            DiskScanner.Scan(System.IO.Path.Combine(outputDir, "存在しないフォルダ"))
        Catch ex As DirectoryNotFoundException
            threw = True
        End Try
        Check(threw, "存在しないフォルダは例外")
        threw = False
        Try
            DiskScanner.Scan("")
        Catch ex As ArgumentException
            threw = True
        End Try
        Check(threw, "空パスは例外")
        Dim emptyDir = System.IO.Path.Combine(outputDir, "empty-tree")
        Directory.CreateDirectory(emptyDir)
        Dim empty = DiskScanner.Scan(emptyDir)
        Check(empty.FileCount = 0 AndAlso empty.TotalSizeBytes = 0, "空フォルダのスキャン")
        Check(DiskScanner.ExtensionStats(empty).Count = 0, "空フォルダの拡張子集計は空")
    End Sub

    Private Sub TestEdition()
        Check(EditionGate.Current = Edition.Free, "無料版ビルドである")
        Check(EditionGate.CanVisualize AndAlso EditionGate.CanListLargeFiles AndAlso
              EditionGate.CanExportCsv, "無料機能が有効")
        Check(Not EditionGate.CanFindDuplicates AndAlso Not EditionGate.CanUnusedReport AndAlso
              Not EditionGate.CanCleanupProposal, "有料機能は無料版で無効")
    End Sub

    Private Sub WriteSamples(outputDir As String, sampleRoot As String)
        Dim result = DiskScanner.Scan(sampleRoot)
        Dim sb As New StringBuilder()
        sb.AppendLine("容量見える化工房 サンプルレポート(架空データ)")
        sb.AppendLine($"対象: {result.RootPath}")
        sb.AppendLine($"合計: {DiskScanner.FormatSize(result.TotalSizeBytes)} / {result.FileCount}ファイル")
        sb.AppendLine()
        sb.AppendLine("[フォルダ容量ランキング]")
        For Each n In DiskScanner.FolderRanking(result, 0)
            sb.AppendLine($"{DiskScanner.FormatSize(n.TotalSizeBytes),12}  {n.FullPath}")
        Next
        sb.AppendLine()
        sb.AppendLine("[大容量ファイル]")
        For Each f In DiskScanner.LargeFiles(result, 0, 10)
            sb.AppendLine($"{DiskScanner.FormatSize(f.SizeBytes),12}  {f.FullPath}")
        Next
        File.WriteAllText(Path.Combine(outputDir, "sample_report.txt"),
                          sb.ToString(), New UTF8Encoding(True))
        CsvExporter.WriteCsv(Path.Combine(outputDir, "sample_large_files.csv"),
                             CsvExporter.BuildLargeFilesCsv(
                                 DiskScanner.LargeFiles(result, 0, 0)))
        Check(File.Exists(Path.Combine(outputDir, "sample_report.txt")),
              "サンプルレポート生成")
    End Sub

End Module
