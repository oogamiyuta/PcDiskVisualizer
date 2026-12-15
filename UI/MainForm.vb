Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' メイン画面(無料版)。フォルダ容量の見える化・大容量ファイル一覧・
''' 拡張子別集計・CSV出力。有料版画面(ProMainForm)が継承して拡張する。
''' </summary>
Public Class MainForm
    Inherits Form

    Protected _settings As AppSettings
    Protected _scanResult As ScanResult
    Protected _extraToolbar As FlowLayoutPanel
    Protected _editionNotice As Label

    Private _folderBox As TextBox
    Private _driveCombo As ComboBox
    Private _minSizeBox As NumericUpDown
    Private _scanButton As Button
    Private _cancelButton As Button
    Private _summaryLabel As Label
    Private _statusLabel As ToolStripStatusLabel
    Private _tree As TreeView
    Private _folderGrid As DataGridView
    Private _largeGrid As DataGridView
    Private _extGrid As DataGridView
    Private _cts As CancellationTokenSource

    Public Sub New()
        _settings = SettingsStore.Load(SettingsStore.DefaultSettingsPath())
        Text = $"容量見える化工房 ({EditionGate.DisplayName})"
        Width = 1180
        Height = 760
        MinimumSize = New Drawing.Size(900, 560)
        StartPosition = FormStartPosition.CenterScreen
        AllowDrop = True
        BuildUi()
        AddHandler DragEnter, AddressOf HandleDragEnter
        AddHandler DragDrop, AddressOf HandleDragDrop
        AddHandler FormClosing, AddressOf OnFormClosingSave
        If _settings.LastFolder <> "" Then _folderBox.Text = _settings.LastFolder
        SetStatus("スキャンするフォルダを選んで「スキャン開始」を押してください(フォルダのドラッグ&ドロップも可)。")
    End Sub

    ' ---------- UI構築 ----------

    Private Sub BuildUi()
        Dim top As New FlowLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True,
            .Padding = New Padding(8, 6, 8, 2)}
        top.Controls.Add(New Label With {.Text = "対象フォルダ:", .AutoSize = True,
                                         .Margin = New Padding(0, 8, 4, 0)})
        _folderBox = New TextBox With {.Width = 420, .Margin = New Padding(0, 4, 6, 4)}
        top.Controls.Add(_folderBox)
        top.Controls.Add(MakeButton("フォルダを選ぶ", AddressOf OnPickFolder))
        _driveCombo = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList,
                                          .Width = 110, .Margin = New Padding(0, 4, 6, 4)}
        For Each d In DriveInfo.GetDrives()
            If d.IsReady Then _driveCombo.Items.Add(d.Name)
        Next
        If _driveCombo.Items.Count > 0 Then _driveCombo.SelectedIndex = 0
        top.Controls.Add(_driveCombo)
        top.Controls.Add(MakeButton("ドライブ全体", AddressOf OnPickDrive))
        _scanButton = MakeButton("スキャン開始", AddressOf OnScanClicked)
        top.Controls.Add(_scanButton)
        _cancelButton = MakeButton("中止", AddressOf OnCancelClicked)
        _cancelButton.Enabled = False
        top.Controls.Add(_cancelButton)
        top.Controls.Add(New Label With {.Text = "  大容量しきい値(MB):", .AutoSize = True,
                                         .Margin = New Padding(0, 8, 4, 0)})
        _minSizeBox = New NumericUpDown With {
            .Minimum = 0, .Maximum = 1048576, .DecimalPlaces = 0,
            .Value = CDec(Math.Max(0, Math.Min(1048576, _settings.MinSizeMB))),
            .Width = 90, .Margin = New Padding(0, 4, 6, 4)}
        AddHandler _minSizeBox.ValueChanged, Sub(s, e) RefreshLargeGrid()
        top.Controls.Add(_minSizeBox)
        top.Controls.Add(MakeButton("大容量一覧をCSV出力", AddressOf OnExportLargeCsv))
        top.Controls.Add(MakeButton("フォルダ容量をCSV出力", AddressOf OnExportFolderCsv))

        _extraToolbar = New FlowLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True,
            .Padding = New Padding(8, 0, 8, 2), .Visible = False}

        _editionNotice = New Label With {
            .Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(12, 2, 8, 4),
            .Text = If(EditionGate.IsPro, "",
                       "無料版: フォルダ容量の見える化と大容量ファイル一覧が使えます。" &
                       "重複検出・長期間未使用レポート・自動クリーンアップ提案は有料版の機能です。")}

        _summaryLabel = New Label With {
            .Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(12, 2, 8, 6),
            .Font = New Drawing.Font(Font, Drawing.FontStyle.Bold),
            .Text = "未スキャン"}

        Dim tabs As New TabControl With {.Dock = DockStyle.Fill}

        Dim folderTab As New TabPage("フォルダ容量")
        Dim split As New SplitContainer With {.Dock = DockStyle.Fill,
                                              .Orientation = Orientation.Vertical}
        _tree = New TreeView With {.Dock = DockStyle.Fill}
        split.Panel1.Controls.Add(_tree)
        _folderGrid = MakeGrid({"フォルダ", "合計サイズ", "割合", "ファイル数"})
        AddHandler _folderGrid.CellPainting, AddressOf OnFolderGridPainting
        split.Panel2.Controls.Add(_folderGrid)
        folderTab.Controls.Add(split)
        tabs.TabPages.Add(folderTab)

        Dim largeTab As New TabPage("大容量ファイル")
        _largeGrid = MakeGrid({"ファイル名", "サイズ", "更新日時", "パス"})
        AddHandler _largeGrid.CellDoubleClick, AddressOf OnLargeGridDoubleClick
        largeTab.Controls.Add(_largeGrid)
        tabs.TabPages.Add(largeTab)

        Dim extTab As New TabPage("拡張子別")
        _extGrid = MakeGrid({"拡張子", "合計サイズ", "割合", "ファイル数"})
        extTab.Controls.Add(_extGrid)
        tabs.TabPages.Add(extTab)

        Dim status As New StatusStrip()
        _statusLabel = New ToolStripStatusLabel With {.Spring = True,
                                                      .TextAlign = Drawing.ContentAlignment.MiddleLeft}
        status.Items.Add(_statusLabel)

        Controls.Add(tabs)
        Controls.Add(_summaryLabel)
        Controls.Add(_editionNotice)
        Controls.Add(_extraToolbar)
        Controls.Add(top)
        Controls.Add(status)
        AddHandler Shown, Sub(s, e) split.SplitterDistance = 420
    End Sub

    Protected Function MakeButton(text As String, handler As EventHandler) As Button
        Dim btn As New Button With {.Text = text, .AutoSize = True,
                                    .Margin = New Padding(0, 2, 6, 6),
                                    .Padding = New Padding(8, 3, 8, 3)}
        AddHandler btn.Click, handler
        Return btn
    End Function

    Public Shared Function MakeGrid(columns As String()) As DataGridView
        Dim grid As New DataGridView With {
            .Dock = DockStyle.Fill, .ReadOnly = True, .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False, .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            .RowHeadersVisible = False}
        For Each c In columns
            grid.Columns.Add(c, c)
        Next
        Return grid
    End Function

    Protected Sub SetStatus(text As String)
        _statusLabel.Text = text
    End Sub

    ' ---------- 操作 ----------

    Private Sub OnPickFolder(sender As Object, e As EventArgs)
        Using dlg As New FolderBrowserDialog With {.Description = "スキャンするフォルダを選んでください"}
            If _folderBox.Text <> "" AndAlso Directory.Exists(_folderBox.Text) Then
                dlg.SelectedPath = _folderBox.Text
            End If
            If dlg.ShowDialog(Me) = DialogResult.OK Then _folderBox.Text = dlg.SelectedPath
        End Using
    End Sub

    Private Sub OnPickDrive(sender As Object, e As EventArgs)
        If _driveCombo.SelectedItem IsNot Nothing Then
            _folderBox.Text = _driveCombo.SelectedItem.ToString()
        End If
    End Sub

    Private Sub HandleDragEnter(sender As Object, e As DragEventArgs)
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.Copy
        End If
    End Sub

    Private Sub HandleDragDrop(sender As Object, e As DragEventArgs)
        Dim paths = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        If paths IsNot Nothing AndAlso paths.Length > 0 AndAlso Directory.Exists(paths(0)) Then
            _folderBox.Text = paths(0)
        End If
    End Sub

    Private Async Sub OnScanClicked(sender As Object, e As EventArgs)
        Dim root = _folderBox.Text.Trim()
        If root = "" OrElse Not Directory.Exists(root) Then
            MessageBox.Show("スキャンするフォルダを選んでください。", "容量見える化工房",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        _scanButton.Enabled = False
        _cancelButton.Enabled = True
        _cts = New CancellationTokenSource()
        Dim token = _cts.Token
        SetStatus($"スキャン中: {root}")
        Try
            Dim progress As New Progress(Of Integer)(
                Sub(n) SetStatus($"スキャン中: {root} ({n:N0}ファイル確認済み)"))
            Dim result = Await Task.Run(
                Function() DiskScanner.Scan(root, Sub(n) CType(progress, IProgress(Of Integer)).Report(n), token))
            _scanResult = result
            _settings.LastFolder = root
            SaveSettings()
            RefreshAll()
            Dim warn = If(result.Warnings.Count > 0,
                          $" 読めなかった場所{result.Warnings.Count}件(リンク・権限など)は除いています。", "")
            SetStatus($"スキャン完了: {result.FileCount:N0}ファイル / {DiskScanner.FormatSize(result.TotalSizeBytes)}。{warn}")
        Catch ex As OperationCanceledException
            SetStatus("スキャンを中止しました。")
        Catch ex As Exception
            MessageBox.Show($"スキャンできませんでした。{vbLf}{ex.Message}", "エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
            SetStatus("スキャンに失敗しました。")
        Finally
            _scanButton.Enabled = True
            _cancelButton.Enabled = False
            If _cts IsNot Nothing Then _cts.Dispose() : _cts = Nothing
        End Try
    End Sub

    Private Sub OnCancelClicked(sender As Object, e As EventArgs)
        If _cts IsNot Nothing Then _cts.Cancel()
    End Sub

    Private Sub OnExportLargeCsv(sender As Object, e As EventArgs)
        If Not EnsureScanned() Then Return
        Dim files = CurrentLargeFiles()
        ExportCsv("大容量ファイル一覧.csv", CsvExporter.BuildLargeFilesCsv(files),
                  $"大容量ファイル{files.Count}件をCSV出力しました。")
    End Sub

    Private Sub OnExportFolderCsv(sender As Object, e As EventArgs)
        If Not EnsureScanned() Then Return
        Dim folders = DiskScanner.FolderRanking(_scanResult, 0)
        ExportCsv("フォルダ容量.csv",
                  CsvExporter.BuildFolderCsv(folders, _scanResult.TotalSizeBytes),
                  $"フォルダ{folders.Count}件をCSV出力しました。")
    End Sub

    Protected Function EnsureScanned() As Boolean
        If _scanResult Is Nothing Then
            MessageBox.Show("先にフォルダをスキャンしてください。", "容量見える化工房",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return False
        End If
        Return True
    End Function

    Protected Sub ExportCsv(defaultName As String, content As String, doneMessage As String)
        Using dlg As New SaveFileDialog With {
            .Filter = "CSVファイル (*.csv)|*.csv", .FileName = defaultName,
            .Title = "CSV出力"}
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                CsvExporter.WriteCsv(dlg.FileName, content)
                SetStatus($"{doneMessage} {dlg.FileName}")
            Catch ex As Exception
                MessageBox.Show($"書き出せませんでした。{vbLf}{ex.Message}", "エラー",
                                MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Sub OnLargeGridDoubleClick(sender As Object, e As DataGridViewCellEventArgs)
        If e.RowIndex < 0 Then Return
        Dim path = CStr(_largeGrid.Rows(e.RowIndex).Cells(3).Value)
        Try
            Dim dir = System.IO.Path.GetDirectoryName(path)
            If Directory.Exists(dir) Then
                Process.Start(New ProcessStartInfo("explorer.exe", $"/select,""{path}""") With {
                    .UseShellExecute = True})
            End If
        Catch ex As Exception
            MessageBox.Show($"エクスプローラーで開けませんでした。{vbLf}{ex.Message}", "エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ' ---------- 表示更新 ----------

    Private Sub RefreshAll()
        Dim r = _scanResult
        Dim freeText = ""
        Try
            Dim drive = New DriveInfo(System.IO.Path.GetPathRoot(r.RootPath))
            If drive.IsReady Then
                freeText = $" / ドライブ空き {DiskScanner.FormatSize(drive.AvailableFreeSpace)}" &
                           $" (全{DiskScanner.FormatSize(drive.TotalSize)})"
            End If
        Catch
            ' ネットワークパス等では空き容量表示を省く
        End Try
        _summaryLabel.Text =
            $"{r.RootPath} : 合計 {DiskScanner.FormatSize(r.TotalSizeBytes)} / {r.FileCount:N0}ファイル{freeText}"
        _tree.BeginUpdate()
        _tree.Nodes.Clear()
        _tree.Nodes.Add(BuildTreeNode(r.RootNode, r.TotalSizeBytes))
        _tree.Nodes(0).Expand()
        _tree.EndUpdate()
        RefreshFolderGrid()
        RefreshLargeGrid()
        RefreshExtGrid()
    End Sub

    Private Function BuildTreeNode(node As FolderNode, total As Long) As TreeNode
        Dim pct = If(total > 0, node.TotalSizeBytes * 100.0 / total, 0)
        Dim tn As New TreeNode(
            $"{node.Name}  {DiskScanner.FormatSize(node.TotalSizeBytes)} ({pct:0.0}%)") With {
            .Tag = node.FullPath}
        For Each child In node.Children.Take(300)
            tn.Nodes.Add(BuildTreeNode(child, total))
        Next
        If node.Children.Count > 300 Then
            tn.Nodes.Add(New TreeNode($"…ほか{node.Children.Count - 300}フォルダ(容量順上位300件を表示)"))
        End If
        Return tn
    End Function

    Private Sub RefreshFolderGrid()
        _folderGrid.Rows.Clear()
        If _scanResult Is Nothing Then Return
        Dim total = _scanResult.TotalSizeBytes
        For Each n In DiskScanner.FolderRanking(_scanResult, 500)
            Dim pct = If(total > 0, n.TotalSizeBytes * 100.0 / total, 0)
            Dim idx = _folderGrid.Rows.Add(n.FullPath, DiskScanner.FormatSize(n.TotalSizeBytes),
                                           $"{pct:0.0}%", n.TotalFileCount.ToString("N0"))
            _folderGrid.Rows(idx).Cells(2).Tag = pct
        Next
    End Sub

    ''' <summary>割合セルに横棒を描く(容量の見える化)。</summary>
    Private Sub OnFolderGridPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
        If e.RowIndex < 0 OrElse e.ColumnIndex <> 2 Then Return
        Dim pctObj = _folderGrid.Rows(e.RowIndex).Cells(2).Tag
        If pctObj Is Nothing Then Return
        Dim pct = CDbl(pctObj)
        e.PaintBackground(e.ClipBounds, True)
        Dim barWidth = CInt((e.CellBounds.Width - 4) * Math.Min(100, pct) / 100.0)
        If barWidth > 0 Then
            Using brush As New Drawing.SolidBrush(Drawing.Color.FromArgb(120, 70, 130, 200))
                e.Graphics.FillRectangle(brush, e.CellBounds.X + 2, e.CellBounds.Y + 3,
                                         barWidth, e.CellBounds.Height - 6)
            End Using
        End If
        e.PaintContent(e.ClipBounds)
        e.Handled = True
    End Sub

    Protected Function CurrentLargeFiles() As List(Of FileEntry)
        Dim minBytes = CLng(CDbl(_minSizeBox.Value) * 1024 * 1024)
        Return DiskScanner.LargeFiles(_scanResult, minBytes, _settings.TopN)
    End Function

    Private Sub RefreshLargeGrid()
        If _largeGrid Is Nothing Then Return
        _largeGrid.Rows.Clear()
        If _scanResult Is Nothing Then Return
        For Each f In CurrentLargeFiles()
            _largeGrid.Rows.Add(f.Name, DiskScanner.FormatSize(f.SizeBytes),
                                f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"), f.FullPath)
        Next
    End Sub

    Private Sub RefreshExtGrid()
        _extGrid.Rows.Clear()
        If _scanResult Is Nothing Then Return
        Dim total = _scanResult.TotalSizeBytes
        For Each s In DiskScanner.ExtensionStats(_scanResult).Take(200)
            Dim pct = If(total > 0, s.TotalSizeBytes * 100.0 / total, 0)
            _extGrid.Rows.Add(s.Extension, DiskScanner.FormatSize(s.TotalSizeBytes),
                              $"{pct:0.0}%", s.FileCount.ToString("N0"))
        Next
    End Sub

    Private Sub OnFormClosingSave(sender As Object, e As FormClosingEventArgs)
        _settings.MinSizeMB = CDbl(_minSizeBox.Value)
        If _folderBox.Text.Trim() <> "" Then _settings.LastFolder = _folderBox.Text.Trim()
        SaveSettings()
    End Sub

    Private Sub SaveSettings()
        Try
            SettingsStore.Save(SettingsStore.DefaultSettingsPath(), _settings)
        Catch
            ' 設定保存失敗で操作を止めない
        End Try
    End Sub

End Class
