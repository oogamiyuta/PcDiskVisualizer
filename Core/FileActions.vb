Imports System.IO

''' <summary>
''' ゴミ箱への移動手段。実機では WindowsRecycleBin、検証では偽実装を
''' 差し込んで「実データをゴミ箱へ送らずに」動作を確かめられる。
''' </summary>
Public Interface IRecycleBin
    ''' <summary>ファイルをゴミ箱へ送る(完全削除はしない)。失敗時は例外。</summary>
    Sub SendToRecycleBin(path As String)
End Interface

''' <summary>Windowsのゴミ箱へ送る実装(元に戻せる)。</summary>
Public Class WindowsRecycleBin
    Implements IRecycleBin

    Public Sub SendToRecycleBin(path As String) Implements IRecycleBin.SendToRecycleBin
        If Directory.Exists(path) Then
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
                path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
        Else
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
        End If
    End Sub
End Class

''' <summary>ゴミ箱移動の1件分の結果。</summary>
Public Class RecycleMoveEntry
    Public Property Path As String = ""
    Public Property Success As Boolean
    Public Property ErrorMessage As String = ""
End Class

''' <summary>ゴミ箱移動全体の結果(成功/失敗を分けて保持)。</summary>
Public Class RecycleMoveResult
    Public Property Entries As New List(Of RecycleMoveEntry)

    Public ReadOnly Property MovedPaths As List(Of String)
        Get
            Return Entries.Where(Function(e) e.Success).
                Select(Function(e) e.Path).ToList()
        End Get
    End Property

    Public ReadOnly Property FailedEntries As List(Of RecycleMoveEntry)
        Get
            Return Entries.Where(Function(e) Not e.Success).ToList()
        End Get
    End Property

    Public ReadOnly Property MovedCount As Integer
        Get
            Return MovedPaths.Count
        End Get
    End Property

    Public ReadOnly Property FailedCount As Integer
        Get
            Return FailedEntries.Count
        End Get
    End Property
End Class

''' <summary>
''' プレビュー確認済みの場合のみゴミ箱へ移動する安全実行部。
''' 確認なし(confirmed=False)では一切移動せず例外にする。
''' 重複パスは1回だけ処理し、存在しないパスは失敗として記録する。
''' </summary>
Public Module RecycleMover

    Public Function MoveToRecycleBin(paths As IEnumerable(Of String),
                                     bin As IRecycleBin,
                                     confirmed As Boolean) As RecycleMoveResult
        If Not confirmed Then
            Throw New InvalidOperationException(
                "プレビュー確認が済んでいないため、ゴミ箱へ移動しません。")
        End If
        If bin Is Nothing Then Throw New ArgumentNullException(NameOf(bin))
        Dim result As New RecycleMoveResult()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each path In paths
            If String.IsNullOrWhiteSpace(path) Then Continue For
            If Not seen.Add(path) Then Continue For
            Dim entry As New RecycleMoveEntry With {.Path = path}
            Try
                If Not File.Exists(path) AndAlso Not Directory.Exists(path) Then
                    entry.Success = False
                    entry.ErrorMessage = "見つかりません(既に移動/削除済みの可能性)"
                Else
                    bin.SendToRecycleBin(path)
                    entry.Success = True
                End If
            Catch ex As Exception
                entry.Success = False
                entry.ErrorMessage = ex.Message
            End Try
            result.Entries.Add(entry)
        Next
        Return result
    End Function

    ''' <summary>
    ''' エクスプローラーでファイルを選択表示する引数。
    ''' 空白やカンマを含むパスでも壊れないよう引用符で囲む。
    ''' </summary>
    Public Function ExplorerSelectArguments(path As String) As String
        If String.IsNullOrWhiteSpace(path) Then
            Throw New ArgumentException("パスが指定されていません。")
        End If
        Return $"/select,""{path}"""
    End Function

End Module
