using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using ModelContextProtocol.Server;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// No automation tool gives away text that may be a secret (#1209): an environment variable's value or an argument, which the
/// question before a launch file starts a program shows the person in full. The tools are read from the code, so a new one that
/// takes a control or a window is covered here, or fails until this test can call it. A picture shows what the person sees.
/// </summary>
public sealed class PrivateTextToolTests : IDisposable
{
    private const string Secret = "hunter2-value";
    private const string Argument = "--password=opensesame";

    private readonly Window ide = new() { Title = "IDE" };
    private readonly IApplicationLifetime? previousLifetime = Application.Current!.ApplicationLifetime;
    private readonly FieldInfo lifetimeField = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
        .Single(field => field.FieldType == typeof(IApplicationLifetime));
    private readonly List<Window> windows = [];

    public PrivateTextToolTests()
    {
        windows.Add(ide);
        var lifetime = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(ide);
        lifetime.Windows.Returns(windows);
        lifetimeField.SetValue(Application.Current, lifetime);
        ide.Show();
    }

    public void Dispose()
    {
        foreach (var window in windows.AsEnumerable().Reverse()) window.Close();
        lifetimeField.SetValue(Application.Current, previousLifetime);
    }

    private Window Ask()
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var folder = Path.GetTempPath();
        var question = new AdapterLaunchViewModel(AdapterCommand.Of(Path.Combine(folder, "launch.json"), new DapLaunchConfiguration
        {
            Executable = Path.Combine(folder, "adapter.exe"),
            Arguments = [Argument],
            WorkingDirectory = folder,
            Environment = new() { ["API_TOKEN"] = Secret },
            AdapterId = "fixture",
            Launch = JsonSerializer.SerializeToElement(new { }),
        }), changed: false, code: null, localization);
        var window = new DialogWindow { DataContext = question, Content = new AdapterLaunchView { DataContext = question } };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).Should()
            .Contain($"\"{Secret}\"", "the person sees it").And.Contain($"\"{Argument}\"");
        return window;
    }

    /// <summary>The tools that read or act on a control or a window, by the parameters that name one.</summary>
    private static MethodInfo[] Readers() => typeof(HexIdeTools).GetMethods()
        .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null
            && method.GetParameters().Any(parameter => parameter.Name is "window" or "target" or "root"))
        .ToArray();

    private static string NameOf(MethodInfo tool) => tool.GetCustomAttribute<McpServerToolAttribute>()!.Name ?? tool.Name;

    /// <summary>What a tool answers when it is given <paramref name="path"/>, once for each action it can be asked for.</summary>
    private static async Task<List<object?>> Replies(HexIdeTools tools, MethodInfo tool, string path)
    {
        var parameters = tool.GetParameters();
        var actions = parameters.Any(parameter => parameter.Name == "action") ? UiAutomationDriver.Verbs.ToArray() : [""];
        var replies = new List<object?>();
        foreach (var action in actions)
        {
            var arguments = parameters.Select(parameter => parameter.Name switch
            {
                "target" or "root" => path,
                "action" => action,
                "text" => "x",
                "key" => "C",
                "modifiers" => "Ctrl",
                "state" => "Normal",
                "interactiveOnly" => false,
                "dwellMs" => 0,
                "ct" => TestContext.Current.CancellationToken,
                _ => parameter.HasDefaultValue ? parameter.DefaultValue
                    : throw new InvalidOperationException($"Say here what {NameOf(tool)}'s {parameter.Name} is, so that it can be called."),
            }).ToArray();
            var task = (Task)tool.Invoke(tools, arguments)!;
            await task;
            replies.Add(task.GetType().GetProperty("Result")!.GetValue(task));
        }
        return replies;
    }

    private static IEnumerable<string> Paths(UiNode node) => node.Children.SelectMany(Paths).Prepend(node.Path);

    [AvaloniaFact]
    public async Task No_tool_that_reads_a_control_gives_a_secret_in_text()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        using var context = new IdeContext(null!, Substitute.For<IDocumentDockService>(), Substitute.For<HexIDE.Lsp.ILspClient>(),
            null!, null!, null!, null!, null!, null!, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            composition.Root, null!, null!, null!, null!, composition.Capture, null!, composition.LocalizationService, null!);
        var tools = new HexIdeTools(context);
        var window = Ask();
        var paths = Paths(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false)).ToArray();
        paths.Length.Should().BeGreaterThan(15, "the whole question is walked");
        var readers = Readers();
        readers.Select(NameOf).Should().Contain(["take_snapshot", "dump_visual_tree", "inspect_element", "interact", "hover", "press_key", "type_text"]);

        var named = new HashSet<string>();
        foreach (var tool in readers)
            foreach (var path in tool.GetParameters().Any(parameter => parameter.Name is "target" or "root") ? paths : ["Window"])
                foreach (var reply in await Replies(tools, tool, path))
                {
                    if (reply is SnapshotResult { Path: { } picture })
                        File.Delete(picture);
                    var text = JsonSerializer.Serialize(reply);
                    text.Should().NotContain("hunter2", "{0} read {1}", NameOf(tool), path).And.NotContain("opensesame");
                    if (text.Contains("API_TOKEN"))
                        named.Add(NameOf(tool));
                }

        named.Should().Contain(["dump_visual_tree", "inspect_element"], "a variable's name is given, so these read the question");
        windows.Should().Contain(window);
        window.IsVisible.Should().BeTrue("no tool answered it");
    }

    // A view shows such text through a control it has to mark. One that forgot is hidden by what it shows.
    [AvaloniaFact]
    public void A_control_whose_data_is_private_is_hidden_though_no_view_marked_it()
    {
        var control = new TextBox { DataContext = new PrivateText(Secret), Text = Secret };
        var window = new Window { Content = control };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        JsonSerializer.Serialize(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false)).Should().NotContain("hunter2");
        JsonSerializer.Serialize(UiAutomationDriver.Inspect(control, "Window", window)).Should().NotContain("hunter2");
    }
}
