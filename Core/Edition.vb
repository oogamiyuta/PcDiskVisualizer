' 無料版/有料版の出し分け(無料版ビルド)。
' 無料版: フォルダ容量の見える化、大容量ファイル一覧、拡張子別集計、CSV出力。
' 有料版(BOOTHで販売予定): 重複ファイル検出、長期間未使用ファイルの
' レポート生成、自動クリーンアップ提案(プレビュー+明示確認つき)。
' 有料版の実装はこのリポジトリには含まれず、無料版では案内表示のみ行う。

' 版はビルドで固定され、実行時の切替はない。

Public Enum Edition
    Free = 0
    Pro = 1
End Enum

Public Module EditionGate

    Public ReadOnly Property Current As Edition
        Get
            Return Edition.Free
        End Get
    End Property

    Public ReadOnly Property IsPro As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property DisplayName As String
        Get
            Return "無料版"
        End Get
    End Property

    ' --- 無料版で使えるもの ---
    Public ReadOnly Property CanVisualize As Boolean
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property CanListLargeFiles As Boolean
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property CanExportCsv As Boolean
        Get
            Return True
        End Get
    End Property

    ' --- 有料版のみ(無料版では案内表示だけ)---
    Public ReadOnly Property CanFindDuplicates As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanUnusedReport As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanCleanupProposal As Boolean
        Get
            Return False
        End Get
    End Property


    Public ReadOnly Property CanSafeCleanup As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanHashCache As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanGrowthHistory As Boolean
        Get
            Return False
        End Get
    End Property

End Module
