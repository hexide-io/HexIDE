using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// What HexIDE carries without modelling goes through the designer's clipboard with the control that holds it (#1453):
/// a control it does not model, kept as text on its container, and a modelled control's own unmodelled properties,
/// each with the companion records it cites.
/// </summary>
/// <remarks>
/// <para>
/// Paste rebuilds every control from a property snapshot, and neither of these is a property, so both used to be left
/// behind. A cut removed the original, so the next save lost them, with nothing said.
/// </para>
/// <para>
/// A single carried control whose name is taken gets its class's next default name, matching the No answer measured
/// for ImageList in #1458 (oracle PRs #5265 and #5285). A paste that carries a control adds any missing declarations
/// from the source form (#1458).
/// A carried block declaring several controls still goes only where all its names are free.
/// </para>
/// </remarks>
public class CarriedPasteTests
{
    private static readonly byte[] ListImageRecord = [4, 0, 0, 0, 3, 3, 3, 3];
    private static readonly byte[] BadgeRecord = [4, 0, 0, 0, 2, 2, 2, 2];
    private static readonly byte[] Companion = [.. ListImageRecord, .. BadgeRecord];

    private const string ComctlDeclaration = "Object = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"";
    private const string OtherDeclaration = "Object = \"{11111111-2222-3333-4444-555555555555}#1.0#0\"; \"OTHER.OCX\"";
    private const string ComctlProjectLine = "Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX";
    private const string OtherProjectLine = "Object={11111111-2222-3333-4444-555555555555}#1.0#0; OTHER.OCX";

    // A Frame holding an unregistered ImageList class (#1083 models the real one), kept as text and citing a picture; and a
    // CommandButton with a Badge, a property HexIDE does not model, citing a record of its own.
    private const string Form1 =
        "VERSION 5.00\r\n" +
        ComctlDeclaration + "\r\n" +
        "Begin VB.Form Form1 \r\n" +
        "   Caption         =   \"Form1\"\r\n" +
        "   ClientHeight    =   4500\r\n" +
        "   ClientLeft      =   60\r\n" +
        "   ClientTop       =   345\r\n" +
        "   ClientWidth     =   6000\r\n" +
        "   Begin VB.Frame Frame1 \r\n" +
        "      Caption         =   \"Frame1\"\r\n" +
        "      Height          =   1800\r\n" +
        "      Left            =   600\r\n" +
        "      TabIndex        =   0\r\n" +
        "      Top             =   1500\r\n" +
        "      Width           =   3000\r\n" +
        "      Begin VB.Label Label1 \r\n" +
        "         Caption         =   \"Before\"\r\n" +
        "         Height          =   255\r\n" +
        "         Left            =   120\r\n" +
        "         TabIndex        =   2\r\n" +
        "         Top             =   120\r\n" +
        "         Width           =   1000\r\n" +
        "      End\r\n" +
        "      Begin NoSuchLib.ImageList imlIcons \r\n" +
        "         Left            =   150\r\n" +
        "         Top             =   450\r\n" +
        "         BeginProperty Images {2C247F25-8591-11D1-B16A-00C0F0283628} \r\n" +
        "            NumListImages   =   1\r\n" +
        "            BeginProperty ListImage1 {2C247F27-8591-11D1-B16A-00C0F0283628} \r\n" +
        "               Picture         =   \"Form1.frx\":0000\r\n" +
        "               Key             =   \"\"\r\n" +
        "            EndProperty\r\n" +
        "         EndProperty\r\n" +
        "      End\r\n" +
        "      Begin VB.Label Label2 \r\n" +
        "         Caption         =   \"After\"\r\n" +
        "         Height          =   255\r\n" +
        "         Left            =   120\r\n" +
        "         TabIndex        =   3\r\n" +
        "         Top             =   1200\r\n" +
        "         Width           =   1000\r\n" +
        "      End\r\n" +
        "   End\r\n" +
        "   Begin VB.CommandButton Command1 \r\n" +
        "      Badge           =   \"Form1.frx\":0008\r\n" +
        "      Caption         =   \"Command1\"\r\n" +
        "      Height          =   495\r\n" +
        "      Left            =   3900\r\n" +
        "      TabIndex        =   1\r\n" +
        "      Top             =   300\r\n" +
        "      Width           =   1500\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Form1\"\r\n";

    private static string Form2(string? declaration = null) =>
        "VERSION 5.00\r\n" +
        (declaration is null ? "" : declaration + "\r\n") +
        "Begin VB.Form Form2 \r\n" +
        "   Caption         =   \"Form2\"\r\n" +
        "   ClientHeight    =   4500\r\n" +
        "   ClientLeft      =   60\r\n" +
        "   ClientTop       =   345\r\n" +
        "   ClientWidth     =   6000\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Form2\"\r\n";

    private static string RichTextBoxForm(string enabled = "") =>
        "VERSION 5.00\r\n" +
        "Object = \"{3B7C8863-D78F-101B-B9B5-04021C009402}#1.2#0\"; \"RICHTX32.OCX\"\r\n" +
        "Begin VB.Form Form1 \r\n" +
        "   Begin RichTextLib.RichTextBox RichTextBox1 \r\n" +
        "      Height          =   750\r\n" +
        "      Width           =   1500\r\n" +
        enabled +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Form1\"\r\n";

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static (FormEditViewModel Vm, FormDefinition Form) Open(string source, byte[]? companion = null,
        ProjectDefinition? project = null, IEventBus? events = null, ILocalizationService? localization = null)
    {
        project ??= new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, new NullSink(),
            companion is null ? null : FrxDeserializer.Read(companion, source))!;
        project.AddForm(form);
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        localization ??= Substitute.For<ILocalizationService>();
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization);
        var vm = new FormEditViewModel(toolbox, events ?? Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            settings, localization).Initialize(form);
        return (vm, form);
    }

    // It would have gone into the other form as a control that HexIDE can't write, and that form couldn't be saved any more (#6731).
    [AvaloniaTheory]
    [InlineData("VB.Form")]
    [InlineData("VB.MDIForm")]
    public void A_control_whose_text_a_save_would_lose_isnt_copied_and_the_others_are(string root)
    {
        const string strip = "Begin MSComctlLib.TabStrip {0}\r\nLeft = 0\r\nTop = 0\r\nHeight = 495\r\nWidth = 1215\r\n"
            + "BeginProperty Tabs {{1EFB6598-857C-11D1-B16A-00C0F0283628}}\r\nNumTabs = 1\r\n"
            + "BeginProperty Tab1 {{1EFB659A-857C-11D1-B16A-00C0F0283628}}\r\nCaption = $\"Form1.frx\":0000\r\nImageVarType = 2\r\n"
            + "EndProperty\r\nEndProperty\r\nEnd\r\n";
        var events = new EventBus();
        List<string> said = [];
        using var _ = events.Subscribe<DesignerPlacementRefusedEvent>(e => said.Add(e.Message));
        var (from, source) = Open($"VERSION 5.00\r\nBegin {root} Form1\r\nBegin VB.PictureBox Picture1\r\nAlign = 1\r\nHeight = 900\r\nWidth = 3000\r\n"
            + string.Format(strip, "Inner") + "Begin VB.CommandButton Command1\r\nHeight = 495\r\nWidth = 1215\r\nEnd\r\nEnd\r\n"
            + (root == "VB.Form" ? string.Format(strip, "Outer") : "") + "End\r\nAttribute VB_Name = \"Form1\"\r\n", [6, 0, 0, 0, .. "ab\r\ncd"u8], events: events);
        source.CanSaveFaithfully.Should().Be(root == "VB.MDIForm");
        var (to, form) = Open(Form2());
        string Refused(string name) => $"{name} can't be copied: HexIDE can't read its Tab1.Caption from the .frx file yet (#6731).";
        DesignerClipboard.Clear();

        Select(from, "Inner");
        from.CopySelectedControls();
        said.Should().Equal(Refused("Inner"));
        to.PasteControls();
        to.AllComponents.Should().ContainSingle("nothing was copied");

        said.Clear();
        from.SetSelectedComponents([.. from.AllComponents.Where(c => c != from.Form)]);
        from.CutSelectedControls();
        from.AllComponents.Should().HaveCount(root == "VB.Form" ? 5 : 4, "what isn't copied would be gone");
        from.CopySelectedControls();
        var refused = root == "VB.Form" ? Refused("Inner") + " " + Refused("Outer") : Refused("Inner");
        said.Should().Equal(refused, refused);

        to.PasteControls();
        to.AllComponents.Skip(1).Select(c => c.Name).Should().Equal("Picture1", "Command1");
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, _) = Save(to, form, "Form2.frm");
        text.Should().Contain("Begin VB.CommandButton Command1").And.NotContain("TabStrip").And.NotContain(".frx");
    }

    private sealed class ProjectGroup
    {
        public ProjectDefinition A { get; } = new(VBProjectType.EXE, "ProjectA");
        public ProjectDefinition B { get; } = new(VBProjectType.EXE, "ProjectB");
        public ProjectManager Manager { get; } = new(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());

        public ProjectGroup()
        {
            Manager.AddProject(A);
            Manager.AddProject(B);
            Manager.CurrentGroup = new ProjectGroupDefinition("Together") { AbsolutePath = Path.GetFullPath("Together.vbg") };
            Manager.StartupProject = B;
            A.AddObjectLine(ComctlProjectLine);
        }

        public static string SaveProject(ProjectDefinition project) =>
            new ProjectSerializer().Serialize(project, Path.GetFullPath(project.Name + ".vbp"));

        public static FormEditViewModel Cut(string name, ProjectDefinition project, string source = Form1)
        {
            var (vm, _) = Open(source, Companion, project);
            Select(vm, name);
            vm.CutSelectedControls();
            return vm;
        }
    }

    private static void Select(FormEditViewModel vm, string name)
    {
        var target = vm.AllComponents.Single(c => c.Name == name);
        vm.SelectedComponent = target;
        vm.SetSelectedComponents([target]);
    }

    private static (string Text, byte[] Companion) Save(FormEditViewModel vm, FormDefinition form, string fileName)
    {
        vm.CommitLayout();
        var (text, companion) = new FormSerializer().Serialize(form, fileName);
        return (text, companion ?? []);
    }

    private static int Count(string text, string what) => text.Split(what).Length - 1;

    private static string SavedRichTextBox(string text, string name)
    {
        var parts = text.ReplaceLineEndings("\n").Split($"\n   Begin RichTextLib.RichTextBox {name} \n");
        parts.Should().HaveCount(2);
        return parts[1].Split("\n   End\n")[0];
    }

    // The record each citation of the saved companion names, by the property citing it.
    private static List<(string Property, byte[] Record)> Cited(string text, byte[] companion)
    {
        var records = FrxDeserializer.Read(companion, text);
        var cited = new List<(string, byte[])>();
        foreach (var line in text.Split("\r\n"))
        {
            if (!FrxDeserializer.IsFrxReference(line)) continue;
            var offset = FrxDeserializer.CitedOffsets(line).Single();
            cited.Add((line[..line.IndexOf('=')].Trim(), records.TryGetValue(offset, out var r) ? r : []));
        }
        return cited;
    }

    // The Label caption measured in VB6 SP6 in oracle PR #6794: 65 of U+3042 and an A, in code page 932's bytes. The plain
    // reader can't read text outside ASCII from a record, so the caption is carried as its line and record.
    private static readonly byte[] JapaneseCaptionRecord =
        [0x83, 0, 0, 0, .. System.Convert.FromHexString(string.Concat(Enumerable.Repeat("82A0", 65))), (byte)'A'];

    private static string LabelForm(string name, string caption) =>
        "VERSION 5.00\r\n" +
        $"Begin VB.Form {name} \r\n" +
        "   ClientHeight    =   3000\r\n" +
        "   ClientWidth     =   4000\r\n" +
        "   Begin VB.Label Label1 \r\n" +
        $"      Caption         =   {caption}\r\n" +
        "      Height          =   300\r\n" +
        "      Left            =   120\r\n" +
        "      Top             =   120\r\n" +
        "      Width           =   1200\r\n" +
        "   End\r\n" +
        "End\r\n" +
        $"Attribute VB_Name = \"{name}\"\r\n";

    // A pasted control carrying a record its source couldn't read brings bytes the target's own read never decoded, so the
    // target stops vouching for its companion's code page at a crash recovery (#6953). One with none leaves it alone.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pasting_a_control_that_carries_an_unreadable_record_leaves_the_read_outcome_unknown(bool unreadable)
    {
        var sourceProject = new ProjectDefinition(VBProjectType.EXE, "Source") { Format = new Vb6ProjectFileFormat() };
        var (source, sourceForm) = unreadable
            ? Open(LabelForm("Form1", "$\"Form1.frx\":0000"), JapaneseCaptionRecord, sourceProject)
            : Open(LabelForm("Form1", "\"Plain\""), project: sourceProject);
        ((IUnreadableDesignerProperties)new Vb6ProjectFileFormat()).UnreadableProperties(sourceForm.Components.Single(c => c.BaseClass.VBTypeName == "VB.Label"))
            .Should().HaveCount(unreadable ? 1 : 0, "the source's caption is what the paste carries");
        Select(source, "Label1");
        source.CopySelectedControls();
        var targetProject = new ProjectDefinition(VBProjectType.EXE, "Target") { Format = new Vb6ProjectFileFormat() };
        var (target, targetForm) = Open(LabelForm("Form2", "\"Kept\""), project: targetProject);
        targetForm.ReadByteForByte = false;

        target.PasteControls();

        target.AllComponents.Should().Contain(c => c.Name == "Label2");
        targetForm.ReadByteForByte.Should().Be(unreadable ? (bool?)null : false);
    }

    [AvaloniaFact]
    public void A_frame_cut_and_pasted_keeps_the_control_inside_it_and_its_picture()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CutSelectedControls();
        vm.PasteControls();

        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        // Inside the frame, between the labels it was read between: its place among its siblings is its z-order.
        var frame = text.IndexOf("Begin VB.Frame", System.StringComparison.Ordinal);
        var images = text.IndexOf("Begin NoSuchLib.ImageList", System.StringComparison.Ordinal);
        images.Should().BeGreaterThan(text.IndexOf("Caption         =   \"Before\"", frame, System.StringComparison.Ordinal))
            .And.BeLessThan(text.IndexOf("Caption         =   \"After\"", frame, System.StringComparison.Ordinal));
        text.IndexOf("Caption         =   \"Before\"", System.StringComparison.Ordinal).Should().BeGreaterThan(frame);
        Cited(text, companion).Should().ContainSingle(c => c.Property == "Picture")
            .Which.Record.Should().Equal(ListImageRecord);
    }

    [AvaloniaFact]
    public void A_frame_copied_and_pasted_keeps_the_original_and_renames_the_carried_copy()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin VB.Frame").Should().Be(2);
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList ImageList1").Should().Be(1);
        var original = vm.AllComponents.Single(c => c.Name == "Frame1").Instance.PreservedChildSubtrees.Single();
        var copy = vm.AllComponents.Single(c => c.Name == "Frame2").Instance.PreservedChildSubtrees.Single();
        copy.Text.Should().Be(original.Text.Replace("ImageList imlIcons", "ImageList ImageList1"),
            "only the Begin line's name changes; Left, Top and Images stay as read");
        Cited(text, companion).Where(c => c.Property == "Picture").Should().HaveCount(2)
            .And.AllSatisfy(c => c.Record.Should().Equal(ListImageRecord));
    }

    [AvaloniaFact]
    public void A_copied_RichTextBox_with_no_Enabled_line_writes_True_only_in_the_copy()
    {
        var (vm, form) = Open(RichTextBoxForm());
        Select(vm, "RichTextBox1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        SavedRichTextBox(text, "RichTextBox2").Should().Contain("Enabled         =   -1  'True"); // Oracle PR #6504, case 1.
        // VB6 SP6 also writes True in the original. HexIDE keeps its missing line missing (#6384).
        SavedRichTextBox(text, "RichTextBox1").Should().NotContain("Enabled");
    }

    [AvaloniaFact]
    public void A_copied_RichTextBox_with_an_Enabled_True_line_omits_it_only_in_the_copy()
    {
        const string enabled = "      Enabled         =   -1  'True";
        var (vm, form) = Open(RichTextBoxForm(enabled + "\r\n"));
        Select(vm, "RichTextBox1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        SavedRichTextBox(text, "RichTextBox1").Should().Contain(enabled);
        SavedRichTextBox(text, "RichTextBox2").Should().NotContain("Enabled"); // Oracle PR #6625, case e2.
    }

    [AvaloniaFact]
    public void A_copied_disabled_RichTextBox_writes_False_in_both_boxes()
    {
        const string enabled = "      Enabled         =   0   'False";
        var (vm, form) = Open(RichTextBoxForm(enabled + "\r\n"));
        Select(vm, "RichTextBox1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        // Both boxes keep the disabled value measured in oracle PR #6504, case 2.
        SavedRichTextBox(text, "RichTextBox1").Should().Contain(enabled);
        SavedRichTextBox(text, "RichTextBox2").Should().Contain(enabled);
    }

    [AvaloniaFact]
    public void A_cut_RichTextBox_with_no_Enabled_line_writes_True_when_pasted()
    {
        var (vm, form) = Open(RichTextBoxForm());
        Select(vm, "RichTextBox1");
        vm.CutSelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        Count(text, "Begin RichTextLib.RichTextBox").Should().Be(1);
        SavedRichTextBox(text, "RichTextBox1").Should().Contain("Enabled         =   -1  'True"); // Oracle PR #6504, case 3.
    }

    [AvaloniaFact]
    public void A_cut_RichTextBox_with_an_Enabled_True_line_omits_it_when_pasted()
    {
        var (vm, form) = Open(RichTextBoxForm("      Enabled         =   -1  'True\r\n"));
        Select(vm, "RichTextBox1");
        vm.CutSelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        Count(text, "Begin RichTextLib.RichTextBox").Should().Be(1);
        SavedRichTextBox(text, "RichTextBox1").Should().NotContain("Enabled"); // Oracle PR #6641, case e4.
    }

    [AvaloniaFact]
    public void A_cut_frame_pasted_twice_keeps_its_name_then_renames_the_carried_copy()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CutSelectedControls();
        vm.PasteControls();
        vm.PasteControls();

        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin VB.Frame").Should().Be(2);
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList ImageList1").Should().Be(1);
        Cited(text, companion).Where(c => c.Property == "Picture").Should().HaveCount(2)
            .And.AllSatisfy(c => c.Record.Should().Equal(ListImageRecord));
    }

    [AvaloniaFact]
    public void Two_pastes_of_one_copy_take_successive_carried_names()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        vm.PasteControls();
        vm.PasteControls();

        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList ImageList1").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList ImageList2").Should().Be(1);
        Cited(text, companion).Where(c => c.Property == "Picture").Should().HaveCount(3)
            .And.AllSatisfy(c => c.Record.Should().Equal(ListImageRecord));
    }

    [AvaloniaFact]
    public void A_carried_copy_fills_the_lowest_free_number_ignoring_case()
    {
        var source = Form1.Replace("VB.Label Label1", "VB.Label imagelist1")
            .Replace("VB.Label Label2", "VB.Label ImageList3");
        var (vm, form) = Open(source, Companion);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, _) = Save(vm, form, "Form1.frm");

        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList ImageList2").Should().Be(1);
        text.Should().NotContain("Begin NoSuchLib.ImageList ImageList1");
    }

    [AvaloniaFact]
    public void Undoing_a_renamed_paste_removes_the_copy_and_keeps_the_original()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        vm.PasteControls();
        var (pasted, _) = Save(vm, form, "Form1.frm");
        Count(pasted, "Begin NoSuchLib.ImageList ImageList1").Should().Be(1);

        vm.UndoStack.Undo();
        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin VB.Frame").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        text.Should().NotContain("Begin NoSuchLib.ImageList ImageList1");
        Cited(text, companion).Should().ContainSingle(c => c.Property == "Picture")
            .Which.Record.Should().Equal(ListImageRecord);
    }

    [AvaloniaFact]
    public void A_control_keeps_its_own_unmodelled_property_through_cut_and_paste_and_copy()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Command1");
        vm.CutSelectedControls();
        vm.PasteControls();
        Select(vm, vm.AllComponents.Single(c => c.Instance.BaseClass.VBTypeName == "VB.CommandButton").Name);
        vm.CopySelectedControls();
        vm.PasteControls();

        var (text, companion) = Save(vm, form, "Form1.frm");

        Count(text, "Begin VB.CommandButton").Should().Be(2);
        Cited(text, companion).Where(c => c.Property == "Badge").Select(c => c.Record)
            .Should().HaveCount(2).And.AllSatisfy(r => r.Should().Equal(BadgeRecord),
                "a property has no name to repeat, so a copy carries it as VB6 copies every property");
    }

    [AvaloniaFact]
    public void Undoing_the_paste_takes_the_carried_control_away_again()
    {
        var (vm, form) = Open(Form1, Companion);
        Select(vm, "Frame1");
        vm.CutSelectedControls();
        vm.PasteControls();
        vm.UndoStack.Undo();
        vm.UndoStack.Undo();

        var (text, _) = Save(vm, form, "Form1.frm");

        Count(text, "Begin VB.Frame").Should().Be(1, "undoing the paste and then the cut leaves the form as it was read");
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cutting_into_another_form_keeps_the_carried_control_and_declares_its_library(bool declaresComctl)
    {
        var (from, _) = Open(Form1, Companion);
        Select(from, "Frame1");
        from.CutSelectedControls();
        var (to, form2) = Open(Form2(declaresComctl ? ComctlDeclaration : null));
        to.PasteControls();

        var (text, companion) = Save(to, form2, "Form2.frm");

        Count(text, "Begin VB.Frame").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(text, ComctlDeclaration).Should().Be(1);
        // Its picture goes into this form's companion and is cited from there.
        Cited(text, companion).Should().ContainSingle(c => c.Property == "Picture")
            .Which.Record.Should().Equal(ListImageRecord);
        text.Should().Contain("\"Form2.frx\":").And.NotContain("Form1.frx");
    }

    [AvaloniaFact]
    public void One_undo_and_redo_restore_the_controls_and_only_the_added_declarations()
    {
        var (from, _) = Open(Form1, Companion);
        Select(from, "Frame1");
        from.CutSelectedControls();
        var (to, form2) = Open(Form2(OtherDeclaration));
        var (before, _) = Save(to, form2, "Form2.frm");
        to.PasteControls();

        to.UndoStack.Undo();
        var (undone, _) = Save(to, form2, "Form2.frm");
        undone.Should().Be(before);
        form2.HeaderLines.Should().Equal(OtherDeclaration);

        to.UndoStack.Redo();
        var (redone, companion) = Save(to, form2, "Form2.frm");
        Count(redone, "Begin VB.Frame").Should().Be(1);
        Count(redone, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        Count(redone, ComctlDeclaration).Should().Be(1);
        form2.HeaderLines.Should().Equal(OtherDeclaration, ComctlDeclaration);
        Cited(redone, companion).Should().ContainSingle(c => c.Property == "Picture")
            .Which.Record.Should().Equal(ListImageRecord);
    }

    [AvaloniaFact]
    public void Copying_into_another_form_adds_each_missing_library_once_and_leaves_the_source_alone()
    {
        var declaration = "\t" + ComctlDeclaration.Replace("Object = ", "object  = ") + "  ";
        var source = Form1.Replace(ComctlDeclaration,
            string.Join("\r\n", declaration, ComctlDeclaration.Replace("#2.0#", "#2.1#"), OtherDeclaration));
        var (from, form1) = Open(source, Companion);
        var (before, beforeCompanion) = Save(from, form1, "Form1.frm");
        Select(from, "Frame1");
        from.CopySelectedControls();
        var (to, form2) = Open(Form2());
        to.PasteControls();

        var (text, companion) = Save(to, form2, "Form2.frm");
        Count(text, "Begin VB.Frame").Should().Be(1);
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        form2.HeaderLines.Should().Equal(declaration, OtherDeclaration);
        text.ReplaceLineEndings().Split(System.Environment.NewLine).Should().ContainInOrder(declaration, OtherDeclaration);
        Cited(text, companion).Should().ContainSingle(c => c.Property == "Picture")
            .Which.Record.Should().Equal(ListImageRecord);
        var (after, afterCompanion) = Save(from, form1, "Form1.frm");
        after.Should().Be(before);
        afterCompanion.Should().Equal(beforeCompanion);
    }

    [AvaloniaFact]
    public void A_target_declaration_with_the_same_guid_at_another_version_is_kept()
    {
        var (from, _) = Open(Form1, Companion);
        Select(from, "Frame1");
        from.CutSelectedControls();
        var declaration = ComctlDeclaration.Replace("#2.0#", "#2.1#").ToLowerInvariant();
        var (to, form2) = Open(Form2(declaration));
        to.PasteControls();

        var (text, _) = Save(to, form2, "Form2.frm");
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        form2.HeaderLines.Should().Equal(declaration);
        Count(text, declaration).Should().Be(1);
        text.Should().NotContain(ComctlDeclaration);
    }

    [AvaloniaFact]
    public void Pasting_only_modelled_controls_does_not_add_library_declarations()
    {
        var (from, _) = Open(Form1, Companion);
        Select(from, "Command1");
        from.CopySelectedControls();
        var (to, form2) = Open(Form2());
        to.PasteControls();

        var (text, _) = Save(to, form2, "Form2.frm");
        Count(text, "Begin VB.CommandButton").Should().Be(1);
        form2.HeaderLines.Should().BeEmpty();
        text.Should().NotContain(ComctlDeclaration);
    }

    /// <summary>A form has the lines of the libraries it uses (measured, #6125). A control HexIDE reads says which one that is, a Winsock inside a Frame too (#6394).</summary>
    [AvaloniaTheory]
    [InlineData("MSWinsockLib.Winsock", "Object = \"{248DD890-BB45-11CF-9ABC-0080C7E7B78D}#1.0#0\"; \"MSWINSCK.OCX\"")]
    [InlineData("MSComctlLib.ProgressBar", ComctlDeclaration)]
    public void A_librarys_modelled_control_brings_that_librarys_lines_and_no_others(string type, string declaration)
    {
        var source = "VERSION 5.00\r\n" + OtherDeclaration + "\r\n" + declaration + "\r\nBegin VB.Form Form1 \r\n   ClientHeight    =   4500\r\n   ClientWidth     =   6000\r\n" +
            "   Begin VB.Frame Frame1 \r\n      Height          =   2000\r\n      TabIndex        =   0\r\n      Width           =   3000\r\n" +
            $"      Begin {type} Inner1 \r\n         Left            =   150\r\n         Top             =   450\r\n      End\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        var (from, _) = Open(source);
        Select(from, "Frame1");
        from.CopySelectedControls();
        var (to, form2) = Open(Form2());
        to.PasteControls();
        form2.HeaderLines.Should().Equal(declaration);
        Count(Save(to, form2, "Form2.frm").Text, $"Begin {type} Inner1").Should().Be(1);
        to.UndoStack.Undo();
        form2.HeaderLines.Should().BeEmpty();

        var group = new ProjectGroup();
        using var cut = ProjectGroup.Cut("Frame1", group.A, source);
        var (across, form) = Open(Form2(), project: group.B);
        using var destination = across;
        across.PasteControls();
        form.HeaderLines.Should().Equal(declaration);
        ObjectReference.TryParse(declaration, out var library).Should().BeTrue();
        group.B.ObjectReferences.Select(reference => reference.File).Should().Equal(library.File);
    }

    // VB6 SP6 requires the library in the .vbp and refuses the paste after the cut (#6129).
    // #6130 preserves the cut control by referencing its library in the destination project.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cross_project_cut_adds_the_registered_librarys_project_line(bool noncanonicalHeader)
    {
        var group = new ProjectGroup();
        group.A.AddObjectLine(OtherProjectLine);
        var declaration = noncanonicalHeader
            ? ComctlDeclaration.Replace("#2.0#0", "#2.1#9").Replace("MSCOMCTL.OCX", "ALIAS.OCX")
            : ComctlDeclaration;
        using var from = ProjectGroup.Cut("Frame1", group.A, Form1.Replace(ComctlDeclaration, declaration));
        var (to, form) = Open(Form2(), project: group.B);
        using var destination = to;

        to.PasteControls();

        var (text, _) = Save(to, form, "Form2.frm");
        Count(text, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        form.HeaderLines.Should().Equal(declaration);
        group.B.ObjectReferences.Should().ContainSingle().Which.File.Should().Be("MSCOMCTL.OCX");
        group.B.UnknownPreSectionLines.Should().ContainSingle().Which.RawLine.Should().Be(ComctlProjectLine);
        group.A.ObjectReferences.Select(r => r.File).Should().Equal("MSCOMCTL.OCX", "OTHER.OCX");
        group.Manager.CurrentGroup!.Name.Should().Be("Together");
        group.Manager.LoadedProjects.Should().Equal(group.A, group.B);
        group.Manager.StartupProject.Should().BeSameAs(group.B);
    }

    [AvaloniaFact]
    public void One_undo_removes_the_cross_project_paste_and_both_declarations_and_redo_restores_them()
    {
        var group = new ProjectGroup();
        group.B.AddObjectLine(OtherProjectLine);
        using var from = ProjectGroup.Cut("Frame1", group.A);
        var (to, form) = Open(Form2(OtherDeclaration), project: group.B);
        using var destination = to;
        var projectBefore = ProjectGroup.SaveProject(group.B);
        var (before, _) = Save(to, form, "Form2.frm");
        to.PasteControls();
        group.B.ObjectReferences.Select(r => r.File).Should().Equal("OTHER.OCX", "MSCOMCTL.OCX");

        to.UndoStack.Undo();

        var (undone, _) = Save(to, form, "Form2.frm");
        undone.Should().Be(before);
        form.HeaderLines.Should().Equal(OtherDeclaration);
        ProjectGroup.SaveProject(group.B).Should().Be(projectBefore);
        to.UndoStack.CanUndo.Should().BeFalse();

        to.UndoStack.Redo();

        var (redone, _) = Save(to, form, "Form2.frm");
        Count(redone, "Begin NoSuchLib.ImageList imlIcons").Should().Be(1);
        form.HeaderLines.Should().Equal(OtherDeclaration, ComctlDeclaration);
        group.B.ObjectReferences.Select(r => r.File).Should().Equal("OTHER.OCX", "MSCOMCTL.OCX");
    }

    [AvaloniaFact]
    public async Task A_cross_project_paste_names_the_library_and_destination_once_in_the_status_bar()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        composition.LocalizationService.Apply("en");
        var statusBar = composition.Root.StatusBar;
        var group = new ProjectGroup();
        using var from = ProjectGroup.Cut("Frame1", group.A);
        var (to, _) = Open(Form2(), project: group.B, events: composition.EventBus,
            localization: composition.LocalizationService);
        using var destination = to;
        var version = statusBar.MessageVersion;

        try
        {
            to.PasteControls();

            statusBar.Message.Should().Be("Added MSCOMCTL.OCX to the components for ProjectB.");
            statusBar.MessageVersion.Should().Be(version + 1);
        }
        finally
        {
            statusBar.ClearMessage();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_project_that_already_names_the_library_keeps_its_line_without_a_notice(bool sameProject)
    {
        var group = new ProjectGroup();
        group.B.AddObjectLine(ComctlProjectLine.Replace("#2.0#", "#2.1#").ToLowerInvariant());
        var project = sameProject ? group.A : group.B;
        using var from = ProjectGroup.Cut("Frame1", group.A);
        var events = Substitute.For<IEventBus>();
        var (to, form) = Open(Form2(), project: project, events: events);
        using var destination = to;
        var before = ProjectGroup.SaveProject(project);

        to.PasteControls();

        form.HeaderLines.Should().Equal(ComctlDeclaration);
        ProjectGroup.SaveProject(project).Should().Be(before);
        events.DidNotReceive().Publish(Arg.Any<StatusMessageEvent>());
    }

    [AvaloniaFact]
    public void A_cross_project_paste_of_modelled_controls_keeps_the_project_and_header_as_they_were()
    {
        var group = new ProjectGroup();
        using var from = ProjectGroup.Cut("Command1", group.A);
        var events = Substitute.For<IEventBus>();
        var (to, form) = Open(Form2(), project: group.B, events: events);
        using var destination = to;
        var before = ProjectGroup.SaveProject(group.B);

        to.PasteControls();

        var (text, _) = Save(to, form, "Form2.frm");
        Count(text, "Begin VB.CommandButton").Should().Be(1);
        form.HeaderLines.Should().BeEmpty();
        ProjectGroup.SaveProject(group.B).Should().Be(before);
        events.DidNotReceive().Publish(Arg.Any<StatusMessageEvent>());
    }

    // An unlisted library's line is the form's, respelled, with its version and locale kept as written.
    [AvaloniaTheory]
    [InlineData("1033")]
    [InlineData("40C")]
    public void Saving_the_destination_writes_the_project_lines_even_for_a_library_the_registry_does_not_list(string locale)
    {
        var group = new ProjectGroup();
        var declaration = OtherDeclaration.Replace("#1.0#0", "#1.2#" + locale);
        group.A.AddObjectLine(OtherProjectLine.Replace("#1.0#0", "#1.2#" + locale));
        var source = Form1.Replace(ComctlDeclaration,
            string.Join("\r\n", ComctlDeclaration, declaration, OtherDeclaration));
        using var from = ProjectGroup.Cut("Frame1", group.A, source);
        var (to, _) = Open(Form2(ComctlDeclaration), project: group.B);
        using var destination = to;

        to.PasteControls();

        var lines = ProjectGroup.SaveProject(group.B).ReplaceLineEndings().Split(System.Environment.NewLine);
        lines.Where(line => line.StartsWith("Object=", System.StringComparison.Ordinal)).Should()
            .Equal(ComctlProjectLine, OtherProjectLine.Replace("#1.0#0", "#1.2#" + locale));
    }

    // A form that names the library after the paste, as one drawn from the toolbox does, still needs the project's line.
    [AvaloniaFact]
    public void Undo_keeps_the_project_line_while_another_form_names_the_library()
    {
        var group = new ProjectGroup();
        using var from = ProjectGroup.Cut("Frame1", group.A);
        var (to, form) = Open(Form2(), project: group.B);
        using var destination = to;
        var (other, form3) = Open(Form2().Replace("Form2", "Form3"), project: group.B);
        using var otherDesigner = other;
        to.PasteControls();
        form3.HeaderLines.Add(ComctlDeclaration);

        to.UndoStack.Undo();

        form.HeaderLines.Should().BeEmpty();
        group.B.UnknownPreSectionLines.Should().ContainSingle().Which.RawLine.Should().Be(ComctlProjectLine);
    }
}
