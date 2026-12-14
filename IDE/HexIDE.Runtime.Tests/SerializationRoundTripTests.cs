using System.Collections.Generic;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class SerializationRoundTripTests
{
    [Theory]
    [InlineData("Other.rdproj")]
    [InlineData(@"nested\Other.RDPROJ")]
    public void Group_WriterRefusesNonVbpMembers(string member)
    {
        var project = MakeProject();
        project.AbsolutePath = member;
        var serialize = () => new GroupSerializer().Serialize(Path.Combine(TestDir, "G.vbg"), [project], project);
        serialize.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Group_WriterChecksPlannedPathsAndSkipsPathlessMembers()
    {
        var project = MakeProject();
        var pathless = new ProjectDefinition(VBProjectType.EXE, "Unsaved");
        var serialize = () => new GroupSerializer().Serialize(Path.Combine(TestDir, "G.vbg"), [project, pathless], project,
            pathOf: _ => @"nested\Other.rdproj");
        serialize.Should().Throw<ArgumentException>();
        new GroupSerializer().Serialize(Path.Combine(TestDir, "G.vbg"), [project, pathless], project,
            pathOf: p => ReferenceEquals(p, project) ? Path.Combine(TestDir, "Upper.VBP") : null)
            .Should().Be("VBGROUP 5.0\r\nStartupProject=Upper.VBP\r\n");
    }

    // #5274; VB6 SP6's F11 save, oracle serialization--file-format-fidelity.md, Q11.
    private const string Version4Form = "VERSION 4.00\r\n"
        + "Begin VB.Form F11 \r\n"
        + "   Caption         =   \"F11\"\r\n"
        + "   ClientHeight    =   3000\r\n"
        + "   ClientLeft      =   60\r\n"
        + "   ClientTop       =   345\r\n"
        + "   ClientWidth     =   4500\r\n"
        + "   LinkTopic       =   \"F11\"\r\n"
        + "   ScaleHeight     =   3000\r\n"
        + "   ScaleWidth      =   4500\r\n"
        + "   StartUpPosition =   3  'Windows Default\r\n"
        + "   Begin VB.CommandButton Command1 \r\n"
        + "      Caption         =   \"Command1\"\r\n"
        + "      Height          =   495\r\n"
        + "      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Top             =   240\r\n"
        + "      Width           =   1215\r\n"
        + "   End\r\n"
        + "End\r\n";

    [Fact]
    public void FormSerializer_Version4Form_AddsMeasuredPaletteMode()
    {
        var form = new FormDeserializer().Deserialize(MakeProject(), Version4Form, NullSink.Instance)!;
        form.DesignerText.Should().Be(Version4Form);
        var (written, _) = new FormSerializer().Serialize(form, "F11.frm");
        const string expected = "VERSION 5.00\r\n"
            + "Begin VB.Form F11 \r\n"
            + "   Caption         =   \"F11\"\r\n"
            + "   ClientHeight    =   3000\r\n"
            + "   ClientLeft      =   60\r\n"
            + "   ClientTop       =   345\r\n"
            + "   ClientWidth     =   4500\r\n"
            + "   LinkTopic       =   \"F11\"\r\n"
            + "   PaletteMode     =   1  'UseZOrder\r\n"
            + "   ScaleHeight     =   3000\r\n"
            + "   ScaleWidth      =   4500\r\n"
            + "   StartUpPosition =   3  'Windows Default\r\n"
            + "   Begin VB.CommandButton Command1 \r\n"
            + "      Caption         =   \"Command1\"\r\n"
            + "      Height          =   495\r\n"
            + "      Left            =   240\r\n"
            + "      TabIndex        =   0\r\n"
            + "      Top             =   240\r\n"
            + "      Width           =   1215\r\n"
            + "   End\r\n"
            + "End\r\n";
        written.Should().Be(expected);
    }

    [Fact]
    public void FormSerializer_Version5Form_DoesNotAddPaletteMode()
    {
        var input = Version4Form.Replace("VERSION 4.00", "VERSION 5.00");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "F11.frm").frmText.Should().Be(input);
    }

    [Fact]
    public void FormSerializer_Version4Form_KeepsExistingPaletteMode()
    {
        var input = Version4Form.Replace("   ScaleHeight", "   PaletteMode     =   0  'Halftone\r\n   ScaleHeight");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "F11.frm").frmText.Should()
            .Be(input.Replace("VERSION 4.00", "VERSION 5.00"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FormRoundTrip_WritesMaxButtonBeforeMdiChild(bool mdiChildFirst)
    {
        // VB6 SP6's designer save produced identical bytes from both input orders (#6859).
        const string maxButton = "   MaxButton       =   0   'False\r\n";
        const string mdiChild = "   MDIChild        =   -1  'True\r\n";
        const string expected = "VERSION 5.00\r\n"
            + "Begin VB.Form Form1 \r\n"
            + "   Caption         =   \"Form1\"\r\n"
            + "   ClientHeight    =   3000\r\n"
            + "   ClientLeft      =   60\r\n"
            + "   ClientTop       =   360\r\n"
            + "   ClientWidth     =   4800\r\n"
            + "   LinkTopic       =   \"Form1\"\r\n"
            + maxButton + mdiChild
            + "   ScaleHeight     =   3000\r\n"
            + "   ScaleWidth      =   4800\r\n"
            + "End\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\n"
            + "Attribute VB_Creatable = False\r\n"
            + "Attribute VB_PredeclaredId = True\r\n"
            + "Attribute VB_Exposed = False\r\n"
            + "Option Explicit\r\n\r\n"
            + "Private Sub Form_Load()\r\n"
            + "    Caption = \"Loaded\"\r\n"
            + "End Sub\r\n";
        var input = expected.Replace("Begin VB.Form Form1 \r\n", "Begin VB.Form Form1\r\n");
        if (mdiChildFirst)
            input = input.Replace(maxButton + mdiChild, mdiChild + maxButton);
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;

        var (written, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        written.Should().Be(expected);
        companion.Should().BeNull();
    }

    // #6385's fixture in the writer's layout. English VB6 rewrites these comments on save
    // (an-enum-comment-in-another-language-on-save.md, oracle PR #6443).
    private static readonly string LocalizedCommentForm = """
        VERSION 5.00
        Begin VB.Form Form1
           BorderStyle     =   1  'Fest Einfach
           Caption         =   "Form1"
           ClientHeight    =   1500
           ClientLeft      =   60
           ClientTop       =   360
           ClientWidth     =   3000
           LinkTopic       =   "Form1"
           ScaleHeight     =   1500
           ScaleWidth      =   3000
           StartUpPosition =   3  'Windows-Standard
        End
        Attribute VB_Name = "Form1"
        """.ReplaceLineEndings("\r\n").Replace("Begin VB.Form Form1\r\n", "Begin VB.Form Form1 \r\n");

    [Fact]
    public void FormRoundTrip_KeepsLocalizedEnumCommentsByteForByte()
    {
        var form = new FormDeserializer().Deserialize(MakeProject(), LocalizedCommentForm, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(LocalizedCommentForm);
    }

    [Fact]
    public void FormRoundTrip_ReplacesOnlyTheChangedEnumComment()
    {
        var form = new FormDeserializer().Deserialize(MakeProject(), LocalizedCommentForm, NullSink.Instance)!;
        var root = form.Components[0];
        root.SetProperty(FormProperties.FormBorderStyleProperty, VBFormBorderStyle.FixedDialog);
        FormComponentClass.Instance.ApplyDesignerConsequences(root, FormProperties.FormBorderStyleProperty);

        var (written, _) = new FormSerializer().Serialize(form, "Form1.frm");
        written.Should().Contain("   BorderStyle     =   3  'Fixed Dialog\r\n");
        written.Should().Contain("   StartUpPosition =   3  'Windows-Standard\r\n");
        written.Should().Contain("   MaxButton       =   0   'False\r\n");
    }

    [Fact]
    public void FormRoundTrip_ChangingAnEnumBackRestoresItsComment()
    {
        var form = new FormDeserializer().Deserialize(MakeProject(), LocalizedCommentForm, NullSink.Instance)!;
        var root = form.Components[0];
        root.SetProperty(FormProperties.FormBorderStyleProperty, VBFormBorderStyle.FixedDialog);
        root.SetProperty(FormProperties.FormBorderStyleProperty, VBFormBorderStyle.FixedSingle);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(LocalizedCommentForm);
    }

    [Fact]
    public void FormRoundTrip_KeepsAControlsEnumComment()
    {
        var input = Version4Form.Replace("VERSION 4.00", "VERSION 5.00")
            .Replace("      Caption", "      Appearance      =   0  'Flach\r\n      Caption");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "F11.frm").frmText.Should().Be(input);
    }

    [Fact]
    public void FormRoundTrip_KeepsAMenusBooleanCommentUntilItsValueChanges()
    {
        // Synthetic comment text exercises spaces, a second apostrophe and a non-ASCII character.
        const string original = "      Checked         =   -1  ' Später's text  \r\n";
        var input = LocalizedCommentForm.Replace("End\r\n", "   Begin VB.Menu Menu1 \r\n"
            + "      Caption         =   \"Menu1\"\r\n" + original + "   End\r\nEnd\r\n");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain(original);
        form.Components[1].SetProperty(VBProperties.CheckedProperty, false);
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Contain("      Checked         =   0   'False\r\n");
    }

    [Fact]
    public void FormRoundTrip_KeepsAMenusNegotiatePositionComment()
    {
        const string original = "      NegotiatePosition=   1  'Links\r\n";
        var input = LocalizedCommentForm.Replace("End\r\n", "   Begin VB.Menu Menu1 \r\n"
            + "      Caption         =   \"Menu1\"\r\n" + original + "   End\r\nEnd\r\n");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain(original);
    }

    [Fact]
    public void FormRoundTrip_KeepsTheLockControlsComment()
    {
        const string original = "   LockControls    =   -1  'Locked\r\n";
        var input = LocalizedCommentForm.Replace("   ScaleHeight", original + "   ScaleHeight");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain(original);
    }

    [Fact]
    public void FormRoundTrip_KeepsTheLineDrawModeComment()
    {
        const string original = "      DrawMode        =   7  'Custom text\r\n";
        var input = LocalizedCommentForm.Replace("End\r\n",
            "   Begin VB.Line Line1 \r\n" + original + "   End\r\nEnd\r\n");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain(original);
    }

    [Theory]
    [InlineData("MSComctlLib.TabStrip", "MultiRow", "-1  ")]
    [InlineData("MSMask.MaskEdBox", "AllowPrompt", "-1  ")]
    [InlineData("RichTextLib.RichTextBox", "Enabled", "0   ")]
    public void FormRoundTrip_KeepsAnInBoxControlsBooleanComment(string type, string property, string value)
    {
        var original = $"      {property.PadRight(16)}=   {value}'Custom text\r\n";
        const string dimensions = "      Height = 1500\r\n      Width = 3000\r\n"
            + "      _ExtentX = 5292\r\n      _ExtentY = 2646\r\n";
        var input = LocalizedCommentForm.Replace("End\r\n",
            $"   Begin {type} Control1 \r\n" + dimensions + original + "   End\r\nEnd\r\n");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain(original);
    }

    [Fact]
    public void FormRoundTrip_KeepsEnglishEnumCommentsByteForByte()
    {
        var input = LocalizedCommentForm.Replace("Fest Einfach", "Fixed Single")
            .Replace("Windows-Standard", "Windows Default");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(input);
    }

    [Fact]
    public void FormRoundTrip_UsesTheEnglishCommentWhenTheLastAssignmentHasNone()
    {
        var input = LocalizedCommentForm.Replace("'Fest Einfach\r\n", "'Fest Einfach\r\n   borderstyle = 1\r\n");
        var form = new FormDeserializer().Deserialize(MakeProject(), input, NullSink.Instance)!;
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Contain("   BorderStyle     =   1  'Fixed Single\r\n");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    // Use an OS-native temp directory so Path.GetDirectoryName / Path.GetRelativePath behave on every
    // platform. Hardcoded Windows paths (C:\test\...) are not parsed as paths on Linux — '\' is an
    // ordinary filename char there, so GetDirectoryName returns "" and GetRelativePath throws.
    private static readonly string TestDir = Path.Combine(Path.GetTempPath(), "hexide-test");

    private static ProjectDefinition MakeProject(string name = "TestProject")
    {
        var p = new ProjectDefinition(VBProjectType.EXE, name);
        p.AbsolutePath = Path.Combine(TestDir, name + ".vbp");
        return p;
    }

    private static ModuleDefinition AddModule(ProjectDefinition project, string name, ModuleKind kind)
    {
        var m = new ModuleDefinition(project, name, kind);
        m.AbsolutePath = Path.Combine(TestDir, name + kind switch
        {
            ModuleKind.ClassModule  => ".cls",
            ModuleKind.UserControl  => ".ctl",
            ModuleKind.PropertyPage => ".pag",
            _                       => ".bas"
        });
        project.AddModule(m);
        return m;
    }

    private static (string vbp, SerializedProject deserialized) RoundTripProject(ProjectDefinition project)
    {
        var serializer   = new ProjectSerializer();
        var deserializer = new ProjectDeserializer();
        var vbp = serializer.Serialize(project, project.AbsolutePath!);
        var deserialized = deserializer.Deserialize(vbp, NullSink.Instance);
        return (vbp, deserialized);
    }

    private class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string error) { }
    }

    // Bug-hunt LOW: a corrupt/truncated .vbp value that is a lone `"` both starts and ends with `"`, so
    // Substring(1, -1) threw ArgumentOutOfRangeException and aborted the whole project open.
    [Fact]
    public void ProjectDeserializer_LoneQuoteValue_DoesNotThrow()
    {
        var deserializer = new ProjectDeserializer();
        var act = () => deserializer.Deserialize("Type=Exe\nHelpFile=\"\n", NullSink.Instance);
        act.Should().NotThrow();
    }

    // Bug-hunt LOW: a crafted .frx blob length near int.MaxValue overflowed `pos + length`, defeating the bound and
    // allocating ~2 GB. The impossible length must be rejected without allocating.
    [Fact]
    public void FrxDeserializer_HugeBlobLength_IsRejected_NotAllocated()
    {
        var crafted = new byte[8];
        System.BitConverter.GetBytes(int.MaxValue).CopyTo(crafted, 0);   // length prefix = int.MaxValue, tiny payload

        var blobs = FrxDeserializer.Read(crafted);

        blobs.Should().BeEmpty();
    }

    // ── ProjectSerializer: key names ─────────────────────────────────────────

    [Fact]
    public void ProjectSerializer_StandardModule_WritesModuleKey()
    {
        var p = MakeProject();
        AddModule(p, "Module1", ModuleKind.StandardModule);
        var (vbp, _) = RoundTripProject(p);
        vbp.Should().Contain("Module=Module1;");
    }

    [Fact]
    public void ProjectSerializer_ClassModule_WritesClassKey()
    {
        var p = MakeProject();
        AddModule(p, "Class1", ModuleKind.ClassModule);
        var (vbp, _) = RoundTripProject(p);
        vbp.Should().Contain("Class=Class1;");
    }

    // These two asked for the wrong thing until 2026-09-20. They asserted `UserControl=UserControl1;` —
    // the `Name; File` shape the code emitted — and VB6 reads that whole value as a filename, so every
    // project HexIDE saved with a UserControl or a PropertyPage in it was unopenable (hexide-io/HexIDE#483,
    // measured in docs/vb6-fidelity-oracle/a-vbp-item-line-has-two-shapes-and-the-keys-do-not-agree-on-which.md). The assertion certified the defect for as long as it
    // existed, which is what an expectation written from the code rather than from the compiler does.
    // ProjectItemLineShapeTests carries the rule for all four keys.

    [Fact]
    public void ProjectSerializer_UserControl_WritesUserControlKey()
    {
        var p = MakeProject();
        AddModule(p, "UserControl1", ModuleKind.UserControl);
        var (vbp, _) = RoundTripProject(p);
        vbp.Should().Contain("UserControl=UserControl1.ctl");
        vbp.Should().NotContain("UserControl1;", "VB6 takes the whole value on this key as a filename");
        vbp.Should().NotContain("Module=UserControl1");
    }

    [Fact]
    public void ProjectSerializer_PropertyPage_WritesPropertyPageKey()
    {
        var p = MakeProject();
        AddModule(p, "PropPage1", ModuleKind.PropertyPage);
        var (vbp, _) = RoundTripProject(p);
        vbp.Should().Contain("PropertyPage=PropPage1.pag");
        vbp.Should().NotContain("PropPage1;", "VB6 takes the whole value on this key as a filename");
        vbp.Should().NotContain("Module=PropPage1");
    }

    // ── ProjectDeserializer: kind round-trips ─────────────────────────────────

    [Fact]
    public void ProjectSerializer_UserControl_RoundTripsKind()
    {
        var p = MakeProject();
        AddModule(p, "UserControl1", ModuleKind.UserControl);
        var (_, deserialized) = RoundTripProject(p);
        var (name, _, kind) = deserialized.RelativeModulePaths.Single();
        kind.Should().Be(ModuleKind.UserControl);
        name.Should().Be("UserControl1");
    }

    [Fact]
    public void ProjectSerializer_PropertyPage_RoundTripsKind()
    {
        var p = MakeProject();
        AddModule(p, "PropPage1", ModuleKind.PropertyPage);
        var (_, deserialized) = RoundTripProject(p);
        var (_, _, kind) = deserialized.RelativeModulePaths.Single();
        kind.Should().Be(ModuleKind.PropertyPage);
    }

    [Fact]
    public void ProjectSerializer_MixedModuleKinds_AllRoundTrip()
    {
        var p = MakeProject();
        AddModule(p, "Module1",      ModuleKind.StandardModule);
        AddModule(p, "Class1",       ModuleKind.ClassModule);
        AddModule(p, "UserControl1", ModuleKind.UserControl);
        AddModule(p, "PropPage1",    ModuleKind.PropertyPage);

        var (_, deserialized) = RoundTripProject(p);

        deserialized.RelativeModulePaths.Should().HaveCount(4);
        deserialized.RelativeModulePaths.Should().Contain(x => x.Name == "Module1"      && x.Kind == ModuleKind.StandardModule);
        deserialized.RelativeModulePaths.Should().Contain(x => x.Name == "Class1"       && x.Kind == ModuleKind.ClassModule);
        deserialized.RelativeModulePaths.Should().Contain(x => x.Name == "UserControl1" && x.Kind == ModuleKind.UserControl);
        deserialized.RelativeModulePaths.Should().Contain(x => x.Name == "PropPage1"    && x.Kind == ModuleKind.PropertyPage);
    }

    // ── FormSerializer: UserControl .ctl output ───────────────────────────────

    [Fact]
    public void FormSerializer_UserControl_ProducesUserControlHeader()
    {
        var p       = MakeProject();
        var formPart = new FormDefinition(p, FormComponentClass.Instance, "UserControl1");
        formPart.UpdateRootTypeName("VB.UserControl");

        var serializer = new FormSerializer();
        var (ctl, _) = serializer.Serialize(formPart, "UserControl code here", "UserControl1.ctl");

        ctl.Should().Contain("Begin VB.UserControl UserControl1");
        ctl.Should().Contain("UserControl code here");
    }

    [Fact]
    public void FormSerializer_UserControl_UsesExplicitCodeNotFormPartCode()
    {
        var p       = MakeProject();
        var formPart = new FormDefinition(p, FormComponentClass.Instance, "UserControl1");
        formPart.UpdateRootTypeName("VB.UserControl");
        formPart.UpdateCode("old FormPart code");

        var serializer = new FormSerializer();
        var (ctl, _) = serializer.Serialize(formPart, "fresh module code", "UserControl1.ctl");

        ctl.Should().Contain("fresh module code");
        ctl.Should().NotContain("old FormPart code");
    }

    // ── FormSerializer + FormDeserializer: full .ctl round-trip ──────────────

    [Fact]
    public void FormSerializer_UserControl_RoundTrips_RootTypeName()
    {
        var p       = MakeProject();
        var formPart = new FormDefinition(p, FormComponentClass.Instance, "UserControl1");
        formPart.UpdateRootTypeName("VB.UserControl");

        var serializer   = new FormSerializer();
        var deserializer = new FormDeserializer();

        var (ctl, _) = serializer.Serialize(formPart, "Attribute VB_Name = \"UserControl1\"", "UserControl1.ctl");
        var result = deserializer.Deserialize(p, ctl, NullSink.Instance);

        result.Should().NotBeNull();
        result!.RootVBTypeName.Should().Be("VB.UserControl");
    }

    [Fact]
    public void FormSerializer_UserControl_RoundTrips_ChildControl()
    {
        var p       = MakeProject();
        var formPart = new FormDefinition(p, FormComponentClass.Instance, "UserControl1");
        formPart.UpdateRootTypeName("VB.UserControl");

        var label = new ComponentInstance(LabelComponentClass.Instance, "Label1")
            .SetProperty(VBProperties.CaptionProperty, "Hello");
        formPart.UpdateComponents([formPart.Components[0], label]);

        var serializer   = new FormSerializer();
        var deserializer = new FormDeserializer();

        var (ctl, _) = serializer.Serialize(formPart, "Attribute VB_Name = \"UserControl1\"", "UserControl1.ctl");
        var result = deserializer.Deserialize(p, ctl, NullSink.Instance);

        result.Should().NotBeNull();
        result!.Components.Should().HaveCount(2);
        var deserializedLabel = result.Components.FirstOrDefault(c => c.BaseClass is LabelComponentClass);
        deserializedLabel.Should().NotBeNull();
        deserializedLabel!.GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("Hello");
    }

    [Fact]
    public void A_new_Timer_has_zero_Interval()
    {
        var timer = new ComponentInstance(TimerComponentClass.Instance, "Timer1");
        timer.GetPropertyOrDefault(VBProperties.IntervalProperty).Should().Be(0);
    }

    [Fact]
    public void A_Timer_writes_only_a_nonzero_Interval_and_round_trips()
    {
        foreach (var interval in new[] { 0, 1000 })
        {
            var form = new FormDefinition(MakeProject(), FormComponentClass.Instance, "Form1");
            var timer = new ComponentInstance(TimerComponentClass.Instance, "Timer1")
                .SetProperty(VBProperties.IntervalProperty, interval);
            form.UpdateComponents([form.Components[0], timer]);

            var (written, _) = new FormSerializer().Serialize(form, "Form1.frm");
            if (interval == 0)
                written.Should().NotContain("Interval");
            else
                written.Should().Contain("Interval        =   1000");
            var loaded = new FormDeserializer().Deserialize(MakeProject(), written, NullSink.Instance)!;
            loaded.Components.Single(c => c.BaseClass is TimerComponentClass)
                .GetPropertyOrDefault(VBProperties.IntervalProperty).Should().Be(interval);
            var (again, _) = new FormSerializer().Serialize(loaded, "Form1.frm");
            again.Should().Be(written);
        }
    }

    [Fact]
    public void FormSerializer_Timer_OmitsWidthHeightVisible()
    {
        // A VB6 Timer is invisible — emitting Width/Height/Visible makes vb6.exe reject the .frm
        // ("property name Width in Timer0 is invalid"). It keeps Left/Top (the designer icon position).
        var p = MakeProject();
        var form = new FormDefinition(p, FormComponentClass.Instance, "Form1");
        var timer = new ComponentInstance(TimerComponentClass.Instance, "Timer0")
            .SetProperty(VBProperties.LeftProperty, 300.0)
            .SetProperty(VBProperties.TopProperty, 300.0)
            .SetProperty(VBProperties.WidthProperty, 480.0)
            .SetProperty(VBProperties.HeightProperty, 480.0);
        form.UpdateComponents([form.Components[0], timer]);

        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");

        var begin = frm.IndexOf("Begin VB.Timer");
        begin.Should().BeGreaterThan(-1);
        var timerBlock = frm[begin..frm.IndexOf("End", begin)];
        timerBlock.Should().Contain("Left");
        timerBlock.Should().NotContain("Width");
        timerBlock.Should().NotContain("Height");
        timerBlock.Should().NotContain("Visible");
    }

    [Fact]
    public void FormSerializer_ListBox_MultiSelect_RoundTripsAsVb6WroteIt()
    {
        // The three lists of a form the VB6 IDE re-saved (#1413): it wrote 1 and 2 with their names, between Left and
        // TabIndex, and dropped 0. Each list's block is written back as it was read.
        const string lists = "   Begin VB.ListBox List3 \r\n      Height          =   1815\r\n      Left            =   4000\r\n"
                           + "      TabIndex        =   2\r\n      Top             =   120\r\n      Width           =   1500\r\n   End\r\n"
                           + "   Begin VB.ListBox List2 \r\n      Height          =   1815\r\n      Left            =   2000\r\n"
                           + "      MultiSelect     =   2  'Extended\r\n      TabIndex        =   1\r\n      Top             =   120\r\n"
                           + "      Width           =   1500\r\n   End\r\n"
                           + "   Begin VB.ListBox List1 \r\n      Height          =   1815\r\n      Left            =   120\r\n"
                           + "      MultiSelect     =   1  'Simple\r\n      TabIndex        =   0\r\n      Top             =   120\r\n"
                           + "      Width           =   1500\r\n   End\r\n";
        var frm = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Save\"\r\n   ClientHeight    =   2400\r\n"
                  + "   ClientLeft      =   60\r\n   ClientTop       =   405\r\n   ClientWidth     =   6000\r\n   LinkTopic       =   \"Form1\"\r\n"
                  + "   ScaleHeight     =   2400\r\n   ScaleWidth      =   6000\r\n" + lists + "End\r\nAttribute VB_Name = \"Form1\"\r\n";
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, frm, NullSink.Instance)!;

        var (written, _) = new FormSerializer().Serialize(form, "Form1.frm");

        written.Should().Contain(lists);
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "List2")
            .GetPropertyOrDefault(VBProperties.MultiSelectProperty).Should().Be(VBMultiSelect.Extended);
    }

    [Theory]
    [InlineData("Form", "Form1", "   Caption         =   \"Form1\"\r\n   ClientHeight    =   1200\r\n   ClientLeft      =   120\r\n"
                + "   ClientTop       =   465\r\n   ClientWidth     =   2400\r\n   Enabled         =   0   'False\r\n"
                + "   LinkTopic       =   \"Form1\"\r\n   ScaleHeight     =   1200\r\n   ScaleWidth      =   2400\r\n", "Form1.frm")]
    [InlineData("UserControl", "Gauge", "   ClientHeight    =   600\r\n   ClientLeft      =   0\r\n   ClientTop       =   0\r\n"
                + "   ClientWidth     =   1200\r\n   Enabled         =   0   'False\r\n   ScaleHeight     =   600\r\n"
                + "   ScaleWidth      =   1200\r\n", "Gauge.ctl")]
    public void A_form_or_UserControl_saved_disabled_is_written_back_as_it_was(string kind, string name, string properties, string file)
    {
        // Enabled is declared on the form's designer half now, which a UserControl's shares, so it runs (#1101). The line
        // it was read from must still come back in its sorted place.
        var block = $"Begin VB.{kind} {name} \r\n{properties}End\r\n";
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, $"VERSION 5.00\r\n{block}Attribute VB_Name = \"{name}\"\r\n", NullSink.Instance)!;

        var (written, _) = new FormSerializer().Serialize(form, file);

        written.Should().Contain(block);
        form.Components.Single(c => c.BaseClass is FormComponentClass)
            .GetPropertyOrDefault(VBProperties.EnabledProperty).Should().BeFalse();
    }

    // ── Unknown preservation: .vbp ────────────────────────────────────────────

    private static ProjectDefinition ProjectFromSerialized(SerializedProject sp)
    {
        var p = new ProjectDefinition(sp.ProjectType, sp.Name ?? "TestProject");
        p.AbsolutePath = Path.Combine(TestDir, (sp.Name ?? "TestProject") + ".vbp");
        // Mirror the real loader (ProjectService) so full open->save round-trip tests are faithful.
        foreach (var r in sp.References)
            p.AddReference(r);
        foreach (var path in sp.RelativeFormPaths)
            p.AddForm(new FormDefinition(p, FormComponentClass.Instance, SerializedProject.FileNameWithoutExtensionOf(path))
            {
                AbsolutePath = Path.Combine(TestDir, SerializedProject.ToHostPath(path)),
            });
        foreach (var (name, path, kind) in sp.RelativeModulePaths)
            p.AddModule(new ModuleDefinition(p, name, kind)
            {
                AbsolutePath = Path.Combine(TestDir, SerializedProject.ToHostPath(path)),
            });
        p.StartupForm = p.Forms.FirstOrDefault(f => f.Name == sp.StartupFormName);
        p.UnknownPreSectionLines.AddRange(sp.UnknownPreSectionLines);
        p.KnownLineKeys.AddRange(sp.KnownLineKeys);
        for (var i = 0; i < sp.PreservedItemLines.Count; i++)
            p.PreserveItemLine(sp.PreservedItemLines[i], sp.PreservedItemLineSlots[i]);
        p.StartupFormName = sp.StartupFormName;
        p.Description = sp.Description ?? "";
        p.ExtensionTail = sp.ExtensionTail;
        return p;
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void OleExe_save_adds_missing_Retained_in_the_measured_place(string newline)
    {
        var source = "Type=OleExe\r\nName=\"TestProject\"\r\nUnattended=0\r\nThreadPerObject=0\r\nMaxNumberOfThreads=1\r\n";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(source.ReplaceLineEndings(newline), NullSink.Instance));
        var expected = source.Replace("Unattended=0\r\n", "Unattended=0\r\nRetained=0\r\n");

        var saved = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        saved.Should().Be(expected);
        var reloaded = ProjectFromSerialized(new ProjectDeserializer().Deserialize(saved, NullSink.Instance));
        new ProjectSerializer().Serialize(reloaded, reloaded.AbsolutePath!).Should().Be(expected);
    }

    [Theory]
    [InlineData("Exe", "Unattended=0\r\nThreadPerObject=0\r\n")]
    [InlineData("OleDll", "Unattended=0\r\nThreadPerObject=0\r\n")]
    [InlineData("Control", "Unattended=0\r\nThreadPerObject=0\r\n")]
    [InlineData("OleExe", "Unattended=0\r\nRetained=1\r\nThreadPerObject=0\r\n")]
    [InlineData("OleExe", "Retained=0\r\nUnattended=0\r\nThreadPerObject=0\r\n")]
    [InlineData("OleExe", "ThreadPerObject=0\r\nUnattended=0\r\n")]
    [InlineData("OleExe", "Unattended=0\r\n")]
    [InlineData("OleExe", "ThreadPerObject=0\r\n")]
    [InlineData("OleExe", "Unattended=0\r\nOther=0\r\nThreadPerObject=0\r\n")]
    public void Retained_save_leaves_other_types_and_unmeasured_layouts_unchanged(string type, string settings)
    {
        var source = $"Type={type}\r\nName=\"TestProject\"\r\n{settings}";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(source, NullSink.Instance));

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should().Be(source);
    }

    // #6863, VB6 SP6 Save Project measurements in oracle PR #6870.
    [Theory]
    [InlineData("", "Form=Form1.frm\r\nForm=Form2.frm\r\n")]
    [InlineData("Type=Exe\r\n", "Form=Form1.frm\r\nModule=Module1; Module1.bas\r\n")]
    public async Task Missing_startup_and_icon_save_the_startup_form_in_both_lines(string type, string members)
    {
        const string name = "Name=\"TestProject\"\r\n";

        var saved = await SaveStartupProject(type + members + name);

        saved.Should().Be("Type=Exe\r\n" + members + "IconForm=\"Form1\"\r\nStartup=\"Form1\"\r\n" + name);
    }

    [Fact]
    public async Task A_module_only_project_without_startup_saves_without_an_icon_form()
    {
        const string source = "Module=Module1; Module1.bas\r\nName=\"TestProject\"\r\n";

        var saved = await SaveStartupProject(source);

        // VB6 writes Startup="Sub Main" here. #6863 leaves HexIDE's implicit Sub Main handling for a separate fix.
        saved.Should().Be("Type=Exe\r\n" + source);
    }

    [Theory]
    [InlineData("IconForm=\"Form2\"\r\n", "IconForm=\"Form2\"\r\nStartup=\"Form1\"\r\n")]
    [InlineData("Startup=\"Form2\"\r\n", "Startup=\"Form2\"\r\n")]
    [InlineData("Startup=\"Sub Main\"\r\n", "Startup=\"Sub Main\"\r\n")]
    public async Task A_read_icon_or_startup_line_suppresses_a_default_icon_form(string settings, string expected)
    {
        const string forms = "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\n";
        const string name = "Name=\"TestProject\"\r\n";

        var saved = await SaveStartupProject(forms + settings + name);

        saved.Should().Be(forms + expected + name);
    }

    [Fact]
    public async Task The_default_icon_form_survives_reload_and_resave()
    {
        const string source = "Form=Form1.frm\r\nForm=Form2.frm\r\nName=\"TestProject\"\r\n";
        var saved = await SaveStartupProject(Encoding.ASCII.GetBytes(source));

        (await SaveStartupProject(saved)).Should().Equal(saved);
    }

    [Fact]
    public void A_project_created_in_HexIDE_saves_without_an_icon_form()
    {
        var project = MakeProject();
        project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form1")
        {
            AbsolutePath = Path.Combine(TestDir, "Form1.frm"),
        });
        // A save can pin the kept-line directory (#737) even when the project was never read.
        project.ItemLinesDirectory = TestDir;

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should()
            .Be("Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"TestProject\"\r\n");
    }

    private static async Task<string> SaveStartupProject(string source) =>
        Encoding.ASCII.GetString(await SaveStartupProject(Encoding.ASCII.GetBytes(source)));

    private static async Task<byte[]> SaveStartupProject(byte[] source)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-vbp-startup-");
        try
        {
            foreach (var form in new[] { "Form1", "Form2" })
                File.WriteAllText(Path.Combine(directory.FullName, form + ".frm"),
                    $"VERSION 5.00\r\nBegin VB.Form {form}\r\nEnd\r\nAttribute VB_Name = \"{form}\"\r\n");
            File.WriteAllText(Path.Combine(directory.FullName, "Module1.bas"),
                "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
            var path = Path.Combine(directory.FullName, "TestProject.vbp");
            File.WriteAllBytes(path, source);

            var result = await new ProjectLoader().LoadAsync(path, NullSink.Instance);
            var saved = new ProjectSerializer().Serialize(result.Project, path);
            return Vb6TextFile.EncodeDocument(path, saved, result.Project.TextEncoding);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("Form=Form1.frm\r\nObject=kept\r\nReference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##OLE Automation\r\n", false)]
    [InlineData("Form=Form1.frm\r\nObject=between\r\nModule=Module1; Module1.bas\r\n", false)]
    [InlineData("Designer=Probe.dsr\r\nReference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##OLE Automation\r\n", false)]
    [InlineData("Module=Module1; Module1.bas\r\nForm=Form1.frm\r\n", false)]
    [InlineData("Form=Form1.frm\r\nReference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##OLE Automation\r\n", true)]
    public void Project_unedited_save_keeps_read_order(string items, bool rename)
    {
        var original = "Type=Exe\r\n" + items + "Name=\"TestProject\"\r\nStartup=\"(None)\"\r\n";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(original, NullSink.Instance));
        if (rename)
            project.Forms[0].AbsolutePath = Path.Combine(TestDir, "Saved.frm");

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should()
            .Be(rename ? original.Replace("Form1.frm", "Saved.frm") : original);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Project_slots_handle_added_and_removed_items(bool remove)
    {
        const string original = "Type=Exe\r\nName=\"TestProject\"\r\nModule=Module1; Module1.bas\r\nObject=kept\r\nForm=Form1.frm\r\nStartup=\"(None)\"\r\n";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(original, NullSink.Instance));
        if (remove)
            project.DeleteModule(project.Modules[0]);
        else
            project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form2")
            {
                AbsolutePath = Path.Combine(TestDir, "Form2.frm"),
            });
        project.StartupForm = null;
        var expected = remove
            ? "Type=Exe\r\nName=\"TestProject\"\r\nForm=Form1.frm\r\nObject=kept\r\nStartup=\"(None)\"\r\n"
            : original.Replace("Form=Form1.frm\r\n", "Form=Form1.frm\r\nForm=Form2.frm\r\n");

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should().Be(expected);
    }

    [Fact]
    public void Interleaved_library_and_group_project_references_keep_their_exact_lines()
    {
        // Line measured on VB6 SP6 in #4899 / oracle PR #4900; preservation already worked before #4899.
        const string original = "Type=Exe\r\n"
            + "Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##First\r\n"
            + "Reference=*\\A..\\Lib\\Lib.vbp\r\n"
            + "Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##Last\r\n"
            + "Reference=*\\A..\\Other\\Other.vbp\r\nName=\"TestProject\"\r\n";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(original, NullSink.Instance));

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should().Be(original);
        project.References.Select(r => r.Name).Should().Equal("First", "Last");
    }

    [Fact]
    public void An_unsupported_item_keeps_its_slot_before_loaded_members()
    {
        const string original = "Type=Exe\r\nUserDocument=Doc1.dob\r\nObject=kept\r\nModule=Module1; Module1.bas\r\nName=\"TestProject\"\r\n";
        var project = ProjectFromSerialized(new ProjectDeserializer().Deserialize(original, NullSink.Instance));

        new ProjectSerializer().Serialize(project, project.AbsolutePath!).Should().Be(original);
    }

    [Fact]
    public void ProjectDeserializer_UnknownScalarKey_IsCaptured()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\nSomeUnknownKey=SomeValue\r\nStartup=Form1\r\n";
        var deserialized = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        deserialized.UnknownPreSectionLines.Should().ContainSingle();
        deserialized.UnknownPreSectionLines[0].RawLine.Should().Be("SomeUnknownKey=SomeValue");
    }

    [Fact]
    public void ProjectSerializer_UnknownScalarKey_IsEmittedInOutput()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\nSomeUnknownKey=SomeValue\r\nStartup=Form1\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);
        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);
        output.Should().Contain("SomeUnknownKey=SomeValue");
    }

    [Fact]
    public void ProjectSerializer_UnknownScalarKey_PositionPreservedRelativeToKnownKeys()
    {
        // The input is written in VB6's own key order — Type first, Name last — because that is the order
        // the writer now emits and the order PositionHint is counted against. The unknown key sits between
        // them and must come back between them.
        var vbp = "Type=Exe\r\nSomeUnknownKey=SomeValue\r\nStartup=Form1\r\nName=TestProject\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);
        project.StartupForm = null; // ensure Startup key is written
        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        var typeIdx    = output.IndexOf("Type=Exe");
        var unknownIdx = output.IndexOf("SomeUnknownKey=SomeValue");
        var nameIdx    = output.IndexOf("Name=\"TestProject\"");

        typeIdx.Should().BeGreaterThan(-1, "Type is written as VB6 spells it — Exe, not EXE");
        unknownIdx.Should().BeGreaterThan(typeIdx);
        nameIdx.Should().BeGreaterThan(unknownIdx, "Name comes last of the known keys, as VB6 writes it");

        // And the whole thing round-trips, which is the property the index checks only approximate.
        output.Should().Be(vbp.Replace("Name=TestProject", "Name=\"TestProject\"")
                              .Replace("Startup=Form1", "Startup=\"Form1\""));
    }

    [Fact]
    public void ProjectDeserializer_ExtensionSection_IsCapturedAsVerbatimTail()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\n[CodeSMART]\r\nSomeAddinSetting=Value\r\n";
        var deserialized = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        deserialized.ExtensionTail.Should().Contain("[CodeSMART]");
        deserialized.ExtensionTail.Should().Contain("SomeAddinSetting=Value");
    }

    [Fact]
    public void ProjectSerializer_ExtensionSection_IsAppendedLastVerbatim()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\n[CodeSMART]\r\nSomeAddinSetting=Value\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);
        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain("[CodeSMART]");
        output.Should().Contain("SomeAddinSetting=Value");
        // Extension section must appear after all known keys
        var nameIdx      = output.IndexOf("Name=");
        var extensionIdx = output.IndexOf("[CodeSMART]");
        extensionIdx.Should().BeGreaterThan(nameIdx);
    }

    [Fact]
    public void ProjectSerializer_Name_WritesQuotedAndEscaped()
    {
        var project = MakeProject("My \"Quoted\" Project");
        var serializer = new ProjectSerializer();
        var output = serializer.Serialize(project, project.AbsolutePath!);

        output.Should().Contain("Name=\"My \"\"Quoted\"\" Project\"");

        var deserialized = new ProjectDeserializer().Deserialize(output, NullSink.Instance);
        deserialized.Name.Should().Be("My \"Quoted\" Project");
    }

    [Fact]
    public void ProjectDeserializer_NoUnknowns_ExtensionTailIsNull()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\n";
        var deserialized = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        deserialized.UnknownPreSectionLines.Should().BeEmpty();
        deserialized.ExtensionTail.Should().BeNullOrEmpty();
    }

    // ── References: VB6 reference line format (*\G{GUID}#Ver#LCID#Path#Name) ───

    // Measured by vb6.exe SP6: docs/vb6-fidelity-oracle/a-references-lcid-is-lowercase-hex.md.
    [Theory]
    [InlineData("0", 0, "0")]
    [InlineData("9", 9, "9")]
    [InlineData("409", 1033, "409")]
    [InlineData("c0a", 3082, "c0a")]
    [InlineData("C09", 3081, "c09")]
    public void ProjectRoundTrip_ReferenceLcid_ReadsHexAndWritesLowercase(string input, int expected, string output)
    {
        const string prefix = "Reference=*\\G{11111111-0000-0000-0000-000000000001}#1.0#";
        const string suffix = "#libs\\probe.tlb#Probe Library";
        var sp = new ProjectDeserializer().Deserialize(prefix + input + suffix + "\r\n", NullSink.Instance);

        sp.References.Should().ContainSingle().Which.Lcid.Should().Be(expected);
        var project = ProjectFromSerialized(sp);
        var text = new ProjectSerializer().Serialize(project, project.AbsolutePath!);
        text.ReplaceLineEndings("\n").Split('\n').Where(line => line.StartsWith("Reference="))
            .Should().Equal(prefix + output + suffix);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(9, "9")]
    [InlineData(1033, "409")]
    [InlineData(3082, "c0a")]
    [InlineData(3081, "c09")]
    public void ProjectSerializer_ReferenceLcid_WritesUnpaddedHex(int lcid, string expected)
    {
        var project = MakeProject();
        project.AddReference(new VbReference(
            "{11111111-0000-0000-0000-000000000001}", "1.0", lcid, null, "Probe Library"));

        var text = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        text.Should().Contain($"#1.0#{expected}##Probe Library");
    }

    [Fact]
    public void ProjectSerializer_Reference_IncludesName()
    {
        // Regression: a name-less reference line ("...#0#") makes vb6.exe /make fail with
        // "could not be loaded" — even though the GUID resolves via the registry. The trailing
        // #Name is required; LibPath may be empty (VB6 resolves the typelib from the GUID).
        var project = MakeProject();
        project.AddReference(new VbReference(
            "{00020430-0000-0000-C000-000000000046}", "2.0", 0, null, "OLE Automation"));

        var (vbp, _) = RoundTripProject(project);

        vbp.Should().Contain("Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##OLE Automation");
    }

    [Fact]
    public void ProjectSerializer_Reference_RoundTripsNameAndPath()
    {
        var project = MakeProject();
        project.AbsolutePath = @"C:\work\probe\TestProject.vbp";
        project.AddReference(new VbReference(
            "{11111111-0000-0000-0000-000000000001}", "1.5", 0, @"C:\libs\foo.tlb", "Foo Library"));

        var (_, deserialized) = RoundTripProject(project);

        var r = deserialized.References.Single();
        r.Guid.Should().Be("{11111111-0000-0000-0000-000000000001}");
        r.Version.Should().Be("1.5");
        // VB6 saves a same-drive absolute path relative to the project (#2274).
        r.LibPath.Should().Be(@"..\..\libs\foo.tlb");
        r.Name.Should().Be("Foo Library");
    }

    [Fact]
    public void ProjectDeserializer_Reference_WithPathAndName_ParsesBoth()
    {
        var vbp = "Name=TestProject\r\nType=EXE\r\n" +
            "Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\SysWOW64\\stdole2.tlb#OLE Automation\r\n";
        var deserialized = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var r = deserialized.References.Single();
        r.LibPath.Should().Be(@"C:\Windows\SysWOW64\stdole2.tlb");
        r.Name.Should().Be("OLE Automation");
    }

    // ── Dependency preservation: missing deps / other machines must not corrupt the .vbp ──

    [Fact]
    public void ProjectRoundTrip_UnresolvableReference_IsPreserved()
    {
        // An unresolved reference on another drive survives open->save unchanged (#2274).
        // It is carried as data and never resolved at load time.
        const string refLine =
            "Reference=*\\G{DEADBEEF-0000-0000-0000-000000000001}#1.0#0#X:\\nope\\missing.tlb#Missing Library";
        var vbp = "Name=TestProject\r\nType=EXE\r\n" + refLine + "\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);
        project.AbsolutePath = @"C:\work\probe\TestProject.vbp";

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain(refLine);
    }

    [Fact]
    public void ProjectRoundTrip_ObjectComponentLine_IsPreservedVerbatim()
    {
        // ActiveX component (OCX) lines (Object=...) are not modelled; they must be carried verbatim
        // as unknowns so a project depending on an uninstalled OCX is not corrupted on save.
        const string objectLine = "Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX";
        var vbp = "Name=TestProject\r\nType=EXE\r\n" + objectLine + "\r\nStartup=Form1\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain(objectLine);
    }

    [Fact]
    public void ProjectRoundTrip_UnparseableReferenceLine_IsPreservedNotDropped()
    {
        // A Reference line in an unexpected format must be preserved verbatim, never silently dropped.
        const string weird = "Reference=#unexpected-format-no-guid#";
        var vbp = "Name=TestProject\r\nType=EXE\r\n" + weird + "\r\nStartup=Form1\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);
        var project = ProjectFromSerialized(sp);

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain(weird);
    }

    [Fact]
    public void ProjectRoundTrip_UserDocument_SurvivesAndStillWarns()
    {
        // ActiveX Documents (.dob) are unsupported — the warning intent must still be recorded — but the
        // line must survive the round-trip rather than being silently dropped.
        const string udLine = "UserDocument=Document1; src\\Document1.dob";
        var vbp = "Name=TestProject\r\nType=EXE\r\n" + udLine + "\r\nStartup=Form1\r\n";
        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);

        sp.SkippedUserDocumentPaths.Should().ContainSingle(); // unsupported-warning intent preserved

        var project = ProjectFromSerialized(sp);
        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);
        output.Should().Contain(udLine);                      // ...and the entry survives
    }

    [Fact]
    public void ProjectSerializer_PreservedItemLines_AreEmittedVerbatim()
    {
        // The loader records missing-file forms (and the deserializer records UserDocuments) as preserved
        // item lines; the serializer must re-emit them so missing nodes are never dropped on save.
        var project = MakeProject();
        project.PreservedItemLines.Add("Form=MissingForm.frm");
        project.PreservedItemLines.Add("UserDocument=Doc1; Doc1.dob");

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain("Form=MissingForm.frm");
        output.Should().Contain("UserDocument=Doc1; Doc1.dob");
    }

    [Fact]
    public void ProjectSerializer_StartupName_SurvivesWhenStartupFormMissing()
    {
        // If the startup form's .frm was missing (no FormDefinition created), Startup= must still
        // round-trip via the retained StartupFormName.
        var project = MakeProject();
        project.StartupForm.Should().BeNull();
        project.StartupFormName = "MissingForm";

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        // Quoted, as VB6 writes every Startup= line in its own Template tree.
        output.Should().Contain("Startup=\"MissingForm\"");
    }

    [Fact]
    public void ProjectSerializer_UnknownLines_InterleaveByPositionEvenIfAppendedOutOfOrder()
    {
        // PositionHint interleaving must be robust to unknowns appended out of order (e.g. by the loader):
        // nothing lost, and lower hints emitted before higher ones.
        var project = MakeProject();
        project.UnknownPreSectionLines.Add((5, "LateKey=late"));    // higher hint added first
        project.UnknownPreSectionLines.Add((1, "EarlyKey=early"));  // lower hint added second

        var output = new ProjectSerializer().Serialize(project, project.AbsolutePath!);

        output.Should().Contain("EarlyKey=early");
        output.Should().Contain("LateKey=late");
        output.IndexOf("EarlyKey=early").Should().BeLessThan(output.IndexOf("LateKey=late"));
    }

    // ── Unknown preservation: .frm component properties ───────────────────────

    private const string FormWithUnknownProperty = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           UnknownProp     =   42
           Height          =   3600
        End
        Attribute VB_Name = "Form1"
        """;

    [Fact]
    public void FormDeserializer_UnknownScalarProperty_IsCapturedOnComponentInstance()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownProperty, NullSink.Instance);
        form.Should().NotBeNull();
        var formComp = form!.Components.Single(c => c.BaseClass is FormComponentClass);
        formComp.UnknownRawPropertyLines.Should().ContainSingle(l => l.Contains("UnknownProp"));
    }

    [Fact]
    public void FormSerializer_UnknownScalarProperty_IsEmittedInOutput()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownProperty, NullSink.Instance)!;
        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");
        frm.Should().Contain("UnknownProp");
    }

    private const string FormWithUnknownBlockProperty = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           BeginProperty UnknownBlock
              InnerKey     =   "InnerValue"
           EndProperty
        End
        Attribute VB_Name = "Form1"
        """;

    [Fact]
    public void FormDeserializer_UnknownBlockProperty_IsCapturedOnComponentInstance()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownBlockProperty, NullSink.Instance);
        form.Should().NotBeNull();
        var formComp = form!.Components.Single(c => c.BaseClass is FormComponentClass);
        formComp.UnknownRawPropertyLines.Should().Contain(l => l.Contains("BeginProperty UnknownBlock"));
        formComp.UnknownRawPropertyLines.Should().Contain(l => l.Contains("InnerKey"));
        formComp.UnknownRawPropertyLines.Should().Contain(l => l.Contains("EndProperty"));
    }

    [Fact]
    public void FormSerializer_UnknownBlockProperty_IsEmittedInOutput()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownBlockProperty, NullSink.Instance)!;
        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");
        frm.Should().Contain("BeginProperty UnknownBlock");
        frm.Should().Contain("InnerKey");
        frm.Should().Contain("EndProperty");
    }

    // ── Unknown preservation: .frm unknown component subtrees ─────────────────

    private const string FormWithUnknownSubtree = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           Begin VB.OLEContainer OLE1
              OcxProp      =   123
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [Fact]
    public void FormDeserializer_UnknownSubtree_IsCapturedOnFormDefinition()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownSubtree, NullSink.Instance);
        form.Should().NotBeNull();
        form!.UnknownChildSubtreeTexts.Should().ContainSingle();
        form.UnknownChildSubtreeTexts[0].Should().Contain("VB.OLEContainer");
        form.UnknownChildSubtreeTexts[0].Should().Contain("OcxProp");
    }

    [Fact]
    public void FormSerializer_UnknownSubtree_IsEmittedInsideFormBlock()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnknownSubtree, NullSink.Instance)!;
        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");
        frm.Should().Contain("VB.OLEContainer");
        frm.Should().Contain("OcxProp");
        // Must appear inside the outer Begin...End block
        var beginFormIdx    = frm.IndexOf("Begin VB.Form");
        var oleIdx          = frm.IndexOf("VB.OLEContainer");
        var outerEndIdx     = frm.LastIndexOf("\r\nEnd\r\n");
        oleIdx.Should().BeGreaterThan(beginFormIdx);
        oleIdx.Should().BeLessThan(outerEndIdx);
    }

    [Fact]
    public void FormRoundTrip_IndexedDesignerBandProperty_IsPreservedVerbatim()
    {
        // VB6 SP6 builds the form with these two grid properties (#6544).
        const string properties = """
                  _NumberOfBands  =   1
                  _Band(0).Cols   =   2
            """;
        var source = $$"""
            VERSION 5.00
            Object = "{0ECD9B60-23AA-11D0-B351-00A0C9055D8E}#6.0#0"; "MSHFLXGD.OCX"
            Begin VB.Form Form1
               Begin MSHierarchicalFlexGridLib.MSHFlexGrid Grid1
            {{properties}}
               End
            End
            Attribute VB_Name = "Form1"
            """.ReplaceLineEndings("\r\n") + "\r\n";
        var form = new FormDeserializer().Deserialize(MakeProject(), source, NullSink.Instance)!;

        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");

        frm.ReplaceLineEndings("\n").Should().Contain(properties.ReplaceLineEndings("\n"));
    }

    // ── Unknown preservation: a modelled binary property is not also kept raw ──

    private const string FormWithFrxReference = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           Picture         =   "Form1.frx":0000
        End
        Attribute VB_Name = "Form1"
        """;

    [Fact]
    public void FormDeserializer_BinaryReferencingUnknown_IsNotPreserved()
    {
        // Picture is a known byte[] property — it gets handled by the binary path, not unknowns, so it must not
        // also be kept as a raw line. An *unknown* property citing the companion is carried, with the record it
        // cites (#60, CarriedCompanionRecordTests). This test verifies no crash and no binary ref in
        // UnknownRawPropertyLines.
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithFrxReference, NullSink.Instance);
        form.Should().NotBeNull();
        var formComp = form!.Components.Single(c => c.BaseClass is FormComponentClass);
        formComp.UnknownRawPropertyLines.Should().NotContain(l => l.Contains(".frx"));
    }

    // ── Unknown preservation: .vbg group files ────────────────────────────────

    [Fact]
    public void GroupDeserializer_UnknownLine_IsCaptured()
    {
        var vbg = "VBGROUP 5.00\r\nProject=Project1.vbp\r\nSomeExtensionKey=SomeValue\r\n";
        var sg = new GroupDeserializer().Deserialize(vbg);
        sg.UnknownLines.Should().ContainSingle(l => l.Contains("SomeExtensionKey=SomeValue"));
    }

    [Fact]
    public void GroupSerializer_UnknownLines_AreAppendedToOutput()
    {
        var vbg = "VBGROUP 5.00\r\nProject=Project1.vbp\r\nSomeExtensionKey=SomeValue\r\n";
        var sg = new GroupDeserializer().Deserialize(vbg);

        var projects = new List<ProjectDefinition>();
        var output = new GroupSerializer().Serialize(@"C:\test\Group1.vbg", projects, null, sg.UnknownLines);

        output.Should().Contain("SomeExtensionKey=SomeValue");
    }

    // Measured bytes: docs/vb6-fidelity-oracle/a-project-groups-file-as-vb6-writes-it.md (#579).
    [Theory]
    [InlineData("VBGROUP 5.0\r\nStartupProject=A\\A.vbp\r\nProject=B\\B.vbp\r\n", "A")]
    [InlineData("VBGROUP 5.0\r\nProject=A\\A.vbp\r\nStartupProject=B\\B.vbp\r\n", "B")]
    [InlineData("VBGROUP 5.00\r\nStartupProject=B\\B.vbp\r\nProject=A\\A.vbp\r\nProject=B\\B.vbp\r\n", "B")]
    public void Group_OracleAndLegacyFiles_ReadInOrderAndWriteVb6Bytes(string source, string startup)
    {
        var group = new GroupDeserializer().Deserialize(source);
        group.ProjectRelativePaths.Should().Equal(@"A\A.vbp", @"B\B.vbp");
        group.StartupProjectRelativePath.Should().Be($@"{startup}\{startup}.vbp");
        group.UnknownLines.Should().BeEmpty();
        var root = TestRoot();
        var projects = new[] { "A", "B" }.Select(name => new ProjectDefinition(VBProjectType.EXE, name)
        {
            AbsolutePath = System.IO.Path.Combine(root, name, name + ".vbp")
        }).ToArray();
        var output = new GroupSerializer().Serialize(System.IO.Path.Combine(root, "G1.vbg"), projects,
            projects.Single(p => p.Name == startup));
        var expected = startup == "A"
            ? "VBGROUP 5.0\r\nStartupProject=A\\A.vbp\r\nProject=B\\B.vbp\r\n"
            : "VBGROUP 5.0\r\nProject=A\\A.vbp\r\nStartupProject=B\\B.vbp\r\n";
        System.Text.Encoding.ASCII.GetBytes(output).Should().Equal(System.Text.Encoding.ASCII.GetBytes(expected));
        System.Text.Encoding.ASCII.GetByteCount(output).Should().Be(54);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void Group_WriterUsesOracleBytesAtPlannedDestinations(string startup)
    {
        var root = TestRoot();
        var projects = new[] { "A", "B" }.Select(name => new ProjectDefinition(VBProjectType.EXE, name)).ToArray();
        string? PathOf(object project) => project is ProjectDefinition p
            ? System.IO.Path.Combine(root, p.Name, p.Name + ".vbp") : null;
        var output = new GroupSerializer().Serialize(System.IO.Path.Combine(root, "G1.vbg"), projects,
            projects.Single(p => p.Name == startup), pathOf: PathOf);
        output.Should().Be(startup == "A"
            ? "VBGROUP 5.0\r\nStartupProject=A\\A.vbp\r\nProject=B\\B.vbp\r\n"
            : "VBGROUP 5.0\r\nProject=A\\A.vbp\r\nStartupProject=B\\B.vbp\r\n");
    }

    [Fact]
    public void Group_StartupOnly_IsAMember()
    {
        var group = new GroupDeserializer().Deserialize("VBGROUP 5.0\r\nStartupProject=probe1.vbp\r\n");
        group.ProjectRelativePaths.Should().Equal("probe1.vbp");
    }

    // ── Subdirectory member paths (project-explorer spec Phase 1) ────────────
    // Platform-neutral absolute paths: Path.GetRelativePath is platform-semantic, and CI runs
    // on Linux, so these tests build paths from a temp root instead of C:\.

    private static ProjectDefinition MakeProjectAt(string root, string name = "TestProject")
    {
        var p = new ProjectDefinition(VBProjectType.EXE, name);
        p.AbsolutePath = System.IO.Path.Combine(root, name + ".vbp");
        return p;
    }

    private static string TestRoot() =>
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexide-vbp-tests");

    [Fact]
    public void ProjectSerializer_FormInSubdirectory_WritesRelativePath()
    {
        var root = TestRoot();
        var p = MakeProjectAt(root);
        var form = new FormDefinition(p, FormComponentClass.Instance, "Main");
        form.AbsolutePath = System.IO.Path.Combine(root, "Forms", "Main.frm");
        p.AddForm(form);

        var (vbp, _) = RoundTripProject(p);

        // Literal backslash, NOT Path.Combine. The input above is a host path and is rightly built with
        // Path.Combine; this is a .vbp's CONTENT, and a .vbp carries backslashes on every host. Building the
        // expectation with Path.Combine makes it follow whatever machine runs it — which is how this test
        // spent its life on Linux CI certifying that HexIDE writes "Forms/Main.frm" into a VB6 project file.
        vbp.Should().Contain(@"Form=Forms\Main.frm");
    }

    [Fact]
    public void ProjectSerializer_ModuleInNestedSubdirectory_WritesRelativePath()
    {
        var root = TestRoot();
        var p = MakeProjectAt(root);
        var m = new ModuleDefinition(p, "Helpers", ModuleKind.StandardModule);
        m.AbsolutePath = System.IO.Path.Combine(root, "Modules", "ui", "Helpers.bas");
        p.AddModule(m);

        var (vbp, _) = RoundTripProject(p);

        vbp.Should().Contain(@"Module=Helpers; Modules\ui\Helpers.bas");
    }

    [Fact]
    public void RoundTrip_SubdirectoryPaths_PreservedVerbatim()
    {
        var root = TestRoot();
        var p = MakeProjectAt(root);
        var form = new FormDefinition(p, FormComponentClass.Instance, "Main");
        form.AbsolutePath = System.IO.Path.Combine(root, "Forms", "Main.frm");
        p.AddForm(form);
        var m = new ModuleDefinition(p, "Util", ModuleKind.ClassModule);
        m.AbsolutePath = System.IO.Path.Combine(root, "src", "Util.cls");
        p.AddModule(m);

        var (_, deserialized) = RoundTripProject(p);

        // "Verbatim" is the claim this test's name makes, and Path.Combine is the opposite of verbatim:
        // these collections hold the RAW value as it sits in the .vbp, which is backslashed everywhere.
        deserialized.RelativeFormPaths.Should().ContainSingle()
            .Which.Should().Be(@"Forms\Main.frm");
        deserialized.RelativeModulePaths.Should().ContainSingle()
            .Which.Path.Should().Be(@"src\Util.cls");
    }

    [Fact]
    public void ProjectDeserializer_SubdirectoryAndTraversalPaths_KeptVerbatim()
    {
        // Entry paths are stored exactly as written — no normalization on read. (VB6 only ever
        // wrote backslashes; resave normalizes to the platform separator, which is acceptable.)
        var vbp = "Type=Exe\r\nForm=Forms\\Main.frm\r\nForm=Forms/ui/About.frm\r\nModule=Shared; ..\\Common\\Shared.bas\r\n";

        var sp = new ProjectDeserializer().Deserialize(vbp, NullSink.Instance);

        sp.RelativeFormPaths.Should().ContainInOrder(@"Forms\Main.frm", "Forms/ui/About.frm");
        sp.RelativeModulePaths.Should().ContainSingle()
            .Which.Path.Should().Be(@"..\Common\Shared.bas");
    }

    // ── option button Value (#95) — the boolean spelling, not the check box's ────────────────────

    private const string FormWithSelectedOption = """
        VERSION 5.00
        Begin VB.Form Form1 
           Caption         =   "Form1"
           Begin VB.OptionButton Option1 
              Caption         =   "Option1"
              Height          =   300
              Left            =   300
              Top             =   400
              Value           =   -1  'True
              Width           =   1500
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string FormWithUnselectedOption = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           Begin VB.OptionButton Option1
              Caption         =   "Option1"
              Height          =   300
              Left            =   300
              Top             =   400
              Width           =   1500
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [Fact]
    public void FormRoundTrip_SelectedOptionButton_KeepsTheBooleanSpelling()
    {
        // VB98's own Template tree contains not one OptionButton, so the corpus lane cannot reach this and
        // the spelling has to come from elsewhere. It comes from two measured facts rather than a guess:
        // vb6.exe compiles and loads this exact file with Option1.Value reading True (see the #95 probe in
        // docs/vb6-fidelity-oracle/option-buttons--value-is-a-boolean-and-the-group-can-be-empty.md), and `-1  'True` is the boolean layout the corpus already pinned
        // (VbFrmFormatSerializer.BooleanValueWidth, from EditAtDesignTime).
        //
        // What this catches is the property being modelled as the check box's tri-state, which would write
        // `Value           =   1   'Checked` — a file VB6 still loads, wrong by one byte in the value and
        // six in the comment, on every option button anyone ever selected in the designer.
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithSelectedOption, NullSink.Instance)!;

        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");

        frm.Should().Contain("   Value           =   -1  'True");
        frm.Should().NotContain("Checked");
    }

    [Fact]
    public void FormRoundTrip_UnselectedOptionButton_OmitsValueEntirely()
    {
        // False is the default, and VB6 writes no line for a property left at its default.
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithUnselectedOption, NullSink.Instance)!;

        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");

        frm.Should().NotContain("Value");
    }

    [Fact]
    public void FormRoundTrip_SelectedOptionButton_IsIdempotent()
    {
        var p = MakeProject();
        var form = new FormDeserializer().Deserialize(p, FormWithSelectedOption, NullSink.Instance)!;
        var (once, _) = new FormSerializer().Serialize(form, "Form1.frm");

        var reloaded = new FormDeserializer().Deserialize(MakeProject(), once, NullSink.Instance)!;
        var (twice, _) = new FormSerializer().Serialize(reloaded, "Form1.frm");

        twice.Should().Be(once);
    }
}
