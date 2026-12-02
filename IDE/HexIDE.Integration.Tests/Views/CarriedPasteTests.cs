using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless.XUnit;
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

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static (FormEditViewModel Vm, FormDefinition Form) Open(string source, byte[]? companion = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, new NullSink(),
            companion is null ? null : FrxDeserializer.Read(companion, source))!;
        project.AddForm(form);
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        var vm = new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            settings, Substitute.For<ILocalizationService>()).Initialize(form);
        return (vm, form);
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
}
