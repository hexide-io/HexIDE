using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Core;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tools;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A line about what a debugger ignores shows Immediate, which nobody asked for (#8925). Opening a tool lays the panes out again, and
/// whoever was typing would have lost the keyboard to nobody.
/// </summary>
public class ImmediateShownUnaskedTests
{
    [AvaloniaTheory]
    [InlineData("code", "closed", "", "code")]
    [InlineData("code", "covered", "", "code")]
    [InlineData("code", "in front", "", "code")]
    [InlineData("Project", "closed", "", "Project")]
    // Under a dialog, as after a change in Options; with the program's own window in front; and with something else taking it meanwhile.
    [InlineData("code", "closed", "held", "code")]
    [InlineData("code", "closed", "away", "code")]
    [InlineData("code", "closed", "taken", "elsewhere")]
    public async Task The_keyboard_stays_where_it_was(string before, string immediate, string meanwhile, string after)
    {
        await using var owned = new RealComposition();
        var (composition, root) = (owned.Composition, owned.Composition.Root);
        root.ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        // Outside the panes, which are laid out again.
        var elsewhere = new TextBox();
        view.FindControl<DockPanel>("StatusBarPanel")!.Children.Add(elsewhere);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        try
        {
            composition.EditorService.EditCode(form);
            root.SetToolWindowVisible("Immediate", immediate != "closed").Error.Should().BeNull();
            if (immediate == "covered")
            {
                root.OpenLocalsTool();
                var tabs = (IDock)root.Immediate.Owner!;
                if (!ReferenceEquals(root.Locals.Owner, tabs)) root.Layout.Factory!.MoveDockable((IDock)root.Locals.Owner!, tabs, root.Locals, null);
                tabs.ActiveDockable = root.Locals;
            }
            await Settle();
            window.UpdateLayout();
            await Settle();
            Shown().Should().Be(immediate == "in front", "the premise");
            Holder(before).Focus().Should().BeTrue();
            await Settle();
            if (meanwhile == "held") window.IsEnabled = false;
            if (meanwhile == "away") WindowActivationTests.Leave(window);

            root.ShowImmediateTool();
            if (meanwhile == "taken") elsewhere.Focus().Should().BeTrue();
            await Settle();
            window.UpdateLayout();
            await Settle();

            Shown().Should().BeTrue();
            if (meanwhile == "held") window.IsEnabled = true;
            if (meanwhile == "away")
            {
                window.FocusManager!.GetFocusedElement().Should().BeNull("another window has the keyboard, and keeps it");
                window.Activate();
            }
            await Settle();
            var focused = window.FocusManager!.GetFocusedElement() as Control;
            ReferenceEquals(focused, Holder(after)).Should().BeTrue($"{focused?.GetType().Name ?? "nothing"} has it");

            bool Shown() => view.GetVisualDescendants().OfType<ImmediateToolView>().Any(v => v.IsEffectivelyVisible);
            Control Holder(string place) => place switch
            {
                "code" => view.GetVisualDescendants().OfType<HexIDE.Forms.Views.CodeEditorView>().Single(v => v.IsEffectivelyVisible).ActiveTextArea,
                "Project" => view.GetVisualDescendants().OfType<TreeViewItem>().First(i => i.IsEffectivelyVisible),
                _ => elsewhere,
            };
        }
        finally { composition.ProjectManager.UnloadAllProjects(); window.Close(); }
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
