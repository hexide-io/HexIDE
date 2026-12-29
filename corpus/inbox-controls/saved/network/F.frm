VERSION 5.00
Object = "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0"; "MSWINSCK.OCX"
Object = "{48E59290-9880-11CF-9754-00AA00C00908}#1.0#0"; "MSINET.OCX"
Object = "{648A5603-2C6E-101B-82B6-000000000014}#1.1#0"; "MSCOMM32.OCX"
Begin VB.Form F 
   Caption         =   "F"
   ClientHeight    =   4005
   ClientLeft      =   0
   ClientTop       =   0
   ClientWidth     =   6000
   ScaleHeight     =   4005
   ScaleWidth      =   6000
   Begin MSWinsockLib.Winsock WPlain 
      Left            =   120
      Top             =   120
      _ExtentX        =   741
      _ExtentY        =   741
      _Version        =   393216
   End
   Begin MSWinsockLib.Winsock WAll 
      Left            =   120
      Tag             =   "t"
      Top             =   900
      _ExtentX        =   741
      _ExtentY        =   741
      _Version        =   393216
      Protocol        =   1
      RemoteHost      =   "example"
      RemotePort      =   80
      LocalPort       =   5000
   End
   Begin MSWinsockLib.Winsock WArr 
      Index           =   0
      Left            =   3000
      Top             =   120
      _ExtentX        =   741
      _ExtentY        =   741
      _Version        =   393216
      LocalPort       =   5000
   End
   Begin MSWinsockLib.Winsock WArr 
      Index           =   1
      Left            =   3000
      Top             =   900
      _ExtentX        =   741
      _ExtentY        =   741
      _Version        =   393216
   End
   Begin InetCtlsObjects.Inet IPlain 
      Left            =   920
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
   Begin InetCtlsObjects.Inet IAll 
      Left            =   920
      Tag             =   "t"
      Top             =   900
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
      AccessType      =   1
      Protocol        =   4
      RemotePort      =   8080
      URL             =   "http://h:8080/d.htm"
      Proxy           =   "x:1"
      Document        =   "d.htm"
      UserName        =   "u"
      Password        =   "p"
      RequestTimeout  =   5
   End
   Begin InetCtlsObjects.Inet IArr 
      Index           =   0
      Left            =   3800
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
      RequestTimeout  =   5
   End
   Begin InetCtlsObjects.Inet IArr 
      Index           =   1
      Left            =   3800
      Top             =   900
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
   Begin MSCommLib.MSComm MPlain 
      Left            =   1720
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
   Begin MSCommLib.MSComm MAll 
      Left            =   1720
      Tag             =   "t"
      Top             =   900
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
      CommPort        =   3
      DTREnable       =   0   'False
      Handshaking     =   2
      InBufferSize    =   2048
      InputLen        =   5
      NullDiscard     =   -1  'True
      OutBufferSize   =   1024
      ParityReplace   =   33
      RThreshold      =   1
      RTSEnable       =   -1  'True
      BaudRate        =   19200
      ParitySetting   =   2
      DataBits        =   7
      StopBits        =   2
      SThreshold      =   1
      EOFEnable       =   -1  'True
      InputMode       =   1
   End
   Begin MSCommLib.MSComm MArr 
      Index           =   0
      Left            =   4600
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
      InputMode       =   1
   End
   Begin MSCommLib.MSComm MArr 
      Index           =   1
      Left            =   4600
      Top             =   900
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
   End
   Begin InetCtlsObjects.Inet IHost 
      Left            =   5000
      Top             =   120
      _ExtentX        =   2646
      _ExtentY        =   1323
      _Version        =   393216
      RemoteHost      =   "h"
   End
   Begin MSCommLib.MSComm MTool 
      Left            =   5000
      Top             =   900
      _ExtentX        =   1005
      _ExtentY        =   1005
      _Version        =   393216
      DTREnable       =   -1  'True
   End
   Begin VB.Frame Holder 
      Caption         =   "Holder"
      Height          =   1500
      Left            =   120
      TabIndex        =   0
      Top             =   1800
      Width           =   3000
      Begin MSWinsockLib.Winsock WIn 
         Left            =   120
         Top             =   120
         _ExtentX        =   741
         _ExtentY        =   741
         _Version        =   393216
      End
      Begin InetCtlsObjects.Inet IIn 
         Left            =   900
         Top             =   120
         _ExtentX        =   2646
         _ExtentY        =   1323
         _Version        =   393216
      End
      Begin MSCommLib.MSComm MIn 
         Left            =   1700
         Top             =   120
         _ExtentX        =   2646
         _ExtentY        =   1323
         _Version        =   393216
      End
   End
End
Attribute VB_Name = "F"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = True
Attribute VB_Exposed = False
