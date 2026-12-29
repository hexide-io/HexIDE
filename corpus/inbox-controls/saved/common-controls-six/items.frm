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
      Max             =   40
      SelectRange     =   -1  'True
      SelStart        =   4
      SelLength       =   6
      TickFrequency   =   5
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
      Max             =   250
   End
   Begin MSComctlLib.TabStrip TS 
      Height          =   480
      Left            =   3900
      TabIndex        =   4
      Top             =   3255
      Width           =   1200
      _ExtentX        =   2117
      _ExtentY        =   847
      ImageList       =   "IL"
      _Version        =   393216
      BeginProperty Tabs {1EFB6598-857C-11D1-B16A-00C0F0283628} 
         NumTabs         =   2
         BeginProperty Tab1 {1EFB659A-857C-11D1-B16A-00C0F0283628} 
            Caption         =   "First"
            Key             =   "t1"
            ImageVarType    =   2
         EndProperty
         BeginProperty Tab2 {1EFB659A-857C-11D1-B16A-00C0F0283628} 
            Caption         =   "Second"
            Key             =   "t2"
            Object.ToolTipText     =   "two"
            ImageVarType    =   2
            ImageIndex      =   1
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
      Indentation     =   529
      LineStyle       =   1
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
      SortKey         =   1
      View            =   3
      Sorted          =   -1  'True
      LabelWrap       =   -1  'True
      HideSelection   =   -1  'True
      _Version        =   393217
      SmallIcons      =   "IL"
      ForeColor       =   -2147483640
      BackColor       =   -2147483643
      BorderStyle     =   1
      Appearance      =   1
      NumItems        =   3
      BeginProperty ColumnHeader(1) {BDD1F052-858B-11D1-B16A-00C0F0283628} 
         Key             =   "nm"
         Text            =   "Name"
         Object.Width           =   2646
      EndProperty
      BeginProperty ColumnHeader(2) {BDD1F052-858B-11D1-B16A-00C0F0283628} 
         Alignment       =   1
         SubItemIndex    =   1
         Key             =   "sz"
         Text            =   "Size"
         Object.Width           =   1587
      EndProperty
      BeginProperty ColumnHeader(3) {BDD1F052-858B-11D1-B16A-00C0F0283628} 
         Alignment       =   2
         SubItemIndex    =   2
         Text            =   "Kind"
         Object.Width           =   1235
      EndProperty
   End
   Begin MSComctlLib.Toolbar TB 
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
      _Version        =   393216
      BeginProperty Buttons {66833FE8-8583-11D1-B16A-00C0F0283628} 
         NumButtons      =   5
         BeginProperty Button1 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Caption         =   "New"
            Key             =   "new"
            Object.ToolTipText     =   "Makes a new one"
            Object.Tag             =   "tag1"
            ImageIndex      =   1
         EndProperty
         BeginProperty Button2 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Key             =   "s1"
            Style           =   3
         EndProperty
         BeginProperty Button3 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Caption         =   "Check"
            Key             =   "chk"
            ImageIndex      =   2
            Style           =   1
            Value           =   1
         EndProperty
         BeginProperty Button4 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Enabled         =   0   'False
            Caption         =   "One"
            Key             =   "g1"
            Style           =   2
         EndProperty
         BeginProperty Button5 {66833FEA-8583-11D1-B16A-00C0F0283628} 
            Key             =   "ph"
            Style           =   4
            Object.Width           =   1500
         EndProperty
      EndProperty
   End
   Begin MSComctlLib.ImageList IL 
      Left            =   3900
      Top             =   3255
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      ImageWidth      =   16
      ImageHeight     =   16
      MaskColor       =   12632256
      _Version        =   393216
      BeginProperty Images {2C247F25-8591-11D1-B16A-00C0F0283628} 
         NumListImages   =   2
         BeginProperty ListImage1 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "items.frx":0000
            Key             =   "red"
         EndProperty
         BeginProperty ListImage2 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "items.frx":0352
            Key             =   "blue"
            Object.Tag             =   "second"
         EndProperty
      EndProperty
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
      SimpleText      =   "simple"
      _Version        =   393216
      BeginProperty Panels {8E3867A5-8586-11D1-B16A-00C0F0283628} 
         NumPanels       =   3
         BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            AutoSize        =   1
            Object.Width           =   11165
            Text            =   "Ready"
            TextSave        =   "Ready"
            Key             =   "main"
         EndProperty
         BeginProperty Panel2 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Style           =   1
            Alignment       =   1
            Bevel           =   2
            TextSave        =   "CAPS"
            Key             =   "caps"
         EndProperty
         BeginProperty Panel3 {8E3867AB-8586-11D1-B16A-00C0F0283628} 
            Style           =   5
            Object.Width           =   1587
            MinWidth        =   1587
            TextSave        =   "01:52"
            Key             =   "time"
            Object.ToolTipText     =   "Now"
         EndProperty
      EndProperty
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
