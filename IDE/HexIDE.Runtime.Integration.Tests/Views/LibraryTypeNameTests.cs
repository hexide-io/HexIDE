using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control library's types by their short names, <c>As MSFlexGrid</c> or <c>As Node</c>, wherever a type can be named (#9008). Every expected line is VB6's own, SP6, native and p-code alike
/// (2026-12-26): control-library-types-by-their-short-names.md.
/// </summary>
public class LibraryTypeNameTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static async Task<List<string>> Run(string form, string module, params (string Name, string Code)[] classes)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        project.AddForm(new FormDeserializer().Deserialize(project, form.ReplaceLineEndings("\r\n"), new NullSink())!);
        foreach (var (name, kind, code) in classes.Select(c => (c.Name, ModuleKind.ClassModule, c.Code)).Prepend(("M", ModuleKind.StandardModule, module)))
        {
            var added = new ModuleDefinition(project, name, kind);
            added.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(added);
        }
        var printed = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => printed.Add("fault: " + e.Message);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        try
        {
            await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out var _,
                debugController: null, commandLine: null, waitForForms: false);
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    public static TheoryData<string, string, string> Controls => new()
    {
        { "MSComctlLib", "ListView", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "TreeView", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "ImageList", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "ProgressBar", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "Slider", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "StatusBar", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "Toolbar", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSComctlLib", "TabStrip", "\"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"" },
        { "MSFlexGridLib", "MSFlexGrid", "\"{5E9E78A0-531B-11CF-91F6-C2863C385E30}#1.0#0\"; \"MSFLXGRD.OCX\"" },
        { "RichTextLib", "RichTextBox", "\"{3B7C8863-D78F-101B-B9B5-04021C009402}#1.2#0\"; \"RICHTX32.OCX\"" },
        { "MSComDlg", "CommonDialog", "\"{F9043C88-F6F2-101A-A3C9-08002B2F49FB}#1.2#0\"; \"COMDLG32.OCX\"" },
        { "TabDlg", "SSTab", "\"{BDC217C8-ED16-11CD-956C-0000C04E4C0A}#1.1#0\"; \"TABCTL32.OCX\"" },
        { "MSComCtl2", "DTPicker", "\"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"" },
        { "MSComCtl2", "MonthView", "\"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"" },
        { "MSComCtl2", "UpDown", "\"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"" },
        { "MSComCtl2", "Animation", "\"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"" },
        { "MSComCtl2", "FlatScrollBar", "\"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"" },
        { "MSMask", "MaskEdBox", "\"{C932BA88-4374-101B-A56C-00AA003668DC}#1.1#0\"; \"MSMASK32.OCX\"" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task Every_controls_short_name_is_its_type(string library, string name, string declared) =>
        (await Run($$"""
            VERSION 5.00
            Object = {{declared}}
            Begin VB.Form Form1
               ClientHeight = 6000
               ClientWidth = 9000
               Begin {{library}}.{{name}} x{{name}}
               End
               Begin VB.CommandButton Command1
                  Height = 300
                  Width = 900
               End
            End
            Attribute VB_Name = "Form1"
            """, OfOneControl.Replace("@Lib@", library).Replace("@Name@", name))).Should().Equal(
            "Dim Nothing 0 {0}True 13 {0} 0 | module 0 13 {0} | empty result 0 True 0 Nothing 0 | result 0 {0} 13 Nothing | ref {0} 0 {0} 0 | val {0} 0 {0} 0 13 Nothing 0 | field Nothing 0 {0} 13 {0} | TypeOf TrueFalseTrue".Replace("{0}", name));

    private const string OfOneControl = """
        Private m@Name@ As @Name@
        Private z As String
        Private Type T@Name@
            f As @Name@
        End Type
        Private Sub E()
            z = z & " " & Err.Number: Err.Clear
        End Sub
        Private Function Empty@Name@() As @Name@
        End Function
        Private Function Give@Name@(o As Object) As @Name@
            Set Give@Name@ = o
        End Function
        Private Sub Ref@Name@(p As @Name@)
            z = z & " " & TypeName(p)
        End Sub
        Private Sub Val@Name@(ByVal p As @Name@)
            z = z & " " & TypeName(p)
        End Sub
        Private Sub Q@Name@()
            Dim v As @Name@, c As Object, b As Object, o As Object, t As T@Name@, r As @Name@
            On Error Resume Next
            Set c = Form1.x@Name@: Set b = Form1.Command1: Err.Clear
            z = "Dim " & TypeName(v): Set v = c: E: z = z & " " & TypeName(v) & (v Is c): Set v = b: E: z = z & " " & TypeName(v): Set v = Nothing: E
            z = z & " | module": Set m@Name@ = c: E: Set m@Name@ = b: E: z = z & " " & TypeName(m@Name@)
            z = z & " | empty result": Set o = Form1: Set o = Empty@Name@(): E: z = z & " " & (o Is Nothing): Set r = Empty@Name@(): E: z = z & " " & TypeName(Empty@Name@()): E
            z = z & " | result": Set o = Give@Name@(c): E: z = z & " " & TypeName(o): Set o = Nothing: Set o = Give@Name@(b): E: z = z & " " & TypeName(o)
            z = z & " | ref": Ref@Name@ m@Name@: E: Ref@Name@ Form1.x@Name@: E
            z = z & " | val": Val@Name@ m@Name@: E: Val@Name@ c: E: Val@Name@ b: E: Val@Name@ Nothing: E
            z = z & " | field " & TypeName(t.f): Set t.f = c: E: z = z & " " & TypeName(t.f): Set t.f = b: E: z = z & " " & TypeName(t.f)
            z = z & " | TypeOf " & (TypeOf c Is @Name@) & (TypeOf b Is @Name@) & (TypeOf c Is @Lib@.@Name@)
            Debug.Print z
        End Sub
        Sub Main()
            Load Form1
            Q@Name@
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData("fill", "FillGrid Form1.grd: E: A Form1.grd.TextMatrix(1, 1) & Form1.grd.Rows", "MSFlexGrid 3r2 0 r13")]
    [InlineData("fill by an Object", "Set o = Form1.grd: FillGrid o: E", "MSFlexGrid 3r2 0")]
    [InlineData("fill by a Control", "Set c = Form1.grd: FillGrid c: E", "MSFlexGrid 3r2 0")]
    [InlineData("fill with another", "Set o = Form1.cmd: FillGrid o: E: Set o = Form1.lvw: FillGrid o: E", "13 13")]
    [InlineData("fill with Nothing", "FillGrid Nothing: E", "Nothing 91")]
    [InlineData("fill with a variable", "Set g = Form1.grd: FillGrid g: E: Set q = Form1.grd: FillGrid q: E: A TypeName(q) & (q Is g)", "MSFlexGrid 3r2 0 MSFlexGrid 3r2 0 MSFlexGridTrue")]
    [InlineData("fill with no object", "v = 5: FillGrid (v): E: v = Empty: FillGrid (v): E", "424 424")]
    [InlineData("left out", "Opt: E: Opt Form1.grd: E", "0 False 0")]
    [InlineData("result", "A TheGrid().Rows: E: A TheGrid.Rows: TheGrid.TextMatrix(1, 1) = \"z\": E: A Form1.grd.TextMatrix(1, 1): TheGrid().Rows = 4: E: A Form1.grd.Rows", "3 0 3 0 z 0 4")]
    [InlineData("result of an item", "Set li = FirstItem(Form1.lvw): E: A li.Text & TypeName(li): A FirstItem(Form1.lvw).Text: FirstItem(Form1.lvw).Text = \"new\": E: A Form1.lvw.ListItems(1).Text", "0 oneIListItem one 0 new")]
    [InlineData("no item", "Set li = NoItem(): E: A (li Is Nothing): A NoItem().Text: E: Set o = NoItem: E", "0 True 91 0")]
    [InlineData("no node", "Set n = NoNode(): E: A (n Is Nothing) & TypeName(NoNode())", "0 TrueNothing")]
    [InlineData("no button, panel, tab", "Set o = NoButton(): E: Set o = NoPanel(): E: Set o = NoTab(): E: Set o = NoHeader(): E: A (o Is Nothing)", "0 0 0 0 True")]
    [InlineData("item in a variable", "Set li = Form1.lvw.ListItems(1): E: Set o = Form1.tvw.Nodes(1): Set li = o: E: A li.Text", "0 13 one")]
    [InlineData("item in a field", "A TypeName(t.li): Set t.li = Form1.lvw.ListItems(2): E: A t.li.Text: t.li.Text = \"f\": E: A Form1.lvw.ListItems(2).Text: Set o = Form1.cmd: Set t.li = o: E: A (t.li Is Nothing)", "Nothing 0 two 0 f 13 False")]
    [InlineData("node in a field", "Set t.nd = Form1.tvw.Nodes(1): E: A t.nd.Text & TypeName(t.nd): Set o = Form1.lvw.ListItems(1): Set t.nd = o: E: Set t.nd = Nothing: E: A (t.nd Is Nothing): A t.nd.Text: E", "0 rootINode 13 0 True 91")]
    [InlineData("grid in a field", "Set t.g = Form1.grd: E: t.g.Rows = 6: E: A Form1.grd.Rows & t.g.Rows: With t.g: .Cols = 3: A .Cols: End With: FillGrid t.g: E", "0 0 66 3 MSFlexGrid 3r2 0")]
    [InlineData("copied record", "Set t.g = Form1.grd: u = t: E: A (u.g Is Form1.grd): Set u.g = Nothing: A (t.g Is Nothing)", "0 True False")]
    [InlineData("nested record", "Set w1.inner.g = Form1.grd: E: A w1.inner.g.Rows: E", "0 3 0")]
    [InlineData("qualified field", "A TypeName(t.q): Set t.q = Form1.grd: E: Set o = Form1.cmd: Set t.q = o: E: A TypeName(t.q)", "Nothing 0 13 MSFlexGrid")]
    [InlineData("array field", "A TypeName(t.arr(0)) & \" \" & TypeName(t.arr): Set t.arr(0) = Form1.tvw.Nodes(1): E: A t.arr(0).Text: Set o = Form1.cmd: Set t.arr(1) = o: E: A TypeName(t.arr(1))", "Nothing Object() 0 root 13 Nothing")]
    [InlineData("dynamic field", "ReDim t.dyn(2): E: Set t.dyn(2) = Form1.grd: E: A t.dyn(2).Rows: Set o = Form1.cmd: Set t.dyn(1) = o: E: A TypeName(t.dyn(1))", "0 0 3 13 Nothing")]
    [InlineData("property", "Set k = New Keeper: A TypeName(k.Grid): Set k.Grid = Form1.grd: E: A k.Grid.Rows: k.Grid.Rows = 5: E: A Form1.grd.Rows: Set o = Form1.cmd: Set k.Grid = o: E: A TypeName(k.Grid)", "Nothing 0 3 0 5 13 MSFlexGrid")]
    [InlineData("public variable of a class", "Set k = New Keeper: A TypeName(k.Pub) & TypeName(k.Item): Set k.Pub = Form1.grd: E: A k.Pub.Rows: Set k.Item = Form1.lvw.ListItems(1): E: A k.Item.Text: Set o = Form1.cmd: Set k.Pub = o: E: Set k.Item = o: E", "NothingNothing 0 3 0 one 13 13")]
    [InlineData("list and node", "Set k = New Keeper: Set k.List = Form1.lvw: E: A k.List.ListItems.Count: A k.NodeOf(Form1.tvw, 1).Text: E: Set n = k.NodeOf(Form1.tvw, 1): E: A n.Text", "0 2 root 0 0 root")]
    [InlineData("for each", "For Each li In Form1.lvw.ListItems: A li.Text: Next: E: For Each n In Form1.tvw.Nodes: A n.Text: Next: E", "one two 0 root 0")]
    [InlineData("controls", "For Each c In Form1.Controls\n    If TypeOf c Is MSFlexGrid Then Set g = c: A g.Rows: E\n    Next", "3 0")]
    [InlineData("controls, slider", "For Each c In Form1.Controls\n    If TypeOf c Is Slider Then Set sl = c: A sl.Max: E\n    Next", "10 0")]
    [InlineData("collection", "Set col = New Collection: col.Add Form1.grd: Set g = Nothing: Set g = col(1): E: A g.Rows: FillGrid col(1): E", "0 3 MSFlexGrid 3r2 0")]
    [InlineData("static", "Keep Form1.grd: E: Keep Nothing: E", "0 kept 3 0")]
    [InlineData("byref", "Set g = Nothing: Pick g: E: A TypeName(g): Set o = Nothing: Pick2 o: E: A TypeName(o)", "0 MSFlexGrid 0 MSFlexGrid")]
    [InlineData("result Set to another", "Set o = Wrong(Form1.cmd): E: Set o = Wrong(Form1.grd): E: A TypeName(o)", "13 0 MSFlexGrid")]
    [InlineData("Is", "Set g = Form1.grd: A (g Is Form1.grd) & (TheGrid() Is g) & (NoItem() Is Nothing)", "TrueTrueTrue")]
    [InlineData("default of a slider", "Set sl = Form1.sld: sl.Value = 3: E: A sl.Value & Form1.sld.Value: sl = 4: E: A sl: E", "0 33 0 4 0")]
    public async Task What_programs_write_with_them_is_as_in_VB6(string what, string statements, string expected) =>
        (await Run(Form, $$"""
            {{Module}}
            Sub Main()
                Dim o As Object, c As Control, v As Variant, q As MSFlexGridLib.MSFlexGrid, t As Rec, u As Rec, w1 As Outer, k As Keeper, col As Collection
                Load Form1
                Form1.grd.Rows = 3: Form1.grd.Cols = 2: Form1.grd.Row = 1
                Form1.lvw.ListItems.Add , , "one": Form1.lvw.ListItems.Add , , "two": Form1.tvw.Nodes.Add , , , "root"
                On Error Resume Next
                {{statements}}
                Debug.Print Trim$(z)
            End Sub
            """, ("Keeper", Keeper))).Should().Equal([expected], what);

    /// <summary>Of two libraries with the same name the first in the project has it, and the project's own class before both.</summary>
    [AvaloniaFact]
    public async Task Of_two_libraries_the_projects_first_one_has_the_name() =>
        (await Run("""
            VERSION 5.00
            Object = "{6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0"; "COMCTL32.OCX"
            Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
            Begin VB.Form Form1
               Caption         =   "Form1"
               ClientHeight    =   6000
               ClientLeft      =   60
               ClientTop       =   345
               ClientWidth     =   9000
               LinkTopic       =   "Form1"
               ScaleHeight     =   6000
               ScaleWidth      =   9000
               Begin MSComctlLib.ProgressBar pb6
                  Height          =   900
                  Left            =   120
                  TabIndex        =   0
                  Top             =   120
                  Width           =   2400
                  _ExtentX        =   4233
                  _ExtentY        =   1588
                  _Version        =   393216
               End
               Begin ComctlLib.ProgressBar pb5
                  Height          =   900
                  Left            =   2820
                  TabIndex        =   1
                  Top             =   120
                  Width           =   2400
                  _ExtentX        =   4233
                  _ExtentY        =   1588
                  _Version        =   327682
               End
            End
            Attribute VB_Name = "Form1"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            """, """
            Private Type R
                p As ProgressBar
                p6 As MSComctlLib.ProgressBar
                s As Slider
            End Type
            Public z As String
            Public Sub W(ByVal s As String)
                Debug.Print s
            End Sub
            Public Sub E()
                z = z & " " & Err.Number: Err.Clear
            End Sub
            Public Sub A(ByVal s As String)
                z = z & " " & s
            End Sub
            Private Function Give(o As Object) As ProgressBar
                Set Give = o
            End Function
            Private Function Own() As Slider
                Set Own = New Slider
                Own.Hello = "own"
            End Function
            Private Sub Take(p As ProgressBar)
                A TypeName(p)
            End Sub
            Private Sub TakeS(s As Slider)
                A s.Hello
            End Sub
            Sub Main()
                Dim p As ProgressBar, p6 As MSComctlLib.ProgressBar, t As R, s As Slider, o As Object, x As MSComctlLib.Slider
                Load Form1
                On Error Resume Next
                z = "Dim": Set p = Form1.pb5: E: Set p = Form1.pb6: E: Set p6 = Form1.pb6: E: Set p6 = Form1.pb5: E: W z
                z = "field": Set t.p = Form1.pb5: E: Set t.p = Form1.pb6: E: Set t.p6 = Form1.pb6: E: Set t.p6 = Form1.pb5: E: W z
                z = "result": Set o = Give(Form1.pb5): E: Set o = Give(Form1.pb6): E: W z
                z = "parameter": Set o = Form1.pb5: Take o: E: Set o = Form1.pb6: Take o: E: W z
                z = "TypeOf": A (TypeOf Form1.pb5 Is ProgressBar) & (TypeOf Form1.pb6 Is ProgressBar): W z
                z = "own class": Set s = New Slider: E: s.Hello = "hi": TakeS s: E: A Own().Hello: Set t.s = s: E: A t.s.Hello: A TypeName(s): Set x = s: E: W z
                Unload Form1
            End Sub
            """, ("Slider", "Public Hello As String"))).Should().Equal(
            "Dim 0 13 0 13",
            "field 0 13 0 13",
            "result 0 13",
            "parameter ProgressBar 0 13",
            "TypeOf TrueFalse",
            "own class 0 hi 0 own 0 hi Slider 13");

    private const string Form = """
        VERSION 5.00
        Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
        Object = "{5E9E78A0-531B-11CF-91F6-C2863C385E30}#1.0#0"; "MSFLXGRD.OCX"
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   6000
           ClientLeft      =   60
           ClientTop       =   345
           ClientWidth     =   9000
           LinkTopic       =   "Form1"
           ScaleHeight     =   6000
           ScaleWidth      =   9000
           Begin MSComctlLib.ListView lvw
              Height          =   900
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSComctlLib.TreeView tvw
              Height          =   900
              Left            =   2820
              TabIndex        =   1
              Top             =   120
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSFlexGridLib.MSFlexGrid grd
              Height          =   900
              Left            =   5520
              TabIndex        =   2
              Top             =   120
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSComctlLib.StatusBar sbr
              Height          =   900
              Left            =   120
              TabIndex        =   3
              Top             =   1320
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSComctlLib.Toolbar tbr
              Height          =   900
              Left            =   2820
              TabIndex        =   4
              Top             =   1320
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSComctlLib.TabStrip tbs
              Height          =   900
              Left            =   5520
              TabIndex        =   5
              Top             =   1320
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin MSComctlLib.Slider sld
              Height          =   900
              Left            =   120
              TabIndex        =   6
              Top             =   2520
              Width           =   2400
              _ExtentX        =   4233
              _ExtentY        =   1588
              _Version        =   393216
           End
           Begin VB.CommandButton cmd
              Height          =   900
              Left            =   2820
              TabIndex        =   7
              Top             =   2520
              Width           =   2400
           End
        End
        Attribute VB_Name = "Form1"
        Attribute VB_GlobalNameSpace = False
        Attribute VB_Creatable = False
        Attribute VB_PredeclaredId = True
        Attribute VB_Exposed = False
        """;

    private const string Keeper = """
        Private g As MSFlexGrid
        Public Pub As MSFlexGrid
        Public Item As ListItem
        Private mList As ListView
        Public Property Get Grid() As MSFlexGrid
            Set Grid = g
        End Property
        Public Property Set Grid(ByVal v As MSFlexGrid)
            Set g = v
        End Property
        Public Property Get List() As ListView
            Set List = mList
        End Property
        Public Property Set List(v As ListView)
            Set mList = v
        End Property
        Public Function NodeOf(t As TreeView, ByVal i As Long) As Node
            Set NodeOf = t.Nodes(i)
        End Function
        """;

    private const string Module = """
        Private Type Rec
            li As ListItem
            nd As Node
            g As MSFlexGrid
            q As MSFlexGridLib.MSFlexGrid
            arr(1) As Node
            dyn() As MSFlexGrid
        End Type
        Private Type Outer
            inner As Rec
        End Type
        Private g As MSFlexGrid, gg As MSFlexGrid, sl As Slider, li As ListItem, n As Node
        Public z As String
        Public Sub E()
            z = z & " " & Err.Number: Err.Clear
        End Sub
        Public Sub A(ByVal s As String)
            z = z & " " & s
        End Sub
        Private Sub FillGrid(g As MSFlexGrid)
            Dim i As Long
            A TypeName(g)
            With g
                .Rows = 3
                For i = 1 To 2
                    .TextMatrix(i, 1) = "r" & i
                Next
                A .Rows & .TextMatrix(2, 1)
            End With
        End Sub
        Private Sub Opt(Optional ByVal g As MSFlexGrid)
            A (g Is Nothing)
        End Sub
        Private Function TheGrid() As MSFlexGrid
            Set TheGrid = Form1.grd
        End Function
        Private Function Wrong(o As Object) As MSFlexGrid
            Set Wrong = o
        End Function
        Private Function FirstItem(l As ListView) As ListItem
            Set FirstItem = l.ListItems(1)
        End Function
        Private Function NoItem() As ListItem
        End Function
        Private Function NoNode() As Node
        End Function
        Private Function NoButton() As Button
        End Function
        Private Function NoPanel() As Panel
        End Function
        Private Function NoTab() As MSComctlLib.Tab
        End Function
        Private Function NoHeader() As ColumnHeader
        End Function
        Private Sub Keep(ByVal x As MSFlexGrid)
            Static s As MSFlexGrid
            If Not s Is Nothing Then A "kept " & s.Rows
            If Not x Is Nothing Then Set s = x
        End Sub
        Private Sub Pick(g As MSFlexGrid)
            Set g = Form1.grd
        End Sub
        Private Sub Pick2(g As Object)
            Set g = Form1.grd
        End Sub
        """;
}
