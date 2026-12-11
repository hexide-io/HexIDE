using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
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

    private static string Form(string name, string controls, string code = "") =>
        ("VERSION 5.00\r\n"
       + $"Begin VB.Form {name} \r\n"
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

    private static ProjectDefinition ProjectWithCompanion(string type, string properties, string record)
    {
        var source = Form("Form1", $"   Begin VB.{type} Ctl1\r\n" + properties
            + "      Height = 375\r\n      Width = 1215\r\n   End\r\n");
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var blobs = FrxDeserializer.Read(Convert.FromHexString(record), source);
        project.AddForm(new FormDeserializer().Deserialize(project, source, NullSink.Instance, blobs)!);
        return project;
    }

    // The unreadable property cases in #6731. These are HexIDE load refusals.
    [AvaloniaTheory]
    [InlineData("TextBox", "Text", "$", "040000006162E963")]
    [InlineData("TextBox", "Text", "$", "03000000610062")] // #6750
    [InlineData("Label", "Caption", "", "0661620D0A6364")]
    [InlineData("Label", "Tag", "", "0661620D0A6364")]
    public void A_made_program_refuses_an_unreadable_companion_property(
        string type, string property, string marker, string record)
    {
        var project = ProjectWithCompanion(type, $"      {property} = {marker}\"Form1.frx\":0000\r\n", record);
        using var cancel = new CancellationTokenSource();
        try
        {
            Action start = () => _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);

            start.Should().Throw<NotImplementedException>()
                .WithMessage($"HexIDE can't read Ctl1's {property} from the form's .frx file (#6731).");
        }
        finally
        {
            cancel.Cancel();
            Pump();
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

    // An MDI child can't run whatever its size (#5313), so its refusal stays #5313's. The reader still records the reason.
    [AvaloniaFact]
    public void A_made_program_refuses_an_mdi_child_with_an_unknown_client_size_as_an_mdi_child()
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

    // The two carried Label rows in #6731, and a Dropdown List, which ignores saved Text (VB6 oracle #926).
    [AvaloniaTheory]
    [InlineData("Label", "Caption", "", "01000000E9")]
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
