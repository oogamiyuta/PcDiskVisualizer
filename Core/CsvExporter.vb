Imports System.IO
Imports System.Text

''' <summary>一覧のCSV出力(UTF-8 BOM付き、Excelでそのまま開ける)。</summary>
Public Module CsvExporter

    Public Function EscapeCsv(value As String) As String
        If value Is Nothing Then Return ""
        Dim q = ChrW(34)
        If value.Contains(","c) OrElse value.Contains(q) OrElse
           value.Contains(vbCr) OrElse value.Contains(vbLf) Then
            Return q & value.Replace(q, q & q) & q
        End If
        Return value
    End Function

    Public Function BuildLargeFilesCsv(files As IEnumerable(Of FileEntry)) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("パス,ファイル名,拡張子,サイズ(バイト),サイズ,更新日時,アクセス日時")
        For Each f In files
            sb.AppendLine(String.Join(",", {
                EscapeCsv(f.FullPath), EscapeCsv(f.Name), EscapeCsv(f.Extension),
                f.SizeBytes.ToString(), EscapeCsv(DiskScanner.FormatSize(f.SizeBytes)),
                f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                f.LastAccessTime.ToString("yyyy-MM-dd HH:mm:ss")}))
        Next
        Return sb.ToString()
    End Function

    Public Function BuildFolderCsv(folders As IEnumerable(Of FolderNode),
                                   totalBytes As Long) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("フォルダ,合計サイズ(バイト),合計サイズ,割合(%),ファイル数")
        For Each n In folders
            Dim pct = If(totalBytes > 0, n.TotalSizeBytes * 100.0 / totalBytes, 0)
            sb.AppendLine(String.Join(",", {
                EscapeCsv(n.FullPath), n.TotalSizeBytes.ToString(),
                EscapeCsv(DiskScanner.FormatSize(n.TotalSizeBytes)),
                pct.ToString("0.0"), n.TotalFileCount.ToString()}))
        Next
        Return sb.ToString()
    End Function

    Public Sub WriteCsv(path As String, content As String)
        File.WriteAllText(path, content, New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
    End Sub

End Module
