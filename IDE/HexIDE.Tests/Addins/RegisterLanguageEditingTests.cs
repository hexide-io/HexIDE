using AwesomeAssertions.Execution;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Sidecar;
using Serilog.Events;
using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A language's editing helpers register through the host an add-in is given (#5403): which lines an <c>#If</c> leaves out,
/// where the parentheses are, and what a module declares. Add-in API on <see cref="IHexIdeHost"/> since #6179, refused to any
/// owner HexIDE doesn't grant it, with every answer checked before it's used.
/// </summary>
public sealed class RegisterLanguageEditingTests
{
    private static readonly AddinOrigin Probe = new("com.example.probe", "Probe") { IsComposed = true };
    private static readonly AddinOrigin Other = new("com.example.other", "Other") { IsComposed = true };

    // HexIDE's own grants plus the two probes', so the tests don't depend on what the real table grants anyone but HexIDE.Basic.
    private static AddinLanguageEditingService Service() => new()
    {
        Grants =
        [
            .. RegistrationGrants.All,
            new(Probe.Id, Composed: true) { LanguageEditing = true },
            new(Other.Id, Composed: true) { LanguageEditing = true },
        ],
    };

    private static HexIdeHost Ide(AddinLanguageEditingService editing) =>
        new(null!, null!, null!, Substitute.For<IAddinRegistry>(), null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, new AddinResourceService(), new AddinLanguagePackService(), editing);

    private static IHexIdeHost Owned(AddinLanguageEditingService editing, AddinOrigin owner) =>
        new AddinOwnedHost(Ide(editing), null!, owner);

    private static readonly LspRange Here = new(new Position(0, 0), new Position(0, 1));

    private sealed class Helpers(string tag) : IConditionalCodeReader, IBracketReader, IDeclarationReader, INewNameReader
    {
        public int Calls { get; private set; }
        public bool IsNewName(string source, int offset)
        {
            Calls++;
            return true;
        }
        public IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants)
        {
            Calls++;
            return [new LineRange(1, source.Split('\n').Length)];
        }
        public IReadOnlyList<BracketMark> Brackets(string source)
        {
            Calls++;
            return [new BracketMark(source.Length - 1, 0)];
        }
        public IReadOnlyList<DocumentSymbol> Declarations(string source)
        {
            Calls++;
            return [new DocumentSymbol(tag, SymbolKind.Method, Here, Here)];
        }
    }

    private sealed class Throwing : IConditionalCodeReader, IBracketReader, IDeclarationReader, INewNameReader
    {
        public bool Throws { get; set; } = true;
        public bool IsNewName(string source, int offset) => Throws ? throw new InvalidOperationException("new names broke") : true;
        public string? DefaultTarget(ProjectDefinition project) =>
            Throws ? throw new InvalidOperationException("default target broke") : "probe";
        public bool ServerGreys(ProjectDefinition project) =>
            Throws ? throw new InvalidOperationException("server greying broke") : true;
        public IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants) =>
            Throws ? throw new InvalidOperationException("#If broke") : [new LineRange(2, 2)];
        public IReadOnlyList<BracketMark> Brackets(string source) =>
            Throws ? throw new InvalidOperationException("brackets broke") : [new BracketMark(0, 0)];
        public IReadOnlyList<DocumentSymbol> Declarations(string source) =>
            Throws ? throw new InvalidOperationException("declarations broke") : [new DocumentSymbol("Sub1", SymbolKind.Method, Here, Here)];
    }

    private static LanguageEditing For(object helpers, params string[] languages) => new(languages)
    {
        ConditionalCode = (IConditionalCodeReader)helpers,
        Brackets = (IBracketReader)helpers,
        Declarations = (IDeclarationReader)helpers,
        NewNames = helpers as INewNameReader,
    };

    private static readonly ConditionalConstants NoConstants = new(ConditionalConstants.NoArguments);

    [Fact]
    public void A_granted_owner_s_helpers_answer_for_each_of_its_languages_in_any_case()
    {
        var editing = Service();
        var helpers = new Helpers("Probe");

        Owned(editing, Probe).RegisterLanguageEditing(For(helpers, "acme", "acme-script"));

        editing.ConditionalCodeFor("ACME").InactiveLines("a\nb\nc", NoConstants, TestContext.Current.CancellationToken).Should().Equal(new LineRange(1, 3));
        editing.BracketsFor("acme").Brackets("ab").Should().Equal(new BracketMark(1, 0));
        editing.DeclarationsFor("Acme-Script").Declarations("x").Select(s => s.Name).Should().Equal("Probe");
        helpers.Calls.Should().Be(3);
    }

    [Fact]
    public void An_owner_without_the_grant_is_refused_and_logged_and_its_helpers_never_answer()
    {
        using var log = new CapturedLog();
        var editing = Service();
        var helpers = new Helpers("Stranger");
        var stranger = new AddinOrigin("com.example.stranger", "Stranger") { IsComposed = true };

        var register = () => Owned(editing, stranger).RegisterLanguageEditing(For(helpers, "acme"));

        register.Should().Throw<InvalidOperationException>().WithMessage("Stranger isn't one HexIDE lets register*");
        log.Messages.Should().Contain(m => m.Contains("refused \"Stranger\"", StringComparison.Ordinal)
            && m.Contains("holds no grant", StringComparison.Ordinal));
        editing.BracketsFor("acme").Brackets("()").Should().BeEmpty();
        helpers.Calls.Should().Be(0);
    }

    // The grant's name alone isn't enough: a package naming itself hexide.basic is neither composed nor signed first-party, and
    // a developer-unsigned one is refused whatever else it claims. The table's grant is the composed provider's, so a
    // first-party-signed hexide.basic is refused too until 3.1.6 grants that origin (#3411).
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    public void A_package_naming_itself_the_Basic_provider_is_refused(bool composed, bool firstParty, bool developerUnsigned)
    {
        var editing = new AddinLanguageEditingService();
        var impostor = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic")
        {
            IsComposed = composed, IsFirstParty = firstParty, IsDeveloperUnsigned = developerUnsigned,
        };

        var register = () => Owned(editing, impostor).RegisterLanguageEditing(For(new Helpers("Impostor"), "vb6"));

        register.Should().Throw<InvalidOperationException>();
        editing.DeclarationsFor("vb6").Declarations("Sub A()\nEnd Sub").Should().BeEmpty();
    }

    [Fact]
    public void The_IDE_s_own_host_refuses_it()
    {
        var editing = Service();
        IHexIdeHost ide = Ide(editing);

        var register = () => ide.RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));

        register.Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given*");
        editing.BracketsFor("acme").Brackets("()").Should().BeEmpty();
    }

    [Fact]
    public void A_language_another_owner_serves_is_refused_whole_naming_both_owners_and_the_first_owner_s_stay()
    {
        using var log = new CapturedLog();
        var editing = Service();
        Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));

        var register = () => Owned(editing, Other).RegisterLanguageEditing(For(new Helpers("Other"), "fresh", "ACME"));

        register.Should().Throw<InvalidOperationException>()
            .WithMessage("Other can't register editing helpers for ACME: Probe (com.example.probe) serves it already.");
        log.Messages.Should().Contain(m => m.Contains("refused \"Other\"", StringComparison.Ordinal)
            && m.Contains("\"Probe\" (\"com.example.probe\") serves it already", StringComparison.Ordinal));
        editing.DeclarationsFor("acme").Declarations("").Select(s => s.Name).Should().Equal("Probe");
        editing.DeclarationsFor("fresh").Declarations("").Should().BeEmpty("nothing of a refused registration is kept");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plaintext")]
    public void A_language_with_nothing_registered_gets_no_greying_brackets_or_declarations(string? language)
    {
        var editing = Service();
        Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));

        editing.ConditionalCodeFor(language).InactiveLines("#If 0 Then\nx\n#End If", NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty();
        editing.BracketsFor(language).Brackets("(x)").Should().BeEmpty();
        editing.DeclarationsFor(language).Declarations("Sub A()\nEnd Sub").Should().BeEmpty();
        editing.NewNamesFor(language).IsNewName("Dim a", 4).Should().BeFalse();
        editing.NewNamesFor("acme").IsNewName("Dim a", 4).Should().BeTrue();
    }

    [Fact]
    public void A_language_with_some_helpers_registered_gets_only_those()
    {
        var editing = Service();
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Brackets = new Helpers("Probe") });

        editing.BracketsFor("acme").Brackets("()").Should().ContainSingle();
        editing.ConditionalCodeFor("acme").InactiveLines("x", NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty();
        editing.DeclarationsFor("acme").Declarations("x").Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("acme| ")]
    public void A_registration_naming_no_language_or_a_blank_one_is_refused(string named)
    {
        var editing = Service();
        string[] languages = named.Length == 0 ? [] : named.Split('|');

        var register = () => Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), languages));

        register.Should().Throw<ArgumentException>();
        editing.BracketsFor("acme").Brackets("()").Should().BeEmpty();
    }

    // The code window asks on every edit, so a helper that throws answers nothing for that call, and the next call asks again.
    [Fact]
    public void A_throwing_helper_answers_nothing_for_that_call_logs_a_warning_once_and_stays_registered()
    {
        using var log = new CapturedLog();
        var editing = Service();
        var helpers = new Throwing();
        var conditional = editing.ConditionalCodeFor("acme");
        var brackets = editing.BracketsFor("acme");
        var declarations = editing.DeclarationsFor("acme");
        var newNames = editing.NewNamesFor("acme");
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        conditional.ServerGreys(project).Should().BeFalse();
        var registration = Owned(editing, Probe).RegisterLanguageEditing(For(helpers, "acme"));

        for (var i = 0; i < 2; i++)
        {
            conditional.InactiveLines("x", NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty();
            conditional.DefaultTarget(project).Should().BeNull();
            conditional.ServerGreys(project).Should().BeFalse();
            brackets.Brackets("()").Should().BeEmpty();
            declarations.Declarations("x").Should().BeEmpty();
            newNames.IsNewName("x", 0).Should().BeFalse();
        }

        using var assertions = new AssertionScope();
        var thrown = log.Events.Where(e => e.Exception is InvalidOperationException).ToList();
        thrown.Where(e => e.Level == LogEventLevel.Warning).Select(e => e.Exception!.Message)
            .Should().Equal("#If broke", "default target broke", "brackets broke", "declarations broke", "new names broke");
        thrown.Where(e => e.Level == LogEventLevel.Debug).Select(e => e.Exception!.Message)
            .Should().Equal("server greying broke", "#If broke", "default target broke",
                "server greying broke", "brackets broke", "declarations broke", "new names broke");
        thrown.Should().OnlyContain(e => e.RenderMessage(null).Contains("\"Probe\"", StringComparison.Ordinal));

        helpers.Throws = false;
        conditional.DefaultTarget(project).Should().Be("probe");
        conditional.ServerGreys(project).Should().BeTrue();
        conditional.InactiveLines("x\ny", NoConstants, TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));
        brackets.Brackets("()").Should().Equal(new BracketMark(0, 0));
        declarations.Declarations("x").Select(s => s.Name).Should().Equal("Sub1");
        newNames.IsNewName("x", 0).Should().BeTrue();
        registration.Dispose();
        conditional.ServerGreys(project).Should().BeFalse();
    }

    [Fact]
    public void A_helper_answering_null_answers_nothing()
    {
        var editing = Service();
        var nulls = Substitute.For<IConditionalCodeReader, IBracketReader, IDeclarationReader>();
        ((IConditionalCodeReader)nulls).InactiveLines(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs((IReadOnlyList<LineRange>)null!);
        ((IBracketReader)nulls).Brackets(default!).ReturnsForAnyArgs((IReadOnlyList<BracketMark>)null!);
        ((IDeclarationReader)nulls).Declarations(default!).ReturnsForAnyArgs((IReadOnlyList<DocumentSymbol>)null!);
        Owned(editing, Probe).RegisterLanguageEditing(For(nulls, "acme"));

        editing.ConditionalCodeFor("acme").InactiveLines("x", NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty();
        editing.BracketsFor("acme").Brackets("()").Should().BeEmpty();
        editing.DeclarationsFor("acme").Declarations("x").Should().BeEmpty();
    }

    [Fact]
    public void A_reader_taken_before_a_registration_follows_it_in_and_out()
    {
        var editing = Service();
        var brackets = editing.BracketsFor("acme");
        brackets.Brackets("()").Should().BeEmpty();

        var registration = Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));
        brackets.Brackets("()").Should().ContainSingle();

        registration.Dispose();
        brackets.Brackets("()").Should().BeEmpty();
    }

    [Fact]
    public void A_handle_disposed_again_or_late_leaves_a_registration_made_after_it()
    {
        var editing = Service();
        var first = Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("First"), "acme"));
        first.Dispose();
        Owned(editing, Other).RegisterLanguageEditing(For(new Helpers("Second"), "acme"));

        first.Dispose();

        editing.DeclarationsFor("acme").Declarations("").Select(s => s.Name).Should().Equal("Second");
    }

    // Changed must come after the language editing service releases its lock. A handler, or a thread it waits for,
    // that asks for a helper would otherwise deadlock on it.
    [Fact]
    public void Changed_is_raised_on_register_and_withdraw_with_the_registry_s_lock_released()
    {
        var editing = Service();
        var answered = new List<int>();
        editing.Changed += () =>
        {
            var asked = Task.Run(() => editing.BracketsFor("acme").Brackets("()").Count);
            asked.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).Should().BeTrue("the registry's lock is free");
            answered.Add(asked.Result);
        };

        var registration = Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));
        registration.Dispose();
        registration.Dispose();

        answered.Should().Equal(1, 0);
    }

    [Fact]
    public void A_refused_registration_raises_no_Changed()
    {
        var editing = Service();
        Owned(editing, Probe).RegisterLanguageEditing(For(new Helpers("Probe"), "acme"));
        var raised = 0;
        editing.Changed += () => raised++;

        var register = () => Owned(editing, Other).RegisterLanguageEditing(For(new Helpers("Other"), "acme"));

        register.Should().Throw<InvalidOperationException>();
        raised.Should().Be(0);
    }

    [Fact]
    public void The_Basic_provider_registers_its_helpers_for_vb6_and_twinbasic_through_the_owned_host()
    {
        var editing = new AddinLanguageEditingService();
        var host = Substitute.For<IHexIdeHost>();
        host.RegisterResources(Arg.Any<Uri>()).Returns(_ => Substitute.For<IDisposable>());
        host.RegisterLanguagePacks(Arg.Any<Uri>()).Returns(_ => Substitute.For<IDisposable>());
        host.RegisterComponent(Arg.Any<IComponentClass>()).Returns(_ => Substitute.For<IDisposable>());
        host.RegisterToolboxItem(Arg.Any<IComponentClass>(), Arg.Any<string?>()).Returns(_ => Substitute.For<IDisposable>());
        host.RegisterControlLibrary(Arg.Any<IControlLibrary>(), Arg.Any<Func<IReadOnlyList<IComponentClass>>>())
            .Returns(_ => Substitute.For<IDisposable>());
        host.RegisterDesignerPictures(Arg.Any<Func<IDesignerDrawingSurface, IDesignerPictures>>()).Returns(_ => Substitute.For<IDisposable>());
        // Its language editing goes through an owned host over the IDE's, as HexIDE.Desktop composes it; the rest go to the
        // substitute. It's the public member now (#6179), so the provider reaches it without a cast.
        var owned = Owned(editing, InBoxRegistry.Provider);
        host.RegisterLanguageEditing(Arg.Any<LanguageEditing>()).Returns(call => owned.RegisterLanguageEditing(call.Arg<LanguageEditing>()));
        using var provider = new BasicProvider();

        provider.Initialize(host);

        BasicProvider.LanguageEditing.LanguageIds.Should().Equal("vb6", "twinbasic");
        foreach (var language in new[] { "vb6", "twinbasic" })
        {
            editing.BracketsFor(language).Brackets("(x)").Should().HaveCount(2);
            editing.ConditionalCodeFor(language).InactiveLines("#If 0 Then\nx\n#End If\n", NoConstants, TestContext.Current.CancellationToken).Should().NotBeEmpty();
        }
        editing.DeclarationsFor("vb6").Declarations("Sub Bump()\nEnd Sub").Select(s => s.Name).Should().Equal("Bump");

        provider.Dispose();
        editing.BracketsFor("vb6").Brackets("(x)").Should().BeEmpty();
    }

    // A helper has a time budget now (#6180), but one that never returns still keeps a thread busy until HexIDE closes, and
    // ConditionalConstants is the VB family's shape (#6179). So another owner's grant is a decision to review, not a row to add.
    [Fact]
    public void Only_the_Basic_provider_is_granted_language_editing()
    {
        RegistrationGrants.All.Where(grant => grant.LanguageEditing).Select(grant => grant.OwnerId)
            .Should().NotBeEmpty().And.OnlyContain(id => id == RegistrationGrants.BasicProvider,
                "a stuck helper is only waited for, not stopped (#6180), and the contract is shaped for the VB family (#6179), "
                + "so another owner's grant is reviewed first");
    }

    // A helper that waits until the test lets it go, in place of one that never returns: the test always gets its thread back.
    private sealed class Stuck : IConditionalCodeReader, IBracketReader, IDeclarationReader, INewNameReader, IDisposable
    {
        private readonly ManualResetEventSlim letGo = new();
        public bool IsNewName(string source, int offset) => Answer(true);
        private int calls;
        public int Calls => Volatile.Read(ref calls);
        public CountdownEvent Returned { get; } = new(1);
        public bool Sticks { get; set; } = true;

        /// <summary>Sticks as the answer is read rather than as it's asked for.</summary>
        public bool SticksInTheAnswer { get; init; }

        public void LetGo() => letGo.Set();
        public void Dispose() => letGo.Set();

        private T Answer<T>(T answer)
        {
            Interlocked.Increment(ref calls);
            if (Sticks && !SticksInTheAnswer) Wait();
            return answer;
        }

        private void Wait()
        {
            letGo.Wait(TimeSpan.FromSeconds(60));
            if (!Returned.IsSet) Returned.Signal();
        }

        private IEnumerable<T> Endless<T>(T item)
        {
            if (Sticks && SticksInTheAnswer) Wait();
            yield return item;
        }

        public string? DefaultTarget(ProjectDefinition project) => Answer("probe");
        public bool ServerGreys(ProjectDefinition project) => Answer(true);
        public IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants) =>
            Answer<IReadOnlyList<LineRange>>(new LazyList<LineRange>(Endless(new LineRange(1, 1))));
        public IReadOnlyList<BracketMark> Brackets(string source) =>
            Answer<IReadOnlyList<BracketMark>>(new LazyList<BracketMark>(Endless(new BracketMark(0, 0))));
        public IReadOnlyList<DocumentSymbol> Declarations(string source) =>
            Answer<IReadOnlyList<DocumentSymbol>>(new LazyList<DocumentSymbol>(Endless(new DocumentSymbol("Sub1", SymbolKind.Method, Here, Here))));
    }

    private sealed class LazyList<T>(IEnumerable<T> items) : IReadOnlyList<T>
    {
        public T this[int index] => items.ElementAt(index);
        public int Count => items.Count();
        public IEnumerator<T> GetEnumerator() => items.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Volatile.Read(ref now);
        public void Pass(TimeSpan time) => Interlocked.Add(ref now, time.Ticks);
    }

    private static AddinLanguageEditingService Budgeted(Clock clock, double budgetSeconds = 0.2) => new()
    {
        Grants = [new(Probe.Id, Composed: true) { LanguageEditing = true }],
        Budget = TimeSpan.FromSeconds(budgetSeconds),
        Rest = TimeSpan.FromSeconds(60),
        Time = clock,
    };

    // What the service itself warned of. The log is the whole process's, so work another test left running can write in it too (#8105).
    private static List<LogEvent> Warnings(CapturedLog log) => log.Events
        .Where(e => e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.StartsWith("Language editing: ", StringComparison.Ordinal)).ToList();

    // On main a stuck helper holds its caller, so the call is made elsewhere and given up on: the test fails rather than hangs.
    private static Task<T> Bounded<T>(Func<T> call) =>
        Task.Run(call).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

    public static TheoryData<string> Questions => ["default target", "server greys", "inactive lines", "brackets", "declarations", "new names"];

    // What a question answers: null, false or empty is what a language with no helpers gets.
    private static object? Ask(AddinLanguageEditingService editing, string question)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        return question switch
        {
            "default target" => editing.ConditionalCodeFor("acme").DefaultTarget(project),
            "server greys" => editing.ConditionalCodeFor("acme").ServerGreys(project) ? true : null,
            "inactive lines" => editing.ConditionalCodeFor("acme").InactiveLines("x", NoConstants, TestContext.Current.CancellationToken).Count is > 0 and var lines ? lines : null,
            "brackets" => editing.BracketsFor("acme").Brackets("()").Count is > 0 and var marks ? marks : null,
            "declarations" => editing.DeclarationsFor("acme").Declarations("x").Count is > 0 and var symbols ? symbols : null,
            "new names" => editing.NewNamesFor("acme").IsNewName("x", 0) ? true : null,
            _ => throw new ArgumentException(question),
        };
    }

    // Opening a module with 250 Nots in one #If held the UI thread for over 20 s (measured, #6180), and nothing stopped a helper
    // holding it for ever.
    [Theory]
    [MemberData(nameof(Questions))]
    public async Task A_helper_that_does_not_return_answers_nothing_once_its_budget_runs_out(string question)
    {
        using var log = new CapturedLog();
        using var stuck = new Stuck();
        var editing = Budgeted(new Clock());
        Owned(editing, Probe).RegisterLanguageEditing(For(stuck, "acme"));

        (await Bounded(() => Ask(editing, question))).Should().BeNull();

        stuck.Calls.Should().Be(1);
        stuck.Returned.IsSet.Should().BeFalse("the caller stopped waiting while the helper was still busy");
        Warnings(log).Should().ContainSingle()
            .Which.RenderMessage(null).Should().Contain("\"Probe\"").And.Contain("hadn't answered after 0.2 s");
    }

    // An answer is copied inside the budget: a list whose reading never ends would hold the caller just as well.
    [Theory]
    [InlineData("inactive lines")]
    [InlineData("brackets")]
    [InlineData("declarations")]
    public async Task An_answer_that_never_finishes_being_read_answers_nothing(string question)
    {
        using var stuck = new Stuck { SticksInTheAnswer = true };
        var editing = Budgeted(new Clock());
        Owned(editing, Probe).RegisterLanguageEditing(For(stuck, "acme"));

        (await Bounded(() => Ask(editing, question))).Should().BeNull();
    }

    // The code window asks at every key and the Watch dialog once for each module, so a stuck helper is asked once: neither the
    // wait nor the thread is paid for again until it has returned and rested.
    [Fact]
    public async Task A_stuck_helper_is_left_alone_until_it_returns_and_rests_and_is_then_asked_again()
    {
        using var log = new CapturedLog();
        using var stuck = new Stuck();
        var clock = new Clock();
        var editing = Budgeted(clock);
        Owned(editing, Probe).RegisterLanguageEditing(For(stuck, "acme"));

        await Bounded(() => Ask(editing, "brackets"));
        for (var i = 0; i < 50; i++)
            (await Bounded(() => Ask(editing, "brackets"))).Should().BeNull();
        stuck.Calls.Should().Be(1, "it is still stuck");

        clock.Pass(TimeSpan.FromHours(1));
        (await Bounded(() => Ask(editing, "brackets"))).Should().BeNull();
        stuck.Calls.Should().Be(1, "it is still stuck, however long that has been");

        stuck.Sticks = false;
        stuck.LetGo();
        stuck.Returned.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken).Should().BeTrue();
        SpinWait.SpinUntil(() => Ask(editing, "brackets") is not null, TimeSpan.FromSeconds(20)).Should().BeTrue("it has returned and rested");
        Warnings(log).Should().ContainSingle("it is said once, not at every key");
    }

    [Fact]
    public async Task A_helper_that_ran_over_and_returned_is_not_asked_again_until_it_has_rested()
    {
        using var stuck = new Stuck();
        var clock = new Clock();
        var editing = Budgeted(clock);
        Owned(editing, Probe).RegisterLanguageEditing(For(stuck, "acme"));
        await Bounded(() => Ask(editing, "brackets"));

        stuck.Sticks = false;
        stuck.LetGo();
        stuck.Returned.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken).Should().BeTrue();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        clock.Pass(TimeSpan.FromSeconds(59));

        (await Bounded(() => Ask(editing, "brackets"))).Should().BeNull("a helper slow at every key would hold the window up at every key");
        stuck.Calls.Should().Be(1);

        clock.Pass(TimeSpan.FromSeconds(1));
        (await Bounded(() => Ask(editing, "brackets"))).Should().NotBeNull("its late answer was dropped, and it's asked afresh");
        stuck.Calls.Should().Be(2);
    }

    // A window reads its project's target once, as it opens, so a module that stalled the greying must not make every window
    // opened in the next minute take VB6's target for its own.
    [Theory]
    [InlineData("default target")]
    [InlineData("server greys")]
    public async Task A_projects_target_is_still_answered_while_the_greying_is_stuck(string question)
    {
        using var stuck = new Stuck();
        var reader = Substitute.For<IConditionalCodeReader>();
        reader.DefaultTarget(default!).ReturnsForAnyArgs("probe");
        reader.ServerGreys(default!).ReturnsForAnyArgs(true);
        reader.InactiveLines(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs(_ => stuck.InactiveLines("", NoConstants));
        var editing = Budgeted(new Clock(), budgetSeconds: 1);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { ConditionalCode = reader });
        (await Bounded(() => Ask(editing, "inactive lines"))).Should().BeNull();

        (await Bounded(() => Ask(editing, question))).Should().NotBeNull();
    }

    // One helper stuck says nothing about the owner's others.
    [Fact]
    public async Task The_owners_other_helpers_go_on_answering_while_one_is_stuck()
    {
        using var stuck = new Stuck();
        var editing = Budgeted(new Clock(), budgetSeconds: 1);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"])
        {
            Brackets = stuck, ConditionalCode = new Helpers("Probe"), Declarations = new Helpers("Probe"),
        });

        (await Bounded(() => Ask(editing, "brackets"))).Should().BeNull();

        (await Bounded(() => Ask(editing, "inactive lines"))).Should().NotBeNull();
        (await Bounded(() => Ask(editing, "declarations"))).Should().NotBeNull();
    }

    // HexIDE's own greying stops when it's told to, so a module that stalls it costs one wait and no thread: once it has rested,
    // the next module is greyed. InterpreterConditionalCodeTests has the shapes that stall it.
    [Fact]
    public async Task The_Basic_providers_greying_stops_at_the_budget_and_greys_the_next_module()
    {
        using var log = new CapturedLog();
        var clock = new Clock();
        var editing = Budgeted(clock, budgetSeconds: 1);
        var basic = BasicProvider.LanguageEditing.ConditionalCode!;
        // A process's first condition can take longer than this test's budget, whatever it says (#7838).
        basic.InactiveLines("#If 0 Then\nx\n#End If\n", NoConstants, TestContext.Current.CancellationToken).Should().ContainSingle();
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { ConditionalCode = basic });
        var greying = editing.ConditionalCodeFor("acme");
        var stalls = "#If " + string.Concat(Enumerable.Repeat("Len(", 100)) + "1" + new string(')', 100) + " Then\nx\n#End If\n";

        (await Bounded(() => greying.InactiveLines(stalls, NoConstants, TestContext.Current.CancellationToken))).Should().BeEmpty();
        Warnings(log).Should().ContainSingle().Which.Exception.Should().BeNull("it ran over; it didn't throw");

        clock.Pass(TimeSpan.FromMinutes(1));
        var greyed = await Bounded(() =>
        {
            // Its thread is on its way out for a moment after the caller goes.
            SpinWait.SpinUntil(() => greying.InactiveLines("#If 0 Then\nx\n#End If\n", NoConstants, TestContext.Current.CancellationToken).Count > 0, TimeSpan.FromSeconds(15));
            return greying.InactiveLines("#If 0 Then\nx\n#End If\n", NoConstants, TestContext.Current.CancellationToken);
        });
        greyed.Should().Equal(new LineRange(2, 2));
    }

    // What a helper registers on its token runs elsewhere: run by the caller, it could hold the UI thread after all.
    [Fact]
    public async Task What_a_helper_does_when_told_to_stop_does_not_hold_the_caller()
    {
        using var letGo = new ManualResetEventSlim();
        var reader = Substitute.For<IConditionalCodeReader>();
        reader.InactiveLines(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs(call =>
        {
            call.Arg<CancellationToken>().Register(() => letGo.Wait(TimeSpan.FromSeconds(60)));
            letGo.Wait(TimeSpan.FromSeconds(60));
            return [];
        });
        var editing = Budgeted(new Clock());
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { ConditionalCode = reader });
        try
        {
            (await Bounded(() => editing.ConditionalCodeFor("acme").InactiveLines("x", NoConstants, TestContext.Current.CancellationToken))).Should().BeEmpty();
        }
        finally { letGo.Set(); }
    }

    // An answer is copied and checked before the IDE uses it (#6179). The code window's colouring keeps the list it's given and
    // stops at the first parenthesis past the line it draws.
    [Fact]
    public void Parentheses_outside_the_text_go_and_the_rest_come_back_in_order_as_a_copy()
    {
        var editing = Service();
        var given = new List<BracketMark> { new(2, 1), new(-1, 0), new(0, 0), new(3, 0), new(int.MaxValue, 0) };
        var reader = Substitute.For<IBracketReader>();
        reader.Brackets(default!).ReturnsForAnyArgs(given);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Brackets = reader });

        var answer = editing.BracketsFor("acme").Brackets("(x)");
        given.Add(new BracketMark(1, 0));

        answer.Should().Equal(new BracketMark(0, 0), new BracketMark(2, 1));
        answer.Should().NotBeSameAs(given);
    }

    [Fact]
    public void Inactive_lines_outside_the_text_go_and_a_range_past_its_end_stops_at_its_last_line()
    {
        var editing = Service();
        var reader = Substitute.For<IConditionalCodeReader>();
        reader.InactiveLines(default!, default!, TestContext.Current.CancellationToken).ReturnsForAnyArgs(
            [new LineRange(0, 1), new LineRange(2, 9), new LineRange(4, 5), new LineRange(3, 2), new LineRange(1, 1)]);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { ConditionalCode = reader });

        // Three lines, ended as the code window ends them: CR LF, then a lone CR.
        editing.ConditionalCodeFor("acme").InactiveLines("a\r\nb\rc", NoConstants, TestContext.Current.CancellationToken)
            .Should().Equal(new LineRange(2, 3), new LineRange(1, 1));
    }

    // The Object Browser and the Watch dialog read a symbol's name and both ranges, and walk its children, with no null check.
    [Fact]
    public void Declarations_without_a_name_or_a_range_inside_the_text_go_and_the_rest_are_copies()
    {
        var editing = Service();
        var child = new DocumentSymbol("Child", SymbolKind.Method, Here, Here);
        var given = new List<DocumentSymbol>
        {
            null!,
            new(null!, SymbolKind.Method, Here, Here),
            new("NoRange", SymbolKind.Method, null!, Here),
            new("NoStart", SymbolKind.Method, Here, new LspRange(null!, new Position(0, 0))),
            new("PastTheEnd", SymbolKind.Method, new LspRange(new Position(0, 0), new Position(2, 0)), Here),
            new("Negative", SymbolKind.Method, Here, new LspRange(new Position(0, -1), new Position(0, 0))),
            new("Parent", SymbolKind.Class, Here, Here, Children: [null!, child, new("BadChild", SymbolKind.Method, null!, Here)]),
        };
        var reader = Substitute.For<IDeclarationReader>();
        reader.Declarations(default!).ReturnsForAnyArgs(given);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Declarations = reader });

        var answer = editing.DeclarationsFor("acme").Declarations("Sub A()\nEnd Sub");

        answer.Select(s => s.Name).Should().Equal("Parent");
        answer[0].Children!.Select(s => s.Name).Should().Equal("Child");
        answer[0].Children![0].Should().Be(child).And.NotBeSameAs(child);
    }

    // Children is an array, so a helper can make a tree that holds itself. Copying it whole would never end.
    [Fact]
    public void A_declaration_tree_holding_itself_is_copied_only_as_deep_as_Flatten_walks()
    {
        var editing = Service();
        var children = new DocumentSymbol[1];
        children[0] = new DocumentSymbol("Loop", SymbolKind.Class, Here, Here, Children: children);
        var reader = Substitute.For<IDeclarationReader>();
        reader.Declarations(default!).ReturnsForAnyArgs([children[0]]);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Declarations = reader });

        var answer = editing.DeclarationsFor("acme").Declarations("x");

        answer.SelectMany(s => s.Flatten(int.MaxValue)).Should().HaveCount(CheckedAnswers.MaxDeclarationDepth);
    }

    // A symbol can be its parent's child twice, so a small answer stands for a vast tree: one that holds itself twice is about
    // 2^64 symbols to the depth cap. This one is seventeen levels of that, 131,071 symbols, so without the count cap it
    // fails on its count rather than filling the machine.
    [Fact]
    public void A_declaration_tree_sharing_its_symbols_is_copied_only_to_the_count_cap()
    {
        var editing = Service();
        var shared = new DocumentSymbol("Level17", SymbolKind.Method, Here, Here);
        for (var level = 16; level >= 1; level--)
            shared = new DocumentSymbol($"Level{level}", SymbolKind.Class, Here, Here, Children: [shared, shared]);
        var reader = Substitute.For<IDeclarationReader>();
        reader.Declarations(default!).ReturnsForAnyArgs([shared]);
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Declarations = reader });

        var answer = editing.DeclarationsFor("acme").Declarations("x");

        answer.SelectMany(s => s.Flatten(int.MaxValue)).Should().HaveCount(CheckedAnswers.MaxDeclarations);
    }

    // The copy is made inside the call's catch, so a list that throws as it's read is contained as a throw is.
    [Fact]
    public void An_answer_that_throws_as_it_is_read_answers_nothing()
    {
        var editing = Service();
        var reader = Substitute.For<IBracketReader>();
        reader.Brackets(default!).ReturnsForAnyArgs(new ThrowingList<BracketMark>());
        Owned(editing, Probe).RegisterLanguageEditing(new LanguageEditing(["acme"]) { Brackets = reader });

        editing.BracketsFor("acme").Brackets("()").Should().BeEmpty();
    }

    private sealed class ThrowingList<T> : IReadOnlyList<T>
    {
        public T this[int index] => throw new InvalidOperationException("read broke");
        public int Count => 1;
        public IEnumerator<T> GetEnumerator() => throw new InvalidOperationException("read broke");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // As VB6 lists them in the Watch dialog when no code window has a server's outline: with nothing registered for vb6, none.
    [Fact]
    public async Task The_Watch_dialog_lists_no_procedures_for_a_module_when_nothing_is_registered_for_vb6()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Bump()\nEnd Sub\n");
        project.AddModule(module);
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(project);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(Array.Empty<BaseEditorWindowViewModel>());

        var none = await new HexIDE.Tools.WatchDialogContextSource(dock, projects, new AddinLanguageEditingService())
            .ReadAsync("(All Procedures)");
        var registered = await new HexIDE.Tools.WatchDialogContextSource(dock, projects, InBoxRegistry.LanguageEditing())
            .ReadAsync("(All Procedures)");

        none.Modules.Single().Procedures.Should().BeEmpty();
        registered.Modules.Single().Procedures.Should().Equal("Bump");
    }
}
