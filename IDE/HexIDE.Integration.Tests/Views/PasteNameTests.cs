using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The names pasted controls take. VB6 keeps a control's name wherever the form it's pasted into has no control of that name,
/// as after a cut (measured, #1480), so its event procedures go on running. HexIDE gave every one the next default name, so
/// cutting <c>cmdOK</c> into a Frame left <c>cmdOK_Click</c> with nothing to run it.
/// </summary>
/// <remarks>
/// Read from the saved <c>.frm</c>, as a spec: <c>Frame1(cmdOK,cmdA#1)</c> is Frame1 holding cmdOK and cmdA with Index 1. A form
/// is written the same way, with a class after a colon where the name doesn't say it.
/// </remarks>
public class PasteNameTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private sealed record Node(string Name, List<Node> Children);

    private static List<Node> Parse(string spec)
    {
        var at = 0;
        List<Node> List()
        {
            var nodes = new List<Node>();
            while (at < spec.Length && spec[at] != ')')
            {
                var start = at;
                while (at < spec.Length && spec[at] is not (',' or '(' or ')')) at++;
                var node = new Node(spec[start..at], []);
                if (at < spec.Length && spec[at] == '(')
                {
                    at++;
                    node.Children.AddRange(List());
                    at++;
                }
                nodes.Add(node);
                if (at < spec.Length && spec[at] == ',') at++;
            }
            return nodes;
        }
        return List();
    }

    private static string Spec(IEnumerable<Node> nodes) =>
        string.Join(",", nodes.Select(n => n.Children.Count == 0 ? n.Name : $"{n.Name}({Spec(n.Children)})"));

    private static string Frm(string form, string spec)
    {
        var tab = 0;
        string Block(Node node, string indent)
        {
            var typed = node.Name.Split(':');
            var name = typed[0].Split('#');
            var type = typed.Length > 1 ? typed[1] : "VB." + name[0] switch
            {
                var frame when frame.StartsWith("Frame", StringComparison.Ordinal) || frame.StartsWith("fra", StringComparison.Ordinal) => "Frame",
                var text when text.StartsWith("txt", StringComparison.Ordinal) => "TextBox",
                _ => "CommandButton",
            };
            return $"{indent}Begin {type} {name[0]} \r\n{indent}   Height          =   495\r\n"
                + (name.Length > 1 ? $"{indent}   Index           =   {name[1]}\r\n" : "")
                + $"{indent}   Left            =   {120 * ++tab}\r\n{indent}   TabIndex        =   {tab - 1}\r\n"
                + $"{indent}   Top             =   120\r\n{indent}   Width           =   1215\r\n"
                + string.Concat(node.Children.Select(child => Block(child, indent + "   "))) + $"{indent}End\r\n";
        }
        return $"VERSION 5.00\r\nBegin VB.Form {form} \r\n   ClientHeight    =   4500\r\n   ClientWidth     =   6000\r\n"
            + string.Concat(Parse(spec).Select(node => Block(node, "   "))) + $"End\r\nAttribute VB_Name = \"{form}\"\r\n";
    }

    private static (FormEditViewModel Vm, FormDefinition Form) Open(string spec, string name = "Form1", ProjectDefinition? project = null)
    {
        project ??= new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Frm(name, spec), new NullSink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        return (new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form), form);
    }

    // The saved form's controls, sorted within each container: where a paste stacks isn't what's asked here.
    private static string Saved((FormEditViewModel Vm, FormDefinition Form) form)
    {
        form.Vm.CommitLayout();
        var root = new Node("", []);
        var open = new Stack<(int Indent, Node Node)>();
        var nodes = new Dictionary<Node, string>(ReferenceEqualityComparer.Instance);
        foreach (var line in new FormSerializer().Serialize(form.Form, "Form1.frm").frmText.Split("\r\n"))
        {
            if (Regex.Match(line, @"^( *)Begin \S+ (\S+)") is { Success: true } begin)
            {
                while (open.Count > 0 && open.Peek().Indent >= begin.Groups[1].Length) open.Pop();
                var node = new Node(begin.Groups[2].Value, []);
                (open.Count > 0 ? open.Peek().Node.Children : root.Children).Add(node);
                open.Push((begin.Groups[1].Length, node));
            }
            else if (Regex.Match(line, @"^( *)Index +=\s+(\d+)") is { Success: true } index && open.Count > 0)
                nodes[open.Peek().Node] = index.Groups[2].Value;
        }
        string Sorted(List<Node> children) => string.Join(",", children.Select(child =>
            child.Name + (nodes.TryGetValue(child, out var index) ? "#" + index : "")
            + (child.Children.Count == 0 ? "" : $"({Sorted(child.Children)})")).Order(StringComparer.Ordinal));
        return Sorted(root.Children.Single().Children);
    }

    private static void Select(FormEditViewModel vm, string? name)
    {
        vm.SelectedComponent = name is null ? vm.Form : Named(vm, name).Single();
        vm.SetSelectedComponents(name is null ? [] : [vm.SelectedComponent]);
    }

    private static IEnumerable<ComponentInstanceViewModel> Named(FormEditViewModel vm, string name) =>
        vm.AllComponents.Where(c => c.Name + (PropertyText.ArrayIndexOf(c.Instance) is { } index ? "#" + index : "") == name);

    // The controls named, together.
    private static void Take(FormEditViewModel vm, string names, bool cut)
    {
        var controls = names.Split('+').Select(name => Named(vm, name).Single()).ToList();
        vm.SelectedComponent = controls[^1];
        vm.SetSelectedComponents(controls);
        if (cut) vm.CutSelectedControls();
        else vm.CopySelectedControls();
    }

    [AvaloniaTheory]
    [InlineData("cmdOK,cmdCancel", "cmdOK", null, "cmdCancel,cmdOK")]
    [InlineData("cmdOK,cmdCancel,Frame1", "cmdOK", "Frame1", "Frame1(cmdOK),cmdCancel")]
    [InlineData("Command7,Command3", "Command7", null, "Command3,Command7")]
    [InlineData("cmdOK,cmdCancel,txtName", "cmdOK+txtName", null, "cmdCancel,cmdOK,txtName")]
    // A Frame's buttons came back with each other's names.
    [InlineData("Frame1(Command2,Command1)", "Frame1", null, "Frame1(Command1,Command2)")]
    [InlineData("fraMain(cmdOK,Frame2(cmdDeep)),Command1", "fraMain", null, "Command1,fraMain(Frame2(cmdDeep),cmdOK)")]
    public void A_cut_control_keeps_its_name(string form, string cut, string? into, string saved)
    {
        var opened = Open(form);
        Take(opened.Vm, cut, cut: true);

        Select(opened.Vm, into);
        opened.Vm.PasteControls();

        Saved(opened).Should().Be(saved);
    }

    // Where each button was, so a swap of two names shows.
    [AvaloniaFact]
    public void Each_button_of_a_cut_Frame_is_the_one_it_was()
    {
        var opened = Open("Frame1(Command2,Command1),Command3");
        var before = opened.Vm.AllComponents.Where(c => c.Name.StartsWith("Command", StringComparison.Ordinal)).ToDictionary(c => c.Name, c => c.RelativeLeft);
        Take(opened.Vm, "Frame1", cut: true);
        Select(opened.Vm, null);

        opened.Vm.PasteControls();

        opened.Vm.AllComponents.Where(c => c.Name.StartsWith("Command", StringComparison.Ordinal))
            .ToDictionary(c => c.Name, c => c.RelativeLeft).Should().BeEquivalentTo(before);
    }

    [AvaloniaFact]
    public void A_second_paste_of_a_cut_control_gets_a_new_name()
    {
        var opened = Open("cmdOK,cmdCancel");
        Take(opened.Vm, "cmdOK", cut: true);

        for (var i = 0; i < 2; i++)
        {
            Select(opened.Vm, null);
            opened.Vm.PasteControls();
        }

        Saved(opened).Should().Be("Command1,cmdCancel,cmdOK");
    }

    [AvaloniaTheory]
    [InlineData("cmdOK,cmdCancel", "cmdOK", "Command1,cmdCancel,cmdOK")]
    [InlineData("Command3,Command1", "Command3", "Command1,Command2,Command3")]
    [InlineData("Frame1(cmdOK)", "Frame1", "Frame1(cmdOK),Frame2(Command1)")]
    public void A_copy_on_its_own_form_gets_a_new_name(string form, string copied, string saved)
    {
        var opened = Open(form);
        Take(opened.Vm, copied, cut: false);

        Select(opened.Vm, null);
        opened.Vm.PasteControls();

        Saved(opened).Should().Be(saved);
    }

    [AvaloniaTheory]
    [InlineData("cmdOK,Command1", "cmdOK", true, "Command1", "Command1,cmdOK")]
    [InlineData("cmdOK,Command1", "cmdOK", false, "Command1", "Command1,cmdOK")]
    [InlineData("cmdOK,Command1", "cmdOK", true, "cmdOK", "Command1,cmdOK")]
    [InlineData("cmdOK,Command1", "cmdOK", true, "CMDOK", "CMDOK,Command1")]
    [InlineData("fraMain(cmdOK,cmdNo)", "fraMain", true, "cmdOK", "cmdOK,fraMain(Command1,cmdNo)")]
    // The new name must not be one another pasted control keeps, or the two would swap event procedures.
    [InlineData("Command1,Command2", "Command1+Command2", false, "Command1", "Command1,Command2,Command3")]
    public void Another_form_keeps_the_names_it_has_free(string form, string taken, bool cut, string target, string saved)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var from = Open(form, project: project);
        var to = Open(target, "Form2", project);
        Take(from.Vm, taken, cut);

        Select(to.Vm, null);
        to.Vm.PasteControls();

        Saved(to).Should().Be(saved);
    }

    [AvaloniaFact]
    public void Of_two_copies_the_one_whose_name_is_free_keeps_it()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var from = Open("Command1,Command2", project: project);
        var to = Open("Command1", "Form2", project);
        var second = Named(from.Vm, "Command2").Single().RelativeLeft - Named(from.Vm, "Command1").Single().RelativeLeft;
        Take(from.Vm, "Command1+Command2", cut: false);
        Select(to.Vm, null);

        to.Vm.PasteControls();

        Named(to.Vm, "Command2").Single().RelativeLeft.Should().Be(second);
        Named(to.Vm, "Command3").Single().RelativeLeft.Should().Be(0);
    }

    [AvaloniaFact]
    public void Undo_and_Redo_after_a_paste_keep_the_name()
    {
        var opened = Open("cmdOK,cmdCancel");
        Take(opened.Vm, "cmdOK", cut: true);
        Select(opened.Vm, null);
        opened.Vm.PasteControls();

        opened.Vm.UndoStack.Undo();
        Saved(opened).Should().Be("cmdCancel");
        opened.Vm.UndoStack.Undo();
        Saved(opened).Should().Be("cmdCancel,cmdOK");
        opened.Vm.UndoStack.Redo();
        opened.Vm.UndoStack.Redo();
        Saved(opened).Should().Be("cmdCancel,cmdOK");
    }

    // Measured in VB6 (#8013), but for the mixed rows, which are reasoned from them: an element never asks. It keeps its name and
    // Index, and where the Index is taken it gets the lowest free one.
    [AvaloniaTheory]
    [InlineData("cmdA#0,cmdA#1", "cmdA#1", true, null, "cmdA#0,cmdA#1")]
    [InlineData("cmdA#0,cmdA#1", "cmdA#0", true, null, "cmdA#0,cmdA#1")]
    [InlineData("Frame1(cmdA#0,cmdA#1),Command1", "Frame1", true, null, "Command1,Frame1(cmdA#0,cmdA#1)")]
    [InlineData("cmdA#0,cmdA#1", "cmdA#1", false, null, "cmdA#0,cmdA#1,cmdA#2")]
    [InlineData("cmdA#0,cmdA#1,Frame1", "cmdA#1", true, "Frame1", "Frame1(cmdA#1),cmdA#0")]
    [InlineData("Frame1(cmdA#0,cmdA#1),cmdA#2", "Frame1", true, null, "Frame1(cmdA#0,cmdA#1),cmdA#2")]
    [InlineData("cmdA#0,cmdA#1", "cmdA#0+cmdA#1", false, null, "cmdA#0,cmdA#1,cmdA#2,cmdA#3")]
    [InlineData("cmdA#0,cmdA#4", "cmdA#0", false, null, "cmdA#0,cmdA#1,cmdA#4")]
    [InlineData("cmdA#0,cmdA#4", "cmdA#0+cmdA#4", false, null, "cmdA#0,cmdA#1,cmdA#2,cmdA#4")]
    [InlineData("cmdA#0,cmdA#4", "cmdA#4", true, null, "cmdA#0,cmdA#4")]
    [InlineData("Frame1(cmdA#0,cmdA#1)", "Frame1", false, null, "Frame1(cmdA#0,cmdA#1),Frame2(cmdA#2,cmdA#3)")]
    public void An_element_of_a_control_array_stays_in_it(string form, string taken, bool cut, string? into, string saved)
    {
        var opened = Open(form);
        Take(opened.Vm, taken, cut);

        Select(opened.Vm, into);
        opened.Vm.PasteControls();

        Saved(opened).Should().Be(saved);
    }

    [AvaloniaFact]
    public void A_second_paste_of_a_cut_element_gets_the_next_Index()
    {
        var opened = Open("cmdA#0,cmdA#1");
        Take(opened.Vm, "cmdA#1", cut: true);

        for (var i = 0; i < 2; i++)
        {
            Select(opened.Vm, null);
            opened.Vm.PasteControls();
        }

        Saved(opened).Should().Be("cmdA#0,cmdA#1,cmdA#2");
        opened.Vm.UndoStack.Undo();
        Saved(opened).Should().Be("cmdA#0,cmdA#1");
        opened.Vm.UndoStack.Redo();
        Saved(opened).Should().Be("cmdA#0,cmdA#1,cmdA#2");
    }

    // Measured in VB6 (#8013).
    [AvaloniaTheory]
    [InlineData("cmdA#0,cmdA#4", "cmdA#0", 4, "cmdA#0,cmdA#1,cmdA#2,cmdA#3,cmdA#4,cmdA#5")]
    [InlineData("cmdA#2,cmdA#4", "cmdA#2", 1, "cmdA#0,cmdA#2,cmdA#4")]
    [InlineData("cmdA#2,cmdA#4", "cmdA#2", 3, "cmdA#0,cmdA#1,cmdA#2,cmdA#3,cmdA#4")]
    public void Each_paste_of_an_element_fills_the_lowest_gap(string form, string taken, int pastes, string saved)
    {
        var opened = Open(form);
        Take(opened.Vm, taken, cut: false);

        for (var i = 0; i < pastes; i++)
        {
            Select(opened.Vm, null);
            opened.Vm.PasteControls();
        }

        Saved(opened).Should().Be(saved);
    }

    [AvaloniaTheory]
    [InlineData("Command1", "Command1,cmdA#1")]
    [InlineData("cmdA#0", "cmdA#0,cmdA#1")]
    [InlineData("cmdA#1", "cmdA#0,cmdA#1")]
    // Not an array there, and not an array of buttons: the name is another control's, so the paste gets a new one.
    [InlineData("cmdA", "Command1#1,cmdA")]
    [InlineData("cmdA#0:VB.TextBox", "Command1#1,cmdA#0")]
    // One of the array is in a container HexIDE carries as text, so which Indexes are free isn't known.
    [InlineData("cmdA#0,Panel1:NoSuchLib.Panel(cmdA#5)", "Command1#1,Panel1(cmdA#5),cmdA#0")]
    // The highest Index VB6 has, and one only a file could hold.
    [InlineData("cmdA#1,cmdA#32767", "cmdA#0,cmdA#1,cmdA#32767")]
    [InlineData("cmdA#1,cmdA#2147483647", "cmdA#0,cmdA#1,cmdA#2147483647")]
    public void An_element_pasted_into_another_form(string target, string saved)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var from = Open("cmdA#0,cmdA#1", project: project);
        var to = Open(target, "Form2", project);
        Take(from.Vm, "cmdA#1", cut: false);

        Select(to.Vm, null);
        to.Vm.PasteControls();

        Saved(to).Should().Be(saved);
    }
}
