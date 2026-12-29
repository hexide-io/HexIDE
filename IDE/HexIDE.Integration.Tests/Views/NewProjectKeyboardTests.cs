using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Ctrl+N and Enter made no project: no button of the window was the default, the focus began on the tab's header, and a list takes
/// Enter for itself (#8467).
/// </summary>
public sealed class NewProjectKeyboardTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-new-keys-").FullName;
    private readonly Window window;
    private readonly NewProjectViewModel dialog;
    private bool? closed;

    public NewProjectKeyboardTests()
    {
        Directory.CreateDirectory(Path.Join(directory, "sub"));
        Directory.CreateDirectory(Path.Join(directory, "sub", "leer"));
        File.WriteAllText(Path.Join(directory, "a.vbp"), "");
        File.WriteAllText(Path.Join(directory, "b.vbp"), "");
        File.WriteAllText(Path.Join(directory, "sub", "c.vbp"), "");
        var browser = new FileBrowserViewModel(Substitute.For<ILocalizationService>(), directory);
        browser.OfferProjects(["*.vbp"]);
        var recent = Substitute.For<IRecentProjectsService>();
        recent.GetRecent().Returns([Path.Join(directory, "a.vbp"), Path.Join(directory, "b.vbp")]);
        window = NewProjectLayoutTests.Open(browser, recent);
        dialog = (NewProjectViewModel)window.DataContext!;
        dialog.CloseRequested += result => closed ??= result;
        Settle();
    }

    public void Dispose()
    {
        if (closed is null) window.Close();
        Directory.Delete(directory, recursive: true);
    }

    private void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        if (closed is not null)
            return;
        window.KeyRelease(key, modifiers, physical, null);
        Settle();
    }

    private void Enter() => Press(Key.Enter, PhysicalKey.Enter);
    private void Down() => Press(Key.Down, PhysicalKey.ArrowDown);

    private Control Focused => (Control)window.FocusManager!.GetFocusedElement()!;
    private ListBox List => window.GetVisualDescendants().OfType<ListBox>().Single(list => list.IsEffectivelyVisible);
    private string[] Entries => [.. dialog.FileBrowser.Entries.Select(entry => entry.Name)];

    private void Page(int index)
    {
        dialog.SelectedTabIndex = index;
        Settle();
    }

    private void FocusItem(int index)
    {
        List.ContainerFromIndex(index)!.Focus(NavigationMethod.Tab);
        Settle();
    }

    [AvaloniaFact]
    public void Enter_makes_the_project_that_is_selected()
    {
        Focused.Should().BeSameAs(List.ContainerFromIndex(0), "the arrow keys go on from the selected template");

        Enter();

        closed.Should().BeTrue();
        dialog.ResultFilePath.Should().BeNull();
        dialog.SelectedTemplate.Should().BeSameAs(dialog.Templates[0]);
    }

    // The second template is one that HexIDE can't make yet: it says so, and the window stays.
    [AvaloniaFact]
    public void The_arrow_keys_choose_the_template_that_Enter_makes()
    {
        Press(Key.Right, PhysicalKey.ArrowRight);
        dialog.SelectedTemplate.Should().BeSameAs(dialog.Templates[1]);
        dialog.Templates[1].Supported.Should().BeFalse();
        Enter();
        closed.Should().BeNull();

        Press(Key.Left, PhysicalKey.ArrowLeft);
        Enter();

        closed.Should().BeTrue();
        dialog.SelectedTemplate.Should().BeSameAs(dialog.Templates[0]);
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Only_the_page_in_front_has_a_default_button(int page)
    {
        Page(page);

        var button = window.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault);

        button.Command.Should().BeSameAs(new[] { dialog.OkNew, dialog.OkExisting, dialog.OkRecent }[page]);
    }

    [AvaloniaFact]
    public void Enter_on_the_pages_header_makes_it_too()
    {
        window.GetVisualDescendants().OfType<TabItem>().First().Focus(NavigationMethod.Tab);
        Settle();

        Enter();

        closed.Should().BeTrue();
    }

    [AvaloniaFact]
    public void Enter_on_Cancel_cancels()
    {
        window.GetVisualDescendants().OfType<Button>().Single(button => button.IsCancel).Focus(NavigationMethod.Tab);
        Settle();

        Enter();

        closed.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("b.vbp", "b.vbp")]
    [InlineData("sub/c.vbp", "sub/c.vbp")]
    [InlineData("\"b.vbp\"", "b.vbp")]
    public void Enter_in_the_file_name_box_opens_that_file(string typed, string file)
    {
        Page(1);
        window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "ProjectFileName").Focus();
        window.KeyTextInput(typed);
        Settle();

        Enter();

        closed.Should().BeTrue();
        dialog.ResultFilePath.Should().Be(Path.GetFullPath(Path.Join(directory, file)));
    }

    [AvaloniaTheory]
    [InlineData("sub")]
    [InlineData("sub/")]
    [InlineData("\"sub\"")]
    public void Enter_in_the_file_name_box_goes_to_a_folder(string typed)
    {
        Page(1);
        window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "ProjectFileName").Focus();
        window.KeyTextInput(typed);
        Settle();

        Enter();

        closed.Should().BeNull();
        Entries.Should().Equal("leer", "c.vbp");
        dialog.FileBrowser.FileName.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Enter_on_a_folder_goes_into_it_and_the_keys_go_on_working()
    {
        Page(1);
        Entries.Should().Equal("sub", "a.vbp", "b.vbp");
        FocusItem(0);

        Enter();

        closed.Should().BeNull();
        Entries.Should().Equal("leer", "c.vbp");
        Focused.Should().BeSameAs(List.ContainerFromIndex(0));

        Down();
        Enter();

        closed.Should().BeTrue();
        dialog.ResultFilePath.Should().Be(Path.GetFullPath(Path.Join(directory, "sub", "c.vbp")));
    }

    [AvaloniaFact]
    public void An_empty_folder_leaves_the_focus_in_the_file_name_box()
    {
        Page(1);
        FocusItem(0);
        Enter();
        Enter();

        Entries.Should().BeEmpty();
        Focused.Name.Should().Be("ProjectFileName");
        closed.Should().BeNull();
    }

    [AvaloniaFact]
    public void Enter_on_a_recent_project_opens_it()
    {
        Page(2);
        FocusItem(0);
        Down();

        Enter();

        closed.Should().BeTrue();
        dialog.ResultFilePath.Should().Be(Path.Join(directory, "b.vbp"));
    }
}
