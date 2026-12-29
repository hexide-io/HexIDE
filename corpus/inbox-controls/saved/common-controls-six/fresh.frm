VERSION 5.00
Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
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
   Begin MSComctlLib.Slider SL 
      Height          =   480
      Left            =   3900
      TabIndex        =   6
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   393216
   End
   Begin MSComctlLib.ProgressBar PB 
      Height          =   480
      Left            =   3900
      TabIndex        =   5
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   393216
      Appearance      =   1
   End
   Begin MSComctlLib.TabStrip TS 
      Height          =   480
      Left            =   3900
      TabIndex        =   4
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   393216
      BeginProperty Tabs {1EFB6598-857C-11D1-B16A-00C0F0283628} 
         NumTabs         =   1
         BeginProperty Tab1 {1EFB659A-857C-11D1-B16A-00C0F0283628} 
            ImageVarType    =   2
         EndProperty
      EndProperty
   End
   Begin MSComctlLib.TreeView TV 
      Height          =   480
      Left            =   3900
      TabIndex        =   3
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      _Version        =   393217
      Style           =   7
      Appearance      =   1
   End
   Begin MSComctlLib.ListView LV 
      Height          =   480
      Left            =   3900
      TabIndex        =   2
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      LabelWrap       =   -1  'True
      HideSelection   =   -1  'True
      _Version        =   393217
      ForeColor       =   -2147483640
      BackColor       =   -2147483643
      BorderStyle     =   1
      Appearance      =   1
      NumItems        =   0
   End
   Begin MSComctlLib.Toolbar TB 
      Align           =   1  'Align Top
      Height          =   480
      Left            =   0
      TabIndex        =   0
      Top             =   0
      Width           =   9000
      _ExtentX        =   15875
      _ExtentY        =   847
      Appearance      =   1
      _Version        =   393216
   End
   Begin MSComctlLib.ImageList IL 
      Left            =   3900
      Top             =   3255
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      MaskColor       =   12632256
      _Version        =   393216
   End
   Begin MSComctlLib.StatusBar SB 
      Align           =   2  'Align Bottom
      Height          =   480
      Left            =   0
      TabIndex        =   1
      Top             =   6525
      Width           =   9000
      _ExtentX        =   15875
      _ExtentY        =   847
      _Version        =   393216
      BeginProperty Panels {8E3867A5-8586-11D1-B16A-00C0F0283628} 
         NumPanels       =   1
         BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
         EndProperty
      EndProperty
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
