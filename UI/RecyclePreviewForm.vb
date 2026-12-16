Imports System.Windows.Forms

''' <summary>
''' ゴミ箱へ移動する前のプレビュー+明示確認画面(共通)。
''' 対象全件と合計容量を表示し、確認チェックを入れた場合のみ
''' 実行ボタンを有効にする。完全削除はせず、ゴミ箱から元に戻せる。
''' moveAction を渡すと有料版の履歴記録付き実行などへ差し替えられる。
''' </summary>
Public Class RecyclePreviewForm
    Inherits Form

    Private ReadOnly _targets As List(Of FileEntry)
    Private ReadOnly _moveAction As Func(Of List(Of String), RecycleMoveResult)
    Private _confirmCheck As CheckBox
    Private _executeButton As Button

    <System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property Result As RecycleMoveResult

    Public Sub New(targets As List(Of FileEntry),
                   Optional moveAction As Func(Of List(Of String), RecycleMoveResult) = Nothing)
        _targets = targets
        _moveAction = moveAction
        Text = "ゴミ箱へ移動するファイルの確認(プレビュー)"
        Width = 900
        Height = 560
        StartPosition = FormStartPosition.CenterParent
        Dim total = targets.Sum(Function(f) f.SizeBytes)
        Dim header As New Label With {
            .Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(12, 10, 12, 6),
            .Text = $"以下の{targets.Count}件(合計 {DiskScanner.FormatSize(total)})をゴミ箱へ移動します。" &
                    $"{vbLf}完全削除ではありません。ゴミ箱から元に戻せます。内容を確認してください。"}
        Dim grid = MainForm.MakeGrid({"サイズ", "パス"})
        For Each f In targets
            grid.Rows.Add(DiskScanner.FormatSize(f.SizeBytes), f.FullPath)
        Next
        _confirmCheck = New CheckBox With {
            .Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(12, 6, 12, 6),
            .Text = "一覧を確認しました。チェックしたファイルをゴミ箱へ移動してよい"}
        Dim buttons As New FlowLayoutPanel With {
            .Dock = DockStyle.Bottom, .AutoSize = True, .Padding = New Padding(8, 4, 8, 8),
            .FlowDirection = FlowDirection.RightToLeft}
        _executeButton = New Button With {.Text = "ゴミ箱へ移動する", .AutoSize = True,
                                          .Enabled = False, .Padding = New Padding(12, 4, 12, 4)}
        Dim openBinButton As New Button With {.Text = "ゴミ箱を開く", .AutoSize = True,
                                              .Padding = New Padding(12, 4, 12, 4)}
        Dim cancelButton As New Button With {.Text = "やめる", .AutoSize = True,
                                             .DialogResult = DialogResult.Cancel,
                                             .Padding = New Padding(12, 4, 12, 4)}
        buttons.Controls.Add(_executeButton)
        buttons.Controls.Add(openBinButton)
        buttons.Controls.Add(cancelButton)
        AddHandler _confirmCheck.CheckedChanged,
            Sub(s, e) _executeButton.Enabled = _confirmCheck.Checked
        AddHandler _executeButton.Click, AddressOf OnExecute
        AddHandler openBinButton.Click, AddressOf OnOpenRecycleBin
        Controls.Add(grid)
        Controls.Add(header)
        Controls.Add(_confirmCheck)
        Controls.Add(buttons)
    End Sub

    Private Sub OnOpenRecycleBin(sender As Object, e As EventArgs)
        Try
            Process.Start(New ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") With {
                .UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show($"ゴミ箱を開けませんでした。{vbLf}{ex.Message}", "エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub OnExecute(sender As Object, e As EventArgs)
        If Not _confirmCheck.Checked Then Return
        Dim paths = _targets.Select(Function(f) f.FullPath).ToList()
        Try
            If _moveAction IsNot Nothing Then
                Result = _moveAction(paths)
            Else
                Result = RecycleMover.MoveToRecycleBin(
                    paths, New WindowsRecycleBin(), confirmed:=True)
            End If
        Catch ex As Exception
            MessageBox.Show($"ゴミ箱へ移動できませんでした。{vbLf}{ex.Message}", "エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return
        End Try
        Dim message = $"ゴミ箱へ移動: {Result.MovedCount}件 / 失敗: {Result.FailedCount}件"
        If Result.FailedCount > 0 Then
            message &= vbLf & String.Join(vbLf,
                Result.FailedEntries.Take(5).Select(
                    Function(en) $"{en.Path} ({en.ErrorMessage})"))
        End If
        message &= vbLf & "元に戻す場合はゴミ箱を開いて「元に戻す」を選んでください。"
        MessageBox.Show(message, "完了", MessageBoxButtons.OK, MessageBoxIcon.Information)
        DialogResult = DialogResult.OK
        Close()
    End Sub

End Class
