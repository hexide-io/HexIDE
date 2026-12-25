using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Debugging;
using HexIDE.Desktop;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Menus;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A library or a control has no program to make or start, and both messages say where to build it instead. That place is looked up in
/// the open File menu, so renaming or moving an entry without the messages fails here (#8474).
/// </summary>
public sealed class MakeWithPathInMessagesTests : IDisposable
{
    public void Dispose() => new LocalizationService().Apply("en");

    public static TheoryData<string, string> Messages()
    {
        var data = new TheoryData<string, string>();
        foreach (var message in new[] { "Str.MakeProject.NoProgram", "Str.Vb6Toolchain.RunNotAProgram" })
            foreach (var language in new[] { "en", "de", "ja", "ar", "fr-CA" })
                data.Add(message, language);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Messages))]
    public async Task What_a_library_is_built_with_is_an_entry_that_the_File_menu_has(string message, string language)
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var (words, contributed, origin) = (composition.LocalizationService, composition.ContributedProjects, BasicProviderComposition.Origin);
        using var packs = ((HexIdeHost)composition.HexIdeHost).RegisterLanguagePacks(new Uri("avares://HexIDE.Runtime/Localization/Packs/"), origin, typeof(Vb6Toolchain).Assembly);
        words.Apply(language);
        // As the provider registers them, with a compiler that's installed on every machine.
        var maker = new Vb6ProjectMaker();
        contributed.Makers.Register(maker, Vb6ProjectMaker.Vb6ProjectTypeId, origin);
        var compiler = Substitute.For<IProjectToolchain>();
        compiler.Id.Returns(Vb6Toolchain.ToolchainId);
        compiler.CaptionKey.Returns(Vb6Toolchain.Caption);
        compiler.Availability.Returns(ToolchainAvailability.Installed);
        compiler.CanStartWhatItMade.Returns(true);
        compiler.TargetArchitecture(Arg.Any<ProjectDefinition>()).Returns(Architecture.X86);
        foreach (var toolchain in new[] { new RunnerToolchain(maker), compiler })
            contributed.Toolchains.Register(toolchain, Vb6ProjectMaker.Vb6ProjectTypeId, origin, origin.Id);
        var library = new ProjectDefinition(VBProjectType.OleDll, "Ledger");
        composition.ProjectManager.AddProject(library);
        composition.ProjectManager.StartupProject = library;

        var said = await Said(message, library, words, contributed, composition.ProjectManager);

        var around = words.GetString(message).Replace("{0}", library.Name).Split("{1}");
        said.Should().StartWith(around[0]).And.EndWith(around[1]);
        var path = said[around[0].Length..^around[1].Length].Split(" > ");
        path.Should().HaveCount(3);
        using var renderer = new MenuRenderer(composition.Root);
        var host = new Window { Content = renderer.Menu, Width = 900, Height = 600 };
        host.Show();
        try
        {
            var file = Opened(renderer.Menu.Items.OfType<MenuItem>().Single(item => Reads(item) == path[0]));
            var makeWith = Opened(file.Items.OfType<MenuItem>().Single(item => Reads(item) == path[1]));
            makeWith.IsEffectivelyVisible.Should().BeTrue();
            makeWith.GetRealizedContainers().OfType<MenuItem>().Select(Reads).Should().HaveCount(2)
                .And.HaveElementAt(1, path[2], "the compiler was registered second, and only it can build a library");
        }
        finally { host.Close(); }
    }

    private static string Reads(MenuItem item) => MenuPath.StripAccessKey(item.Header as string ?? "");

    private static MenuItem Opened(MenuItem item)
    {
        item.Open();
        Dispatcher.UIThread.RunJobs();
        return item;
    }

    private static async Task<string> Said(string message, ProjectDefinition library, ILocalizationService words, ContributedProjects contributed,
        IProjectManager projects)
    {
        var windows = Substitute.For<IWindowManager>();
        var folder = ResolvedTemp.CreateDirectory("hexide-make-with-path-");
        try
        {
            if (message == "Str.MakeProject.NoProgram")
            {
                var service = new ProjectService(() => throw new InvalidOperationException(), windows, new EventBus(), projects,
                    Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(),
                    new FileBaselineStore(), words, Substitute.For<IHeaderRefresher>(), Substitute.For<IComponentRegistry>(),
                    contributed: contributed);
                await FluentActions.Awaiting(() => service.MakeProject(library)).Should().ThrowAsync<OperationCanceledException>();
            }
            else
                await new Vb6ToolchainService(Substitute.For<ILspClient>(), new EventBus(), windows, words, new CodeTrust(windows, words, _ => false),
                    new ProjectRunRecords(Path.Join(folder, "records")), contributed, new NetworkOutputConsent(),
                    new BuildGuard(), projects, Substitute.For<IVb6BuildSources>()).RunWithVb6Async(library);
        }
        finally { Directory.Delete(folder, recursive: true); }
        return (string)windows.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox)).GetArguments()[0]!;
    }
}
