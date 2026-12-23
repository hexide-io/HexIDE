using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Tests.Infrastructure;
using NSubstitute.ClearExtensions;

namespace HexIDE.Tests.Addins;

public sealed class DuplicateAddinTests : IDisposable
{
    private readonly string _root = Path.Combine(TestRunDirectory.Root, "hexide-duplicates-" + Guid.NewGuid().ToString("N"));
    private readonly LocalizationService _localization = new();
    private readonly IHexIdeHost _host = ProbeHost();
    private readonly AddinOptionsService _options = new();
    private WeakReference? _probeContext;

    public void Dispose()
    {
        // The substitute retains the registry return and the probe's command delegates until it is cleared.
        _host.ClearSubstitute();
        WaitForProbeUnload(_probeContext);
        try { Directory.Delete(_root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void OnlyTheWinningPackageInitializes(bool firstVerified, bool secondVerified)
    {
        using var registry = Load("a", "b", firstVerified, secondVerified);
        var folders = new[] { Package("a"), Package("b") };
        var winner = !firstVerified && secondVerified ? 1 : 0;
        var loser = 1 - winner;
        registry.GetAll().Should().HaveCount(2);
        _host.Received(1).RegisterCommand("initialized", Path.GetFileName(folders[winner]), Arg.Any<Action>(), null, null);
        _host.DidNotReceive().RegisterCommand("initialized", Path.GetFileName(folders[loser]), Arg.Any<Action>(), null, null);
        registry.GetStatus(folders[winner]).Should().Be(firstVerified || secondVerified ? AddinStatus.Loaded : AddinStatus.DeveloperUnsigned);
        registry.GetStatus(folders[loser]).Should().Be(AddinStatus.Error);
        ((AddinToolWindowService)_host.ToolWindows).Tools.Should().ContainSingle().Which.Title.Should().Be(Path.GetFileName(folders[winner]));
        ((AddinMenuService)_host.Menus).ToolsItems.Should().ContainSingle().Which.Header.Should().Be(Path.GetFileName(folders[winner]));
        var info = registry.GetAll().Single(info => info.AssemblyPath == folders[loser]);
        new AddinOptionsPageViewModel(registry, info).StatusText.Should().Contain("com.hexide.aichat").And.Contain(folders[winner]);
        registry.SetEnabled(folders[loser], false);
        registry.SetEnabled(folders[loser], true);
        registry.GetStatus(folders[loser]).Should().Be(AddinStatus.Error);
    }

    [AvaloniaFact]
    public void A_refused_duplicate_does_not_find_the_winning_package_s_Options_page() =>
        CheckRefusedOptionsPage("a", "b");

    public static bool IsLinux => OperatingSystem.IsLinux();

    [AvaloniaFact(Skip = "Requires case-distinct package directories on Linux.", SkipUnless = nameof(IsLinux))]
    public void A_refused_duplicate_in_a_case_distinct_folder_does_not_find_the_winning_package_s_Options_page() =>
        CheckRefusedOptionsPage("A", "a");

    private void CheckRefusedOptionsPage(string winningFolder, string refusedFolder)
    {
        using var registry = Load(winningFolder, refusedFolder, firstVerified: true, secondVerified: true);
        var refused = registry.GetAll().Single(info => info.AssemblyPath == Package(refusedFolder));
        refused.LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.DuplicateId", "com.hexide.aichat", Package(winningFolder)));
        _host.Received(1).RegisterCommand("initialized", winningFolder, Arg.Any<Action>(), null, null);

        _options.GetFactoryFor(Package(winningFolder)).Should().NotBeNull("the winner registered its page");
        _options.GetFactoryFor(refused.AssemblyPath).Should().BeNull();
    }

    private string Package(string folder) => Path.Combine(_root, "addins", folder);

    private AddinRegistry Load(string firstFolder, string secondFolder, bool firstVerified, bool secondVerified)
    {
        var verifier = Substitute.For<IPackageVerifier>();
        var consent = new ConsentStore(Path.Combine(_root, "consent.json"));
        var folders = new[] { Package(firstFolder), Package(secondFolder) };
        for (var i = 0; i < folders.Length; i++)
        {
            Directory.CreateDirectory(folders[i]);
            const string entry = "DuplicateProbe.dll";
            WriteProbe(Path.Combine(folders[i], entry), Path.GetFileName(folders[i]), registerOptions: true);
            var verified = i == 0 ? firstVerified : secondVerified;
            verifier.Verify(folders[i]).Returns(new PackageVerificationResult(
                verified ? PackageVerdict.Verified : PackageVerdict.Untrusted,
                new AddinManifest { Id = "com.hexide.aichat", Title = "AI Chat", Entry = entry }, null, null, null)
                { IsFirstParty = verified, ManifestHash = i.ToString() });
            consent.Record("com.hexide.aichat", "", i.ToString(), ConsentDecisions.Allow);
        }
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(true);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(true);
        _host.ToolWindows.Returns(new AddinToolWindowService(_localization));
        _host.Menus.Returns(new AddinMenuService(_localization));
        _host.Options.Returns(_options);
        var registry = new AddinRegistry(verifier, settings, developer, Substitute.For<IWindowManager>(), _localization,
            consent, new RevocationStore(null, Path.Combine(_root, "revocations")), Path.Combine(_root, "state.json"), Path.Combine(_root, "addins"));
        _host.Registry.Returns(registry);
        registry.LoadAll(_host);
        _probeContext = ProbeLoadContext(_root);
        return registry;
    }

    internal static IHexIdeHost ProbeHost()
    {
        var host = Substitute.For<IHexIdeHost>();
        // The automatic return is cached by the call arguments, which include the probe's delegate.
        var handle = Substitute.For<IDisposable>();
        host.RegisterCommand(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Action>(), Arg.Any<string?>(), Arg.Any<Func<bool>?>())
            .Returns(handle);
        return host;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static WeakReference ProbeLoadContext(string root)
    {
        var prefix = root + Path.DirectorySeparatorChar;
        var context = AssemblyLoadContext.All.Single(context => context.IsCollectible &&
            context.Assemblies.Any(assembly => assembly.Location.StartsWith(prefix, StringComparison.Ordinal)));
        return new WeakReference(context, trackResurrection: true);
    }

    // Registry disposal requests unload. The file-backed assembly is released once the context is collected.
    internal static void WaitForProbeUnload(WeakReference? context)
    {
        for (var attempt = 0; attempt < 10 && context?.IsAlive == true; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        (context?.IsAlive ?? false).Should().BeFalse("the probe context must be released before its files are deleted");
    }

    internal static void WriteProbe(string path, string label) => WriteProbe(path, label, registerOptions: false);

    private static void WriteProbe(string path, string label, bool registerOptions)
    {
        var registration = registerOptions ? $"options = host.Options.RegisterOptionsPage(() => \"{label}\");" : "";
        var source = $$"""
            using System;
            using HexIDE.Addins;
            public sealed class DuplicateProbe : IAddin
            {
                private IDisposable tool;
                private IDisposable menu;
                private IDisposable options;
                public void Initialize(IHexIdeHost host)
                {
                    {{registration}}
                    host.RegisterCommand("initialized", "{{label}}", () => { });
                    tool = host.ToolWindows.Register("probe", "{{label}}", null, () => { host.RegisterCommand("factory", "{{label}}", () => { }); return new object(); });
                    menu = host.Menus.Add("Tools", "{{label}}", null, () => { });
                }
                public void Dispose() { tool?.Dispose(); menu?.Dispose(); options?.Dispose(); }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(IAddin).Assembly.Location).Distinct()
            .Select(file => MetadataReference.CreateFromFile(file));
        var compilation = CSharpCompilation.Create("DuplicateProbe", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = compilation.Emit(path);
        result.Success.Should().BeTrue(string.Join("; ", result.Diagnostics));
    }
}
