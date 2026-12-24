using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 measurements: docs/vb6-fidelity-oracle/the-ole-container-the-data-control-and-two-controls-with-one-name.md
// (#856, #5230 and #5333), and https://github.com/hexide-io/HexIDE/issues/858.
public class OleContainerRuntimeTests
{
    private const string EmptyForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.OLE OLE1
              Height = 1335
              Left = 240
              TabIndex = 0
              Top = 240
              Width = 2175
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaTheory]
    [InlineData("TypeName(OLE1)", "OLE")]
    [InlineData("OLE1.Name", "OLE1")]
    [InlineData("OLE1.Container.Name", "Form1")]
    [InlineData("CallByName(OLE1, \"Appearance\", 2)", "1")]
    [InlineData("OLE1.Class", "")]
    [InlineData("OLE1.SourceDoc", "")]
    [InlineData("OLE1.SourceItem", "")]
    [InlineData("OLE1.HostName", "")]
    [InlineData("OLE1.Format", "")]
    [InlineData("OLE1.DataField", "")]
    [InlineData("OLE1.Tag", "")]
    [InlineData("OLE1.OLEType", "3")]
    [InlineData("OLE1.OLETypeAllowed", "2")]
    [InlineData("OLE1.AutoActivate", "2")]
    [InlineData("OLE1.DisplayType", "0")]
    [InlineData("OLE1.SizeMode", "0")]
    [InlineData("TypeName(OLE1.Appearance) & CStr(OLE1.Appearance)", "Integer1")]
    [InlineData("TypeName(OLE1.BackColor) & CStr(OLE1.BackColor)", "Long-2147483643")]
    [InlineData("TypeName(OLE1.BackStyle) & CStr(OLE1.BackStyle)", "Integer1")]
    [InlineData("TypeName(OLE1.BorderStyle) & CStr(OLE1.BorderStyle)", "Integer1")]
    [InlineData("TypeName(OLE1.DragMode) & CStr(OLE1.DragMode)", "Integer0")]
    [InlineData("TypeName(OLE1.FileNumber) & CStr(OLE1.FileNumber)", "Integer0")]
    [InlineData("TypeName(OLE1.MiscFlags) & CStr(OLE1.MiscFlags)", "Integer0")]
    [InlineData("TypeName(OLE1.MousePointer) & CStr(OLE1.MousePointer)", "Integer0")]
    [InlineData("TypeName(OLE1.UpdateOptions) & CStr(OLE1.UpdateOptions)", "Integer0")]
    [InlineData("TypeName(OLE1.Verb) & CStr(OLE1.Verb)", "Integer0")]
    [InlineData("TypeName(OLE1.HelpContextID) & CStr(OLE1.HelpContextID)", "Long0")]
    [InlineData("TypeName(OLE1.WhatsThisHelpID) & CStr(OLE1.WhatsThisHelpID)", "Long0")]
    [InlineData("TypeName(OLE1.hWnd) & CStr(OLE1.hWnd)", "Long0")]
    [InlineData("OLE1.AppIsRunning", "False")]
    [InlineData("OLE1.AutoVerbMenu", "True")]
    [InlineData("OLE1.DataChanged", "False")]
    [InlineData("OLE1.Enabled", "True")]
    [InlineData("OLE1.OLEDropAllowed", "False")]
    [InlineData("OLE1.PasteOK", "False")]
    [InlineData("OLE1.TabStop", "True")]
    [InlineData("OLE1.Visible", "True")]
    [InlineData("TypeName(OLE1.DragIcon) & CStr(OLE1.DragIcon.Handle) & CStr(OLE1.DragIcon.Type)", "Picture00")]
    [InlineData("TypeName(OLE1.MouseIcon) & CStr(OLE1.MouseIcon.Handle) & CStr(OLE1.MouseIcon.Type)", "Picture00")]
    public void An_empty_container_has_the_measured_default(string expression, string expected)
    {
        var (printed, errors) = Run(EmptyForm, $"Debug.Print \"[\" & CStr({expression}) & \"]\"");
        errors.Should().BeEmpty();
        printed.Should().Equal($"[{expected}]");
    }

    [AvaloniaFact]
    public void An_empty_containers_handle_stays_zero_after_show()
    {
        var (printed, errors) = Run(EmptyForm, """
            Me.Show
            DoEvents
            Debug.Print CStr(OLE1.hWnd)
            """);
        errors.Should().BeEmpty();
        printed.Should().Equal("0");
    }

    // The six settings in the empty save and the twenty accepted by /make in #856's probe P2, plus P5's Verb.
    [AvaloniaTheory]
    [InlineData("AutoActivate", "0", "0")]
    [InlineData("Class", "\"Package\"", "Package")]
    [InlineData("DisplayType", "1", "1")]
    [InlineData("OLETypeAllowed", "1", "1")]
    [InlineData("SizeMode", "1", "1")]
    [InlineData("SourceDoc", "\"C:\\ole\\note.txt\"", @"C:\ole\note.txt")]
    [InlineData("Appearance", "0", "0")]
    [InlineData("AutoVerbMenu", "0", "False")]
    [InlineData("BackColor", "&H000000FF&", "255")]
    [InlineData("BackStyle", "0", "0")]
    [InlineData("BorderStyle", "0", "0")]
    [InlineData("CausesValidation", "0", "False")]
    [InlineData("DataField", "\"fld\"", "fld")]
    [InlineData("DragMode", "1", "1")]
    [InlineData("Enabled", "0", "False")]
    [InlineData("HelpContextID", "7", "7")]
    [InlineData("HostName", "\"HostX\"", "HostX")]
    [InlineData("MiscFlags", "1", "1")]
    [InlineData("MousePointer", "2", "2")]
    [InlineData("OLEDropAllowed", "-1", "True")]
    [InlineData("SourceItem", "\"R1C1\"", "R1C1")]
    [InlineData("TabStop", "0", "False")]
    [InlineData("Tag", "\"tagX\"", "tagX")]
    [InlineData("UpdateOptions", "2", "2")]
    [InlineData("Visible", "0", "False")]
    [InlineData("WhatsThisHelpID", "9", "9")]
    [InlineData("Verb", "2", "2")]
    public void A_saved_setting_reads_as_written(string member, string value, string expected)
    {
        var (printed, errors) = Run(WithProperty(EmptyForm, member, value), $"Debug.Print CStr(OLE1.{member})");
        errors.Should().BeEmpty();
        printed.Should().Equal(expected);
    }

    public static TheoryData<string> ObjectMembers => new()
    {
        "v = OLE1.Data", "v = OLE1.DataText", "v = OLE1.lpOleObject", "Set v = OLE1.Object",
        "v = OLE1.ObjectAcceptFormatsCount", "v = OLE1.ObjectGetFormatsCount", "v = OLE1.ObjectVerbsCount",
        "Set v = OLE1.Picture", "OLE1.DoVerb", "OLE1.Action = 7",
    };

    [AvaloniaTheory]
    [MemberData(nameof(ObjectMembers))]
    public void An_object_member_on_an_empty_container_raises_no_object(string statement) =>
        CheckVbError(EmptyForm, statement, "31004:No object");

    [AvaloniaTheory]
    [InlineData("v = OLE1.Index", "343:Object not an array")]
    [InlineData("v = OLE1.Action", "394:Get not supported (write-only property)")]
    [InlineData("v = OLE1.ToolTipText", "438")]
    [InlineData("Set v = OLE1.Font", "438")]
    [InlineData("v = OLE1.ForeColor", "438")]
    [InlineData("OLE1.CreateEmbed \"\"", "31018:Class is not set")]
    [InlineData("OLE1.Delete", "0")]
    [InlineData("v = CallByName(OLE1, \"Index\", 2)", "343:Application-defined or object-defined error")]
    [InlineData("v = CallByName(OLE1, \"Data\", 2)", "31004:Application-defined or object-defined error")]
    // a-control-where-a-value-is-wanted-is-its-default-member.md, #790: OLE's default is write-only.
    [InlineData("v = CallByName(OLE1, \"_Default\", VbGet)", "394")]
    public void An_empty_container_raises_the_measured_error(string statement, string expected) =>
        CheckVbError(EmptyForm, statement, expected);

    [AvaloniaFact]
    public void CreateEmbed_with_an_empty_argument_raises_even_with_a_saved_class() =>
        CheckVbError(WithProperty(EmptyForm, "Class", "\"Package\""), "OLE1.CreateEmbed \"\"", "31018:Class is not set");

    [AvaloniaTheory]
    [MemberData(nameof(ObjectMembers))]
    [InlineData("v = OLE1.OLEType")]
    [InlineData("v = TypeName(OLE1.DragIcon)")]
    [InlineData("v = TypeName(OLE1.MouseIcon)")]
    [InlineData("OLE1.Delete")]
    [InlineData("OLE1.CreateEmbed \"\"")]
    public void An_object_member_on_the_embedded_capture_stops_the_run(string statement)
    {
        // VB6 SP6's embedded Package capture, oracle PR #6449. The record stays opaque.
        var folder = Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "OleContainer", "Embedded");
        var frm = File.ReadAllText(Path.Join(folder, "Form1.frm"));
        CheckRefusal(frm, statement, File.ReadAllBytes(Path.Join(folder, "Form1.frx")));
    }

    [AvaloniaFact]
    public void A_missing_companion_stops_object_access() =>
        CheckRefusal(WithProperty(EmptyForm, "OleObjectBlob", "\"Form1.frx\":0000"), "OLE1.Action = 7");

    [AvaloniaFact]
    public void A_missing_record_on_the_form_also_stops_a_blobless_containers_object_access()
    {
        var designer = WithProperty(EmptyForm, "OleObjectBlob", "\"Form1.frx\":0000").Replace("OLE1", "OLE2");
        var other = designer[designer.IndexOf("   Begin VB.OLE", StringComparison.Ordinal)..designer.IndexOf("   End", StringComparison.Ordinal)];
        var form = EmptyForm.Replace("   End", "   End\n" + other + "   End");
        CheckRefusal(form, "OLE1.DoVerb");
    }

    [AvaloniaTheory]
    [InlineData("OLE1.Format = \"CF_TEXT\"")]
    [InlineData("OLE1.SomeWrite = 1")]
    [InlineData("OLE1.ToolTipText = \"tip\"")]
    [InlineData("OLE1.CreateEmbed \"Package\"")]
    [InlineData("v = CallByName(OLE1, \"Format\", 4, \"CF_TEXT\")")]
    public void An_unimplemented_member_stops_even_under_On_Error_Resume_Next(string statement) =>
        CheckRefusal(EmptyForm, statement);

    // #856's P3 did not isolate these saved values. The measured empty defaults apply without those lines.
    [AvaloniaTheory]
    [InlineData("Format", "\"CF_TEXT\"")]
    [InlineData("FileNumber", "3")]
    [InlineData("DataChanged", "-1")]
    public void An_unmeasured_saved_setting_refuses_at_run_time(string member, string value) =>
        CheckRefusal(WithProperty(EmptyForm, member, value), $"v = OLE1.{member}");

    [AvaloniaFact]
    public void Controls_Add_still_refuses_VB_OLE()
    {
        var frm = """
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
            End
            Attribute VB_Name = "Form1"
            """;
        var (printed, errors) = Run(frm, """
            On Error Resume Next
            Dim o As Object
            Set o = Controls.Add("VB.OLE", "Added")
            Debug.Print "after"
            """);
        errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("VB.OLE");
        printed.Should().BeEmpty();
    }

    private static string WithProperty(string frm, string member, string value) =>
        frm.Replace("      Height", $"      {member} = {value}\n      Height");

    private static void CheckVbError(string frm, string statement, string expected)
    {
        var readError = expected.Contains(':') ? "CStr(Err.Number) & \":\" & Err.Description" : "CStr(Err.Number)";
        var (printed, errors) = Run(frm, $"Dim v As Variant\nOn Error Resume Next\n{statement}\nDebug.Print {readError}");
        errors.Should().BeEmpty();
        printed.Should().Equal(expected);
    }

    private static void CheckRefusal(string frm, string statement, byte[]? frx = null)
    {
        var (printed, errors) = Run(frm,
            $"Dim v As Variant\nOn Error Resume Next\n{statement}\nDebug.Print \"after\"", frx);
        errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#858");
        printed.Should().BeEmpty();
    }

    private static (List<string> Printed, List<Exception> Errors) Run(string designer, string load, byte[]? frx = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe");
        var source = (designer + "\nPrivate Sub Form_Load()\n" + load + "\nEnd Sub\n").ReplaceLineEndings("\r\n");
        var form = new FormDeserializer().Deserialize(project, source, new NullSink(),
            frx is null ? null : FrxDeserializer.Read(frx, source))!;
        project.AddForm(form);

        var printed = new List<string>();
        var errors = new List<Exception>();
        void RecordOutput(string line) => printed.Add(line.Trim());
        void RecordError(VBWindowContext _, Exception error) => errors.Add(error);
        using var cancel = new CancellationTokenSource();
        VBDebugConsole.Output += RecordOutput;
        VBWindowContext.Faulted += RecordError;
        VBWindowContext.CompileError += RecordError;
        VBWindowContext.RunTimeError += RecordError;
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out _);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= RecordOutput;
            VBWindowContext.Faulted -= RecordError;
            VBWindowContext.CompileError -= RecordError;
            VBWindowContext.RunTimeError -= RecordError;
        }
        return (printed, errors);
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }
}
