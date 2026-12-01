using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using HexIDE.Desktop;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HexIDE.Tests.Infrastructure;

public class NoProviderLaunchTests : CompositionTestBase
{
    protected override bool RegistersProvider => false;

    [Theory]
    [InlineData("--no-provider")]
    [InlineData("/no-provider")]
    [InlineData("--NO-PROVIDER")]
    public void TheFlagIsReadAndListed(string flag)
    {
        var property = typeof(ServerOptions).GetProperty("NoProvider");
        property.Should().NotBeNull();
        var previous = property!.GetValue(null);
        try
        {
            property.SetValue(null, false);
            ServerOptions.ParseArgs([flag], Environment.CurrentDirectory);
            property.GetValue(null).Should().Be(true);
            ServerOptions.HelpText(new ConsoleTarget(false, 120)).Should().Contain("--no-provider");
        }
        finally
        {
            property.SetValue(null, previous);
        }
    }

    [Fact]
    public void TheFlagReachesTheCompositionInDebugBuildsOnly()
    {
        var source = File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Desktop", "DesktopStartup.cs"))
            .ReplaceLineEndings("\n");
        const string apply = "if (ServerOptions.NoProvider)";
        var at = source.IndexOf(apply, StringComparison.Ordinal);
        at.Should().BeGreaterThan(0);
        source.LastIndexOf("#if DEBUG", at, StringComparison.Ordinal).Should().BeGreaterThan(
            source.LastIndexOf("#endif", at, StringComparison.Ordinal), "a release build leaves the flag inert");
        source.Split(apply).Should().HaveCount(2);
    }

    [AvaloniaFact]
    public void TheDesktopStartupDoesNotComposeTheProvider()
    {
        var properties = typeof(ServerOptions).GetProperties().Where(p => p.SetMethod != null)
            .ToDictionary(p => p, p => p.GetValue(null));
        var startup = Static.StartupProjectHook;
        var desktopStartup = Static.DesktopStartupHook;
        var recovery = Static.IsRecoveryMode;
        var capture = Static.CaptureLsp;
        var developer = Static.DeveloperMode;
        var withoutVb6 = Static.WithoutVb6;
        var provider = DesktopStartup.ComposedProvider;
        var previousLog = Log.Logger;
        var sink = Substitute.For<ILogEventSink>();
        using var log = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        var setup = Composition;
        var window = new Window();
        using var loader = setup.AddinLoader;
        try
        {
            foreach (var property in properties.Keys)
                property.SetValue(null, property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null);
            ServerOptions.ParseArgs(["--no-provider", "--profile", "none"], Environment.CurrentDirectory);
            Log.Logger = log;
            DesktopStartup.ComposedProvider = null;
            DesktopStartup.Register();
            var desktop = new ClassicDesktopStyleApplicationLifetime { MainWindow = window };
            Static.DesktopStartupHook!(setup, desktop);

            DesktopStartup.ComposedProvider.Should().BeNull();
            setup.ContributedProjects.Types.Should().BeEmpty();
            Static.WithoutVb6.Should().BeFalse();
            sink.Received(1).Emit(Arg.Is<LogEvent>(entry => entry.Level == LogEventLevel.Information
                && entry.MessageTemplate.Text == "Basic provider composition skipped (--no-provider)"));
        }
        finally
        {
            if (DesktopStartup.ComposedProvider != provider)
                DesktopStartup.ComposedProvider?.Dispose();
            DesktopStartup.ComposedProvider = provider;
            Static.StartupProjectHook = startup;
            Static.DesktopStartupHook = desktopStartup;
            Static.IsRecoveryMode = recovery;
            Static.CaptureLsp = capture;
            Static.DeveloperMode = developer;
            Static.WithoutVb6 = withoutVb6;
            Log.Logger = previousLog;
            foreach (var (property, value) in properties)
                property.SetValue(null, value);
            window.Close();
        }
    }
}
