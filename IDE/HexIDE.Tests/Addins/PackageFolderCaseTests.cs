using System.Diagnostics;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

/// <summary>
/// How add-in package folders are compared (#6048), by how the add-ins folder itself treats case (#6094). Where it tells case
/// apart, folders that differ only in case are two packages: a refused one's status, and turning its row off, are its own.
/// Where it ignores case, a choice saved under another spelling of a folder still applies.
/// </summary>
public sealed class PackageFolderCaseTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hexide-folder-case-" + Guid.NewGuid().ToString("N"));

    // Asked of the file system itself rather than of the code under test: Linux's usually tells case apart, and a Windows
    // folder does once it's told to.
    public static bool CanTellCaseApart { get; } = InAFolder(tellCaseApart: true, folder => !Directory.Exists(Path.Combine(folder, "a")));
    public static bool CanIgnoreCase { get; } = InAFolder(tellCaseApart: false, folder => Directory.Exists(Path.Combine(folder, "a")));

    private static bool InAFolder(bool tellCaseApart, Func<string, bool> ask)
    {
        var folder = Path.Combine(Path.GetTempPath(), "hexide-folder-case-" + Guid.NewGuid().ToString("N"));
        try
        {
            Make(folder, tellCaseApart);
            Directory.CreateDirectory(Path.Combine(folder, "A"));
            return ask(folder);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Make(string folder, bool tellCaseApart)
    {
        Directory.CreateDirectory(folder);
        if (!tellCaseApart || !OperatingSystem.IsWindows())
            return;
        // Per folder, and only while it's empty. Windows without the feature refuses, and the tests that need it skip.
        using var fsutil = Process.Start(new ProcessStartInfo("fsutil.exe", ["file", "setCaseSensitiveInfo", folder, "enable"])
            { CreateNoWindow = true, RedirectStandardOutput = true })!;
        fsutil.StandardOutput.ReadToEnd();
        fsutil.WaitForExit();
    }

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    private string Package(string folder) => Path.Combine(root, "addins", folder);

    // Packages with one id, first-party so no consent is asked. Folders load in ordinal order, so "A" wins over "a", which
    // is refused as a duplicate. Each call is a start of HexIDE over the same saved choices.
    private (AddinRegistry Registry, AddinToolWindowService Tools) Load(params string[] folders)
    {
        if (!Directory.Exists(Path.Combine(root, "addins")))
            Make(Path.Combine(root, "addins"), tellCaseApart: folders.Length > 1);
        var verifier = Substitute.For<IPackageVerifier>();
        foreach (var name in folders)
        {
            var folder = Package(name);
            Directory.CreateDirectory(folder);
            const string entry = "DuplicateProbe.dll";
            if (!File.Exists(Path.Combine(folder, entry)))
                DuplicateAddinTests.WriteProbe(Path.Combine(folder, entry), name);
            verifier.Verify(folder).Returns(new PackageVerificationResult(PackageVerdict.Verified,
                new AddinManifest { Id = "com.example.cased", Title = "Cased", Entry = entry }, null, null, null)
                { IsFirstParty = true, ManifestHash = name });
        }
        var localization = new LocalizationService();
        var tools = new AddinToolWindowService(localization);
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(tools);
        host.Menus.Returns(new AddinMenuService(localization));
        var registry = new AddinRegistry(verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            Substitute.For<IWindowManager>(), localization, new ConsentStore(Path.Combine(root, "consent.json")),
            new RevocationStore(null, Path.Combine(root, "revocations")), Path.Combine(root, "state.json"), Path.Combine(root, "addins"));
        // The registry tracks what each package contributes, so turning one off takes out what it registered.
        host.Registry.Returns(registry);
        registry.LoadAll(host);
        return (registry, tools);
    }

    [AvaloniaFact(Skip = "Folders that differ only in case are one folder here", SkipUnless = nameof(CanTellCaseApart))]
    public void A_refused_package_in_a_folder_differing_only_in_case_has_its_own_status_and_choice()
    {
        var (registry, tools) = Load("A", "a");
        try
        {
            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded);
            registry.GetStatus(Package("a")).Should().Be(AddinStatus.Error, "it was refused as a duplicate, whatever A's status");

            registry.SetEnabled(Package("a"), false);

            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded, "turning a's row off is a's choice, not A's");
            tools.Tools.Should().ContainSingle("A's contributions stay").Which.Title.Should().Be("A");
        }
        finally { registry.Dispose(); }

        var (next, _) = Load("A", "a");
        using (next)
        {
            next.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded, "the saved choice names a, not A");
            next.GetStatus(Package("a")).Should().Be(AddinStatus.Disabled);
        }
    }

    [AvaloniaFact(Skip = "Folders tell case apart here", SkipUnless = nameof(CanIgnoreCase))]
    public void Where_case_is_ignored_a_folder_named_in_another_case_is_the_same_package_now_and_at_the_next_start()
    {
        var (registry, _) = Load("A");
        try
        {
            registry.SetEnabled(Package("A").ToUpperInvariant(), false);

            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Disabled);
        }
        finally { registry.Dispose(); }

        var (next, _) = Load("A");
        using (next)
            next.GetStatus(Package("A")).Should().Be(AddinStatus.Disabled, "a choice saved under another spelling still applies");
    }

    // The choice was a's, and a has since been removed.
    [AvaloniaFact(Skip = "Folders that differ only in case are one folder here", SkipUnless = nameof(CanTellCaseApart))]
    public void A_choice_saved_for_a_folder_since_removed_isnt_the_one_differing_in_case()
    {
        var (registry, _) = Load("A", "a");
        using (registry)
            registry.SetEnabled(Package("a"), false);
        Directory.Delete(Package("a"), true);

        var (next, _) = Load("A");
        using (next)
            next.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded);
    }

    // --- The comparison ---

    [Theory(Skip = "Folders that differ only in case are one folder here", SkipUnless = nameof(CanTellCaseApart))]
    [InlineData("com.example.a")]
    [InlineData("COM.EXAMPLE.A")]
    [InlineData("7-Zip", "123")]
    public void A_folder_that_tells_case_apart_says_so(params string[] packages)
    {
        Make(root, tellCaseApart: true);
        foreach (var package in packages)
            Directory.CreateDirectory(Path.Combine(root, package));

        PackageFolderComparer.TellsCaseApart(root).Should().BeTrue();
        PackageFolderComparer.For(root).Equals(Path.Combine(root, "A"), Path.Combine(root, "a")).Should().BeFalse();
    }

    [Fact(Skip = "Folders tell case apart here", SkipUnless = nameof(CanIgnoreCase))]
    public void A_folder_that_ignores_case_says_so()
    {
        Directory.CreateDirectory(Path.Combine(root, "com.example.a"));

        PackageFolderComparer.TellsCaseApart(root).Should().BeFalse();
        var comparer = PackageFolderComparer.For(root);
        comparer.Equals(Path.Combine(root, "A"), Path.Combine(root, "a")).Should().BeTrue();
        comparer.GetHashCode(Path.Combine(root, "A")).Should().Be(comparer.GetHashCode(Path.Combine(root, "a")));
    }

    public static bool CanDoBoth => CanTellCaseApart && CanIgnoreCase;

    // HexIDE's own folder and the person's, one on a drive that tells case apart and one on a drive that doesn't (#8605).
    [Theory(Skip = "All folders treat case alike here", SkipUnless = nameof(CanDoBoth))]
    [InlineData(true)]
    [InlineData(false)]
    public void Of_two_add_ins_folders_each_goes_by_its_own_rule(bool firstTellsApart)
    {
        var (first, second) = (Path.Combine(root, "first"), Path.Combine(root, "second"));
        Make(first, firstTellsApart);
        Make(second, !firstTellsApart);
        foreach (var folder in new[] { first, second })
            Directory.CreateDirectory(Path.Combine(folder, "com.example.a"));

        var comparer = PackageFolderComparer.For(first, second);

        comparer.Equals(Path.Combine(first, "A"), Path.Combine(first, "a")).Should().Be(!firstTellsApart);
        comparer.Equals(Path.Combine(second, "A"), Path.Combine(second, "a")).Should().Be(firstTellsApart);
        comparer.Equals(Path.Combine(first, "A"), Path.Combine(second, "A")).Should().BeFalse("they are two packages");
        comparer.GetHashCode(Path.Combine(first, "A")).Should().Be(comparer.GetHashCode(Path.Combine(first, "a")));
    }

    // Nothing there has a letter to ask about, or nothing is there: the system's usual rule stands.
    [Theory]
    [InlineData]
    [InlineData("123")]
    [InlineData("\u00e9")]
    public void A_folder_that_cant_say_goes_by_the_systems_usual_rule(params string[] packages)
    {
        PackageFolderComparer.TellsCaseApart(Path.Combine(root, "missing")).Should().BeNull();
        Directory.CreateDirectory(root);
        foreach (var package in packages)
            Directory.CreateDirectory(Path.Combine(root, package));

        PackageFolderComparer.TellsCaseApart(root).Should().BeNull();
        PackageFolderComparer.For(root).Equals(Path.Combine(root, "A"), Path.Combine(root, "a")).Should().Be(!OperatingSystem.IsLinux());
    }

    // Only the package's own folder goes by the add-ins folder. HexIDE started by another spelling of its path still finds
    // the add-ins the user turned off.
    [Fact(Skip = "Folders that differ only in case are one folder here", SkipUnless = nameof(CanTellCaseApart))]
    public void What_is_above_the_add_ins_folder_goes_by_the_systems_usual_rule()
    {
        Make(root, tellCaseApart: true);
        Directory.CreateDirectory(Path.Combine(root, "A"));
        var respelled = Path.Combine(Path.GetDirectoryName(root)!, Path.GetFileName(root).ToUpperInvariant());

        PackageFolderComparer.For(root).Equals(Path.Combine(root, "A"), Path.Combine(respelled, "A"))
            .Should().Be(!OperatingSystem.IsLinux());
    }
}
