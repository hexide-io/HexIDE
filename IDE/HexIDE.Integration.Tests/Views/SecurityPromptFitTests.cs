using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using MessageBox = HexIDE.Dialogs.MessageBox;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A security question names every file it is about, since a Yes covers them all (#7511), so its box has to hold a list of any
/// length: the text scrolls, the buttons stay in view, and what a Yes does is read before the list.
/// </summary>
public sealed class SecurityPromptFitTests : IDisposable
{
    private const int Modules = 100;
    private readonly LocalizationService localization = new();
    private readonly Func<Window, (PixelRect WorkingArea, double Scaling)?> screenOf = MessageBox.ScreenOf;
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-prompt-fit-").FullName;
    private readonly List<Window> opened = [];

    public SecurityPromptFitTests() => localization.Apply("en");

    public void Dispose()
    {
        foreach (var window in opened)
            window.Close();
        MessageBox.ScreenOf = screenOf;
        Directory.Delete(directory, recursive: true);
    }

    // 1280 by 672 is what a 1280 by 720 screen leaves above the taskbar. At 150% the screen reports half as many pixels again,
    // which is what the box has to allow for.
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public async Task A_hundred_files_fit_the_screen_with_the_buttons_in_view_and_every_file_reachable(double scaling)
    {
        var (window, box) = Shown(await Question(), scaling, MessageBoxLayoutOf(security: true));

        window.Bounds.Height.Should().BeLessThanOrEqualTo(672);
        foreach (var button in Buttons(box))
            Bottom(button, window).Should().BeInRange(1, window.ClientSize.Height, "{0} is in view", button.Content);
        var view = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        view.Extent.Height.Should().BeGreaterThan(view.Viewport.Height, "a hundred names don't fit");
        var text = (TextBlock)view.Content!;
        text.Text.Should().Contain("Module1.bas").And.Contain($"Module{Modules}.bas");

        window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
        Dispatcher.UIThread.RunJobs();

        (view.Offset.Y + view.Viewport.Height).Should().BeApproximately(view.Extent.Height, 1, "End reaches the last file");
        foreach (var button in Buttons(box))
            Bottom(button, window).Should().BeInRange(1, window.ClientSize.Height, "{0} stays in view", button.Content);
    }

    // A window is placed when it's shown. One whose text arrived afterwards was centred while empty and grew off the bottom of
    // the screen, its buttons with it. On headless Avalonia's own screen, which is where it places a window.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(600)]
    public async Task The_whole_box_is_on_the_screen_wherever_its_owner_is(int ownerTop)
    {
        var question = await Question();
        var owner = new Window { Width = 800, Height = 600, Position = new PixelPoint(200, ownerTop), WindowStartupLocation = WindowStartupLocation.Manual };
        owner.Show();
        var area = owner.Screens.Primary!.WorkingArea;
        MessageBox.ScreenOf = screenOf;

        var (window, _) = Shown(question, null, MessageBoxLayoutOf(security: true), owner);

        window.Bounds.Height.Should().BeGreaterThan(area.Height / 2.0, "or there's nothing to place");
        window.Position.Y.Should().BeGreaterThanOrEqualTo(area.Y);
        (window.Position.Y + window.Bounds.Height).Should().BeLessThanOrEqualTo(area.Bottom);
    }

    [AvaloniaFact]
    public void An_ordinary_box_is_centred_on_its_owner_at_its_own_size()
    {
        var owner = new Window { Width = 800, Height = 600, Position = new PixelPoint(200, 100), WindowStartupLocation = WindowStartupLocation.Manual };
        owner.Show();

        var (window, _) = Shown(string.Join("\n", Enumerable.Repeat("A line of an ordinary message.", 20)), null, MessageBoxLayoutOf(security: false), owner);

        (window.Position.Y + window.Bounds.Height / 2).Should().BeApproximately(100 + 300, 2);
        (window.Position.X + window.Bounds.Width / 2).Should().BeApproximately(200 + 400, 2);
    }

    [AvaloniaFact]
    public async Task What_a_Yes_does_and_how_many_files_it_covers_are_read_before_the_list()
    {
        var question = await Question();

        var list = question.IndexOf("Module1.bas", StringComparison.Ordinal);
        question.IndexOf(localization.GetString("Str.CodeTrust.RemovesMark"), StringComparison.Ordinal).Should().BeInRange(0, list);
        question.IndexOf("Run it?", StringComparison.Ordinal).Should().BeInRange(0, list);
        question.IndexOf($"Files from outside this computer: {Modules}\n", StringComparison.Ordinal).Should().BeInRange(0, list);
        question.Should().EndWith($"Module{Modules}.bas, marked as downloaded");
    }

    [AvaloniaFact]
    public async Task No_keeps_the_focus_and_the_box_still_scrolls_from_the_keyboard()
    {
        var (window, box) = Shown(await Question(), 1, MessageBoxLayoutOf(security: true));
        var no = Buttons(box).Last();
        var view = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        no.IsFocused.Should().BeTrue();

        window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
        Dispatcher.UIThread.RunJobs();

        view.Offset.Y.Should().BeGreaterThan(0);
        no.IsFocused.Should().BeTrue();
    }

    // A short question is laid out as it was, and so is any box that asks nothing of the kind.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_short_question_takes_no_more_room_than_an_ordinary_box(bool security)
    {
        var (ordinary, _) = Shown("Run it?", 1, MessageBoxLayoutOf(security: false));
        var (window, box) = Shown("Run it?", 1, MessageBoxLayoutOf(security));

        window.ClientSize.Should().Be(ordinary.ClientSize);
        box.GetVisualDescendants().OfType<ScrollViewer>().Any().Should().Be(security);
    }

    private static MessageBoxLayout MessageBoxLayoutOf(bool security) =>
        MessageBoxLayout.SecondButtonDefault | (security ? MessageBoxLayout.SecurityPrompt : MessageBoxLayout.None);

    private async Task<string> Question()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Invoices") { AbsolutePath = Written("Invoices.vbp") };
        var baselines = new FileBaselineStore();
        for (var i = 1; i <= Modules; i++)
        {
            var file = Written($"Module{i}.bas");
            baselines.Record(file, File.ReadAllBytes(file));
            project.AddModule(new ModuleDefinition(project, "Module" + i, ModuleKind.StandardModule) { AbsolutePath = file });
        }
        string? question = null;
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(default!).ReturnsForAnyArgs(call =>
        {
            question = call.ArgAt<string>(0);
            return MessageBoxResult.No;
        });
        var trust = new CodeTrust(windows, localization, path => path.EndsWith(".bas", StringComparison.Ordinal), baselines);
        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeFalse();
        return question!;
    }

    private string Written(string name)
    {
        var path = Path.Join(directory, name);
        File.WriteAllText(path, "x");
        return path;
    }

    private (Window Window, MessageBox Box) Shown(string text, double? scaling, MessageBoxLayout layout, Window? owner = null)
    {
        if (scaling is { } factor)
            MessageBox.ScreenOf = _ => (new PixelRect(0, 0, (int)(1280 * factor), (int)(672 * factor)), factor);
        owner ??= new Window();
        if (!owner.IsVisible)
            owner.Show();
        var box = new MessageBox
        {
            Text = text, Buttons = MessageBoxButtons.YesNo, Icon = MessageBoxIcon.Warning,
            DefaultButton = layout.HasFlag(MessageBoxLayout.SecondButtonDefault) ? 1 : 0,
            IsSecurityPrompt = layout.HasFlag(MessageBoxLayout.SecurityPrompt),
        };
        var window = new WindowManager(localization).MakeDialogWindow("Code from outside this computer", box);
        opened.Add(window);
        opened.Add(owner);
        _ = box.ShowAndWait(window, owner);
        Dispatcher.UIThread.RunJobs();
        return (window, box);
    }

    private static Button[] Buttons(MessageBox box) =>
        box.GetVisualDescendants().OfType<Button>().Where(button => button.Content is string { Length: > 0 }).ToArray();

    private static double Bottom(Control control, Window window) =>
        control.TranslatePoint(new Point(0, control.Bounds.Height), window)!.Value.Y;
}
