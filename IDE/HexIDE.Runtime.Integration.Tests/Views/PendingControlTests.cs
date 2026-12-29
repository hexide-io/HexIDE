using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A Winsock (#6394), an Internet Transfer control (#6395) and an MSComm (#9039): the form that holds one opens and runs, and a program stops where it
/// uses what isn't there yet: all of the last two, and of a Winsock the part that waits for others to connect. What doesn't stop is VB6's own answer to the same lines (SP6, native, 2026-12-26). The members that VB6 gives every control, these three
/// included, are in <see cref="MembersOfEveryControlTests"/>.
/// </summary>
public class PendingControlTests
{
    private const string Header = """
        VERSION 5.00
        Object = "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0"; "MSWINSCK.OCX"
        Object = "{48E59290-9880-11CF-9754-00AA00C00908}#1.0#0"; "MSINET.OCX"
        Object = "{648A5603-2C6E-101B-82B6-000000000014}#1.1#0"; "MSCOMM32.OCX"

        """;

    private const string Controls = """
           Begin MSWinsockLib.Winsock W
              Left            =   120
              Tag             =   "tag"
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
              RemoteHost      =   "example"
              LocalPort       =   5000
           End
           Begin MSWinsockLib.Winsock S
              Index           =   0
              Left            =   720
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
           End
           Begin MSWinsockLib.Winsock S
              Index           =   1
              Left            =   1320
              Top             =   120
              _ExtentX        =   741
              _ExtentY        =   741
              _Version        =   393216
           End
           Begin InetCtlsObjects.Inet P
              Index           =   0
              Left            =   720
              Top             =   600
              _ExtentX        =   1005
              _ExtentY        =   1005
              _Version        =   393216
           End
           Begin InetCtlsObjects.Inet P
              Index           =   1
              Left            =   1320
              Top             =   600
              _ExtentX        =   1005
              _ExtentY        =   1005
              _Version        =   393216
           End
           Begin VB.Frame Holder
              Caption         =   "Holder"
              Height          =   1500
              Left            =   120
              TabIndex        =   0
              Top             =   900
              Width           =   3000
              Begin InetCtlsObjects.Inet N
                 Left            =   120
                 Top             =   240
                 _ExtentX        =   1005
                 _ExtentY        =   1005
                 _Version        =   393216
              End
              Begin MSCommLib.MSComm M
                 Left            =   900
                 Top             =   240
                 _ExtentX        =   1005
                 _ExtentY        =   1005
                 _Version        =   393216
                 DTREnable       =   -1  'True
              End
           End

        """;

    private static string Form(string code) => Header + """
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   3000
           ClientWidth     =   4000

        """ + Controls + "End\r\nAttribute VB_Name = \"Form1\"\r\nAttribute VB_PredeclaredId = True\r\n" + code;

    private static string Go(string body) => Form($"""
        Private WithEvents Heard As Winsock
        Private Sub TakeControl(c As Control)
            c.Listen
        End Sub
        Private Sub TakeObject(o As Object)
            o.Listen
        End Sub
        Private Sub TakeVariant(v As Variant)
            v.Listen
        End Sub
        Private Sub TakeWinsock(ByVal k As Winsock)
            k.Listen
        End Sub
        Private Sub TakeText(ByVal t As String)
        End Sub
        Public Sub Go()
            Dim c As Control, o As Object, v As Variant, k As MSWinsockLib.Winsock, t As String, b() As Byte, hits As Long
            On Error Resume Next
            Debug.Print "before"
            {body}
            Debug.Print "after"
        End Sub

        """);

    /// <summary>
    /// Every way to a member of the control's own stops there, whatever <c>On Error</c> says, and the message names it. A use that went by would leave a
    /// program that waits for an answer nobody asked for.
    /// </summary>
    [AvaloniaTheory]
    // By its name: read, set, called.
    [InlineData("Debug.Print N.ResponseInfo", "N.ResponseInfo")]
    [InlineData("t = N.ResponseInfo", "N.ResponseInfo")]
    [InlineData("Call W.Listen", "W.Listen")]
    [InlineData("Do While N.StillExecuting: DoEvents: Loop", "N.StillExecuting")]
    [InlineData("Me.W.Listen", "W.Listen")]
    [InlineData("Debug.Print Form1.N.ResponseInfo", "N.ResponseInfo")]
    [InlineData("Me!W.Listen", "W.Listen")]
    // Inside With.
    [InlineData("With N: Debug.Print .ResponseInfo: End With", "N.ResponseInfo")]
    [InlineData("With N: .RemotePort = 5: End With", "N.RemotePort")]
    [InlineData("With W: .Listen: End With", "W.Listen")]
    [InlineData("With S(1): .Listen: End With", "S(1).Listen")]
    // Out of the form's controls.
    [InlineData("Debug.Print Controls(\"N\").ResponseInfo", "N.ResponseInfo")]
    [InlineData("Controls(\"N\").RemotePort = 5", "N.RemotePort")]
    [InlineData("Controls(\"W\").Listen", "W.Listen")]
    [InlineData("Me.Controls(\"M\").PortOpen = True", "M.PortOpen")]
    [InlineData("For Each c In Controls: If TypeOf c Is Winsock Then c.Listen\n Next", "W.Listen")]
    // An element of an array, saved or loaded.
    [InlineData("Debug.Print P(0).ResponseInfo", "P(0).ResponseInfo")]
    [InlineData("P(1).RemotePort = 80", "P(1).RemotePort")]
    [InlineData("S(1).Listen", "S(1).Listen")]
    [InlineData("Load S(2): S(2).Accept 5", "S(2).Accept")]
    [InlineData("For Each v In S: v.Listen: Next", "S(0).Listen")]
    // As an argument, and by another variable.
    [InlineData("TakeControl W", "W.Listen")]
    [InlineData("TakeObject W", "W.Listen")]
    [InlineData("TakeVariant W", "W.Listen")]
    [InlineData("TakeWinsock S(1)", "S(1).Listen")]
    [InlineData("Set o = W: o.Listen", "W.Listen")]
    [InlineData("Set v = N: Debug.Print v.ResponseInfo", "N.ResponseInfo")]
    [InlineData("Dim g As Inet: Set g = N: g.RemotePort = 5", "N.RemotePort")]
    [InlineData("Set Heard = W: Heard.Listen", "W.Listen")]
    [InlineData("Debug.Print CallByName(N, \"ResponseInfo\", vbGet)", "N.ResponseInfo")]
    [InlineData("CallByName N, \"RemotePort\", vbLet, 5", "N.RemotePort")]
    [InlineData("CallByName W, \"Listen\", vbMethod", "W.Listen")]
    // The control as a value is its default member.
    [InlineData("v = N", "N.URL")]
    [InlineData("t = N", "N.URL")]
    [InlineData("N = \"x\"", "N.URL")]
    [InlineData("Debug.Print N", "N.URL")]
    [InlineData("Debug.Print \"to \" & N", "N.URL")]
    [InlineData("If N = \"x\" Then Debug.Print \"in\"", "N.URL")]
    [InlineData("Debug.Print Len(N)", "N.URL")]
    [InlineData("Debug.Print VarType(N)", "N.URL")]
    [InlineData("TakeText N", "N.URL")]
    [InlineData("Set c = N: v = c", "N.URL")]
    [InlineData("Me.N = \"x\"", "N.URL")]
    [InlineData("P(1) = \"x\"", "P(1).URL")]
    [InlineData("v = P(1)", "P(1).URL")]
    [InlineData("Set o = Me: o.Controls(\"N\") = \"x\"", "N.URL")]
    [InlineData("Holder.Caption = N", "N.URL")]
    [InlineData("t = CStr(N)", "N.URL")]
    [InlineData("t = Format$(N)", "N.URL")]
    [InlineData("If IsEmpty(N) Then Debug.Print \"in\"", "N.URL")]
    // Hidden ones, and the control without what VB6 adds.
    [InlineData("W.AboutBox", "W.AboutBox")]
    [InlineData("Debug.Print W.Object.LocalIP", "W.Object")]
    [InlineData("Debug.Print N.Object.URL", "N.Object")]
    // The other two, inside a Frame.
    [InlineData("t = N.OpenURL(\"http://example.com\")", "N.OpenURL")]
    [InlineData("N.Execute , \"GET\"", "N.Execute")]
    [InlineData("N.URL = \"http://example.com\"", "N.URL")]
    [InlineData("M.PortOpen = True", "M.PortOpen")]
    [InlineData("M.Output = \"AT\" & vbCr", "M.Output")]
    [InlineData("t = M.Input", "M.Input")]
    [InlineData("M.Settings = \"9600,N,8,1\"", "M.Settings")]
    [InlineData("v = M", "M.CommPort")]
    public void Every_use_stops_and_names_the_member(string use, string named)
    {
        using var run = OptionTabStopTests.Start(Go(use));
        run.Errors.Should().BeEmpty("the form opens");
        run.Call("Go");
        run.Printed.Should().Equal("before");
        var why = named[0] switch
        {
            'N' or 'P' => "a form can have this control on it, but a program can't use it yet (#6395)",
            'M' => "a form can have this control on it, but a program can't use it yet (#9039)",
            _ when named.EndsWith("Listen") || named.EndsWith("Accept") => "a program can connect to another computer, but it can't wait for others to connect yet (#6394)",
            _ => "HexIDE's Winsock doesn't have that yet (#6394)",
        };
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Be($"{named}: {why}.");
    }

    /// <summary>What a program can do with one that isn't a use of it. Each line is VB6's.</summary>
    [AvaloniaTheory]
    [InlineData("Debug.Print TypeName(W), TypeName(S), TypeName(S(0)), TypeName(N), TypeName(M)", "Winsock|Object|Winsock|Inet|MSComm")]
    [InlineData("Debug.Print TypeOf W Is Winsock, TypeOf W Is MSWinsockLib.Winsock, TypeOf W Is Inet, TypeOf M Is MSComm, TypeOf W Is Control", "True|True|False|True|True")]
    [InlineData("Debug.Print W Is Nothing, IsObject(W), S.Count, S.LBound, S.UBound", "False|True|2|0|1")]
    [InlineData("Set c = W: Set k = c: Set o = k: Debug.Print o Is W, c.Name, c.Tag, k.Parent.Name", "True|W|tag|Form1")]
    [InlineData("Load S(5): Debug.Print Err.Number, S.Count, S(5).Index, S(5).Name: Unload S(5): Debug.Print Err.Number, S.Count", "0|3|5|S|0|2")]
    [InlineData("For Each c In Controls: t = t & c.Name & \" \": Next: Debug.Print t", "W S S P P Holder N M ")]
    [InlineData("For Each c In Controls: c.Visible = False: t = t & Err.Number & \" \": Err.Clear: Next: Debug.Print t", "438 438 438 438 438 0 438 438 ")]
    [InlineData("Debug.Print CallByName(W, \"Tag\", vbGet), CallByName(W, \"Name\", vbGet)", "tag|W")]
    [InlineData("Set o = W: o.Nonesuch = 1: Debug.Print Err.Number: Err.Clear: o.Nonesuch: Debug.Print Err.Number", "438|438")]
    [InlineData("Debug.Print sckConnected, icHTTP, comRTS, StateConstants.sckError, MSWinsockLib.StateConstants.sckListening", "7|4|2|9|2")]
    [InlineData("Dim e As StateConstants: e = sckClosing: Debug.Print e, TypeName(e)", "8|Long")]
    // A Winsock that isn't connected. What one does that is, is in WinsockTests.
    [InlineData("Debug.Print W.State, TypeName(W.State), W.State = sckClosed", "0|Integer|True")]
    [InlineData("If W.State <> sckClosed Then W.Close: Debug.Print \"in\"", "")]
    [InlineData("W.Close: Debug.Print Err.Number, W.State", "0|0")]
    [InlineData("With S(1): .Close: Debug.Print .State, Err.Number: End With", "0|0")]
    [InlineData("Set o = W: o.Close: Debug.Print o.State, TypeName(o.State), Err.Number", "0|Integer|0")]
    [InlineData("For Each c In Controls: If TypeOf c Is Winsock Then c.Close: hits = hits + 1\n Next: Debug.Print hits, Err.Number", "3|0")]
    [InlineData("Debug.Print CallByName(W, \"State\", vbGet): CallByName W, \"Close\", vbMethod: Debug.Print Err.Number", "0|0")]
    public void What_isnt_a_use_answers_as_VB6(string code, string printed)
    {
        using var run = OptionTabStopTests.Start(Go(code));
        run.Call("Go");
        run.Errors.Should().BeEmpty();
        // A comma in Debug.Print goes on in the next column.
        string.Join("|", run.Printed.SelectMany(line => line.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            .Should().Be(printed.Length == 0 ? "before|after" : $"before|{printed.Trim()}|after");
    }

    /// <summary>By its own name, a member that the control lacks doesn't compile in VB6. An event is no member either.</summary>
    [AvaloniaTheory]
    [InlineData("Nonesuch", "Form1.xWinsock.Nonesuch = 1")]
    [InlineData("Nonesuch", "Form1.xWinsock.Nonesuch")]
    [InlineData("Visible", "Form1.xWinsock.Visible = False")]
    [InlineData("DataArrival", "Form1.xWinsock.DataArrival 5")]
    public async Task A_member_it_lacks_isnt_called_unimplemented(string member, string code)
    {
        var run = () => MembersOfEveryControlTests.Run("Winsock", $"    {code}");
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage($"*Method or data member not found ({member})*");
    }

    /// <summary>Its events have handlers in most programs that have one. They're there, and nothing calls them.</summary>
    [AvaloniaFact]
    public void A_program_with_its_handlers_runs()
    {
        using var run = OptionTabStopTests.Start(Form("""
            Private Sub Form_Load()
                Debug.Print "load"
            End Sub
            Private Sub W_DataArrival(ByVal bytesTotal As Long)
                Debug.Print "data"
            End Sub
            Private Sub S_ConnectionRequest(Index As Integer, ByVal requestID As Long)
                Debug.Print "request"
            End Sub
            Private Sub W_Error(ByVal Number As Integer, Description As String, ByVal Scode As Long, ByVal Source As String, ByVal HelpFile As String, ByVal HelpContext As Long, CancelDisplay As Boolean)
                Debug.Print "error"
            End Sub
            Private Sub N_StateChanged(ByVal State As Integer)
                Debug.Print "state"
            End Sub
            Private Sub M_OnComm()
                Debug.Print "comm"
            End Sub
            Public Sub Go()
                Debug.Print "go"
            End Sub

            """));
        run.Call("Go");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("load", "go");
    }

    /// <summary>It never shows, whatever holds it.</summary>
    [AvaloniaFact]
    public void It_never_shows()
    {
        using var run = OptionTabStopTests.Start(Form(""));
        var controls = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(run.Window).OfType<PendingControl>().ToList();
        controls.Should().HaveCount(7);
        controls.Should().OnlyContain(control => !control.IsVisible);
    }

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static string Saved(string file) => Vb6TextFile.ReadAllText(Path.Join(RepoTree.Root(), "corpus", "inbox-controls", "saved", "network", file));

    private static FormDefinition Read(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;

    /// <summary>
    /// Moved in the designer, it keeps everything else that VB6 wrote. That a form comes back byte for byte when nothing changed is
    /// SerializationCorpusTests', over the same files.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("WAll")]
    [InlineData("IAll")]
    [InlineData("MAll")]
    [InlineData("MTool")]
    [InlineData("IIn")]
    public void Moved_it_keeps_what_VB6_wrote(string name)
    {
        var source = Saved("F.frm");
        var form = Read(source);
        form.CanSaveFaithfully.Should().BeTrue();
        var control = form.Components.Single(component => component.GetPropertyOrDefault(Components.VBProperties.NameProperty) == name);
        control.SetProperty(Components.VBProperties.TopProperty, control.GetPropertyOrDefault(Components.VBProperties.TopProperty) + 10);

        var before = source.Split("\r\n");
        var after = new FormSerializer().Serialize(form, "F.frm").frmText.Split("\r\n");
        after.Should().HaveSameCount(before);
        before.Zip(after).Where(pair => pair.First != pair.Second).Should().ContainSingle().Which.Second.Trim().Should().StartWith("Top ");
    }

    /// <summary>Lines in another order, as a person or another tool writes them, come out in the order VB6 writes. None is lost.</summary>
    [AvaloniaFact]
    public void Its_lines_are_written_in_VB6s_order()
    {
        foreach (var kind in PendingComponentClass.All)
        {
            var lines = kind.CarriedPropertyOrder.Select(name => $"      {name,-16}=   1").ToList();
            var form = Read(Header + $"Begin VB.Form Form1\r\n   Begin {kind.VBTypeName} X\r\n{string.Concat(lines.AsEnumerable().Reverse().Select(line => line + "\r\n"))}   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
            var written = new FormSerializer().Serialize(form, "Form1.frm").frmText.Split("\r\n");
            written.SkipWhile(line => !line.Contains("_Version")).Skip(1).TakeWhile(line => line != "   End").Should().Equal(lines, kind.ControlClassName);
            written.Should().Contain($"      _ExtentX        =   {kind.DefaultExtent.X}").And.Contain($"      _ExtentY        =   {kind.DefaultExtent.Y}");
        }
    }

    /// <summary>VB6's saves of an MDI form and of a UserControl have them too, and the designer has each as it has one on a form.</summary>
    [AvaloniaTheory]
    [InlineData("D.frm")]
    [InlineData("C.ctl")]
    public void An_MDI_form_and_a_UserControl_have_them(string file) =>
        Read(Saved(file)).Components.Select(component => component.BaseClass).OfType<PendingComponentClass>().Should().Equal(PendingComponentClass.All);
}
