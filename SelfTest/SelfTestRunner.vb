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
