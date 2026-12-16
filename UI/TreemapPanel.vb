Imports System.Windows.Forms

''' <summary>
''' ツリーマップ描画パネル。面積=容量で子フォルダを色分け表示し、
''' クリックで掘り下げ(ItemClicked)を通知する。配置計算は
''' TreemapLayout(Core)に分離している。
''' </summary>
Public Class TreemapPanel
    Inherits Panel

    Public Event ItemClicked(item As TreemapItem)
    Public Event ItemHovered(item As TreemapItem)

    Private _node As FolderNode
    Private _items As New List(Of TreemapItem)

    Private Shared ReadOnly Palette As Drawing.Color() = {
        Drawing.Color.FromArgb(94, 141, 201), Drawing.Color.FromArgb(240, 173, 78),
        Drawing.Color.FromArgb(108, 184, 126), Drawing.Color.FromArgb(217, 108, 108),
        Drawing.Color.FromArgb(151, 117, 201), Drawing.Color.FromArgb(92, 184, 184),
        Drawing.Color.FromArgb(230, 126, 180), Drawing.Color.FromArgb(165, 190, 90),
        Drawing.Color.FromArgb(120, 144, 180), Drawing.Color.FromArgb(205, 150, 100)}

    Public Sub New()
        DoubleBuffered = True
        BackColor = Drawing.Color.White
        BorderStyle = BorderStyle.FixedSingle
    End Sub

    <System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property CurrentNode As FolderNode
        Get
            Return _node
        End Get
        Set(value As FolderNode)
            _node = value
            Relayout()
            Invalidate()
        End Set
    End Property

    Public ReadOnly Property Items As List(Of TreemapItem)
        Get
            Return _items
        End Get
    End Property

    Private Sub Relayout()
        If _node Is Nothing OrElse ClientSize.Width <= 0 OrElse ClientSize.Height <= 0 Then
            _items = New List(Of TreemapItem)
            Return
        End If
        _items = TreemapLayout.Layout(_node, ClientSize.Width, ClientSize.Height)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        Relayout()
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        If _items.Count = 0 Then
            Dim text = If(_node Is Nothing, "スキャンするとここにツリーマップを表示します。",
                          "このフォルダには容量のある子フォルダ/ファイルがありません。")
            TextRenderer.DrawText(e.Graphics, text, Font,
                                  New Drawing.Rectangle(12, 12, ClientSize.Width - 24, 40),
                                  Drawing.Color.Gray,
                                  TextFormatFlags.WordBreak)
            Return
        End If
        For i = 0 To _items.Count - 1
            Dim item = _items(i)
            Dim rect As New Drawing.RectangleF(
                CSng(item.X), CSng(item.Y), CSng(item.Width), CSng(item.Height))
            Dim color = If(item.IsOwnFiles, Drawing.Color.FromArgb(190, 190, 190),
                        If(item.IsOther, Drawing.Color.FromArgb(160, 160, 160),
                           Palette(i Mod Palette.Length)))
            Using brush As New Drawing.SolidBrush(color)
                e.Graphics.FillRectangle(brush, rect)
            End Using
            e.Graphics.DrawRectangle(Drawing.Pens.White, rect.X, rect.Y, rect.Width, rect.Height)
            If rect.Width >= 70 AndAlso rect.Height >= 30 Then
                Dim label = $"{item.Name}{vbLf}{DiskScanner.FormatSize(item.SizeBytes)} ({item.Share * 100:0.0}%)"
                Dim textRect As New Drawing.Rectangle(
                    CInt(rect.X) + 4, CInt(rect.Y) + 3,
                    Math.Max(0, CInt(rect.Width) - 8), Math.Max(0, CInt(rect.Height) - 6))
                TextRenderer.DrawText(e.Graphics, label, Font, textRect,
                                      Drawing.Color.White,
                                      TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis)
            End If
        Next
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        Dim item = TreemapLayout.HitTest(_items, e.X, e.Y)
        If item IsNot Nothing Then RaiseEvent ItemClicked(item)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim item = TreemapLayout.HitTest(_items, e.X, e.Y)
        Cursor = If(item IsNot Nothing AndAlso item.Node IsNot Nothing,
                    Cursors.Hand, Cursors.Default)
        RaiseEvent ItemHovered(item)
    End Sub

End Class
