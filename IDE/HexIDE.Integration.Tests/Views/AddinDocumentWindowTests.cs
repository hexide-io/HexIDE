using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>An add-in's window among the documents, as it's shown (#8918).</summary>
public class AddinDocumentWindowTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Showing_it_gives_it_the_room_and_the_keyboard_and_registering_it_neither(bool takesKeys)
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var root = composition.Root;
        root.ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        var probe = new AddinOrigin("probe", "Probe");
        var host = new AddinOwnedHost(composition.HexIdeHost, ((AddinToolWindowService)composition.HexIdeHost.ToolWindows).ForOwner(probe), probe);
        var content = new Border { Focusable = takesKeys };
        try
        {
            composition.EditorService.EditForm(form);
            await Settle();
            var designer = view.GetVisualDescendants().OfType<FormEditView>().Single();
            var room = designer.Bounds.Width;
            designer.FindControl<Control>("FormContainer")!.Focus().Should().BeTrue();

            using var handle = host.ToolWindows.Register("designer", new AddinTitle("Designer"), null, () => content, ToolWindowPlace.Documents);
            await Settle();
            designer.IsEffectivelyVisible.Should().BeTrue();
            designer.IsKeyboardFocusWithin.Should().BeTrue();

            handle.Show();
            await Settle();
            var shown = view.GetVisualDescendants().OfType<AddinToolWindowView>().Single();
            shown.IsEffectivelyVisible.Should().BeTrue();
            content.IsEffectivelyVisible.Should().BeTrue();
            content.Bounds.Width.Should().BeApproximately(room, 2);
            shown.IsKeyboardFocusWithin.Should().BeTrue();
            content.IsKeyboardFocusWithin.Should().Be(takesKeys);
        }
        finally { composition.ProjectManager.UnloadAllProjects(); window.Close(); }
    }

    /// <summary>Floated out of the documents, it goes back to its place there: when the floating window is closed, and when it's shown again.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_that_floats_goes_back_to_its_place_among_the_documents(bool closeTheWindow)
    {
        using var layouts = new LayoutSaveRedirect();
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var root = layouts.Root(owned);
        root.ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        var probe = new AddinOrigin("probe", "Probe");
        var host = new AddinOwnedHost(composition.HexIdeHost, ((AddinToolWindowService)composition.HexIdeHost.ToolWindows).ForOwner(probe), probe);
        try
        {
            using var handle = host.ToolWindows.Register("designer", new AddinTitle("Designer"), null, () => new Border(), ToolWindowPlace.Documents);
            using var other = host.ToolWindows.Register("other", new AddinTitle("Other"), null, () => new Border(), ToolWindowPlace.Documents);
            await Settle();
            var tabs = composition.DocumentDockService.AllTabs;
            var tool = tabs[0];
            var factory = (MainViewViewModel.DockFactory)root.Layout.Factory!;

            factory.FloatDockable(tool);
            await Settle();
            composition.DocumentDockService.AllTabs.Should().Equal(tabs[1]);
            var floating = ((Dock.Model.Controls.IRootDock)root.Layout).Windows.Should().ContainSingle().Subject;

            if (closeTheWindow) ((Window)floating.Host!).Close();
            else
            {
                factory.CloseDockable(tool);
                await Settle();
                composition.DocumentDockService.AllTabs.Should().Equal(tabs[1]);
                handle.Show();
            }
            await Settle();

            composition.DocumentDockService.AllTabs.Should().Equal(tabs);
            composition.DocumentDockService.ActiveTab.Should().BeSameAs(tool);
            ((Dock.Model.Controls.IRootDock)root.Layout).Windows.Should().BeNullOrEmpty();
        }
        finally { window.Close(); }
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
