VERSION 5.00
Object = "{6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0"; "COMCTL32.OCX"
Begin VB.Form Form1 
   Caption         =   "Form1"
   ClientHeight    =   7005
   ClientLeft      =   60
   ClientTop       =   345
   ClientWidth     =   9000
   LinkTopic       =   "Form1"
   ScaleHeight     =   7005
   ScaleWidth      =   9000
   StartUpPosition =   3  'Windows Default
   Begin ComctlLib.Toolbar TB 
      Align           =   1  'Align Top
      Height          =   660
      Left            =   0
      TabIndex        =   0
      Top             =   0
      Width           =   9000
      _ExtentX        =   15875
      _ExtentY        =   1164
      ButtonWidth     =   1058
      ButtonHeight    =   1005
      Appearance      =   1
      ImageList       =   "IL"
      _Version        =   327682
      BeginProperty Buttons {0713E452-850A-101B-AFC0-4210102A8DA7} 
         NumButtons      =   5
         BeginProperty Button1 {0713F354-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   "New"
            Key             =   "new"
            Object.ToolTipText     =   "Makes a new one"
            Object.Tag             =   "tag1"
            ImageIndex      =   1
         EndProperty
         BeginProperty Button2 {0713F354-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   ""
            Key             =   "s1"
            Object.Tag             =   ""
            Style           =   3
         EndProperty
         BeginProperty Button3 {0713F354-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   "Check"
            Key             =   "chk"
            Object.Tag             =   ""
            ImageIndex      =   2
            Style           =   1
            Value           =   1
         EndProperty
         BeginProperty Button4 {0713F354-850A-101B-AFC0-4210102A8DA7} 
            Enabled         =   0   'False
            Caption         =   "One"
            Key             =   "g1"
            Object.Tag             =   ""
            Style           =   2
         EndProperty
         BeginProperty Button5 {0713F354-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   ""
            Key             =   "ph"
            Object.Tag             =   ""
            Style           =   4
            Object.Width           =   1500
         EndProperty
      EndProperty
   End
   Begin ComctlLib.Slider SL 
      Height          =   480
      Left            =   3900
      TabIndex        =   6
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   327682
      Max             =   40
      SelectRange     =   -1  'True
      SelStart        =   4
      SelLength       =   6
      TickFrequency   =   5
   End
   Begin ComctlLib.ProgressBar PB 
      Height          =   480
      Left            =   3900
      TabIndex        =   5
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   327682
      Appearance      =   1
      Max             =   250
   End
   Begin ComctlLib.TabStrip TS 
      Height          =   480
      Left            =   3900
      TabIndex        =   4
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      ImageList       =   "IL"
      _Version        =   327682
      BeginProperty Tabs {0713E432-850A-101B-AFC0-4210102A8DA7} 
         NumTabs         =   2
         BeginProperty Tab1 {0713F341-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   "First"
            Key             =   "t1"
            Object.Tag             =   ""
            ImageVarType    =   2
         EndProperty
         BeginProperty Tab2 {0713F341-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   "Second"
            Key             =   "t2"
            Object.Tag             =   ""
            Object.ToolTipText     =   "two"
            ImageVarType    =   2
            ImageIndex      =   1
         EndProperty
      EndProperty
   End
   Begin ComctlLib.TreeView TV 
      Height          =   480
      Left            =   3900
      TabIndex        =   3
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   327682
      Indentation     =   529
      LineStyle       =   1
      Style           =   7
      Appearance      =   1
   End
   Begin ComctlLib.ListView LV 
      Height          =   480
      Left            =   3900
      TabIndex        =   2
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      SortKey         =   1
      View            =   3
      Sorted          =   -1  'True
      LabelWrap       =   -1  'True
      HideSelection   =   -1  'True
      _Version        =   327682
      SmallIcons      =   "IL"
      ForeColor       =   -2147483640
      BackColor       =   -2147483643
      BorderStyle     =   1
      Appearance      =   1
      NumItems        =   3
      BeginProperty ColumnHeader(1) {0713E8C7-850A-101B-AFC0-4210102A8DA7} 
         Key             =   "nm"
         Object.Tag             =   ""
         Text            =   "Name"
         Object.Width           =   2646
      EndProperty
      BeginProperty ColumnHeader(2) {0713E8C7-850A-101B-AFC0-4210102A8DA7} 
         Alignment       =   1
         SubItemIndex    =   1
         Key             =   "sz"
         Object.Tag             =   ""
         Text            =   "Size"
         Object.Width           =   1587
      EndProperty
      BeginProperty ColumnHeader(3) {0713E8C7-850A-101B-AFC0-4210102A8DA7} 
         Alignment       =   2
         SubItemIndex    =   2
         Key             =   ""
         Object.Tag             =   ""
         Text            =   "Kind"
         Object.Width           =   1235
      EndProperty
   End
   Begin ComctlLib.StatusBar SB 
      Align           =   2  'Align Bottom
      Height          =   480
      Left            =   0
      TabIndex        =   1
      Top             =   6525
      Width           =   9000
      _ExtentX        =   15875
      _ExtentY        =   847
      SimpleText      =   "simple"
      _Version        =   327682
      BeginProperty Panels {0713E89E-850A-101B-AFC0-4210102A8DA7} 
         NumPanels       =   3
         BeginProperty Panel1 {0713E89F-850A-101B-AFC0-4210102A8DA7} 
            AutoSize        =   1
            Object.Width           =   11165
            Text            =   "Ready"
            TextSave        =   "Ready"
            Key             =   "main"
            Object.Tag             =   ""
         EndProperty
         BeginProperty Panel2 {0713E89F-850A-101B-AFC0-4210102A8DA7} 
            Style           =   1
            Alignment       =   1
            Bevel           =   2
            TextSave        =   "CAPS"
            Key             =   "caps"
            Object.Tag             =   ""
         EndProperty
         BeginProperty Panel3 {0713E89F-850A-101B-AFC0-4210102A8DA7} 
            Style           =   5
            Object.Width           =   1587
            MinWidth        =   1587
            TextSave        =   "01:51"
            Key             =   "time"
            Object.Tag             =   ""
            Object.ToolTipText     =   "Now"
         EndProperty
      EndProperty
   End
   Begin ComctlLib.ImageList IL 
      Left            =   3900
      Top             =   3255
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      ImageWidth      =   16
      ImageHeight     =   16
      MaskColor       =   12632256
      _Version        =   327682
      BeginProperty Images {0713E8C2-850A-101B-AFC0-4210102A8DA7} 
         NumListImages   =   2
         BeginProperty ListImage1 {0713E8C3-850A-101B-AFC0-4210102A8DA7} 
            Picture         =   "items.frx":0000
            Key             =   "red"
         EndProperty
         BeginProperty ListImage2 {0713E8C3-850A-101B-AFC0-4210102A8DA7} 
            Picture         =   "items.frx":0352
            Key             =   "blue"
            Object.Tag             =   "second"
         EndProperty
      EndProperty
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
