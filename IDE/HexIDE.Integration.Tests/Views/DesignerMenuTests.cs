using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The menus on a form in the designer. VB6 shows them as the running form does, and a click on an item opens its code: the usual way
/// to write a menu item's Click (SP6, 2026-12-24, #8314).
/// </summary>
public sealed class DesignerMenuTests : IDisposable
{
    private const string Frm = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight    =   3000
           ClientWidth     =   6000
           Begin VB.Menu mnuFile
              Caption         =   "&File"
              Begin VB.Menu mnuClear
                 Caption         =   "&Clear"
              End
              Begin VB.Menu mnuLine
                 Caption         =   "-"
              End
              Begin VB.Menu mnuMore
                 Caption         =   "Fish && chips"
                 Begin VB.Menu mnuDeep
                    Caption         =   "One_two &three"
                 End
              End
              Begin VB.Menu mnuExit
                 Caption         =   "E&xit"
              End
           End
           Begin VB.Menu mnuHelp
              Caption         =   "&Help"
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private readonly IEditorService editors = Substitute.For<IEditorService>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly FormDefinition form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), Frm, new NullSink())!;

    private readonly Window window = new() { Width = 1000, Height = 800 };

    public void Dispose()
    {
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private Menu Designed()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(SettingsDefaults.GridWidth);
        var vm = new FormEditViewModel(null!, events, Substitute.For<IProjectService>(), editors, null!, settings,
            Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return view.FindControl<Menu>("FormMenuBar")!;
    }

    private static MenuItem[] Items(ItemsControl menu) => [.. menu.GetRealizedContainers().Cast<MenuItem>()];

    private static MenuItem[] Opened(MenuItem menu)
    {
        menu.IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        return Items(menu);
    }

    private static string Drawn(MenuItem item)
    {
        var caption = item.GetVisualDescendants().OfType<DesignerMenuCaption>().First();
        return caption.Inlines is { Count: > 0 } runs
            ? string.Concat(runs.Cast<Avalonia.Controls.Documents.Run>().Select(run => run.TextDecorations == TextDecorations.Underline ? $"[{run.Text}]" : run.Text))
            : caption.Text ?? "";
    }

    // As a person clicks: the press and the release go through the window, or the popup, that shows the item.
    private static void Click(MenuItem item)
    {
        var shows = TopLevel.GetTopLevel(item)!;
        var at = item.TranslatePoint(new Point(5, 5), shows)!.Value;
        shows.MouseMove(at);
        shows.MouseDown(at, MouseButton.Left);
        shows.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Menus_and_their_items_read_as_on_the_running_form()
    {
        var bar = Items(Designed());

        bar.Select(Drawn).Should().Equal("[F]ile", "[H]elp");
        var file = Opened(bar[0]);
        file.Should().HaveCount(4);
        new[] { file[0], file[2], file[3] }.Select(Drawn).Should().Equal("[C]lear", "Fish & chips", "E[x]it");
        ((IPseudoClasses)file[1].Classes).Contains(":separator").Should().BeTrue();
        var rule = file[1].GetVisualDescendants().OfType<Separator>().Single().Bounds;
        rule.Height.Should().Be(1);
        rule.Width.Should().BeGreaterThan(file[1].Bounds.Width / 2);
        Opened(file[2]).Select(Drawn).Should().Equal("One_two [t]hree");
        file.Select(AutomationProperties.GetName).Should().Equal("Clear", "-", "Fish & chips", "Exit");
    }

    [AvaloniaFact]
    public void A_caption_that_changes_is_drawn_again()
    {
        var bar = Items(Designed());

        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "mnuHelp").SetProperty(VBProperties.CaptionProperty, "A&bout");
        Dispatcher.UIThread.RunJobs();

        Drawn(bar[1]).Should().Be("A[b]out");
    }

    [AvaloniaTheory]
    [InlineData("mnuExit", true)]
    [InlineData("mnuDeep", true)]
    [InlineData("mnuHelp", true)]
    [InlineData("mnuFile", false)]
    [InlineData("mnuMore", false)]
    public async System.Threading.Tasks.Task A_click_on_an_item_opens_its_code(string name, bool opens)
    {
        var bar = Items(Designed());
        Click(bar[0]);
        bar[0].IsSubMenuOpen.Should().BeTrue();
        var file = Items(bar[0]);
        var item = bar.Concat(file).Concat(Opened(file[2])).Single(i => ((ComponentInstanceViewModel)i.DataContext!).Name == name);

        Click(item);
        for (var i = 0; i < 50 && !events.ReceivedCalls().Any(call => call.GetArguments()[0] is CreateOrNavigateToSubEvent); i++)
        {
            await System.Threading.Tasks.Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        editors.Received(opens ? 1 : 0).EditCode(form);
        events.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<CreateOrNavigateToSubEvent>().Select(e => e.Sub)
            .Should().Equal(opens ? [name + "_Click"] : []);
    }

    // The underline is only drawn, so no menu takes the letter. It went on to the Properties window and replaced the selected property.
    [AvaloniaFact]
    public void A_letter_typed_with_a_menu_open_leaves_the_selected_property_alone()
    {
        var bar = Items(Designed());
        Click(bar[0]);
        window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();
        Typed().Should().BeEmpty();

        bar[0].Close();
        window.GetVisualDescendants().OfType<FormEditView>().Single().RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "y" });
        Typed().Should().Equal("y");
    }

    private IEnumerable<string?> Typed() =>
        events.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<TextInputForPropertyEvent>().Select(typed => typed.Text);

    // The rule itself, pressed once; and an item with a menu of its own, pressed twice, which counted as a double click on the form.
    [AvaloniaTheory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void A_rule_and_a_double_click_on_a_submenu_open_no_code(int index, int presses)
    {
        var bar = Items(Designed());
        Click(bar[0]);
        var item = Items(bar[0])[index];
        Control on = index == 1 ? item.GetVisualDescendants().OfType<Separator>().Single() : item;
        var shows = TopLevel.GetTopLevel(item)!;
        var at = on.TranslatePoint(index == 1 ? new Point(on.Bounds.Width / 2, 0.5) : new Point(5, 5), shows)!.Value;
        shows.MouseMove(at);
        for (var press = 0; press < presses; press++)
        {
            shows.MouseDown(at, MouseButton.Left);
            shows.MouseUp(at, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();

        editors.DidNotReceive().EditCode(form);
    }
}
