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
   Begin ComctlLib.Slider SL 
      Height          =   480
      Left            =   3900
      TabIndex        =   6
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   327682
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
   End
   Begin ComctlLib.TabStrip TS 
      Height          =   480
      Left            =   3900
      TabIndex        =   4
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   327682
      BeginProperty Tabs {0713E432-850A-101B-AFC0-4210102A8DA7} 
         NumTabs         =   1
         BeginProperty Tab1 {0713F341-850A-101B-AFC0-4210102A8DA7} 
            Caption         =   ""
            Object.Tag             =   ""
            ImageVarType    =   2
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
      LabelWrap       =   -1  'True
      HideSelection   =   -1  'True
      _Version        =   327682
      ForeColor       =   -2147483640
      BackColor       =   -2147483643
      BorderStyle     =   1
      Appearance      =   1
      NumItems        =   0
   End
   Begin ComctlLib.Toolbar TB 
      Align           =   1  'Align Top
      Height          =   480
      Left            =   0
      TabIndex        =   0
      Top             =   0
      Width           =   9000
      _ExtentX        =   15875
      _ExtentY        =   741
      Appearance      =   1
      _Version        =   327682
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
      SimpleText      =   ""
      _Version        =   327682
      BeginProperty Panels {0713E89E-850A-101B-AFC0-4210102A8DA7} 
         NumPanels       =   1
         BeginProperty Panel1 {0713E89F-850A-101B-AFC0-4210102A8DA7} 
            Object.Tag             =   ""
         EndProperty
      EndProperty
   End
   Begin ComctlLib.ImageList IL 
      Left            =   3900
      Top             =   3255
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      MaskColor       =   12632256
      _Version        =   327682
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
