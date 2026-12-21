using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A form holding a control HexIDE cannot create is refused, rather than run with the control left out (#857). Left out,
/// the form was a different program: code naming the control read Empty, was told it was not defined, or skipped a call
/// with Err.Number 0, and a form whose code never names it ran as if it had never held it.
/// </summary>
public class UncreatableControlTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private const string Data1 =
        "   Begin VB.Data Data1 \r\n"
      + "      Caption         =   \"Data1\"\r\n"
      + "      Height          =   345\r\n"
      + "      Left            =   120\r\n"
      + "      Top             =   120\r\n"
      + "      Width           =   2000\r\n"
      + "   End\r\n";

    // A container HexIDE cannot create, holding a control it can, and a font block, whose BeginProperty is not a control.
    private const string Container1 =
        "   Begin ThirdParty.Container Container1 \r\n"
      + "      Height          =   2000\r\n"
      + "      Left            =   120\r\n"
      + "      Top             =   600\r\n"
      + "      Width           =   3000\r\n"
      + "      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851} \r\n"
      + "         Name            =   \"MS Sans Serif\"\r\n"
      + "      EndProperty\r\n"
      + "      Begin VB.TextBox Text2 \r\n"
      + "         Height          =   375\r\n"
      + "         Left            =   120\r\n"
      + "         Top             =   480\r\n"
      + "         Width           =   1215\r\n"
      + "      End\r\n"
      + "   End\r\n";

    private static readonly string Command1 =
        "   Begin VB.CommandButton Command1 \r\n"
      + "      Caption         =   \"Command1\"\r\n"
      + "      Height          =   495\r\n"
      + "      Left            =   120\r\n"
      + "      Top             =   2700\r\n"
      + "      Width           =   1215\r\n"
      + "   End\r\n";

    private static string Form(string name, string controls, string code = "", string type = "VB.Form") =>
        ("VERSION 5.00\r\n"
       + $"Begin {type} {name} \r\n"
       + $"   Caption         =   \"{name}\"\r\n"
       + "   ClientHeight    =   3300\r\n"
       + "   ClientWidth     =   4000\r\n"
       + controls
       + "End\r\n"
       + $"Attribute VB_Name = \"{name}\"\r\n"
       + code).ReplaceLineEndings("\r\n");

    private static ProjectDefinition Project(params string[] forms)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        foreach (var form in forms)
            project.AddForm(new FormDeserializer().Deserialize(project, form, NullSink.Instance)!);
        return project;
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static string BoundText(string property = "DataSource", bool nested = false)
    {
        var text = "   Begin VB.TextBox Text1\r\n"
            + $"      {property} = \"Data1\"\r\n"
            + "      DataField = \"Author\"\r\n"
            + "      Text = \"Text1\"\r\n"
            + "      Height = 375\r\n      Width = 1215\r\n   End\r\n";
        return nested ? "   Begin VB.Frame Frame1\r\n      Height = 2000\r\n      Width = 3000\r\n"
            + text + "   End\r\n" : text;
    }

    [AvaloniaFact]
    public void A_made_program_refuses_a_bound_control()
    {
        using var cancel = new CancellationTokenSource();
        try
        {
            Action start = () => _ = VBLoader.RunMadeProgram(Project(Form("Form1", BoundText())), cancel.Token, out _);

            start.Should().Throw<NotImplementedException>()
                .WithMessage("HexIDE does not implement data binding: Text1 has DataSource Data1.");
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    private const string OutsideAscii = "its text is outside ASCII (#6771)";
    private const string Unsupported = "HexIDE doesn't read this property from a record (#6731)";

    private static string Refusal(string property, string cause) =>
        $"HexIDE can't read Ctl1's {property} from the form's .frx file: {cause}.";

    private static ProjectDefinition ProjectWithCompanion(string type, string properties, string record, string code = "")
    {
        if (!type.Contains('.'))
            type = "VB." + type;
        var source = Form("Form1", $"   Begin {type} Ctl1\r\n" + properties
            + "      Height = 375\r\n      Width = 1215\r\n   End\r\n", code);
        return ReadWithCompanion(source, record);
    }

    private static ProjectDefinition ReadWithCompanion(string source, string record)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var blobs = FrxDeserializer.Read(Convert.FromHexString(record), source);
        project.AddForm(new FormDeserializer().Deserialize(project, source, NullSink.Instance, blobs)!);
        return project;
    }

    // The unreadable property cases in #6731. These are HexIDE load refusals.
    [AvaloniaTheory]
    [InlineData("TextBox", "Text", "$", "040000006162E963", OutsideAscii)]
    [InlineData("TextBox", "Text", "$", "03000000610062", "its text holds a NUL HexIDE can't save (#6731)")] // #6750
    [InlineData("Label", "Caption", "", "0661620D0A6364", Unsupported)]
    [InlineData("Label", "Caption", "$", "01000000E9", OutsideAscii)]
    [InlineData("ComboBox", "Text", "$", "01000000E9", OutsideAscii)]
    public void A_made_program_refuses_an_unreadable_companion_property(
        string type, string property, string marker, string record, string cause)
    {
        var project = ProjectWithCompanion(type, $"      {property} = {marker}\"Form1.frx\":0000\r\n", record);
        using var cancel = new CancellationTokenSource();
        try
        {
            Action start = () => _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);

            start.Should().Throw<NotImplementedException>()
                .WithMessage(Refusal(property, cause));
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    // VB6 SP6 at 1252, #6771 and oracle PR #6794.
    [AvaloniaFact]
    public async Task A_made_program_reads_the_1252_label_caption_from_its_saved_record()
    {
        var source = Form("Form1", "   Begin VB.Label Label1\r\n"
            + "      Caption = $\"Form1.frx\":0000\r\n      Height = 375\r\n      Width = 1215\r\n   End\r\n",
            "Private Sub Form_Load()\nDebug.Print Right$(Label1.Caption, 1)\nEnd Sub");
        var directory = Directory.CreateTempSubdirectory("hexide-runtime-companion-text-");
        try
        {
            var path = Path.Join(directory.FullName, "P.vbp");
            File.WriteAllText(path, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
            File.WriteAllText(Path.Join(directory.FullName, "Form1.frm"), source);
            File.WriteAllBytes(Path.Join(directory.FullName, "Form1.frx"),
                [0x83, 0, 0, 0, .. Enumerable.Repeat((byte)'A', 130), 0xE9]);
            var result = await new ProjectLoader { HostAnsi = new Vb6TextEncoding(1252) }.LoadAsync(path, NullSink.Instance);

            using var output = new RunOutput();
            output.Start(result.Project);
            output.Errors.Should().BeEmpty();
            output.Printed.Should().Equal("é");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private const string OuterWindow = "Left = 1200\r\nTop = 1200\r\nWidth = 8000\r\nHeight = 5000\r\n";
    private const string ClientPosition = "ClientLeft = 60\r\nClientTop = 345\r\n";
    private const string ClientSize = "ClientWidth = 4800\r\nClientHeight = 2010\r\n";
    private const string Titled = "Caption = \"OuterForm\"\r\n";

    private static ProjectDefinition OuterLineProject(string properties) =>
        Project("VERSION 5.00\r\nBegin VB.Form OuterForm\r\n" + OuterWindow + properties
            + Command1 + "End\r\nAttribute VB_Name = \"OuterForm\"\r\n");

    // #6736 refuses an unknown client size. Oracle PR #6748 measured the menu once and left the other combinations open.
    [AvaloniaTheory]
    [InlineData(Titled + ClientPosition + "Begin VB.Menu Menu1\r\nCaption = \"File\"\r\nEnd\r\n", "a menu")]
    [InlineData(Titled + ClientPosition + "ClientHeight = 2010\r\n", "ClientHeight without ClientWidth")]
    [InlineData(ClientPosition + "BorderStyle = 1\r\n", "BorderStyle = 1 with no Caption")]
    [InlineData(ClientPosition + "BorderStyle = 1\r\n", "BorderStyle = 1 with no Caption", true)]
    public void A_made_program_refuses_a_form_with_an_unknown_client_size(string properties, string reason, bool resize = false)
    {
        var project = OuterLineProject(properties);
        if (resize)
        {
            var root = project.StartupForm!.Components[0];
            root.SetProperty(VBProperties.WidthProperty, 517d);
            root.SetProperty(VBProperties.HeightProperty, 294d);
        }

        using var cancel = new CancellationTokenSource();
        try
        {
            Action start = () => _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);
            start.Should().Throw<NotImplementedException>()
                .WithMessage($"HexIDE can't size OuterForm from its outer window lines: VB6 hasn't been measured with {reason} (#6736).");
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    // A startup MDI child without an MDI parent still refuses under #5313. The reader still records the size reason.
    [AvaloniaFact]
    public void A_made_program_without_an_MDI_parent_refuses_a_startup_MDI_child()
    {
        var project = OuterLineProject(Titled + ClientPosition + "MDIChild = -1\r\n");
        project.StartupForm!.OuterSizeUnmeasuredReason.Should().Be("an MDIChild line set to true");

        using var cancel = new CancellationTokenSource();
        try
        {
            Action start = () => _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);
            start.Should().Throw<NotImplementedException>()
                .WithMessage("Running an MDI child form is not implemented (#5313).");
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    // o3/o4 keep the client dimensions (oracle PR #6698). A held position alone gives no #6736 run refusal.
    [AvaloniaTheory]
    [InlineData(Titled + ClientPosition + ClientSize, false)]
    [InlineData(Titled + ClientSize, true)]
    public void A_made_program_runs_when_its_client_size_is_known(string properties, bool holdsPosition)
    {
        var project = OuterLineProject(properties);
        var held = project.StartupForm!.HeldOuterLines;
        (held.Width, held.Height).Should().Be((null, null));
        (held.Left is not null, held.Top is not null).Should().Be((holdsPosition, holdsPosition));

        using var cancel = new CancellationTokenSource();
        try
        {
            var run = VBLoader.RunMadeProgram(project, cancel.Token, out var window);
            Pump();

            window.Should().NotBeNull();
            run.IsFaulted.Should().BeFalse();
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    // A carried Label Tag from #6731, a Tag record HexIDE decodes, and a Dropdown List, which ignores saved Text
    // (VB6 oracle #926). A carried Tag refuses only where it's read.
    [AvaloniaTheory]
    [InlineData("Label", "Tag", "", "01000000E9")]
    [InlineData("Label", "Tag")]
    [InlineData("ComboBox", "Text", "      Style = 2\r\n")]
    public void A_made_program_runs_with_a_carried_or_ignored_companion_property(
        string type, string property, string otherProperties = "", string record = "0600000061620D0A6364")
    {
        var project = ProjectWithCompanion(type, $"      {property} = $\"Form1.frx\":0000\r\n" + otherProperties, record);
        using var cancel = new CancellationTokenSource();
        try
        {
            var run = VBLoader.RunMadeProgram(project, cancel.Token, out var window);
            Pump();

            window.Should().NotBeNull();
            run.IsFaulted.Should().BeFalse();
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    private static ProjectDefinition WithUnreadableProperty(string type, string property, string marker = "$",
        string load = "", string otherProperties = "") =>
        ProjectWithCompanion(type, $"      {property} = {marker}\"Form1.frx\":0000\r\n" + otherProperties,
            marker == "$" ? "01000000E9" : "01E9",
            $"Private Sub Form_Load()\n{load}\nEnd Sub\n");

    private sealed class RunOutput : IDisposable
    {
        public List<string> Printed { get; } = [];
        public List<Exception> Errors { get; } = [];
        private readonly CancellationTokenSource cancel = new();

        public RunOutput()
        {
            VBDebugConsole.Output += Printed.Add;
            VBWindowContext.Faulted += OnFault;
            VBWindowContext.CompileError += OnFault;
            VBWindowContext.RunTimeError += OnFault;
        }

        private void OnFault(VBWindowContext _, Exception error) => Errors.Add(error);

        public VBFormRuntime Start(ProjectDefinition project)
        {
            _ = VBLoader.RunMadeProgram(project, cancel.Token, out var window);
            Pump();
            return window!;
        }

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= Printed.Add;
            VBWindowContext.Faulted -= OnFault;
            VBWindowContext.CompileError -= OnFault;
            VBWindowContext.RunTimeError -= OnFault;
            cancel.Dispose();
        }
    }

    private static Control Named(VBFormRuntime window) =>
        window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == "Ctl1");

    // #6731 defers refusal to the property read, even under On Error Resume Next.
    [AvaloniaTheory]
    [InlineData("Label", "Tag", "", Unsupported, false)]
    [InlineData("Label", "Tag", "", Unsupported, true)]
    [InlineData("Label", "Tag", "$", OutsideAscii, false)]
    [InlineData("Label", "Tag", "$", OutsideAscii, true)]
    [InlineData("CommandButton", "ToolTipText", "$", OutsideAscii, false)]
    [InlineData("CommandButton", "ToolTipText", "$", OutsideAscii, true)]
    [InlineData("OLE", "Tag", "$", OutsideAscii, false)]
    public void A_read_in_Form_Load_refuses_the_unreadable_property(
        string type, string property, string marker, string cause, bool resumeNext)
    {
        var handler = resumeNext ? "On Error Resume Next\n" : "";
        using var output = new RunOutput();
        output.Start(WithUnreadableProperty(type, property, marker,
            load: $"Debug.Print \"started\"\n{handler}Debug.Print Ctl1.{property}\nDebug.Print \"continued\""));

        output.Printed.Should().Equal("started");
        output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be(Refusal(property, cause));
    }

    [AvaloniaTheory]
    [InlineData("Label", "Tag", "")]
    [InlineData("Label", "Tag", "$")]
    [InlineData("CommandButton", "ToolTipText", "$")]
    public void An_assignment_before_the_read_clears_the_mark(string type, string property, string marker)
    {
        using var output = new RunOutput();
        var window = output.Start(WithUnreadableProperty(type, property, marker,
            load: $"Ctl1.{property} = \"x\"\nDebug.Print Ctl1.{property}"));

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("x");
        window.IsVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_pointer_hover_refuses_an_unreadable_tip_without_opening_it()
    {
        using var output = new RunOutput();
        var window = output.Start(WithUnreadableProperty("CommandButton", "ToolTipText"));
        var control = Named(window);
        ToolTip.SetShowDelay(control, 0);
        window.MouseMove(control.TranslatePoint(new Point(10, 10), window)!.Value);

        // Watch the input route and the tip. Handled alone still lets Avalonia open it (#6731).
        await WaitForTipOrFault(control, output);
        ToolTip.GetIsOpen(control).Should().BeFalse();
        output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be(Refusal("ToolTipText", OutsideAscii));
    }

    [AvaloniaFact]
    public async Task A_pointer_hover_after_assignment_opens_the_new_tip()
    {
        using var output = new RunOutput();
        var window = output.Start(WithUnreadableProperty("CommandButton", "ToolTipText", load: "Ctl1.ToolTipText = \"x\""));
        var control = Named(window);
        ToolTip.SetShowDelay(control, 0);
        window.MouseMove(control.TranslatePoint(new Point(10, 10), window)!.Value);

        await WaitForTipOrFault(control, output);
        ToolTip.GetIsOpen(control).Should().BeTrue();
        ToolTip.GetTip(control).Should().Be("x");
        output.Errors.Should().BeEmpty();
    }

    // #6782 concerns HexIDE's carried-block reader. The lower-case OCX metadata keeps this block carried.
    private static ProjectDefinition CarriedFlatScrollBar(string properties, string load = "", string? record = null)
    {
        var source = Form("Form1", "   Begin MSComCtl2.FlatScrollBar FlatScrollBar1\r\n"
            + "      _version = 393216\r\n      Height = 375\r\n      Width = 1215\r\n"
            + properties + "   End\r\n", $"Private Sub Form_Load()\n{load}\nEnd Sub\n");
        var project = record is null ? Project(source) : ReadWithCompanion(source, record);
        project.StartupForm!.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("FlatScrollBar1");
        return project;
    }

    private static string FlatScrollBarRefusal(string property) =>
        $"HexIDE can't read FlatScrollBar1's {property} from the form's .frx file: {Unsupported}.";

    [AvaloniaTheory]
    [InlineData("Tag", "", "0178")]
    [InlineData("Tag", "$", "0100000078")]
    [InlineData("ToolTipText", "", "0178")]
    [InlineData("ToolTipText", "$", "0100000078")]
    public void A_carried_FlatScrollBar_refuses_a_cited_property_read(string property, string prefix, string record)
    {
        using var output = new RunOutput();
        output.Start(CarriedFlatScrollBar($"      {property} = {prefix}\"Form1.frx\":0000\r\n",
            $"Debug.Print \"started\"\nDebug.Print FlatScrollBar1.{property}\nDebug.Print \"continued\"", record));

        output.Printed.Should().Equal("started");
        output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be(FlatScrollBarRefusal(property));
    }

    [AvaloniaTheory]
    [InlineData("", "0178")]
    [InlineData("$", "0100000078")]
    public async Task A_carried_FlatScrollBar_refuses_a_cited_tooltip_on_hover(string prefix, string record)
    {
        using var output = new RunOutput();
        var window = output.Start(CarriedFlatScrollBar($"      ToolTipText = {prefix}\"Form1.frx\":0000\r\n", record: record));
        var bar = window.GetVisualDescendants().OfType<VBFlatScrollBar>().Single();
        ToolTip.SetShowDelay(bar, 0);
        window.MouseMove(bar.TranslatePoint(new Point(10, 10), window)!.Value);

        await WaitForTipOrFault(bar, output);
        ToolTip.GetIsOpen(bar).Should().BeFalse();
        output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be(FlatScrollBarRefusal("ToolTipText"));
    }

    [AvaloniaTheory]
    [InlineData("", "0178")]
    [InlineData("$", "0100000078")]
    public void A_carried_FlatScrollBar_reads_new_values_after_assignment(string prefix, string record)
    {
        using var output = new RunOutput();
        var window = output.Start(CarriedFlatScrollBar($"      Tag = {prefix}\"Form1.frx\":0000\r\n"
            + $"      ToolTipText = {prefix}\"Form1.frx\":0000\r\n",
            "FlatScrollBar1.Tag = \"x\"\nDebug.Print FlatScrollBar1.Tag\n"
            + "FlatScrollBar1.ToolTipText = \"tip\"\nDebug.Print FlatScrollBar1.ToolTipText", record));

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("x", "tip");
        window.IsVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_carried_FlatScrollBar_reads_quoted_values_as_written()
    {
        using var output = new RunOutput();
        output.Start(CarriedFlatScrollBar("      Tag = \"Form1.frx\"\r\n      ToolTipText = \"A plain tip\"\r\n",
            "Debug.Print FlatScrollBar1.Tag\nDebug.Print FlatScrollBar1.ToolTipText"));

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("Form1.frx", "A plain tip");
    }

    private static async Task WaitForTipOrFault(Control control, RunOutput output)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!ToolTip.GetIsOpen(control) && output.Errors.Count == 0 && deadline.Elapsed < TimeSpan.FromSeconds(2))
            await Task.Delay(10, TestContext.Current.CancellationToken);
    }

    // Load snapshots live values for a Label, but takes a Line's and a menu's Tag from the design instance.
    [AvaloniaTheory]
    [InlineData("Label", false, true)]
    [InlineData("Label", true, false)]
    [InlineData("Line", false, true)]
    [InlineData("Line", true, true)]
    [InlineData("Menu", false, true)]
    [InlineData("Menu", true, true)]
    public void A_loaded_element_uses_the_mark_from_the_source_of_its_Tag(string type, bool assign, bool refuses)
    {
        const string marker = "";
        var assignment = assign ? "Ctl1(0).Tag = \"x\"\n" : "";
        using var output = new RunOutput();
        output.Start(WithUnreadableProperty(type, "Tag", marker,
            load: assignment + "Load Ctl1(1)\nDebug.Print \"loaded\"\nDebug.Print Ctl1(1).Tag",
            otherProperties: "      Index = 0\r\n" + (type == "Menu" ? "      Caption = \"File\"\r\n" : "")));

        if (refuses)
        {
            output.Printed.Should().Equal("loaded");
            output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
                .Which.Message.Should().Be(Refusal("Tag", Unsupported));
        }
        else
        {
            output.Errors.Should().BeEmpty();
            output.Printed.Should().Equal("loaded", "x");
        }
    }

    // VB6 SP6 native and p-code measurements are in "A form's own saved Tag" (oracle PR #7561).
    private const string PrintFormTag = "Debug.Print TypeName(Me.Tag) & \"=[\" & Me.Tag & \"]\"";

    [AvaloniaTheory]
    [InlineData("   Tag = \"saved\"\n", "String=[saved]")]
    [InlineData("", "String=[]")]
    public void The_forms_Tag_reads_as_a_string_in_Form_Load_and_after_Load(string properties, string expected)
    {
        var project = Project(Form("Form1", properties, $"Private Sub Form_Load()\n{PrintFormTag}\nEnd Sub"));
        using var output = new RunOutput();
        ReadTagFromSubMain(output, project, "Form1");

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal(expected, expected);
    }

    [AvaloniaFact]
    public void An_assignment_in_Form_Load_replaces_the_forms_saved_Tag()
    {
        using var output = new RunOutput();
        output.Start(Project(Form("Form1", "   Tag = \"saved\"\n", $"""
            Private Sub Form_Load()
                {PrintFormTag}
                Me.Tag = "new"
                {PrintFormTag}
            End Sub
            """)));

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("String=[saved]", "String=[new]");
    }

    [AvaloniaFact]
    public void An_MDI_child_reads_its_saved_Tag_in_Form_Load_and_after_Load()
    {
        var project = Project(Form("MDIForm1", "", type: "VB.MDIForm"),
            Form("Form1", "   MDIChild = -1\n   Tag = \"child\"\n", $"Private Sub Form_Load()\n{PrintFormTag}\nEnd Sub"));
        using var output = new RunOutput();
        ReadTagFromSubMain(output, project, "Form1");

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("String=[child]", "String=[child]");
    }

    [AvaloniaFact]
    public void An_MDIForm_reads_its_saved_Tag_in_MDIForm_Load_and_after_Load()
    {
        var project = Project(Form("MDIForm1", "   Tag = \"parent\"\n",
            $"Private Sub MDIForm_Load()\n{PrintFormTag}\nEnd Sub", "VB.MDIForm"));
        using var output = new RunOutput();
        ReadTagFromSubMain(output, project, "MDIForm1");

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("String=[parent]", "String=[parent]");
    }

    private static void ReadTagFromSubMain(RunOutput output, ProjectDefinition project, string formName)
    {
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Sub Main()
                Load {formName}
                Debug.Print TypeName({formName}.Tag) & "=[" & {formName}.Tag & "]"
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        project.StartsAtSubMain = true;
        output.Start(project);
    }

    [AvaloniaFact]
    public async Task A_hosted_form_reads_its_saved_Tag_in_Form_Load()
    {
        var window = new ContentControl();
        var closed = new TaskCompletionSource();
        var hosted = Substitute.For<IHostedForm>();
        hosted.Window.Returns(window);
        hosted.When(h => h.SetContent(Arg.Any<object>())).Do(call => window.Content = call.Arg<object>());
        hosted.Show(true).Returns(closed.Task);
        hosted.When(h => h.Close()).Do(_ => closed.TrySetResult());
        var host = Substitute.For<IProgramHost>();
        host.CreateForm(Arg.Any<HostedFormRequest>()).Returns(hosted);
        using var engine = new InterpreterRunEngine(new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(),
            rdcoreWin64OnlySetOnWindows: () => false, singleView: () => true));
        using var output = new RunOutput();
        // Prepare sets the process-wide default form icon; put it back so later tests see what they would have.
        var previousIcon = VBLoader.DefaultFormIcon;
        try
        {
            var start = engine.Prepare(Project(Form("Form1", "   Tag = \"saved\"\n", $"Private Sub Form_Load()\n{PrintFormTag}\nEnd Sub")));
            start.Failure.Should().BeNull();
            var run = start.Run!;
            try
            {
                Pump();
                host.Received(1).CreateForm(Arg.Any<HostedFormRequest>());
                output.Errors.Should().BeEmpty();
                output.Printed.Should().Equal("String=[saved]");
            }
            finally
            {
                run.End();
                Pump();
                (await run.RunToEndAsync().WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken))
                    .Should().BeNull();
            }
        }
        finally
        {
            VBLoader.DefaultFormIcon = previousIcon;
        }
    }

    [AvaloniaFact]
    public void A_read_in_Form_Load_refuses_the_forms_unreadable_Tag()
    {
        var source = Form("Form1", "   Tag = $\"Form1.frx\":0000\n",
            "Private Sub Form_Load()\nDebug.Print \"started\"\nDebug.Print Me.Tag\nEnd Sub");
        using var output = new RunOutput();
        output.Start(ReadWithCompanion(source, "01000000E9"));

        output.Printed.Should().Equal("started");
        output.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be($"HexIDE can't read Form1's Tag from the form's .frx file: {OutsideAscii}.");
    }

    [AvaloniaFact]
    public async Task A_slider_drag_tip_is_independent_of_the_unreadable_hover_tip()
    {
        using var output = new RunOutput();
        var window = output.Start(WithUnreadableProperty("MSComctlLib.Slider", "ToolTipText",
            load: "Ctl1.Text = \"drag tip\""));
        var slider = (VBSlider)Named(window);
        var thumb = slider.TranslatePoint(new Point(10, slider.Bounds.Height / 2), window)!.Value;

        window.MouseDown(thumb, Avalonia.Input.MouseButton.Left);
        ToolTip.GetIsOpen(slider).Should().BeTrue();
        ToolTip.GetTip(slider).Should().Be("drag tip");
        output.Errors.Should().BeEmpty();
        window.MouseUp(thumb, Avalonia.Input.MouseButton.Left);
        ToolTip.GetIsOpen(slider).Should().BeFalse();

        window.MouseMove(new Point(window.Bounds.Width / 2, window.Bounds.Height / 2));
        ToolTip.SetShowDelay(slider, 0);
        window.MouseMove(thumb);
        await WaitForTipOrFault(slider, output);
        ToolTip.GetIsOpen(slider).Should().BeFalse();
        output.Errors.Should().ContainSingle().Which.Message.Should().Be(Refusal("ToolTipText", OutsideAscii));
    }

    [AvaloniaFact]
    public void Locals_lists_the_unreadable_property_as_an_error()
    {
        using var output = new RunOutput();
        var window = output.Start(WithUnreadableProperty("Label", "Tag"));

        var row = AvaloniaInteroperability.ReadProperties(Named(window)).Single(row => row.Name == "Tag");
        row.Error.Should().Be(Refusal("Tag", OutsideAscii));
        row.Value.Should().Be(default(Vb6Value));
        output.Errors.Should().BeEmpty();
        window.IsVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public void An_unmarked_unset_Tag_still_reads_as_an_empty_string()
    {
        using var output = new RunOutput();
        output.Start(Project(Form("Form1", Command1,
            "Private Sub Form_Load()\nDebug.Print \"[\" & Command1.Tag & \"]\"\nEnd Sub")));

        output.Errors.Should().BeEmpty();
        output.Printed.Should().Equal("[]");
    }

    [AvaloniaFact]
    public void The_designer_instantiates_a_control_with_an_unreadable_tip_without_a_tip()
    {
        var form = WithUnreadableProperty("CommandButton", "ToolTipText").StartupForm!;
        var component = form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1");

        ToolTip.GetTip(((ComponentBaseClass)component.BaseClass).InstantiateForDesigner(component)).Should().BeNull();
    }

    // Oracle PRs #6699 and #6747 measured the VB6 designer saves. This checks the HexIDE runtime.
    [AvaloniaTheory]
    [InlineData("CommandButton", "ToolTipText")]
    [InlineData("ComboBox", "Text")]
    public void A_made_program_runs_with_text_from_a_companion_property(string type, string property)
    {
        var project = ProjectWithCompanion(type, $"      {property} = $\"Form1.frx\":0000\r\n", "0600000061620D0A6364");
        using var cancel = new CancellationTokenSource();
        try
        {
            var run = VBLoader.RunMadeProgram(project, cancel.Token, out var window);
            Pump();

            run.IsFaulted.Should().BeFalse();
            var control = window!.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == "Ctl1");
            var value = control is VBComboBox combo ? combo.Text : ToolTip.GetTip(control);
            value.Should().Be("ab\r\ncd");
        }
        finally
        {
            cancel.Cancel();
            Pump();
        }
    }

    [AvaloniaFact]
    public void Every_control_a_block_holds_is_named_even_one_HexIDE_models()
    {
        // Text2 is a TextBox, which HexIDE creates anywhere else. Inside a control it cannot create, nothing is read.
        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", Data1 + Container1)).StartupForm!, CancellationToken.None, out _);

        act.Should().Throw<NotImplementedException>().WithMessage(
            "HexIDE cannot create Data1 (VB.Data).\n"
          + "HexIDE cannot create Container1 (ThirdParty.Container).\n"
          + "HexIDE cannot create Text2, inside Container1 (ThirdParty.Container).");
    }

    [AvaloniaFact]
    public void A_control_array_is_named_once()
    {
        var element = (int index) => Data1.Replace("      Caption", $"      Index           =   {index}\r\n      Caption");

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", element(0) + element(1))).StartupForm!, CancellationToken.None, out _);

        act.Should().Throw<NotImplementedException>().WithMessage("HexIDE cannot create Data1 (VB.Data).");
    }

    // An in-box control HexIDE doesn't model yet names the issue that will (#1082), under either library's name, and
    // wherever it is.
    [AvaloniaFact]
    public void An_in_box_control_names_the_issue_that_tracks_it()
    {
        var listView = Data1.Replace("VB.Data Data1", "ComctlLib.ListView ListView1").Replace("      Caption         =   \"Data1\"\r\n", "");
        var treeView = Data1.Replace("VB.Data Data1", "ComctlLib.TreeView TreeView1").Replace("      Caption         =   \"Data1\"\r\n", "");
        var tab = Container1.Replace("VB.TextBox Text2", "MSComctlLib.Slider Slider1");

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", listView + treeView + tab)).StartupForm!, CancellationToken.None, out _);

        act.Should().Throw<NotImplementedException>().WithMessage(
            "HexIDE cannot create ListView1 (ComctlLib.ListView), which isn't implemented yet (#1085).\n"
          + "HexIDE cannot create TreeView1 (ComctlLib.TreeView), which isn't implemented yet (#1086).\n"
          + "HexIDE cannot create Container1 (ThirdParty.Container).\n"
          + "HexIDE cannot create Slider1, inside Container1 (ThirdParty.Container), which isn't implemented yet (#1091).");
    }

    // SHDocVwCtl.WebBrowser is the type VB6 saved (serialization--file-format-fidelity.md, #160).
    private const string WebBrowser =
        "   Begin SHDocVwCtl.WebBrowser brwWebBrowser\r\n"
      + "      Height = 375\r\n"
      + "      Width = 1215\r\n"
      + "   End\r\n";

    private const string UnknownControl =
        "   Begin ThirdParty.Widget Widget1\r\n"
      + "      Height = 375\r\n"
      + "      Width = 1215\r\n"
      + "   End\r\n";

    // The WebBrowser is planned under #6995, which superseded its exclusion in #1081.
    [AvaloniaTheory]
    [InlineData("SHDocVwCtl.WebBrowser")]
    [InlineData("shdocvwctl.webbrowser")]
    public void A_WebBrowser_refusal_names_the_issue_that_tracks_it(string typeName)
    {
        var browser = WebBrowser.Replace("SHDocVwCtl.WebBrowser", typeName);

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", browser)).StartupForm!, CancellationToken.None, out _);

        var thrown = act.Should().Throw<NotImplementedException>().Which;
        thrown.Message.Should().Be(
            $"HexIDE cannot create brwWebBrowser ({typeName}), which isn't implemented yet (#6995).");
        thrown.Should().BeOfType<NotImplementedException>();
    }

    [AvaloniaFact]
    public void Two_WebBrowsers_each_name_the_issue_that_tracks_them()
    {
        var second = WebBrowser.Replace("brwWebBrowser", "brwOther");

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", WebBrowser + second)).StartupForm!, CancellationToken.None, out _);

        var thrown = act.Should().Throw<NotImplementedException>().Which;
        thrown.Message.ReplaceLineEndings("\n").Should().Be(
            "HexIDE cannot create brwWebBrowser (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).\n"
          + "HexIDE cannot create brwOther (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).");
        thrown.Should().BeOfType<NotImplementedException>();
    }

    [AvaloniaFact]
    public void A_nested_WebBrowser_refusal_also_names_its_container()
    {
        var container = Container1.Replace("VB.TextBox Text2", "SHDocVwCtl.WebBrowser brwWebBrowser");

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", container)).StartupForm!, CancellationToken.None, out _);

        var thrown = act.Should().Throw<NotImplementedException>().Which;
        thrown.Message.ReplaceLineEndings("\n").Should().Be(
            "HexIDE cannot create Container1 (ThirdParty.Container).\n"
          + "HexIDE cannot create brwWebBrowser, inside Container1 (ThirdParty.Container), which isn't implemented yet (#6995).");
        thrown.Should().BeOfType<NotImplementedException>();
    }

    [AvaloniaFact]
    public void A_form_with_a_WebBrowser_and_an_unknown_control_reports_both()
    {
        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", WebBrowser + UnknownControl)).StartupForm!, CancellationToken.None, out _);

        var thrown = act.Should().Throw<NotImplementedException>().Which;
        thrown.Message.ReplaceLineEndings("\n").Should().Be(
            "HexIDE cannot create brwWebBrowser (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).\n"
          + "HexIDE cannot create Widget1 (ThirdParty.Widget).");
        thrown.Should().BeOfType<NotImplementedException>();
    }

    // The run engine picks the frame: "doesn't run" for a refusal that is all exclusions, "doesn't implement yet" otherwise (#7025).
    [AvaloniaTheory]
    [InlineData(false, "Not implemented yet: HexIDE cannot create brwWebBrowser (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).")]
    [InlineData(true, "Not implemented yet: HexIDE cannot create brwWebBrowser (SHDocVwCtl.WebBrowser), which isn't implemented yet (#6995).\n"
        + "HexIDE cannot create Widget1 (ThirdParty.Widget).")]
    public void The_run_engine_frames_a_WebBrowser_refusal_as_not_implemented_yet(bool withUnknownControl, string expected)
    {
        var host = Substitute.For<IProgramHost>();
        host.NotImplementedYet.Returns("Not implemented yet: {0}");
        host.NotRunByDesign.Returns("Not run: {0}");
        host.StartupFormFailedToLoad("Form1", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        using var engine = new InterpreterRunEngine(new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(),
            () => false, () => false));

        var failure = engine.Prepare(Project(Form("Form1", withUnknownControl ? WebBrowser + UnknownControl : WebBrowser))).Failure;

        failure.Should().NotBeNull();
        failure!.Text.ReplaceLineEndings("\n").Should().Be(expected);
        _ = host.DidNotReceive().NotRunByDesign;
    }

    [AvaloniaFact]
    public void An_unknown_control_uses_the_generic_refusal()
    {
        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", UnknownControl)).StartupForm!, CancellationToken.None, out _);

        act.Should().Throw<NotImplementedException>().Which.Message.Should().Be("HexIDE cannot create Widget1 (ThirdParty.Widget).");
    }

    // An unsupported container still prevents the runtime from creating its children (#164).
    [AvaloniaTheory]
    [InlineData("File")]
    [InlineData("Drive")]
    [InlineData("Dir")]
    public void A_filesystem_list_box_inside_an_uncreatable_block_names_its_parent(string name)
    {
        var container = Container1.Replace("VB.TextBox Text2", $"VB.{name}ListBox {name}1");

        Action act = () => _ = VBLoader.RunForm(Project(Form("Form1", container)).StartupForm!, CancellationToken.None, out _);

        act.Should().Throw<NotImplementedException>().WithMessage(
            "HexIDE cannot create Container1 (ThirdParty.Container).\n"
          + $"HexIDE cannot create {name}1, inside Container1 (ThirdParty.Container).");
    }

    [AvaloniaFact]
    public void Another_form_holding_one_stops_the_run_when_it_loads_and_On_Error_cannot_trap_it()
    {
        var project = Project(
            Form("Form1", Command1,
                "Private Sub Command1_Click()\r\n    On Error Resume Next\r\n    Load Form2\r\n    Debug.Print \"after \" & Err.Number\r\nEnd Sub\r\n"),
            Form("Form2", Data1));
        var printed = new List<string>();
        var faults = new List<Exception>();
        Action<string> print = printed.Add;
        void OnFaulted(VBWindowContext _, Exception e) => faults.Add(e);
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window);
            Pump();

            window.ExecuteSub("Command1_Click");
            Pump();

            faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
                .Which.Message.Should().Be("HexIDE cannot create Data1 (VB.Data).");
            printed.Should().NotContain(p => p.StartsWith("after"));
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= OnFaulted;
        }
    }

    [AvaloniaFact]
    public void The_designer_still_draws_the_form()
    {
        // Only running it is refused. The designer shows what the form holds, and #157 is what it shows for the control.
        var act = () => VBLoader.SpawnComponentsForDesigner(Project(Form("Form1", Data1 + Command1)).StartupForm!);

        act.Should().NotThrow();
    }
}
