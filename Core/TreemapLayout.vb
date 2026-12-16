''' <summary>ツリーマップの1区画(座標は指定した矩形内の実数座標)。</summary>
Public Class TreemapItem
    ''' <summary>対応フォルダ。直下ファイル/その他集約では Nothing。</summary>
    Public Property Node As FolderNode
    Public Property Name As String = ""
    Public Property FullPath As String = ""
    Public Property SizeBytes As Long
    ''' <summary>このフォルダ直下ファイルの集約区画か。</summary>
    Public Property IsOwnFiles As Boolean
    ''' <summary>表示上限を超えた小さいフォルダの集約区画か。</summary>
    Public Property IsOther As Boolean
    Public Property X As Double
    Public Property Y As Double
    Public Property Width As Double
    Public Property Height As Double
    ''' <summary>親フォルダ合計に対する割合(0〜1)。</summary>
    Public Property Share As Double

    Public ReadOnly Property Area As Double
        Get
            Return Width * Height
        End Get
    End Property

    Public Function Contains(px As Double, py As Double) As Boolean
        Return px >= X AndAlso px < X + Width AndAlso py >= Y AndAlso py < Y + Height
    End Function
End Class

''' <summary>
''' フォルダ容量のツリーマップ配置(squarified treemap)。
''' 子フォルダ(配下合計)と直下ファイルを面積比例で並べる純粋ロジックで、
''' 描画やクリック処理(UI)とは分離している。
''' </summary>
Public Module TreemapLayout

    Public Const DefaultMaxItems As Integer = 60

    ''' <summary>
    ''' node の内訳を (0,0)-(width,height) の矩形へ配置する。
    ''' サイズ0の子は除く。上限を超えた分は「その他」に集約する。
    ''' </summary>
    Public Function Layout(node As FolderNode, width As Double, height As Double,
                           Optional maxItems As Integer = DefaultMaxItems) As List(Of TreemapItem)
        Dim items As New List(Of TreemapItem)
        If node Is Nothing OrElse width <= 0 OrElse height <= 0 Then Return items
        If maxItems < 2 Then maxItems = 2

        Dim entries As New List(Of TreemapItem)
        For Each child In node.Children.Where(Function(c) c.TotalSizeBytes > 0).
                OrderByDescending(Function(c) c.TotalSizeBytes).
                ThenBy(Function(c) c.FullPath, StringComparer.OrdinalIgnoreCase)
            entries.Add(New TreemapItem With {
                .Node = child, .Name = child.Name, .FullPath = child.FullPath,
                .SizeBytes = child.TotalSizeBytes})
        Next
        If node.OwnSizeBytes > 0 Then
            entries.Add(New TreemapItem With {
                .Name = "(直下ファイル)", .FullPath = node.FullPath,
                .SizeBytes = node.OwnSizeBytes, .IsOwnFiles = True})
            entries = entries.OrderByDescending(Function(e) e.SizeBytes).
                ThenBy(Function(e) e.Name, StringComparer.Ordinal).ToList()
        End If
        If entries.Count = 0 Then Return items

        If entries.Count > maxItems Then
            Dim tail = entries.Skip(maxItems - 1).ToList()
            entries = entries.Take(maxItems - 1).ToList()
            entries.Add(New TreemapItem With {
                .Name = $"その他({tail.Count}フォルダ)", .FullPath = node.FullPath,
                .SizeBytes = tail.Sum(Function(e) e.SizeBytes), .IsOther = True})
        End If

        Dim total = entries.Sum(Function(e) e.SizeBytes)
        If total <= 0 Then Return items
        For Each e In entries
            e.Share = e.SizeBytes / CDbl(total)
        Next

        ' 面積を矩形面積に比例させるための換算係数
        Dim scale = (width * height) / CDbl(total)
        Squarify(entries, 0, 0, width, height, scale)
        Return entries
    End Function

    ''' <summary>座標にある区画を返す(なければ Nothing)。クリック掘り下げ用。</summary>
    Public Function HitTest(items As IEnumerable(Of TreemapItem),
                            px As Double, py As Double) As TreemapItem
        If items Is Nothing Then Return Nothing
        Return items.FirstOrDefault(Function(i) i.Contains(px, py))
    End Function

    ' --- squarified treemap 本体 ---

    Private Sub Squarify(items As List(Of TreemapItem),
                         x As Double, y As Double,
                         width As Double, height As Double, scale As Double)
        Dim remaining = New List(Of TreemapItem)(items)
        Dim rx = x, ry = y, rw = width, rh = height
        While remaining.Count > 0
            Dim side = Math.Min(rw, rh)
            Dim row As New List(Of TreemapItem) From {remaining(0)}
            Dim i = 1
            While i < remaining.Count AndAlso
                  Worst(row, side, scale) >= Worst(WithItem(row, remaining(i)), side, scale)
                row.Add(remaining(i))
                i += 1
            End While
            LayoutRow(row, rx, ry, rw, rh, scale)
            Dim rowArea = row.Sum(Function(e) e.SizeBytes) * scale
            If rw <= rh Then
                Dim rowHeight = If(rw > 0, rowArea / rw, 0)
                ry += rowHeight : rh -= rowHeight
            Else
                Dim rowWidth = If(rh > 0, rowArea / rh, 0)
                rx += rowWidth : rw -= rowWidth
            End If
            remaining.RemoveRange(0, row.Count)
        End While
    End Sub

    Private Function WithItem(row As List(Of TreemapItem), item As TreemapItem) As List(Of TreemapItem)
        Dim copy = New List(Of TreemapItem)(row)
        copy.Add(item)
        Return copy
    End Function

    ''' <summary>行内区画の縦横比の最悪値(小さいほど正方形に近い)。</summary>
    Private Function Worst(row As List(Of TreemapItem), side As Double, scale As Double) As Double
        If side <= 0 Then Return Double.MaxValue
        Dim areas = row.Select(Function(e) e.SizeBytes * scale).ToList()
        Dim sum = areas.Sum()
        If sum <= 0 Then Return Double.MaxValue
        Dim thickness = sum / side
        Dim worstRatio = 0.0
        For Each area In areas
            Dim length = area / thickness
            Dim ratio = Math.Max(thickness / length, length / thickness)
            If ratio > worstRatio Then worstRatio = ratio
        Next
        Return worstRatio
    End Function

    Private Sub LayoutRow(row As List(Of TreemapItem),
                          x As Double, y As Double,
                          width As Double, height As Double, scale As Double)
        Dim rowArea = row.Sum(Function(e) e.SizeBytes) * scale
        If width <= height Then
            ' 横いっぱいの行を上から積む
            Dim rowHeight = If(width > 0, rowArea / width, 0)
            Dim cx = x
            For Each e In row
                Dim w = If(rowHeight > 0, e.SizeBytes * scale / rowHeight, 0)
                e.X = cx : e.Y = y : e.Width = w : e.Height = rowHeight
                cx += w
            Next
        Else
            ' 縦いっぱいの列を左から積む
            Dim rowWidth = If(height > 0, rowArea / height, 0)
            Dim cy = y
            For Each e In row
                Dim h = If(rowWidth > 0, e.SizeBytes * scale / rowWidth, 0)
                e.X = x : e.Y = cy : e.Width = rowWidth : e.Height = h
                cy += h
            Next
        End If
    End Sub

End Module
