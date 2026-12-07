using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tools.ObjectBrowser;

namespace HexIDE.Tests.ViewModels;

// The VBA library comes from whoever the grant lets list it, the Basic provider, through the add-in library service (#6215).
public class ObjectBrowserVbaLibraryTests
{
    private static readonly AddinOrigin Provider = new(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };

    private static readonly IReadOnlyList<LibraryMember> Abs = [new("Abs", "Function Abs(number)", "Absolute value")];

    private sealed class Owner
    {
        public Func<CancellationToken, Task<IReadOnlyList<LibraryMember>?>> Answer { get; set; } =
            _ => Task.FromResult<IReadOnlyList<LibraryMember>?>(Abs);

        public ObjectBrowserLibrary Library => new("VBA", ct => Answer(ct));
    }

    private static (ObjectBrowserToolViewModel Vm, AddinObjectBrowserLibraryService Service, Owner Owner) Make(
        bool registered = true, ILocalizationService? localization = null, TimeSpan? wait = null,
        AddinObjectBrowserLibraryService? libraries = null,
        Func<CancellationToken, Task<IReadOnlyList<LibraryMember>?>>? answer = null,
        Action<ILocalizationService>? configure = null)
    {
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(new List<ProjectDefinition>());
        var loc = localization ?? Substitute.For<ILocalizationService>();
        loc.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        configure?.Invoke(loc);
        var service = libraries ?? new AddinObjectBrowserLibraryService();
        var owner = new Owner();
        if (answer is not null) owner.Answer = answer;
        if (registered) service.Register(owner.Library, Provider);
        var vm = new ObjectBrowserToolViewModel(projects, Substitute.For<ILspClient>(), Substitute.For<IEditorService>(),
            Substitute.For<IComponentRegistry>(), Substitute.For<ITypeLibraryService>(),
            Substitute.For<IFocusedProjectUtil>(), loc, Substitute.For<ILanguageConnectionRegistry>())
        {
            AddinLibraries = service,
            LibraryWait = wait ?? TimeSpan.FromSeconds(15),
        };
        return (vm, service, owner);
    }

    private static Task<IReadOnlyList<LibraryMember>?> Answer(IReadOnlyList<LibraryMember>? members) => Task.FromResult(members);

    [Theory]
    [InlineData("NoServer")]
    [InlineData("NoProvider")]
    [InlineData("Empty")]
    [InlineData("Globals")]
    public async Task Live_language_switch_refreshes_vba_without_reloading(string status)
    {
        var loc = Substitute.For<ILocalizationService>();
        var asked = 0;
        var (vm, _, _) = Make(registered: status != "NoProvider", localization: loc, answer: _ =>
        {
            asked++;
            return Answer(status switch { "NoServer" => null, "Empty" => [], _ => Abs });
        });
        vm.SelectedLibrary = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedClass = vm.FilteredClasses.Single();
        var cls = vm.SelectedClass;
        var library = vm.SelectedLibrary;
        cls.Name.Should().Be("Str.Tool.ObjectBrowser.Vba." + status);
        await vm.SearchWorkspaceAsync("Abs");
        vm.SearchStatus.Should().Be("Str.Tool.ObjectBrowser.Search.NoServer");
        var askedBefore = asked;
        loc.GetString(Arg.Any<string>()).Returns(ci => "New " + ci.Arg<string>());
        loc.GetString("Str.Tool.ObjectBrowser.MembersOf").Returns("New members of {0}");

        loc.LanguageChanged += Raise.Event<System.Action>();

        cls.Name.Should().Be("New Str.Tool.ObjectBrowser.Vba." + status);
        vm.SelectedClass.Should().BeSameAs(cls);
        vm.SelectedLibrary.Should().BeSameAs(library);
        vm.MembersHeader.Should().Contain(cls.Name);
        vm.SearchStatus.Should().BeEmpty();
        asked.Should().Be(askedBefore);
    }

    // Which thread owns the dispatcher depends on which test touched it first, so a switch the view model posted when
    // raised elsewhere passed alone and failed in a full run (#4382). The headless session's thread owns it here, so the
    // thread this starts never can.
    [AvaloniaFact]
    public void A_language_switch_is_handled_on_the_thread_that_raises_it()
    {
        var owner = true;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                owner = Avalonia.Threading.Dispatcher.UIThread.CheckAccess();
                var loc = Substitute.For<ILocalizationService>();
                var (vm, _, _) = Make(localization: loc, answer: _ => Answer(null));
                vm.SelectedLibrary = vm.Libraries.Single(l => l.Name == "VBA");
                var cls = vm.FilteredClasses.Single();
                loc.GetString(Arg.Any<string>()).Returns(ci => "New " + ci.Arg<string>());

                loc.LanguageChanged += Raise.Event<Action>();

                cls.Name.Should().Be("New Str.Tool.ObjectBrowser.Vba.NoServer");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.Start();
        thread.Join();

        owner.Should().BeFalse("the switch is raised on a thread that does not own the dispatcher");
        failure.Should().BeNull();
    }

    [Fact]
    public void The_providers_members_fill_VBA_and_All_Libraries()
    {
        var (vm, _, _) = Make();
        var vba = vm.Libraries.Single(l => l.Name == "VBA");
        vm.FilteredClasses.Should().ContainSingle(c => c.LibraryName == "VBA");
        vm.SelectedLibrary = vba;
        vba.IsLoaded.Should().BeTrue();
        vm.FilteredClasses.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.Globals");
        vm.SelectedClass = vm.FilteredClasses[0];
        vm.FilteredMembers.Should().ContainSingle().Which.Name.Should().Be("Abs");
        vm.FilteredMembers[0].Signature.Should().Be("Function Abs(number)");
        vm.FilteredMembers[0].Description.Should().Be("Absolute value");
    }

    [Theory]
    [InlineData(true, "NoServer")]
    [InlineData(false, "NoProvider")]
    public void An_unavailable_status_appears_only_under_VBA(bool registered, string status)
    {
        var (vm, _, _) = Make(registered, answer: _ => Answer(null));
        var vba = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedLibrary = vba;
        vm.FilteredClasses.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba." + status);

        vm.SelectedLibrary = vm.Libraries[0];
        vm.FilteredClasses.Should().NotContain(c => c.LibraryName == "VBA");
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba." + status);
    }

    [Fact]
    public void A_list_the_owner_cant_give_yet_doesnt_latch_and_choosing_VBA_asks_again()
    {
        var (vm, _, owner) = Make(answer: _ => Answer(null));
        var vba = vm.Libraries.Single(l => l.Name == "VBA");
        vba.IsLoaded.Should().BeFalse();
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.NoServer");

        owner.Answer = _ => Answer(Abs);
        vm.SelectedLibrary = vba;

        vba.Classes.Should().ContainSingle().Which.Members.Should().ContainSingle();
        vba.IsLoaded.Should().BeTrue();
    }

    [Fact]
    public void An_empty_list_latches_with_its_own_status()
    {
        var (vm, _, _) = Make(answer: _ => Answer([]));
        vm.SelectedLibrary = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedLibrary.IsLoaded.Should().BeTrue();
        vm.FilteredClasses.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.Empty");
        vm.SelectedLibrary = vm.Libraries[0];
        vm.FilteredClasses.Should().NotContain(c => c.LibraryName == "VBA");
    }

    // Commit 2's first requirement: an owner's throw is that library's error, shown as text, and never escapes. Its fourth:
    // the owner's text is plain text, markup and all.
    [Fact]
    public void An_owners_throw_is_the_librarys_error_as_plain_text_and_choosing_VBA_again_retries()
    {
        var (vm, _, owner) = Make(answer: _ => throw new InvalidOperationException("<b>server</b> **said no**"));
        var vba = vm.Libraries.Single(l => l.Name == "VBA");

        vm.SelectedLibrary = vba;

        vba.IsLoaded.Should().BeFalse();
        vm.FilteredClasses.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.Failed");
        vba.Classes.Single().IsStatus.Should().BeTrue();

        owner.Answer = _ => Answer(Abs);
        vm.SelectedLibrary = vm.Libraries[0];
        vm.SelectedLibrary = vba;
        vba.IsLoaded.Should().BeTrue();
        vm.FilteredClasses.Should().ContainSingle(c => c.LibraryName == "VBA" && c.Members.Count == 1);
    }

    [Fact]
    public void The_error_shows_the_owners_message_verbatim()
    {
        var (vm, _, _) = Make(
            answer: _ => Task.FromException<IReadOnlyList<LibraryMember>?>(new InvalidOperationException("<b>x</b> **y**")),
            configure: loc => loc.GetString("Str.Tool.ObjectBrowser.Vba.Failed").Returns("Couldn't list them: {0}"));

        vm.SelectedLibrary = vm.Libraries.Single(l => l.Name == "VBA");

        vm.FilteredClasses.Should().ContainSingle().Which.Name.Should().Be("Couldn't list them: <b>x</b> **y**");
    }

    [Fact]
    public void A_members_description_is_shown_as_the_owner_wrote_it()
    {
        var (vm, _, _) = Make(answer: _ => Answer([new("Abs", "Function Abs(<number>)", "<script>x</script> **bold**")]));
        vm.SelectedLibrary = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedClass = vm.FilteredClasses.Single();
        vm.SelectedMember = vm.FilteredMembers.Single();

        vm.DescriptionSignature.Should().Be("Function Abs(<number>)");
        vm.DescriptionText.Should().Be("<script>x</script> **bold**");
    }

    // Commit 2's second requirement: a list that never comes can't hold the Object Browser.
    [Fact]
    public async Task A_list_that_never_comes_ends_in_its_own_status_and_the_owner_is_told_to_stop()
    {
        var cancelled = new TaskCompletionSource();
        var (vm, _, _) = Make(wait: TimeSpan.FromMilliseconds(200), answer: ct =>
        {
            ct.Register(() => cancelled.TrySetResult());
            return new TaskCompletionSource<IReadOnlyList<LibraryMember>?>().Task;
        });
        var vba = vm.Libraries.Single(l => l.Name == "VBA");

        vm.SelectedLibrary = vba;
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (vm.IsLoadingMembers && DateTime.UtcNow < deadline)
            await Task.Delay(20, TestContext.Current.CancellationToken);

        vm.IsLoadingMembers.Should().BeFalse();
        vba.IsLoaded.Should().BeFalse();
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.NoAnswer");
    }

    // Commit 2's third requirement: Changed comes on the registering thread, and the view is touched on the UI thread.
    [AvaloniaFact]
    public void A_library_registered_on_another_thread_reloads_VBA_on_the_UI_thread()
    {
        var (vm, service, _) = Make(registered: false);
        var vba = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedLibrary = vba;
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.NoProvider");
        var late = new Owner();

        Task.Run(() => service.Register(late.Library, Provider), TestContext.Current.CancellationToken)
            .Wait(TestContext.Current.CancellationToken);

        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.NoProvider",
            "nothing is touched until the UI thread runs what was posted");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        vba.IsLoaded.Should().BeTrue();
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.Globals");
    }

    [AvaloniaFact]
    public void Taking_the_library_out_shows_that_no_provider_offers_it()
    {
        var service = new AddinObjectBrowserLibraryService();
        var owner = new Owner();
        var handle = service.Register(owner.Library, Provider);
        var (vm, _, _) = Make(registered: false, libraries: service);
        var vba = vm.Libraries.Single(l => l.Name == "VBA");
        vm.SelectedLibrary = vba;
        vba.IsLoaded.Should().BeTrue();

        handle.Dispose();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        vba.IsLoaded.Should().BeFalse();
        vba.Classes.Should().ContainSingle().Which.Name.Should().Be("Str.Tool.ObjectBrowser.Vba.NoProvider");
    }
}
