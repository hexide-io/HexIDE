VERSION 5.00
Begin VB.Form Form1 
   Caption         =   "Form1"
   ClientHeight    =   4005
   ClientLeft      =   60
   ClientTop       =   345
   ClientWidth     =   4800
   LinkTopic       =   "Form1"
   ScaleHeight     =   4005
   ScaleWidth      =   4800
   StartUpPosition =   3  'Windows Default
   Begin VB.CommandButton ComAll 
      Caption         =   "c"
      DisabledPicture =   "Form1.frx":0000
      DownPicture     =   "Form1.frx":0072
      Height          =   495
      Left            =   240
      MaskColor       =   &H00FF00FF&
      Picture         =   "Form1.frx":00D8
      Style           =   1  'Graphical
      TabIndex        =   0
      Top             =   120
      UseMaskColor    =   -1  'True
      Width           =   1455
   End
   Begin VB.CommandButton ComDefault 
      Caption         =   "c"
      Height          =   495
      Left            =   240
      Style           =   1  'Graphical
      TabIndex        =   1
      Top             =   720
      Width           =   1455
   End
   Begin VB.CheckBox CheAll 
      Caption         =   "c"
      DisabledPicture =   "Form1.frx":012A
      DownPicture     =   "Form1.frx":019C
      Height          =   495
      Left            =   240
      MaskColor       =   &H00FF00FF&
      Picture         =   "Form1.frx":0202
      Style           =   1  'Graphical
      TabIndex        =   2
      Top             =   1320
      UseMaskColor    =   -1  'True
      Width           =   1455
   End
   Begin VB.CheckBox CheDefault 
      Caption         =   "c"
      Height          =   495
      Left            =   240
      Style           =   1  'Graphical
      TabIndex        =   3
      Top             =   1920
      Width           =   1455
   End
   Begin VB.OptionButton OptAll 
      Caption         =   "c"
      DisabledPicture =   "Form1.frx":0254
      DownPicture     =   "Form1.frx":02C6
      Height          =   495
      Left            =   240
      MaskColor       =   &H00FF00FF&
      Picture         =   "Form1.frx":032C
      Style           =   1  'Graphical
      TabIndex        =   4
      Top             =   2520
      UseMaskColor    =   -1  'True
      Width           =   1455
   End
   Begin VB.OptionButton OptDefault 
      Caption         =   "c"
      Height          =   495
      Left            =   240
      Style           =   1  'Graphical
      TabIndex        =   5
      Top             =   3120
      Width           =   1455
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
