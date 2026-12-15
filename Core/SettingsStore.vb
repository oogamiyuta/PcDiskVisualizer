Imports System.IO
Imports System.Text.Json

''' <summary>設定(無料版/有料版で共通の保存場所)。</summary>
Public Class AppSettings
    Public Property LastFolder As String = ""
    ''' <summary>大容量ファイル一覧のしきい値(MB)。</summary>
    Public Property MinSizeMB As Double = 100
    ''' <summary>大容量ファイル一覧の表示件数。</summary>
    Public Property TopN As Integer = 200
End Class

Public Module SettingsStore

    Public Function SettingsDirectory() As String
        Return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PcDiskVisualizer")
    End Function

    Public Function DefaultSettingsPath() As String
        Return Path.Combine(SettingsDirectory(), "settings.json")
    End Function

    Public Function Load(path As String) As AppSettings
        Try
            If File.Exists(path) Then
                Dim json = File.ReadAllText(path)
                Dim loaded = JsonSerializer.Deserialize(Of AppSettings)(json)
                If loaded IsNot Nothing Then Return loaded
            End If
        Catch
            ' 壊れた設定は既定値で起動する(上書き保存で直る)
        End Try
        Return New AppSettings()
    End Function

    Public Sub Save(path As String, settings As AppSettings)
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path))
        Dim json = JsonSerializer.Serialize(settings,
            New JsonSerializerOptions With {.WriteIndented = True})
        File.WriteAllText(path, json)
    End Sub

End Module
