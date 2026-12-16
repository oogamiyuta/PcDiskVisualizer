Imports System.IO

''' <summary>スキャンで見つかった1ファイルの情報。</summary>
Public Class FileEntry
    Public Property FullPath As String = ""
    Public Property Name As String = ""
    Public Property Extension As String = ""
    Public Property SizeBytes As Long
    Public Property LastWriteTime As DateTime
    Public Property LastAccessTime As DateTime

    Public Shared Function FromFileInfo(fi As FileInfo) As FileEntry
        Return New FileEntry With {
            .FullPath = fi.FullName,
            .Name = fi.Name,
            .Extension = If(fi.Extension, "").ToLowerInvariant(),
            .SizeBytes = fi.Length,
            .LastWriteTime = fi.LastWriteTime,
            .LastAccessTime = fi.LastAccessTime}
    End Function

    ''' <summary>最終使用とみなす日時(更新・アクセスの新しい方)。</summary>
    Public ReadOnly Property LastUsedTime As DateTime
        Get
            Return If(LastAccessTime > LastWriteTime, LastAccessTime, LastWriteTime)
        End Get
    End Property
End Class

''' <summary>フォルダ容量ツリーの1ノード(配下合計を含む)。</summary>
Public Class FolderNode
    Public Property Name As String = ""
    Public Property FullPath As String = ""
    ''' <summary>このフォルダ直下ファイルの合計。</summary>
    Public Property OwnSizeBytes As Long
    ''' <summary>配下すべてを含む合計。</summary>
    Public Property TotalSizeBytes As Long
    Public Property OwnFileCount As Integer
    Public Property TotalFileCount As Integer
    Public Property Children As New List(Of FolderNode)
End Class

''' <summary>拡張子別の集計。</summary>
Public Class ExtensionStat
    Public Property Extension As String = ""
    Public Property FileCount As Integer
    Public Property TotalSizeBytes As Long
End Class

''' <summary>1回のスキャン結果。</summary>
Public Class ScanResult
    Public Property RootPath As String = ""
    Public Property ScannedAt As DateTime
    Public Property RootNode As FolderNode
    Public Property Files As New List(Of FileEntry)
    ''' <summary>読めなかったフォルダ/ファイルの警告(処理は続行)。</summary>
    Public Property Warnings As New List(Of String)
    ''' <summary>理由付きでスキップした場所。</summary>
    Public Property Skipped As New List(Of SkippedEntry)

    Public ReadOnly Property TotalSizeBytes As Long
        Get
            Return If(RootNode Is Nothing, 0, RootNode.TotalSizeBytes)
        End Get
    End Property

    Public ReadOnly Property FileCount As Integer
        Get
            Return Files.Count
        End Get
    End Property
End Class

''' <summary>非同期スキャンの進捗(画面表示用)。</summary>
Public Class ScanProgressInfo
    Public Property FilesScanned As Integer
    Public Property FoldersScanned As Integer
    Public Property BytesScanned As Long
    Public Property SkippedCount As Integer
    Public Property CurrentPath As String = ""
    Public Property Elapsed As TimeSpan
End Class

''' <summary>スキャンで安全にスキップした理由。</summary>
Public Enum SkipReason
    AccessDenied = 0
    ReparsePoint = 1
    CloudPlaceholder = 2
    IoError = 3
    NotFound = 4
End Enum

''' <summary>スキップしたフォルダ/ファイルの記録(理由付き)。</summary>
Public Class SkippedEntry
    Public Property FullPath As String = ""
    Public Property Reason As SkipReason
    Public Property Detail As String = ""
    ''' <summary>プレースホルダーの論理サイズ等(分かる場合のみ)。</summary>
    Public Property LogicalSizeBytes As Long

    Public ReadOnly Property ReasonLabel As String
        Get
            Select Case Reason
                Case SkipReason.AccessDenied : Return "アクセス拒否"
                Case SkipReason.ReparsePoint : Return "ジャンクション/リンク"
                Case SkipReason.CloudPlaceholder : Return "OneDrive等のプレースホルダー"
                Case SkipReason.NotFound : Return "見つからない"
                Case Else : Return "読み取りエラー"
            End Select
        End Get
    End Property
End Class
