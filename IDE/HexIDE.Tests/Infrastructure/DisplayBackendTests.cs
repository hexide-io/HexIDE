using System.Reflection;
using Avalonia;
using Avalonia.Media;
using HexIDE.Desktop;
using HexIDE.Infrastructure;
using HexIDE.Startup;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HexIDE.Tests.Infrastructure;

public class DisplayBackendTests
{
    [Theory]
    [InlineData("x11")]
    [InlineData("auto")]
    [InlineData("wayland")]
    public void Platform_option_accepts_each_backend(string value)
    {
        var option = ServerOptions.Options.SingleOrDefault(o => o.Name == "platform");
        option.Should().NotBeNull();
        var previous = ServerOptions.Platform;
        try
        {
            option!.Apply(value).Should().BeTrue();
            ServerOptions.Platform.Should().Be(value);
            var initializer = HexIDE.Desktop.Program.BuildAvaloniaApp().WindowingSubsystemInitializer;
            initializer.Should().NotBeNull();
            if (OperatingSystem.IsLinux())
                initializer!.Method.Name.Should().Contain(value switch
                {
                    "auto" => "UseWaylandWithFallback",
                    "wayland" => "UseWayland",
                    _ => "UseX11"
                });
        }
        finally
        {
            typeof(ServerOptions).GetProperty(nameof(ServerOptions.Platform))!.SetValue(null, previous);
        }
    }

    [Theory]
    [InlineData(null, null, "x11")]
    [InlineData(null, "auto", "auto")]
    [InlineData(null, "WAYLAND", "wayland")]
    [InlineData("x11", "wayland", "x11")]
    [InlineData("AUTO", "x11", "auto")]
    [InlineData("invalid", "wayland", "x11")]
    public void Selection_preserves_default_and_argument_precedence(string? argument, string? environment, string expected)
    {
        DisplayBackend.Select(argument, environment).Should().Be(expected);
    }

    public static bool IsLinux => OperatingSystem.IsLinux();

    [Theory(Skip = "Wayland startup is Linux-only", SkipUnless = nameof(IsLinux))]
    [InlineData("wayland", null)]
    [InlineData(null, "wayland")]
    public void Required_wayland_refuses_with_one_line_and_exit_two(string? argument, string? environment)
    {
        var previous = Console.Error;
        using var stderr = new StringWriter();
        var logged = new List<string>();
        try
        {
            Console.SetError(stderr);
            var exit = DisplayBackend.Run(DisplayBackend.Select(argument, environment),
                () => throw new Avalonia.Wayland.AvaloniaWaylandException("Unable to connect to Wayland display"),
                reason => string.Format(new HexIDE.Localization.LocalizationService()
                    .GetStringFrom("en", argument != null ? "Str.Startup.WaylandUnavailableArgument" : "Str.Startup.WaylandUnavailableEnvironment"), reason), logged.Add);

            exit.Should().Be(2);
            logged.Should().ContainSingle().Which.Should().Be(
                argument != null
                    ? "Native Wayland was required by --platform wayland, but no Wayland display could be reached: Unable to connect to Wayland display. Start with --platform x11 or --platform auto instead."
                    : "Native Wayland was required by HEXIDE_PLATFORM=wayland, but no Wayland display could be reached: Unable to connect to Wayland display. Set HEXIDE_PLATFORM to x11 or auto, or unset it.");
            stderr.ToString().Should().Be(logged.Single() + Environment.NewLine);
        }
        finally { Console.SetError(previous); }
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("x11")]
    public void Other_selections_do_not_handle_wayland_exceptions(string selection)
    {
        Action run = () => DisplayBackend.Run(selection,
            () => throw new Avalonia.Wayland.AvaloniaWaylandException("sentinel"),
            _ => throw new InvalidOperationException("must not format"), _ => throw new InvalidOperationException("must not log"));
        run.Should().Throw<Avalonia.Wayland.AvaloniaWaylandException>().WithMessage("sentinel");
    }

    [Fact]
    public void Required_wayland_does_not_handle_unrelated_exceptions()
    {
        Action run = () => DisplayBackend.Run("wayland", () => throw new InvalidOperationException("sentinel"),
            _ => throw new Exception("must not format"), _ => throw new Exception("must not log"));
        run.Should().Throw<InvalidOperationException>().WithMessage("sentinel");
    }

    [Fact]
    public void Successful_start_preserves_the_lifetime_exit_code()
    {
        DisplayBackend.Run("wayland", () => 7,
            _ => throw new Exception("must not format"), _ => throw new Exception("must not log")).Should().Be(7);
    }

    [Theory]
    [InlineData("IDE")]
    [InlineData("standalone")]
    public void Builder_configures_the_agreed_default_font_family(string app)
    {
        string[] names = ["First Sans", "\0\0", "First Sans", "Agreed Sans", "Agreed Sans"];
        var reads = 0;

        var builder = BuildApp(app, () => names[reads++]);

        (FontOptions(builder)?.DefaultFamilyName).Should().Be("Agreed Sans");
        reads.Should().Be(names.Length);
    }

    [Theory]
    [InlineData("IDE")]
    [InlineData("standalone")]
    public void Builder_leaves_the_default_unset_and_warns_with_read_shapes_when_no_name_agrees(string app)
    {
        var reads = 0;
        var previousLogger = Log.Logger;
        var previousError = Console.Error;
        var sink = new CapturingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        using var stderr = new StringWriter();
        AppBuilder builder;
        try
        {
            Log.Logger = logger;
            Console.SetError(stderr);
            builder = BuildApp(app, () => reads++ % 2 == 0 ? "\0\uFFFD\aPrivateA" : "PrivateB");
        }
        finally
        {
            Console.SetError(previousError);
            Log.Logger = previousLogger;
        }

        (FontOptions(builder)?.DefaultFamilyName).Should().BeNull();
        var warning = stderr.ToString();
        if (app == "IDE")
        {
            var entry = sink.Events.Should().ContainSingle().Subject;
            entry.Level.Should().Be(LogEventLevel.Warning);
            warning = entry.RenderMessage();
        }
        warning.Should().Contain("[length 11: 1 NUL, 1 U+FFFD, 1 other control]", Exactly.Times(5))
            .And.Contain("[length 8: 0 NUL, 0 U+FFFD, 0 other control]", Exactly.Times(5))
            .And.NotContain("PrivateA").And.NotContain("PrivateB").And.NotContain("0050");
        reads.Should().Be(10);
    }

    private static AppBuilder BuildApp(string app, Func<string> read)
    {
        if (app == "IDE")
            return HexIDE.Desktop.Program.BuildAvaloniaApp(read);

        // Both apps compile DisplayBackend, so exposing the runner's internals here would make the type ambiguous.
        var build = typeof(HexIDE.Standalone.Program).GetMethod(nameof(HexIDE.Standalone.Program.BuildAvaloniaApp),
            BindingFlags.Static | BindingFlags.NonPublic, [typeof(Func<string>)])
            ?? throw new InvalidOperationException("HexIDE.Standalone.Program.BuildAvaloniaApp no longer accepts a font reader.");
        return build.CreateDelegate<Func<Func<string>, AppBuilder>>()(read);
    }

    private static FontManagerOptions? FontOptions(AppBuilder builder)
    {
        // Run only the option registrations, in a private locator scope, without starting either windowing backend.
        var options = typeof(AppBuilder).GetField("_optionsInitializers", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw Missing("AppBuilder._optionsInitializers");
        var current = typeof(AvaloniaLocator).GetProperty("Current", BindingFlags.Static | BindingFlags.Public)
            ?? throw Missing("AvaloniaLocator.Current");
        var enterScope = typeof(AvaloniaLocator).GetMethod("EnterScope", BindingFlags.Static | BindingFlags.Public)
            ?? throw Missing("AvaloniaLocator.EnterScope");
        using var scope = (IDisposable?)enterScope.Invoke(null, null) ?? throw Missing("an AvaloniaLocator scope");
        ((Action?)options.GetValue(builder))?.Invoke();
        var locator = current.GetValue(null) ?? throw Missing("an AvaloniaLocator.Current value");
        var getService = locator.GetType().GetMethod("GetService", [typeof(Type)])
            ?? throw Missing("AvaloniaLocator.GetService(Type)");
        return (FontManagerOptions?)getService.Invoke(locator, [typeof(FontManagerOptions)]);
    }

    private static InvalidOperationException Missing(string member) => new(
        $"Avalonia no longer exposes {member}; update the startup font options test.");

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent)
        {
            // Another test's leaked task, whenever a GC collects it (#8135).
            if (logEvent.MessageTemplate.Text == LoggingSetup.UnobservedTaskMessage) return;
            Events.Add(logEvent);
        }
    }
}
