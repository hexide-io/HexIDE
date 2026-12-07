VERSION 5.00
Begin VB.Form Form1 
   Caption         =   "Form1"
   ClientHeight    =   3195
   ClientLeft      =   60
   ClientTop       =   345
   ClientWidth     =   4680
   LinkTopic       =   "Form1"
   ScaleHeight     =   3195
   ScaleWidth      =   4680
   StartUpPosition =   3  'Windows Default
   Begin VB.OLE OLE1 
      AutoActivate    =   0  'Manual
      Class           =   "Package"
      DisplayType     =   1  'Icon
      Height          =   1335
      Left            =   360
      OleObjectBlob   =   "Form1.frx":0000
      OLETypeAllowed  =   1  'Embedded
      SizeMode        =   1  'Stretch
      SourceDoc       =   "C:\ole\note.txt"
      TabIndex        =   0
      Top             =   240
      Width           =   2175
   End
End
Attribute VB_Name = "Form1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
