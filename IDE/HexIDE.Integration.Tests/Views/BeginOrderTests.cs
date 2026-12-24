using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The order the designer draws a form's controls in and writes their blocks in, against what VB6's designer does (#1481).
/// </summary>
/// <remarks>
/// <para>
/// Measured in VB6's IDE (docs/vb6-fidelity-oracle/where-vb6s-designer-puts-a-controls-block.md, "Where VB6's designer puts a control's block"): the first block in
/// a container is the control drawn on top, in the designer and at run time. Each container's blocks run windowed
/// controls first, then windowless ones (Label, Shape, Line, Image), which are drawn under every windowed control. A new
/// or pasted control goes first in its plane's run, and Bring to Front and Send to Back move a block to the start or the
/// end of its plane's run, with what it holds. TabIndex is not touched.
/// The paste measurements in #1481 cover intrinsic controls. ActiveX paste order was measured for #6515.
/// </para>
/// <para>
/// HexIDE drew the last block on top and wrote a new control's block last, so a control added in HexIDE was the bottom
/// one when VB6 opened the file, and Bring to Front and Send to Back each saved the opposite of what they showed.
/// </para>
/// <para>
/// A form is written here as a spec, its blocks in file order with a container's contents in brackets. Each expected
/// spec below is the order VB6 wrote for the same steps, with HexIDE's names where they differ from VB6's (#540).
/// </para>
/// </remarks>
public class BeginOrderTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private sealed record Node(string Name, List<Node> Children);

    private static List<Node> Parse(string spec)
    {
        var at = 0;
        List<Node> Siblings()
        {
            var nodes = new List<Node>();
            while (at < spec.Length && spec[at] != ')')
            {
                var start = at;
                while (at < spec.Length && spec[at] is not ('(' or ')' or ','))
                    at++;
                var node = new Node(spec[start..at], []);
                if (at < spec.Length && spec[at] == '(')
                {
                    at++;
                    node.Children.AddRange(Siblings());
                    at++;
                }
                nodes.Add(node);
                if (at < spec.Length && spec[at] == ',')
                    at++;
            }
            return nodes;
        }
        return Siblings();
    }

    private static string Spec(IEnumerable<Node> nodes) =>
        string.Join(",", nodes.Select(n => n.Children.Count == 0 ? n.Name : $"{n.Name}({Spec(n.Children)})"));

    private static readonly (string Prefix, string VbType)[] Classes =
    [
        ("Picture", "VB.PictureBox"), ("Frame", "VB.Frame"), ("Command", "VB.CommandButton"), ("Label", "VB.Label"),
        ("ImageList", "MSComctlLib.ImageList"),
        ("Shape", "VB.Shape"), ("Image", "VB.Image"), ("Line", "VB.Line"), ("Timer", "VB.Timer"), ("mnu", "VB.Menu"),
        ("Text", "VB.TextBox"), ("RichTextBox", "RichTextLib.RichTextBox"), ("ProgressBar", "MSComctlLib.ProgressBar"),
        ("CommonDialog", "MSComDlg.CommonDialog"), ("UserControl", "Project1.UserControl1"), ("OLE", "VB.OLE"),
        // Carried classes (#1498), using an unregistered ImageList stand-in since #1083 models MSComctlLib.ImageList.
        ("tb", "MSComctlLib.Toolbar"), ("brw", "SHDocVwCtl.WebBrowser"), ("iml", "NoSuchLib.ImageList"),
    ];

    // Every control at its own place, so a copy can be told from its source's sibling by where it is.
    // vb6Indexes writes TabIndexes as VB6 saves them, 0 to N-1 and none on a Shape or Image, so a load leaves them
    // alone (#4843); otherwise each control's TabIndex is its 1-based place among all the nodes.
    private static string Frm(string spec, bool vb6Indexes = false, RuntimeLibrary? library = null)
    {
        var text = new StringBuilder("VERSION 5.00\r\n");
        if (library is not null)
            text.Append(library.FormLine).Append("\r\n");
        text.Append("Begin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" +
            "   ClientHeight    =   4500\r\n   ClientWidth     =   6000\r\n");
        var n = 0;
        var tabIndex = 0;
        void Write(IEnumerable<Node> nodes, string indent)
        {
            foreach (var node in nodes)
            {
                n++;
                var vbType = Classes.First(c => node.Name.StartsWith(c.Prefix, System.StringComparison.Ordinal)).VbType;
                text.Append($"{indent}Begin {vbType} {node.Name} \r\n");
                var p = indent + "   ";
                switch (vbType)
                {
                    case "VB.Menu":
                        text.Append($"{p}Caption         =   \"{node.Name}\"\r\n");
                        break;
                    case "VB.Line":
                        text.Append($"{p}X1              =   {120 * n}\r\n{p}X2              =   {120 * n + 600}\r\n");
                        text.Append($"{p}Y1              =   {120 * n}\r\n{p}Y2              =   {120 * n}\r\n");
                        break;
                    case "VB.Timer":
                    case "MSComctlLib.ImageList":
                    case "MSComDlg.CommonDialog":
                        text.Append($"{p}Left            =   {120 * n}\r\n{p}Top             =   {120 * n}\r\n");
                        if (vbType == "MSComctlLib.ImageList")
                        {
                            text.Append($"{p}_ExtentX        =   1005\r\n{p}_ExtentY        =   1005\r\n");
                            text.Append($"{p}BackColor       =   -2147483643\r\n{p}MaskColor       =   12632256\r\n");
                            text.Append($"{p}_Version        =   393216\r\n");
                        }
                        else if (vbType == "MSComDlg.CommonDialog")
                        {
                            text.Append($"{p}_ExtentX        =   847\r\n{p}_ExtentY        =   847\r\n");
                            text.Append($"{p}_Version        =   393216\r\n");
                        }
                        break;
                    default:
                        if (vbType is not ("VB.PictureBox" or "VB.OLE"))
                            text.Append($"{p}Caption         =   \"{node.Name}\"\r\n");
                        text.Append($"{p}Height          =   495\r\n{p}Left            =   {120 * n}\r\n");
                        if (!vb6Indexes)
                            text.Append($"{p}TabIndex        =   {n}\r\n");
                        else if (vbType is not ("VB.Shape" or "VB.Image"))
                            text.Append($"{p}TabIndex        =   {tabIndex++}\r\n");
                        text.Append($"{p}Top             =   {60 * n}\r\n{p}Width           =   1215\r\n");
                        break;
                }
                Write(node.Children, p);
                text.Append($"{indent}End\r\n");
            }
        }
        Write(Parse(spec), "   ");
        return text.Append("End\r\nAttribute VB_Name = \"Form1\"\r\n").ToString();
    }

    private static (FormEditViewModel Vm, FormDefinition Form) Open(string spec, IWindowManager? windows = null,
        RuntimeLibrary? library = null, ProjectDefinition? project = null)
    {
        project ??= new ProjectDefinition(VBProjectType.EXE, "P");
        if (library is not null)
            project.AddObjectLine(library.ProjectLine);
        var form = new FormDeserializer().Deserialize(project, Frm(spec, library: library), new NullSink(),
            extraComponents: ProjectLoader.BuildUserControlRegistry(project))!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!,
            windows!, Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        return (vm, form);
    }

    // The blocks as the saved .frm holds them, as a spec.
    private static string Saved(FormEditViewModel vm, FormDefinition form)
    {
        vm.CommitLayout();
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        var root = new Node("", []);
        var open = new Stack<(int Indent, Node Node)>();
        foreach (var line in text.Split("\r\n"))
        {
            var match = Regex.Match(line, @"^( *)Begin \S+ (\S+)");
            if (!match.Success)
                continue;
            var node = new Node(match.Groups[2].Value, []);
            while (open.Count > 0 && open.Peek().Indent >= match.Groups[1].Length)
                open.Pop();
            (open.Count > 0 ? open.Peek().Node.Children : root.Children).Add(node);
            open.Push((match.Groups[1].Length, node));
        }
        return Spec(root.Children.Single().Children);
    }

    // The order the canvas draws in, the last on top.
    private static string Drawn(FormEditViewModel vm) => string.Join(",", vm.Components.Select(c => c.Name));

    private static ComponentInstanceViewModel Find(FormEditViewModel vm, string name) =>
        vm.AllComponents.Single(c => c.Name == name);

    private static int TabIndexOf(FormEditViewModel vm, string name) =>
        Find(vm, name).Instance.GetPropertyOrDefault(VBProperties.TabIndexProperty);

    private static string Add(FormEditViewModel vm, ComponentBaseClass type)
    {
        vm.SpawnControlAt(type, new Rect(20, 20, 50, 30));
        return vm.SelectedComponent!.Name;
    }

    private static List<ComponentInstanceViewModel> CopyAndPaste(FormEditViewModel vm, string name)
    {
        var before = vm.AllComponents.ToList();
        var source = Find(vm, name);
        vm.SelectedComponent = source;
        vm.SetSelectedComponents([source]);
        vm.CopySelectedControls();
        vm.PasteControls();
        return vm.AllComponents.Except(before).ToList();
    }

    // ── load and save ───────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_canvas_draws_the_first_block_in_each_container_on_top_and_a_container_under_what_it_holds()
    {
        var (vm, _) = Open("Picture1,Picture2,Frame1(Picture3,Picture4)");

        Drawn(vm).Should().Be("Frame1,Picture4,Picture3,Picture2,Picture1",
            "VB6 draws Picture1 over Picture2 and Picture3 over Picture4, and Frame1 under both of its own");
    }

    [AvaloniaTheory]
    [InlineData("Picture1,Picture2,Frame1(Picture3,Picture4)")]
    [InlineData("Frame2(Picture6,Picture5,Command3),Command1,Picture2,Picture1,Frame1(Command2,Picture4,Picture3),Label2,Label1")]
    [InlineData("Command1,Label1,mnuFile(mnuOpen,mnuExit),mnuHelp")]
    [InlineData("tbToolBar,brwWebBrowser,Timer1,Picture1(Label1),imlIcons")]
    [InlineData("Picture1(tbToolBar,Command1,imlIcons),Label1,imlOther")]
    [InlineData("Command1,imlIcons,mnuFile(mnuOpen),tbToolBar,mnuHelp")]
    // #6536 did not measure carried siblings. Keep the original slots so a flush leaves this form clean.
    [InlineData("Command1,Label1,Timer1,tbToolBar")]
    // An OLE container among the windowless controls, where VB6's files have it (#7943).
    [InlineData("Command1,Label1,OLE1")]
    [InlineData("Command1,OLE1,Label1")]
    [InlineData("Picture1(Command1,Label1,OLE1,Shape1),Image1,OLE2,Line1")]
    public void A_loaded_form_is_saved_in_the_order_it_was_read(string spec)
    {
        var (vm, form) = Open(spec);

        vm.HasComponentsNotInModel.Should().BeFalse("nothing has changed, so the form is not dirty");
        Saved(vm, form).Should().Be(spec);
    }

    // Save measurements: #1517, oracle PR #4518. Label-to-Label drawing keeps the existing rule.
    [AvaloniaTheory]
    [InlineData("LabelFirst,Command1,Command2,Frame1(Label2,Command3)", "LabelFirst,Frame1,Label2,Command3,Command2,Command1")]
    [InlineData("LabelA,Command1,LabelB,Command2,Shape1", "Shape1,LabelB,LabelA,Command2,Command1")]
    [InlineData("Line1,Image1,Command1", "Image1,Line1,Command1")]
    // #6536, oracle PR #6548, i1–i3. Click where the Timer icon and button overlap.
    [InlineData("Timer1,Command1", "Command1,Timer1", "Timer1")]
    [InlineData("Command1,Timer1", "Timer1,Command1", "Command1")]
    [InlineData("LabelA,Timer1,Command1", "LabelA,Command1,Timer1", "Timer1")]
    // #7943, measured in VB6's designer: the button over both, and of the other two the first in the file on top.
    [InlineData("Label1,OLE1,Command1", "OLE1,Label1,Command1")]
    [InlineData("OLE1,Label1,Command1", "Label1,OLE1,Command1")]
    [InlineData("Command1,Label1,OLE1", "OLE1,Label1,Command1")]
    public void Hand_ordered_controls_draw_in_separate_planes(string spec, string drawn, string? selectedAtTimer = null)
    {
        using var vm = Open(spec).Vm;

        if (selectedAtTimer is not null)
        {
            var view = new FormEditView { DataContext = vm };
            var window = new Window { Width = 800, Height = 600, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();

                var controls = view.FindControl<ControlsContainer>("ControlsContainer")!;
                var timer = (ControlItem)controls.ContainerFromIndex(controls.Items.IndexOf(Find(vm, "Timer1")))!;
                var point = timer.TranslatePoint(new Rect(timer.Bounds.Size).Center, window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                vm.SelectedComponent?.Name.Should().Be(selectedAtTimer);
            }
            finally { window.Close(); }
        }

        Drawn(vm).Should().Be(drawn);
    }

    [AvaloniaTheory]
    [InlineData("LabelFirst,Command1,Command2,Frame1(Label2,Command3)", "Command1,Command2,Frame1(Command3,Label2),LabelFirst")]
    [InlineData("LabelA,Command1,LabelB,Command2,Shape1", "Command1,Command2,LabelA,LabelB,Shape1")]
    [InlineData("Command1,Command2,Frame1(Command3,Label2),LabelFirst", "Command1,Command2,Frame1(Command3,Label2),LabelFirst",
        null, "LabelFirst,Frame1,Label2,Command3,Command2,Command1")]
    // #6536, oracle PR #6538, o1–o3, with the pasted Command3 set aside.
    [InlineData("Command1,Label1,Timer1,Command2", "Command1,Timer1,Command2,Label1")]
    [InlineData("Command1,Label1,ImageList1,Command2", "Command1,ImageList1,Command2,Label1", nameof(ControlLibraries.MSComctlLib))]
    [InlineData("Command1,Label1,CommonDialog1,Command2", "Command1,CommonDialog1,Command2,Label1", nameof(ControlLibraries.MSComDlg))]
    // #7943, as VB6 saved the same three orders.
    [InlineData("Label1,OLE1,Command1", "Command1,Label1,OLE1")]
    [InlineData("OLE1,Label1,Command1", "Command1,OLE1,Label1")]
    [InlineData("Command1,Label1,OLE1", "Command1,Label1,OLE1")]
    // Reasoned from o1: the Timer goes before Lines because Lines share the Label's windowless plane.
    [InlineData("Command1,Line1,Line2,Timer1", "Command1,Timer1,Line1,Line2", null, "Line2,Line1,Timer1,Command1")]
    public async Task Hand_ordered_forms_stay_clean_until_a_code_edit_and_save_in_VB6_order(
        string spec, string saved, string? libraryName = null, string? drawn = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), "hexide-begin-order-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "Form1.frm");
            var source = Frm(spec, vb6Indexes: true).Replace("   ClientWidth     =   6000\r\n",
                "   ClientWidth     =   6000\r\n   ScaleHeight     =   4500\r\n   ScaleWidth      =   6000\r\n");
            var library = libraryName is null ? null : ControlLibraries.All.Single(l => l.Name == libraryName);
            if (library is not null)
                source = source.Replace("VERSION 5.00\r\n", $"VERSION 5.00\r\n{library.FormLine}\r\n");
            File.WriteAllText(path, source);
            var original = File.ReadAllBytes(path);
            var projectPath = Path.Combine(dir, "P.vbp");
            var projectSource = "Type=Exe\r\nForm=Form1.frm\r\nName=\"P\"\r\n";
            if (library is not null)
                projectSource += library.ProjectLine + "\r\n";
            File.WriteAllText(projectPath, projectSource);
            await using var owned = new RealComposition();
            var composition = owned.Composition;
            await composition.ProjectService.OpenProject(projectPath);
            var form = composition.ProjectManager.LoadedProjects.Single().Forms.Single();
            using var vm = new FormEditViewModel(null!, composition.EventBus, composition.ProjectService,
                null!, null!, composition.SettingsService, composition.LocalizationService).Initialize(form);

            vm.HasComponentsNotInModel.Should().BeFalse();
            vm.IsModified.Should().BeFalse();
            if (drawn is not null)
                Drawn(vm).Should().Be(drawn);
            composition.EventBus.Publish(new ApplyAllUnsavedChangesEvent());
            composition.ProjectService.HasUnsavedChanges(form).Should().BeFalse();
            await composition.ProjectService.UnloadAllProjects();
            File.ReadAllBytes(path).Should().Equal(original, "closing an unedited form must not rewrite it");
            await composition.ProjectService.OpenProject(projectPath);
            form = composition.ProjectManager.LoadedProjects.Single().Forms.Single();
            vm.Initialize(form);

            form.UpdateCode(form.Code + "Private Sub Form_Load()\r\nEnd Sub\r\n");
            await composition.ProjectService.SaveForm(form, false, interactive: false);
            var written = File.ReadAllText(path);
            Saved(vm, form).Should().Be(saved);
            var begins = Regex.Matches(written, @"(?m)^ *Begin \S+ (\S+)")
                .Select(m => m.Groups[1].Value);
            begins.Should().Equal(new[] { "Form1" }.Concat(Parse(saved).SelectMany(Flatten)));
            static IEnumerable<string> Flatten(Node node) => new[] { node.Name }.Concat(node.Children.SelectMany(Flatten));
            PropertyLines(written).Should().BeEquivalentTo(PropertyLines(source),
                "each control retains every property line, including TabIndex");
            written.Should().Contain("Private Sub Form_Load()");
            await composition.ProjectService.UnloadAllProjects();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static Dictionary<string, List<string>> PropertyLines(string text)
    {
        var properties = new Dictionary<string, List<string>>();
        var blocks = new Stack<string>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var begin = Regex.Match(line, @"^ *Begin \S+ (\S+)");
            if (begin.Success)
            {
                blocks.Push(begin.Groups[1].Value);
                properties.Add(blocks.Peek(), []);
            }
            else if (line.Trim() == "End" && blocks.Count > 0)
                blocks.Pop();
            else if (blocks.Count > 0 && line.Contains(" = "))
                properties[blocks.Peek()].Add(line);
        }
        return properties;
    }

    // ── Bring to Front and Send to Back ──────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Bring_to_Front_writes_the_block_first_and_Send_to_Back_last_and_neither_moves_the_TabIndex()
    {
        var (vm, form) = Open("Picture1,Picture2,Frame1(Picture3,Picture4)");

        vm.BringToFront(Find(vm, "Picture2"));
        Saved(vm, form).Should().Be("Picture2,Picture1,Frame1(Picture3,Picture4)");

        vm.SendToBack(Find(vm, "Picture3"));
        Saved(vm, form).Should().Be("Picture2,Picture1,Frame1(Picture4,Picture3)");

        (TabIndexOf(vm, "Picture1"), TabIndexOf(vm, "Picture2"), TabIndexOf(vm, "Picture3")).Should().Be((1, 2, 4));
    }

    [AvaloniaFact]
    public void A_windowed_control_sent_to_back_stays_over_the_windowless_ones()
    {
        var (vm, form) = Open("Command1,Picture2,Frame1(Picture3),Label2,Label1");

        vm.SendToBack(Find(vm, "Command1"));

        Saved(vm, form).Should().Be("Picture2,Frame1(Picture3),Command1,Label2,Label1");
    }

    [AvaloniaFact]
    public void A_Label_moves_within_the_windowless_controls_and_never_over_a_windowed_one()
    {
        var (vm, form) = Open("Command1,Picture1,Label2,Label1");

        vm.SendToBack(Find(vm, "Label2"));
        Saved(vm, form).Should().Be("Command1,Picture1,Label1,Label2");

        vm.BringToFront(Find(vm, "Label2"));
        Saved(vm, form).Should().Be("Command1,Picture1,Label2,Label1");
        Drawn(vm).Should().Be("Label1,Label2,Picture1,Command1", "a Label is drawn under every windowed control");
    }

    [AvaloniaFact]
    public void A_container_brought_to_front_takes_what_it_holds_and_an_undo_puts_both_back()
    {
        var (vm, form) = Open("Picture1,Frame1(Picture3,Picture4)");

        vm.BringToFront(Find(vm, "Frame1"));

        Saved(vm, form).Should().Be("Frame1(Picture3,Picture4),Picture1");
        Drawn(vm).Should().Be("Picture1,Frame1,Picture4,Picture3", "the Frame is still drawn under its own contents");

        vm.UndoStack.Undo();

        Drawn(vm).Should().Be("Frame1,Picture4,Picture3,Picture1");
        Saved(vm, form).Should().Be("Picture1,Frame1(Picture3,Picture4)");
    }

    // ── a control added ──────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_control_added_is_written_first()
    {
        var (vm, form) = Open("Picture2,Picture1,Frame1(Picture4,Picture3)");

        var added = Add(vm, CommandButtonComponentClass.Instance);

        Saved(vm, form).Should().Be($"{added},Picture2,Picture1,Frame1(Picture4,Picture3)");
    }

    [AvaloniaFact]
    public void A_Label_added_is_written_first_among_the_windowless_controls_after_every_windowed_one()
    {
        var (vm, form) = Open("Command1,Picture1,Label1");

        var added = Add(vm, LabelComponentClass.Instance);

        Saved(vm, form).Should().Be($"Command1,Picture1,{added},Label1");
    }

    [AvaloniaFact]
    public void An_undone_and_redone_add_puts_the_control_back_where_it_was()
    {
        var (vm, form) = Open("Command1,Picture1,Label1");
        var added = Add(vm, LabelComponentClass.Instance);
        var drawn = Drawn(vm);

        vm.UndoStack.Undo();
        vm.UndoStack.Redo();

        Drawn(vm).Should().Be(drawn);
        Saved(vm, form).Should().Be($"Command1,Picture1,{added},Label1");
    }

    // ── a control pasted ─────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_pasted_control_is_written_first_and_a_pasted_Label_first_among_the_Labels()
    {
        var (vm, form) = Open("Command1,Picture1,Label1");

        var picture = CopyAndPaste(vm, "Picture1").Single().Name;
        var label = CopyAndPaste(vm, "Label1").Single().Name;

        Saved(vm, form).Should().Be($"{picture},Command1,Picture1,{label},Label1");
    }

    // VB6 SP6 save order measured for #6515 in https://github.com/hexide-io/HexIDE/pull/6519
    // and https://github.com/hexide-io/HexIDE/pull/6534.
    [AvaloniaTheory]
    [InlineData("Command1,RichTextBox1,Command2", "RichTextBox1", "RichTextLib", "Command1,RichTextBox1,Command2,RichTextBox2")]
    [InlineData("Command1,Label1,RichTextBox1,Command2", "RichTextBox1", "RichTextLib", "Command1,RichTextBox1,Command2,RichTextBox2,Label1")]
    [InlineData("ProgressBar1", "ProgressBar1", "MSComctlLib", "ProgressBar1,ProgressBar2")]
    [InlineData("Command1,CommonDialog1,Command2", "CommonDialog1", "MSComDlg", "Command1,CommonDialog1,Command2,CommonDialog2")]
    public void A_pasted_OCX_control_is_written_at_the_bottom_of_the_windowed_plane(
        string input, string source, string libraryName, string saved)
    {
        var library = ControlLibraries.All.Single(l => l.Name == libraryName);
        var (vm, form) = Open(input, library: library);

        CopyAndPaste(vm, source).Should().ContainSingle();

        Saved(vm, form).Should().Be(saved);
    }

    [AvaloniaFact]
    public void A_cut_OCX_control_is_pasted_at_the_bottom_of_the_windowed_plane()
    {
        var (vm, form) = Open("Command1,RichTextBox1,Command2", library: ControlLibraries.RichTextLib);
        vm.SelectedComponent = Find(vm, "RichTextBox1");

        vm.CutSelectedControls();
        vm.PasteControls();

        Saved(vm, form).Should().Be("Command1,Command2,RichTextBox1");
    }

    [AvaloniaFact]
    public void A_pasted_project_UserControl_is_written_at_the_bottom_of_the_windowed_plane()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var module = new ModuleDefinition(project, "UserControl1", ModuleKind.UserControl);
        module.UpdateFormPart(new FormDeserializer().Deserialize(project,
            "VERSION 5.00\r\nBegin VB.UserControl UserControl1\r\nEnd\r\n", new NullSink()));
        project.AddModule(module);
        var (vm, form) = Open("Command1,UserControl11,Command2", project: project);

        CopyAndPaste(vm, "UserControl11").Should().ContainSingle();

        Saved(vm, form).Should().Be("Command1,UserControl11,Command2,UserControl12");
    }

    [AvaloniaTheory]
    [InlineData("Command1", "Command1", "Command2,Command1")]
    [InlineData("Command1,Timer1,Command2", "Timer1", "Timer2,Command1,Timer1,Command2")]
    [InlineData("Command1,Text1,Command2", "Text1", "Text2,Command1,Text1,Command2")]
    [InlineData("Command1,Label1,Command2", "Label1", "Command1,Command2,Label2,Label1")]
    public void A_pasted_intrinsic_control_is_written_first_in_its_plane(string input, string source, string saved)
    {
        var (vm, form) = Open(input);

        CopyAndPaste(vm, source).Should().ContainSingle();

        Saved(vm, form).Should().Be(saved);
    }

    [AvaloniaTheory]
    [InlineData(true, "RichTextBox1,Command1,Command2")]
    [InlineData(false, "Command3,Command1,Command2")]
    public void A_control_drawn_from_the_toolbox_is_written_first(bool activeX, string saved)
    {
        var library = activeX ? ControlLibraries.RichTextLib : null;
        var (vm, form) = Open("Command1,Command2", library: library);
        ComponentBaseClass type = activeX ? RichTextBoxComponentClass.Instance : CommandButtonComponentClass.Instance;

        vm.SpawnControlAt(type, new Rect(20, 20, 50, 30), pressedAt: new Point(20, 20), library: library);

        Saved(vm, form).Should().Be(saved);
    }

    [AvaloniaFact]
    public void Redo_restores_a_pasted_OCX_control_at_the_bottom_of_the_windowed_plane()
    {
        var (vm, form) = Open("Command1,RichTextBox1,Command2", library: ControlLibraries.RichTextLib);
        CopyAndPaste(vm, "RichTextBox1");
        vm.UndoStack.Undo();
        Saved(vm, form).Should().Be("Command1,RichTextBox1,Command2");

        vm.UndoStack.Redo();

        Drawn(vm).Should().Be("RichTextBox2,Command2,RichTextBox1,Command1");
        Saved(vm, form).Should().Be("Command1,RichTextBox1,Command2,RichTextBox2");
    }

    // These exercise the designer's placement rule beyond the measured single-control pastes on a form (#6515).
    [AvaloniaTheory]
    [InlineData("Picture1(Command1,RichTextBox1,Command2,Label1)", "Picture1(Command1,RichTextBox1,Command2,RichTextBox2,Label1)")]
    [InlineData("Command1,RichTextBox1,tbToolBar,Label1,imlIcons", "Command1,RichTextBox1,tbToolBar,RichTextBox2,Label1,imlIcons")]
    public void An_OCX_paste_uses_the_destination_plane_including_carried_controls(string input, string saved)
    {
        var (vm, form) = Open(input, library: ControlLibraries.RichTextLib);

        CopyAndPaste(vm, "RichTextBox1").Should().ContainSingle();

        Saved(vm, form).Should().Be(saved);
    }

    [AvaloniaFact]
    public void A_mixed_paste_places_each_top_level_control_by_its_class()
    {
        var (vm, form) = Open("Command1,RichTextBox1,Command2,Label1", library: ControlLibraries.RichTextLib);
        vm.SetSelectedComponents([Find(vm, "Command1"), Find(vm, "RichTextBox1"), Find(vm, "Label1")]);
        vm.CopySelectedControls();

        vm.PasteControls();

        Saved(vm, form).Should().Be("Command3,Command1,RichTextBox1,Command2,RichTextBox2,Label2,Label1");
    }

    // VB6 pastes a container's contents one at a time, each on top, so its copy of this Frame holds them the other way up
    // (measured). HexIDE keeps the source's stacking, as a copy should; names and TabIndexes follow the source's order in
    // both.
    [AvaloniaFact]
    public void A_pasted_container_holds_its_contents_stacked_as_its_source_does()
    {
        var (vm, form) = Open("Picture1,Frame1(Command2,Picture4,Picture3)");

        var copies = CopyAndPaste(vm, "Frame1");

        var frame = copies.Single(c => c.Instance.BaseClass is FrameComponentClass);
        // A copy keeps its source's place in the Frame, so where it is says which control it copies.
        string CopyOf(string source) => copies.Single(c =>
            c.Instance.Container == frame.Instance && c.RelativeLeft == Find(vm, source).RelativeLeft
                && c.RelativeTop == Find(vm, source).RelativeTop).Name;
        var (command, picture4, picture3) = (CopyOf("Command2"), CopyOf("Picture4"), CopyOf("Picture3"));

        Saved(vm, form).Should().Be($"{frame.Name}({command},{picture4},{picture3}),Picture1,Frame1(Command2,Picture4,Picture3)");
        Drawn(vm).Should().EndWith($"{frame.Name},{picture3},{picture4},{command}");
        new[] { TabIndexOf(vm, command), TabIndexOf(vm, picture4), TabIndexOf(vm, picture3) }.Should().BeInAscendingOrder();
    }

    [AvaloniaFact]
    public void An_undone_and_redone_paste_puts_every_control_back_where_it_was()
    {
        var (vm, form) = Open("Picture1,Frame1(Command2,Picture4,Picture3)");
        CopyAndPaste(vm, "Frame1");
        var (drawn, saved) = (Drawn(vm), Saved(vm, form));

        vm.UndoStack.Undo();
        Saved(vm, form).Should().Be("Picture1,Frame1(Command2,Picture4,Picture3)");
        vm.UndoStack.Redo();

        Drawn(vm).Should().Be(drawn);
        Saved(vm, form).Should().Be(saved);
    }

    // ── controls HexIDE carries as text ──────────────────────────────────────────────────────────────────

    // Measured on VB6's own Web Browser.frm (#1498): a CommandButton added there was written first, ahead of the toolbar;
    // sent to back, last, after the ImageList; brought to front again, first. A carried control is a control to VB6, so
    // it stacks with the rest. HexIDE wrote each block it carries at the place it was read, so the button went in after
    // the toolbar, and the ImageList ahead of a PictureBox nobody moved.
    private const string WebBrowser = "tbToolBar,brwWebBrowser,Timer1,Picture1(Label1),imlIcons";

    [AvaloniaFact]
    public void A_control_added_goes_ahead_of_every_control_HexIDE_carries_and_moves_past_them_as_VB6s_does()
    {
        var (vm, form) = Open(WebBrowser);

        var added = Add(vm, CommandButtonComponentClass.Instance);
        Saved(vm, form).Should().Be($"{added},{WebBrowser}");

        vm.SendToBack(Find(vm, added));
        Saved(vm, form).Should().Be($"{WebBrowser},{added}");

        vm.BringToFront(Find(vm, added));
        Saved(vm, form).Should().Be($"{added},{WebBrowser}");
    }

    [AvaloniaFact]
    public void An_undone_Send_to_Back_puts_the_control_back_ahead_of_the_carried_ones()
    {
        var (vm, form) = Open(WebBrowser);
        var added = Add(vm, CommandButtonComponentClass.Instance);

        vm.SendToBack(Find(vm, added));
        vm.UndoStack.Undo();
        Saved(vm, form).Should().Be($"{added},{WebBrowser}");

        vm.UndoStack.Redo();
        Saved(vm, form).Should().Be($"{WebBrowser},{added}");
    }

    // Nothing modelled moves in either: the only change is where the control stands against the carried one.
    [AvaloniaTheory]
    [InlineData("tbToolBar,Command1", true, "Command1,tbToolBar")]
    [InlineData("Command1,imlIcons", false, "imlIcons,Command1")]
    [InlineData("Picture1(tbToolBar,Command1)", true, "Picture1(Command1,tbToolBar)")]
    public void Bring_to_Front_and_Send_to_Back_move_a_control_past_a_carried_one_alone(string spec, bool toFront, string saved)
    {
        var (vm, form) = Open(spec);

        if (toFront)
            vm.BringToFront(Find(vm, "Command1"));
        else
            vm.SendToBack(Find(vm, "Command1"));

        Saved(vm, form).Should().Be(saved);
        vm.UndoStack.Undo();
        Saved(vm, form).Should().Be(spec);
    }

    // VB6 writes every windowed control before every windowless one, so a carried block it wrote after a Label is a
    // windowless control: a windowed one sent to back stays over it, and a Label sent to back goes under it.
    [AvaloniaFact]
    public void A_carried_control_written_after_a_Label_is_windowless_and_stacks_with_the_Labels()
    {
        var (vm, form) = Open("Command1,Picture1,Label1,imlIcons");

        vm.SendToBack(Find(vm, "Command1"));
        Saved(vm, form).Should().Be("Picture1,Command1,Label1,imlIcons");

        var added = Add(vm, LabelComponentClass.Instance);
        Saved(vm, form).Should().Be($"Picture1,Command1,{added},Label1,imlIcons");

        vm.SendToBack(Find(vm, "Label1"));
        Saved(vm, form).Should().Be($"Picture1,Command1,{added},imlIcons,Label1");
    }

    [AvaloniaFact]
    public void A_container_cut_and_pasted_keeps_its_carried_controls_where_they_were_among_its_own()
    {
        var (vm, form) = Open("Command1,Picture1(tbToolBar,Command2,imlIcons)");
        var picture = Find(vm, "Picture1");
        vm.SelectedComponent = picture;
        vm.SetSelectedComponents([picture]);

        vm.CutSelectedControls();
        vm.PasteControls();

        Saved(vm, form).Should().Be("Picture1(tbToolBar,Command2,imlIcons),Command1");
    }

    // ── menus ────────────────────────────────────────────────────────────────────────────────────────────

    // VB6's files put every menu after every control: no corpus file has a control after a menu. A menu made in the menu
    // editor used to sort with the first control drawn, so it could be written among them.
    [AvaloniaFact]
    public async Task A_menu_made_in_the_menu_editor_is_written_after_every_control()
    {
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            ((MenuEditorViewModel)call[0]).FlatMenu.Add(new MenuViewModel { Name = "mnuFile", Caption = "File" });
            return Task.FromResult(true);
        });
        var (vm, form) = Open("Command1,Picture1,Label1", windows);

        await vm.EditMenu();

        Saved(vm, form).Should().Be("Command1,Picture1,Label1,mnuFile");
    }

    private static IWindowManager MenuEditor(Action<MenuEditorViewModel> edit)
    {
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            edit((MenuEditorViewModel)call[0]);
            return Task.FromResult(true);
        });
        return windows;
    }

    private static void AddHelp(MenuEditorViewModel editor)
    {
        editor.SelectedMenu = editor.FlatMenu.Last();
        editor.SelectedMenu.Caption = "Help";
        editor.SelectedMenu.Name = "mnuHelp";
    }

    // #5431: the saved menu tree must agree with the editor and survive HexIDE's own reader.
    [AvaloniaFact]
    public async Task A_menu_added_after_loaded_menus_is_written_after_them()
    {
        var (vm, form) = Open("Command1,Label1,mnuFile,mnuEdit", MenuEditor(AddHelp));

        await vm.EditMenu();

        vm.TopLevelMenu.Select(m => m.Name).Should().Equal("mnuFile", "mnuEdit", "mnuHelp");
        Saved(vm, form).Should().Be("Command1,Label1,mnuFile,mnuEdit,mnuHelp");
    }

    [AvaloniaFact]
    public async Task A_loaded_menu_moved_up_is_written_in_the_editors_order()
    {
        var (vm, form) = Open("Command1,Label1,mnuFile,mnuEdit", MenuEditor(editor =>
        {
            editor.SelectedMenu = editor.FlatMenu.Single(m => m.Name == "mnuEdit");
            editor.MoveUp();
        }));

        await vm.EditMenu();

        vm.TopLevelMenu.Select(m => m.Name).Should().Equal("mnuEdit", "mnuFile");
        Saved(vm, form).Should().Be("Command1,Label1,mnuEdit,mnuFile");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Edited_menus_read_back_in_the_designers_order(bool move)
    {
        var (vm, form) = Open("Command1,Label1,mnuFile,mnuEdit", MenuEditor(editor =>
        {
            if (move)
            {
                editor.SelectedMenu = editor.FlatMenu.Single(m => m.Name == "mnuEdit");
                editor.MoveUp();
            }
            else
                AddHelp(editor);
        }));
        await vm.EditMenu();
        var menuBar = vm.TopLevelMenu.Select(m => m.Name).ToArray();
        vm.CommitLayout();
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");

        var reloaded = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            text, new NullSink())!;
        vm.Initialize(reloaded);

        vm.TopLevelMenu.Select(m => m.Name).Should().Equal(menuBar);
    }

    [AvaloniaTheory]
    [InlineData(false, "Command1,mnuFile(mnuOpen,mnuExit,mnuHelp),mnuEdit")]
    [InlineData(true, "Command1,mnuFile(mnuExit,mnuOpen),mnuEdit")]
    public async Task Submenus_are_written_in_the_editors_order(bool move, string saved)
    {
        var (vm, form) = Open("Command1,mnuFile(mnuOpen,mnuExit),mnuEdit", MenuEditor(editor =>
        {
            editor.SelectedMenu = editor.FlatMenu.Single(m => m.Name == "mnuExit");
            if (move)
                editor.MoveUp();
            else
            {
                editor.Insert();
                editor.SelectedMenu!.Caption = "Help";
                editor.SelectedMenu.Name = "mnuHelp";
            }
        }));

        await vm.EditMenu();

        Saved(vm, form).Should().Be(saved);
    }

    [AvaloniaFact]
    public void Loaded_menus_saved_unedited_keep_their_order()
    {
        var (vm, form) = Open("Command1,Label1,mnuFile,mnuEdit");

        Saved(vm, form).Should().Be("Command1,Label1,mnuFile,mnuEdit");
    }

    private static void DeleteEdit(MenuEditorViewModel editor)
    {
        editor.SelectedMenu = editor.FlatMenu.Single(m => m.Name == "mnuEdit");
        editor.Delete();
    }

    [AvaloniaFact]
    public async Task A_deleted_loaded_menu_is_not_written()
    {
        var (vm, form) = Open("Command1,mnuFile,mnuEdit", MenuEditor(DeleteEdit));

        await vm.EditMenu();

        Saved(vm, form).Should().Be("Command1,mnuFile");
    }

    [AvaloniaFact]
    public async Task A_deleted_loaded_menu_is_removed_from_Components_too()
    {
        var (vm, _) = Open("Command1,mnuFile,mnuEdit", MenuEditor(DeleteEdit));

        await vm.EditMenu();

        vm.Components.Should().NotContain(c => c.Name == "mnuEdit");
    }

    // ── Lines ────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void A_Line_brought_to_front_is_drawn_over_the_other_Line()
    {
        var (vm, form) = Open("Line1,Line2");
        Drawn(vm).Should().Be("Line2,Line1", "the first Line is drawn over the second");

        vm.BringToFront(Find(vm, "Line2"));

        Saved(vm, form).Should().Be("Line2,Line1");
        Drawn(vm).Should().Be("Line1,Line2");
    }
}
