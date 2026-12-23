using System;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Headless.XUnit;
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
/// Undo and Redo of a control drawn or pasted into a container (#8009). Each test compares the form's whole saved text: Undo took
/// the control off the canvas and left it in its container's own list, which is the one the writer reads.
/// </summary>
public class ContainerUndoTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private const string Source = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight    =   6000
           ClientWidth     =   9000
           Begin TabDlg.SSTab SSTab1
              Height          =   3195
              Left            =   3750
              TabIndex        =   5
              Top             =   0
              Width           =   4995
              _ExtentX        =   8811
              _ExtentY        =   5636
              Tab             =   1
              TabCaption(0)   =   "Tab 0"
              Tab(0).ControlEnabled=   0   'False
              Tab(0).Control(0)=   "Check1"
              Tab(0).Control(0).Enabled=   0   'False
              Tab(0).ControlCount=   1
              TabCaption(1)   =   "Tab 1"
              Tab(1).ControlEnabled=   -1  'True
              Tab(1).Control(0)=   "Text1"
              Tab(1).Control(0).Enabled=   0   'False
              Tab(1).ControlCount=   1
              TabCaption(2)   =   "Tab 2"
              Tab(2).ControlEnabled=   0   'False
              Tab(2).ControlCount=   0
              Begin VB.CheckBox Check1
                 Height          =   495
                 Left            =   -74670
                 TabIndex        =   7
                 Top             =   630
                 Width           =   1515
              End
              Begin VB.TextBox Text1
                 Height          =   390
                 Left            =   480
                 TabIndex        =   6
                 Top             =   1230
                 Width           =   1215
              End
           End
           Begin VB.Frame Frame1
              Height          =   3000
              Left            =   0
              TabIndex        =   0
              Top             =   0
              Width           =   3600
              Begin VB.PictureBox Picture1
                 Height          =   1500
                 Left            =   1500
                 ScaleHeight     =   1440
                 ScaleWidth      =   1740
                 TabIndex        =   1
                 Top             =   1200
                 Width           =   1800
                 Begin VB.OptionButton Option1
                    Height          =   300
                    Left            =   150
                    TabIndex        =   2
                    Top             =   1050
                    Width           =   900
                 End
              End
              Begin VB.CheckBox Check2
                 Height          =   300
                 Left            =   150
                 TabIndex        =   3
                 Top             =   2550
                 Width           =   900
              End
              Begin VB.CheckBox Check3
                 Height          =   300
                 Left            =   150
                 TabIndex        =   4
                 Top             =   2100
                 Width           =   900
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static (FormEditViewModel Vm, FormDefinition Form) Open()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Source.ReplaceLineEndings("\r\n"), new Sink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        return (new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form), form);
    }

    private static string Text((FormEditViewModel Vm, FormDefinition Form) form)
    {
        form.Vm.CommitLayout();
        return new FormSerializer().Serialize(form.Form, "Form1.frm").frmText;
    }

    private static ComponentInstanceViewModel Find(FormEditViewModel vm, string name) => vm.AllComponents.Single(c => c.Name == name);

    private static void Select(FormEditViewModel vm, string? name)
    {
        vm.SelectedComponent = name is null ? vm.Form : Find(vm, name);
        vm.SetSelectedComponents(name is null ? [] : [vm.SelectedComponent]);
    }

    private static void Draw(FormEditViewModel vm, string? into)
    {
        var at = into is null ? new Point(20, 300) : new Point(Find(vm, into).Left + 24, Find(vm, into).Top + 40);
        vm.SpawnControlAt(CommandButtonComponentClass.Instance, new Rect(at, new Size(60, 24)), at);
    }

    // The names on the Begin lines, each with the container it's in.
    private static string[] Controls(string text)
    {
        var open = new System.Collections.Generic.Stack<string>();
        return text.Split("\r\n").Select(line =>
        {
            if (Regex.Match(line, @"^ *Begin \S+ (\S+)") is { Success: true } begin)
            {
                var name = (open.Count > 1 ? open.Peek() + "." : "") + begin.Groups[1].Value;
                open.Push(begin.Groups[1].Value);
                return name;
            }
            if (line.Trim() == "End") open.Pop();
            return null;
        }).OfType<string>().Skip(1).ToArray();
    }

    [AvaloniaTheory]
    [InlineData(null, 1)]
    [InlineData("Frame1", 1)]
    [InlineData("Picture1", 1)]
    [InlineData("SSTab1", 1)]
    [InlineData("SSTab1", 0)]
    public void Undoing_a_drawn_control_leaves_the_file_as_it_was(string? into, int page)
    {
        var form = Open();
        if (page == 0)
            form.Vm.SwitchDesignerPage(new Point(Find(form.Vm, "SSTab1").Left + 10, 8)).Should().BeTrue();
        var before = Text(form);

        Draw(form.Vm, into);
        var drawn = Text(form);
        Controls(drawn).Except(Controls(before)).Should().Equal(into is null ? "Command1" : into + ".Command1");

        form.Vm.UndoStack.Undo();
        Text(form).Should().Be(before);
        form.Vm.UndoStack.Redo();
        Text(form).Should().Be(drawn, "Redo puts it back where it was among the others");
        form.Vm.UndoStack.Undo();
        Text(form).Should().Be(before);

        Draw(form.Vm, into);
        Text(form).Should().Be(drawn, "the name is free again, and one control has it");
    }

    [AvaloniaTheory]
    [InlineData(null, "Check2")]
    [InlineData("Frame1", "Check2")]
    [InlineData("Picture1", "Check2")]
    [InlineData("SSTab1", "Check2")]
    // Holding Option1, which has to stay inside it through both.
    [InlineData("Frame1", "Picture1")]
    [InlineData("SSTab1", "Picture1")]
    // Holding a Picture1 with an Option1 of its own, and two check boxes in an order.
    [InlineData("SSTab1", "Frame1")]
    [InlineData(null, "Frame1")]
    public void Undoing_a_paste_leaves_the_file_as_it_was(string? into, string copied)
    {
        var form = Open();
        Select(form.Vm, copied);
        form.Vm.CopySelectedControls();
        Select(form.Vm, into);
        var before = Text(form);

        form.Vm.PasteControls();
        var pasted = Text(form);
        Controls(pasted).Length.Should().BeGreaterThan(Controls(before).Length);

        form.Vm.UndoStack.Undo();
        Text(form).Should().Be(before);
        form.Vm.UndoStack.Redo();
        Text(form).Should().Be(pasted);
        form.Vm.UndoStack.Undo();

        Select(form.Vm, into);
        form.Vm.PasteControls();
        Text(form).Should().Be(pasted);
    }

    [AvaloniaFact]
    public void Undoing_several_steps_in_one_container_goes_back_one_at_a_time()
    {
        var form = Open();
        Select(form.Vm, "Check2");
        form.Vm.CopySelectedControls();
        var texts = new System.Collections.Generic.List<string> { Text(form) };
        Draw(form.Vm, "Frame1");
        texts.Add(Text(form));
        Select(form.Vm, "Frame1");
        form.Vm.PasteControls();
        texts.Add(Text(form));
        Select(form.Vm, "Command1");
        form.Vm.DeleteSelected();
        texts.Add(Text(form));
        Draw(form.Vm, "Picture1");
        texts.Add(Text(form));

        for (var i = texts.Count - 2; i >= 0; i--)
        {
            form.Vm.UndoStack.Undo();
            Text(form).Should().Be(texts[i], $"after undoing step {i + 1}");
        }
        for (var i = 1; i < texts.Count; i++)
        {
            form.Vm.UndoStack.Redo();
            Text(form).Should().Be(texts[i], $"after redoing step {i}");
        }
    }
}
