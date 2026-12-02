using System.Linq;
using Avalonia;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using NSubstitute;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Issue #84 phase 6 — the designer learns that model coordinates are relative.
///
/// The designer keeps ONE flat canvas and does the arithmetic, because it cannot have a real visual tree while
/// re-parenting is out of scope. So the boundary between the VB6 container-relative number the model holds and
/// the canvas coordinate everything in the designer reads is exactly one place: the view-model's Left/Top.
///
/// This file is also the first test coverage the designer view-model has had at all. Before it, only the
/// file-watcher reload and the read-only banner referenced FormEditViewModel across all four suites, and
/// neither exercised selection, drag, align, z-order, clipboard or undo.
/// </summary>
public class FormEditViewModelContainerTests
{
    private static readonly ProjectDefinition Project = new(VBProjectType.EXE, "P");

    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private static FormDefinition Deserialize(string source) =>
        new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;

    private static FormEditViewModel NewDesignerVm()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(SettingsDefaults.GridWidth);
        settings.GridHeight.Returns(SettingsDefaults.GridHeight);
        return new(null!, Substitute.For<IEventBus>(), null!, null!, null!, settings,
            Substitute.For<ILocalizationService>());
    }

    private static FormEditViewModel Open(string frm) => NewDesignerVm().Initialize(Deserialize(frm));

    private static ComponentInstanceViewModel Find(FormEditViewModel vm, string name) =>
        vm.AllComponents.First(c => c.Name == name);

    // picOuter at 300 twips = 20 px with a default (bordered) 2 px inset, so its client origin is 22 px.
    // fraInner records 150 twips = 10 px inside it, i.e. 32 px on the canvas; cmdDeep records 10 px inside the
    // Frame, whose own inset is zero, i.e. 42 px.
    private const string NestedForm = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth     =   6000
           ClientHeight    =   4000
           Begin VB.PictureBox picOuter
              Left            =   300
              Top             =   300
              Width           =   4500
              Height          =   3000
              Begin VB.Frame fraInner
                 Caption         =   "Inner"
                 Left            =   150
                 Top             =   150
                 Width           =   3000
                 Height          =   1500
                 Begin VB.CommandButton cmdDeep
                    Caption         =   "Deep"
                    Left            =   150
                    Top             =   150
                    Width           =   1200
                    Height          =   375
                 End
              End
           End
           Begin VB.CommandButton cmdOnForm
              Caption         =   "Form"
              Left            =   300
              Top             =   3600
              Width           =   1200
              Height          =   375
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Microsoft's own shape: four sibling controls sharing one name.
    private const string ControlArrayForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.PictureBox picOptions
              Index           =   0
              Left            =   0
              Top             =   0
              Width           =   1500
              Height          =   1500
           End
           Begin VB.PictureBox picOptions
              Index           =   1
              Left            =   1800
              Top             =   0
              Width           =   1500
              Height          =   1500
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string PasteForm = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 9000
           ClientHeight = 6000
           Begin VB.CommandButton Command1
              Caption = "Command1"
              Left = 240
              Top = 240
              TabIndex = 0
           End
           Begin VB.CommandButton Command2
              Left = 1680
              Top = 240
              TabIndex = 1
           End
           Begin VB.Frame Frame1
              Left = 240
              Top = 1200
              TabIndex = 2
              Begin VB.CheckBox Check1
                 Left = 240
                 Top = 480
                 TabIndex = 3
              End
           End
           Begin VB.TextBox Text1
              Left = 2880
              Top = 1200
              TabIndex = 4
           End
           Begin VB.CommandButton Command3
              Left = 0
              Top = 2700
              TabIndex = 5
           End
           Begin VB.Line Line1
              X1 = 300
              Y1 = 3450
              X2 = 1500
              Y2 = 3450
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static void Select(FormEditViewModel vm, params string[] names)
    {
        var selection = names.Select(name => Find(vm, name)).ToArray();
        vm.SelectedComponent = selection.LastOrDefault() ?? vm.Form;
        vm.SetSelectedComponents(selection);
    }

    private static void CheckPlacement(ComponentInstanceViewModel copy, ComponentInstance? container, int left, int top)
    {
        CheckPasteTarget(copy, container);
        (copy.RelativeLeft * 15, copy.RelativeTop * 15).Should().Be((left, top), "{0}'s position in twips", copy.Name);
    }

    private static void CheckPasteTarget(ComponentInstanceViewModel copy, ComponentInstance? container)
    {
        var expected = container ?? copy.Owner.Form.Instance;
        var actual = copy.Instance.Container ?? copy.Owner.Form.Instance;
        ReferenceEquals(actual, expected).Should().BeTrue("{0} should paste into {1}, but pasted into {2}",
            copy.Name, expected.GetPropertyOrDefault(VBProperties.NameProperty),
            actual.GetPropertyOrDefault(VBProperties.NameProperty));
    }

    private static void CheckLine(ComponentInstanceViewModel copy, int x1, int y1, int x2, int y2)
    {
        CheckPasteTarget(copy, null);
        var line = copy.Instance;
        (line.GetPropertyOrDefault(VBProperties.X1Property), line.GetPropertyOrDefault(VBProperties.Y1Property),
            line.GetPropertyOrDefault(VBProperties.X2Property), line.GetPropertyOrDefault(VBProperties.Y2Property))
            .Should().Be((x1, y1, x2, y2));
    }

    // ── the coordinate boundary ───────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void AContainedControl_ReportsItsCanvasPositionAndItsRelativeOne()
    {
        var vm = Open(NestedForm);
        var deep = Find(vm, "cmdDeep");

        // 20 (picOuter) + 2 (its border) + 10 (fraInner) + 0 (a Frame insets nothing) + 10 (cmdDeep).
        deep.Left.Should().BeApproximately(42, 0.01);
        deep.Top.Should().BeApproximately(42, 0.01);

        // The model keeps the VB6 number, which is what the property grid and the status bar show.
        deep.RelativeLeft.Should().BeApproximately(10, 0.01);
        deep.RelativeTop.Should().BeApproximately(10, 0.01);
    }

    [AvaloniaFact]
    public void AControlOnTheForm_IsUnaffected()
    {
        var vm = Open(NestedForm);
        var onForm = Find(vm, "cmdOnForm");

        // The form's client area IS the canvas, so absolute and relative coincide — which is why this whole
        // change moves nothing on a form with no containers in it.
        onForm.Left.Should().BeApproximately(20, 0.01);
        onForm.RelativeLeft.Should().BeApproximately(20, 0.01);
    }

    [AvaloniaFact]
    public void WritingTheCanvasPosition_StoresTheRelativeOne()
    {
        var vm = Open(NestedForm);
        var deep = Find(vm, "cmdDeep");

        deep.Left = 62;

        deep.RelativeLeft.Should().BeApproximately(30, 0.01);
        deep.Left.Should().BeApproximately(62, 0.01);
    }

    [AvaloniaFact]
    public void AContainersClientRect_IsReportedInCanvasSpace()
    {
        var vm = Open(NestedForm);

        // fraInner's container is picOuter: origin 20 + 2 inset, size 300x200 less 2 px per side.
        var bounds = Find(vm, "fraInner").ContainerBounds;
        bounds.X.Should().BeApproximately(22, 0.01);
        bounds.Y.Should().BeApproximately(22, 0.01);
        bounds.Width.Should().BeApproximately(296, 0.01);

        // A control on the form gets the form's own client rect, which is what the resize clamp needs.
        var formBounds = Find(vm, "cmdOnForm").ContainerBounds;
        formBounds.X.Should().Be(0);
        formBounds.Y.Should().Be(0);
        formBounds.Width.Should().BeApproximately(400, 0.01);
    }

    [AvaloniaFact]
    public void MovingAContainer_NotifiesEveryDescendant()
    {
        var vm = Open(NestedForm);
        var outer = Find(vm, "picOuter");
        var inner = Find(vm, "fraInner");
        var deep = Find(vm, "cmdDeep");

        var raised = new System.Collections.Generic.List<string>();
        inner.PropertyChanged += (_, e) => raised.Add($"inner.{e.PropertyName}");
        deep.PropertyChanged += (_, e) => raised.Add($"deep.{e.PropertyName}");

        outer.Left = 100;

        // Without the fan-out the model raises nothing for the descendants, so the TwoWay (Canvas.Left)
        // setters never fire: the children stay drawn where they were while the marquee and the align commands
        // read the new value. They would only jump into place on the next reload.
        raised.Should().Contain("inner.Left").And.Contain("inner.ContainerBounds");
        raised.Should().Contain("deep.Left").And.Contain("deep.ContainerBounds");

        // And the values themselves follow, with the relative ones untouched.
        deep.Left.Should().BeApproximately(122, 0.01);
        deep.RelativeLeft.Should().BeApproximately(10, 0.01);
    }

    // ── drag, z-order, delete, paste ──────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void ADragSkipsAControlWhoseContainerIsAlsoSelected()
    {
        var vm = Open(NestedForm);
        var outer = Find(vm, "picOuter");
        var deep = Find(vm, "cmdDeep");
        var onForm = Find(vm, "cmdOnForm");

        // The selection a marquee across picOuter produces on a flat canvas — a selection VB6 never makes,
        // because it scopes the marquee to the container the drag began in.
        var effective = vm.WithoutRedundantDragTargets([outer, Find(vm, "fraInner"), deep, onForm]);

        effective.Should().Equal(outer, onForm);
    }

    [AvaloniaFact]
    public void ZOrderIsScopedToSiblings()
    {
        var vm = Open(NestedForm);
        var inner = Find(vm, "fraInner");

        // fraInner's only sibling inside picOuter is itself, so neither command may move it — in particular
        // Bring to Front must not lift it out of its container and onto the end of the whole canvas list.
        var before = vm.Components.IndexOf(inner);
        vm.BringToFront(inner);
        vm.Components.IndexOf(inner).Should().Be(before);

        // The two form-level controls are each other's siblings, so they do reorder.
        var onForm = Find(vm, "cmdOnForm");
        var outer = Find(vm, "picOuter");
        vm.SendToBack(onForm);
        vm.Components.IndexOf(onForm).Should().BeLessThan(vm.Components.IndexOf(outer));
    }

    [AvaloniaFact]
    public void DeletingAContainer_TakesItsContentsAndRestoresThemInOneUndo()
    {
        var vm = Open(NestedForm);
        var outer = Find(vm, "picOuter");
        var before = vm.AllComponents.Count;

        vm.SetSelectedComponents([outer]);
        vm.DeleteSelected();

        // picOuter, fraInner and cmdDeep — leaving the contents behind would leave controls whose container is
        // no longer in the form, and the write-back would try to nest them inside a component it is not writing.
        vm.AllComponents.Count.Should().Be(before - 3);

        vm.UndoStack.Undo();

        vm.AllComponents.Count.Should().Be(before);
        Find(vm, "cmdDeep").Left.Should().BeApproximately(42, 0.01);
        vm.UndoStack.CanUndo.Should().BeFalse("restoring a container and its contents is one undo, not three");
    }

    [AvaloniaFact]
    public void CopyingAContainer_CopiesItsContentsIntoTheCopy()
    {
        var vm = Open(NestedForm);
        var outer = Find(vm, "picOuter");

        vm.SetSelectedComponents([outer]);
        vm.CopySelectedControls();
        vm.PasteControls();

        var pictures = vm.AllComponents.Where(c => c.Instance.BaseClass is PictureBoxComponentClass).ToList();
        pictures.Should().HaveCount(2);

        var copy = pictures.Last();
        copy.Instance.ContainedControls.Should().HaveCount(1, "the copy gets its own children, not the original's");
        copy.Instance.ContainedControls[0].Should().NotBeSameAs(outer.Instance.ContainedControls[0]);
        outer.Instance.ContainedControls.Should().HaveCount(1, "and the original keeps exactly its own");
    }

    [AvaloniaFact]
    public void CopyingOutOfAContainerAndPastingBack_KeepsTheControlInIt()
    {
        var vm = Open(NestedForm);
        var deep = Find(vm, "cmdDeep");
        var inner = Find(vm, "fraInner");

        vm.SetSelectedComponents([deep]);
        vm.CopySelectedControls();
        vm.PasteControls();

        var copy = vm.AllComponents.Last();
        CheckPlacement(copy, inner.Instance, 0, 0);
    }

    private static FormEditViewModel OpenRemovalForm(string controls) => Open($"""
        VERSION 5.00
        Begin VB.Form Form1
        {controls}
        End
        Attribute VB_Name = "Form1"
        """);

    // what-vb6s-designer-selects-after-a-cut-or-a-delete.md (#6059, oracle PR #6072).
    [AvaloniaTheory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "C6")]
    public void CutAndDeleteSelectTheLowestTabIndex(bool delete, string? second)
    {
        int[] fileOrder = [5, 6, 3, 7, 1, 2, 4, 8];
        using var vm = OpenRemovalForm(string.Join("\n", fileOrder.Select(n => $"""
           Begin VB.CommandButton C{n}
              Left = {360 + (n - 1) % 4 * 1080}
              Top = {240 + (n - 1) / 4 * 720}
              TabIndex = {n - 1}
           End
        """)));
        string[] targets = second is null ? ["C3"] : ["C3", second];
        Select(vm, targets);

        if (delete)
            vm.DeleteSelected();
        else
            vm.CutSelectedControls();

        vm.AllComponents.Should().NotContain(c => targets.Contains(c.Name));
        vm.SelectedComponent!.Name.Should().Be("C1");
    }

    [AvaloniaTheory]
    [InlineData("Check2", "Command1", """
       Begin VB.CommandButton Command1
          TabIndex = 0
       End
       Begin VB.CommandButton Command2
          TabIndex = 5
       End
       Begin VB.Frame Frame1
          TabIndex = 1
          Begin VB.CheckBox Check1
             TabIndex = 2
          End
          Begin VB.CheckBox Check2
             TabIndex = 3
          End
          Begin VB.CheckBox Check3
             TabIndex = 4
          End
       End
       """)]
    [InlineData("Command2", "Check1", """
       Begin VB.Frame Frame1
          TabIndex = 1
          Begin VB.CheckBox Check1
             TabIndex = 0
          End
       End
       Begin VB.CommandButton Command1
          TabIndex = 2
       End
       Begin VB.CommandButton Command2
          TabIndex = 3
       End
       """)]
    public void CutSelectsTheLowestTabIndexAcrossContainers(string cut, string selected, string controls)
    {
        using var vm = OpenRemovalForm(controls);
        Select(vm, cut);
        vm.CutSelectedControls();

        vm.SelectedComponent!.Name.Should().Be(selected);
    }

    [AvaloniaTheory]
    [InlineData("Label1", "Begin VB.Label Label1\nTabIndex = 1\nEnd\nBegin VB.Line Line1\nEnd")]
    [InlineData("Line1", "Begin VB.Line Line1\nEnd")]
    [InlineData("Image1", "Begin VB.Line Line1\nEnd\nBegin VB.Shape Shape1\nEnd\nBegin VB.Image Image1\nEnd")]
    [InlineData("Line1", "Begin VB.Image Image1\nEnd\nBegin VB.Shape Shape1\nEnd\nBegin VB.Line Line1\nEnd")]
    [InlineData("Form1", "")]
    public void CutSelectsAmongWindowlessControlsOrFallsBackToTheForm(string selected, string controls)
    {
        using var vm = OpenRemovalForm($"""
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           {controls}
           """);
        Select(vm, "Command1");
        vm.CutSelectedControls();

        vm.AllComponents.Should().NotContain(c => c.Name == "Command1");
        vm.SelectedComponent!.Name.Should().Be(selected);
    }

    // VB6 SP6 paste placement: issue #1480, oracle PRs #5234 and #6058.
    [AvaloniaFact]
    public void CopyOfCommand4PastesIntoTheSelectedFrame()
    {
        using var vm = Open(PasteForm.Replace("Command3", "Command4"));
        Select(vm, "Command4");
        vm.CopySelectedControls();

        Select(vm, "Frame1");
        vm.PasteControls();

        CheckPlacement(Find(vm, "Command3"), Find(vm, "Frame1").Instance, 0, 0);
    }

    [AvaloniaFact]
    public void SecondAndThirdPastesOnTheSelectedFormShareItsOrigin()
    {
        using var vm = Open(PasteForm.Replace("Command3", "Command4"));
        Select(vm, "Command4");
        vm.CopySelectedControls();
        Select(vm, "Frame1");
        vm.PasteControls();

        Select(vm);
        vm.PasteControls();
        var second = Find(vm, "Command5");
        Select(vm);
        vm.PasteControls();
        var third = Find(vm, "Command6");

        // VB6 answered Yes on the third paste. Only the placement is in scope here.
        CheckPlacement(second, null, 0, 0);
        CheckPlacement(third, null, 0, 0);
    }

    [AvaloniaTheory]
    [InlineData("Text1", null, null)]
    [InlineData("Check1", null, "Frame1")]
    [InlineData("Picture1", null, "Picture1")]
    [InlineData("SSTab1", null, "SSTab1")]
    [InlineData("Frame1", "Text1", null)]
    [InlineData("Text1", "Frame1", null)]
    [InlineData("Check1", "Check2", null)]
    public void PasteTargetFollowsTheSelection(string selected, string? primary, string? target)
    {
        var source = PasteForm;
        if (selected == "Picture1")
            source = source.Replace("   Begin VB.TextBox Text1", "   Begin VB.PictureBox Picture1\n   End\n   Begin VB.TextBox Text1");
        if (selected == "SSTab1")
            source = source.Replace("   Begin VB.TextBox Text1", """
                   Begin TabDlg.SSTab SSTab1
                      Width = 4995
                      Height = 3195
                      _ExtentX = 8811
                      _ExtentY = 5636
                   End
                   Begin VB.TextBox Text1
                """);
        if (primary == "Check2")
            source = source.Replace("      Begin VB.CheckBox Check1", "      Begin VB.CheckBox Check2\n      End\n      Begin VB.CheckBox Check1");
        using var vm = Open(source);
        Select(vm, "Command1");
        vm.CopySelectedControls();

        if (primary is null)
            Select(vm, selected);
        else
            Select(vm, selected, primary);
        vm.PasteControls();

        var copy = Find(vm, "Command4");
        CheckPlacement(copy, target is null ? null : Find(vm, target).Instance, 0, 0);
        if (selected == "SSTab1")
        {
            Find(vm, "SSTab1").Instance.BaseClass.Should().BeSameAs(SSTabComponentClass.Instance);
            vm.FlushComponentsToModel();
            var (text, _) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");
            text.ReplaceLineEndings("\n").Split('\n')
                .Should().Contain(line => line.TrimStart().StartsWith("Tab(0).Control(0)")
                    && line.EndsWith("\"Command4\""));
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PastingAGroupKeepsItsSpacing(bool intoFrame)
    {
        using var vm = Open(PasteForm);
        Select(vm, "Command2", "Text1");
        vm.CopySelectedControls();

        var frame = Find(vm, "Frame1");
        if (intoFrame)
            Select(vm, "Frame1");
        else
            Select(vm);
        vm.PasteControls();

        var container = intoFrame ? frame.Instance : null;
        CheckPlacement(Find(vm, "Command4"), container, 0, 0);
        CheckPlacement(Find(vm, "Text2"), container, 1200, 960);
    }

    [AvaloniaFact]
    public void PastingALineUsesItsEndpoints()
    {
        using var vm = Open(PasteForm);
        Select(vm, "Line1");
        vm.CopySelectedControls();
        Select(vm);
        vm.PasteControls();

        CheckLine(Find(vm, "Line2"), 0, 0, 1200, 0);
    }

    [AvaloniaFact]
    public void PastingALineAndAButtonUsesTheGroupsOrigin()
    {
        using var vm = Open(PasteForm);
        Select(vm, "Line1", "Command3");
        vm.CopySelectedControls();
        Select(vm);
        vm.PasteControls();

        CheckPlacement(Find(vm, "Command4"), null, 0, 0);
        CheckLine(Find(vm, "Line2"), 300, 750, 1500, 750);
    }

    [AvaloniaFact]
    public void PastingWithTheSourceFrameSelectedPutsTheCopyBesideIt()
    {
        using var vm = Open(PasteForm);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        vm.PasteControls();

        var copy = Find(vm, "Frame2");
        CheckPlacement(copy, null, 0, 0);
        CheckPlacement(Find(vm, "Check2"), copy.Instance, 240, 480);
    }

    // the-tabindex-a-new-or-pasted-control-takes.md (#6075, oracle PR #6058).
    [AvaloniaFact]
    public void PastingAFrameSelectsTheNewFrame()
    {
        using var vm = Open(PasteForm);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        Select(vm);
        vm.PasteControls();

        vm.SelectedComponent!.Name.Should().Be("Frame2");
    }

    [AvaloniaFact]
    public void RepeatingPasteWithItsResultSelectedPutsTheSecondFrameInsideTheFirst()
    {
        using var vm = Open(PasteForm);
        Select(vm, "Frame1");
        vm.CopySelectedControls();
        Select(vm);
        vm.PasteControls();
        var first = Find(vm, "Frame2");
        vm.PasteControls();

        CheckPlacement(first, null, 0, 0);
        CheckPlacement(Find(vm, "Frame3"), first.Instance, 0, 0);
    }

    [AvaloniaFact]
    public void PastingAFrameAgainPutsTheSecondCopyInsideTheFirst()
    {
        using var vm = Open(PasteForm);
        vm.SelectedComponent = Find(vm, "Frame1");
        vm.CopySelectedControls();
        vm.SelectedComponent = vm.Form;
        vm.PasteControls();
        var first = Find(vm, "Frame2");
        // This placement test selected Frame2 explicitly to work around the old selection:
        // Check1 is copied after its Frame and remains the primary selection in HexIDE, where VB6 selects the Frame (#6075).
        Select(vm, "Frame2");
        vm.PasteControls();

        CheckPlacement(first, null, 0, 0);
        CheckPlacement(Find(vm, "Frame3"), first.Instance, 0, 0);
    }

    [AvaloniaFact]
    public void PastingAButtonAgainUsesTheSamePosition()
    {
        using var vm = Open(PasteForm);
        vm.SelectedComponent = Find(vm, "Command1");
        vm.CopySelectedControls();
        vm.PasteControls();
        var first = Find(vm, "Command4");
        vm.SelectedComponent.Should().BeSameAs(first);
        vm.PasteControls();

        CheckPlacement(first, null, 0, 0);
        CheckPlacement(Find(vm, "Command5"), null, 0, 0);
    }

    [AvaloniaTheory]
    [InlineData("Check1", "Command1")]
    [InlineData("Command1", "Command2")]
    public void PastingACutControlUsesTheSelectedControlsContainer(string name, string selected)
    {
        using var vm = Open(PasteForm);
        vm.SelectedComponent = Find(vm, name);
        vm.CutSelectedControls();
        vm.SelectedComponent.Should().BeSameAs(Find(vm, selected));
        vm.PasteControls();

        CheckPlacement(Find(vm, name), null, 0, 0);
    }

    [AvaloniaFact]
    public void PastingACutFrameAgainPutsTheSecondCopyInsideTheRestoredFrame()
    {
        using var vm = Open(PasteForm);
        var source = Find(vm, "Frame1");
        vm.SelectedComponent = source;
        vm.CutSelectedControls();
        vm.SelectedComponent.Should().BeSameAs(Find(vm, "Command1"));
        vm.PasteControls();
        var restored = Find(vm, "Frame1");
        restored.Instance.Should().NotBeSameAs(source.Instance);
        Select(vm, "Frame1");
        vm.PasteControls();

        CheckPlacement(restored, null, 0, 0);
        CheckPlacement(Find(vm, "Frame2"), restored.Instance, 0, 0);
    }

    // ── the guard that rejected Microsoft's own data ──────────────────────────────────────────────

    [AvaloniaFact]
    public void RenamingAControlToItsOwnName_IsAccepted()
    {
        var vm = Open(NestedForm);
        var deep = Find(vm, "cmdDeep");

        // The property grid commits Name on every focus change, so this fired constantly.
        var rename = () => deep.Instance.SetProperty(VBProperties.NameProperty, "cmdDeep");

        rename.Should().NotThrow();
    }

    [AvaloniaFact]
    public void ANameAlreadyHeldByOneOtherControl_IsStillRejected()
    {
        var vm = Open(NestedForm);
        var deep = Find(vm, "cmdDeep");

        var collide = () => deep.Instance.SetProperty(VBProperties.NameProperty, "cmdOnForm");

        collide.Should().Throw<DataValidationException>();
    }

    [AvaloniaFact]
    public void AControlArraysSharedName_IsNotTreatedAsACollision()
    {
        var vm = Open(ControlArrayForm);

        // Two sibling picOptions load without complaint, and a rename to that name is not a collision with a
        // standalone control — VB6's rule is uniqueness per name AND Index, and Options Dialog.frm ships four.
        vm.AllComponents.Count(c => c.Name == "picOptions").Should().Be(2);

        var rename = () => vm.AllComponents.First(c => c.Name == "picOptions")
                             .Instance.SetProperty(VBProperties.NameProperty, "picOptions");
        rename.Should().NotThrow();
    }
}
