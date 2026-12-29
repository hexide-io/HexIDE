VERSION 5.00
Object = "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0"; "MSWINSCK.OCX"
Object = "{48E59290-9880-11CF-9754-00AA00C00908}#1.0#0"; "MSINET.OCX"
Object = "{648A5603-2C6E-101B-82B6-000000000014}#1.1#0"; "MSCOMM32.OCX"
Begin VB.UserControl C 
   ClientHeight    =   4005
   ClientLeft      =   0
   ClientTop       =   0
   ClientWidth     =   6000
   ScaleHeight     =   4005
   ScaleWidth      =   6000
   Begin MSWinsockLib.Winsock W 
      Left            =   120
      Tag             =   "t"
      Top             =   120
      _ExtentX        =   741
      _ExtentY        =   741
      _Version        =   393216
      Protocol        =   1
      RemoteHost      =   "example"
      RemotePort      =   80
      LocalPort       =   5000
   End
   Begin InetCtlsObjects.Inet I 
      Left            =   900
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
   Begin MSCommLib.MSComm M 
      Left            =   1700
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
End
Attribute VB_Name = "C"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = True
Attribute VB_PredeclaredId = False
Attribute VB_Exposed = False
