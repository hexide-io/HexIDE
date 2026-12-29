using Avalonia.Threading;
using System.Threading;
using HexIDE.Language;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Addins;

/// <summary>
/// The editing helpers each language's owner registered (#5403): which lines an <c>#If</c> leaves out, where the parentheses
/// are, what a module declares, and where a name is being made up. The code window, the archive view, the Object Browser and the Watch dialog ask here by
/// language id.
/// </summary>
/// <remarks>
/// <para>
/// <b>Deny by default.</b> Only an owner whose grant says so may register (<see cref="RegistrationGrant.LanguageEditing"/>).
/// Today that's the Basic provider alone.
/// </para>
/// <para>
/// <b>It only adds.</b> A registration naming a language another owner serves is refused whole and logged, naming both
/// owners, so nothing replaces a language's helpers silently.
/// </para>
/// <para>
/// <b>No helper runs under a lock.</b> The registry's lock guards only its table, and <see cref="Changed"/> is raised after
/// it's released. The UI thread may be waiting on the thread raising <see cref="Changed"/>, so its handlers only
/// post to the UI thread.
/// </para>
/// <para>
/// <b>A throwing helper is contained.</b> That call answers as though nothing were registered, and the registration stays: the
/// code window asks on every edit, and a bad helper mustn't take the editor down. The first throw from each helper is logged
/// as a warning and later ones at debug, so a helper that throws on every keystroke doesn't flood the log.
/// </para>
/// <para>
/// <b>Its answers are checked before they're used</b> (#6179): copied and trimmed by <see cref="CheckedAnswers"/>.
/// </para>
/// <para>
/// <b>A helper has a time budget</b> (#6180). The callers are drawing a line or answering a timer on the UI thread, so each
/// call runs on a thread of its own and the caller waits for it only as long as <see cref="Budget"/>. A call that runs over
/// answers as though nothing were registered, and its late answer is thrown away: the text may have changed since. That
/// helper is then left alone until the call returns and <see cref="Rest"/> has passed, so a stuck helper holds up the window
/// once, not at every key, and has at most one stuck call for each caller that was waiting. A helper that takes a token is
/// told to stop, as HexIDE's own greying does. .NET can't stop a thread, so one that doesn't stop and never returns keeps its
/// thread, and whatever processor time it's using, until HexIDE closes.
/// </para>
/// </remarks>
internal sealed class AddinLanguageEditingService : ILanguageEditing
{
    /// <summary>Who may register what. HexIDE's own table; a test gives its own owners grants here.</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    /// <summary>
    /// How long a caller waits for one helper's answer. There's room above HexIDE's own helpers, whose slowest calls are the
    /// first of a session, before the parser is warm: greying a 60,000-line module (VB6 stops at 65,534) took 2.8 s and then
    /// 0.1 s, and one of 45,000 lines made mostly of directives took 4.9 s and then 0.9 s, in a Debug build on a busy machine
    /// (measured 2026-12-22, #6180). A module that takes longer than this loses its greying, so it errs long.
    /// </summary>
    internal TimeSpan Budget { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a helper that ran over is left alone, from when the caller stopped waiting.</summary>
    internal TimeSpan Rest { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>What <see cref="Rest"/> is measured on; a test moves its own.</summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    private readonly Lock gate = new();
    private readonly Dictionary<string, Registration> served = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;

    public IConditionalCodeReader ConditionalCodeFor(string? languageId) => new ConditionalCodeReader(this, languageId);

    public IBracketReader BracketsFor(string? languageId) => new BracketReader(this, languageId);

    public IDeclarationReader DeclarationsFor(string? languageId) => new DeclarationReader(this, languageId);

    public INewNameReader NewNamesFor(string? languageId) => new NewNameReader(this, languageId);

    internal IDisposable Register(LanguageEditing editing, AddinOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(editing);
        if (RegistrationGrants.For(origin, Grants) is not { LanguageEditing: true })
        {
            Log.Warning("Language editing: refused {Addin} ({AddinId}): it holds no grant to register a language's editing helpers",
                origin.Title, origin.Id);
            throw new InvalidOperationException($"{origin.Title} isn't one HexIDE lets register a language's editing helpers.");
        }

        // A copy, so a list the owner changes later can't change what it serves.
        string[] languages = [.. editing.LanguageIds ?? []];
        if (languages.Length == 0 || languages.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"{origin.Title}'s editing helpers name no language, or a blank one.", nameof(editing));

        Registration registration;
        lock (gate)
        {
            foreach (var language in languages)
                if (served.TryGetValue(language, out var held))
                {
                    Log.Warning("Language editing: refused {Addin} ({AddinId}) for {Language}: {Owner} ({OwnerId}) serves it already",
                        origin.Title, origin.Id, language, held.Owner.Title, held.Owner.Id);
                    throw new InvalidOperationException(
                        $"{origin.Title} can't register editing helpers for {language}: {held.Owner.Title} ({held.Owner.Id}) serves it already.");
                }
            registration = new Registration(this, origin, languages, editing.ConditionalCode, editing.Brackets, editing.Declarations,
                editing.NewNames);
            foreach (var language in languages)
                served[language] = registration;
        }
        Log.Information("Language editing: {Addin} ({AddinId}) serves {Languages}", origin.Title, origin.Id, languages);
        Changed?.Invoke();
        return registration;
    }

    private Registration? Find(string? languageId)
    {
        if (string.IsNullOrEmpty(languageId)) return null;
        lock (gate)
            return served.GetValueOrDefault(languageId);
    }

    private void Withdraw(Registration registration)
    {
        lock (gate)
        {
            // Only its own: a handle disposed late never takes out a registration made after it.
            foreach (var language in registration.Languages)
                if (served.TryGetValue(language, out var held) && ReferenceEquals(held, registration))
                    served.Remove(language);
        }
        Log.Information("Language editing: {Addin} ({AddinId}) no longer serves {Languages}",
            registration.Owner.Title, registration.Owner.Id, registration.Languages);
        Changed?.Invoke();
    }

    private sealed class Registration(AddinLanguageEditingService service, AddinOrigin owner, string[] languages,
        IConditionalCodeReader? conditionalCode, IBracketReader? brackets, IDeclarationReader? declarations, INewNameReader? newNames) : IDisposable
    {
        private int disposed;

        internal AddinOrigin Owner => owner;
        internal string[] Languages => languages;
        internal IConditionalCodeReader? ConditionalCode => conditionalCode;
        internal IBracketReader? Brackets => brackets;
        internal IDeclarationReader? Declarations => declarations;
        internal INewNameReader? NewNames => newNames;

        // Kept here and not on the readers handed out, which the Watch dialog and the Object Browser take afresh each time.
        internal HelperCalls ConditionalCodeCalls { get; } = new(service, owner, "which lines an #If leaves out");
        // Apart from the greying: a window takes its project's answers as it opens and keeps them, so leaving these alone while
        // the greying rests would leave a window greying the wrong branch for as long as it's open.
        internal HelperCalls ProjectCalls { get; } = new(service, owner, "how a project's #Ifs are decided");
        internal HelperCalls BracketsCalls { get; } = new(service, owner, "where the parentheses are");
        internal HelperCalls DeclarationsCalls { get; } = new(service, owner, "what a module declares");
        internal HelperCalls NewNamesCalls { get; } = new(service, owner, "whether a name is being made up");

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                service.Withdraw(this);
        }
    }

    /// <summary>One registered helper's calls: each contained, and waited for no longer than the budget (#6180).</summary>
    private sealed class HelperCalls(AddinLanguageEditingService service, AddinOrigin owner, string question)
    {
        // The UI thread's own on Linux and macOS, where another thread's can be smaller. A helper that recurses into the text
        // got that much when the UI thread ran it.
        private const int StackSize = 8 * 1024 * 1024;

        private readonly Lock gate = new();
        private int threw;
        private int ranOver;
        private int stuck;          // Calls whose caller stopped waiting and that haven't returned. Under gate.
        private long? restingFrom;  // When a caller last stopped waiting. Under gate.

        /// <summary>
        /// What <paramref name="ask"/> answers, or <paramref name="nothing"/> when it throws, runs over the budget, or is being
        /// left alone. Reading the whole answer belongs inside <paramref name="ask"/>: a list the helper made can take for ever too.
        /// </summary>
        internal T Ask<T>(Func<CancellationToken, T> ask, T nothing)
        {
            if (LeftAlone())
                return nothing;

            var call = new Call<T>();
            bool returned;
            try
            {
                new Thread(() => call.Run(ask, Returned), StackSize) { IsBackground = true, Name = "HexIDE editing helper" }.Start();
                // Without this, Windows lets some window messages in while the UI thread waits, so other work could run in the
                // middle of drawing a line.
                using (Dispatcher.UIThread.CheckAccess() ? Dispatcher.UIThread.DisableProcessing() : default)
                    returned = call.Done.WaitOne(service.Budget);
            }
            catch (Exception ex)
            {
                // No thread to be had.
                Threw(ex);
                return nothing;
            }

            if (!returned && Abandon(call))
            {
                // Not Cancel, which would run whatever the helper registered on the token here, on the caller's thread.
                _ = call.Stop.CancelAsync();
                RanOver();
                return nothing;
            }
            if (call.Error is { } error)
            {
                Threw(error);
                return nothing;
            }
            return call.Answer!;
        }

        private bool LeftAlone()
        {
            lock (gate)
                return stuck > 0 || restingFrom is { } from && service.Time.GetElapsedTime(from) < service.Rest;
        }

        // False when the call returned between the wait's end and here, and its answer can be used after all.
        private bool Abandon<T>(Call<T> call)
        {
            lock (gate)
            {
                if (call.Returned)
                    return false;
                call.Abandoned = true;
                stuck++;
                restingFrom = service.Time.GetTimestamp();
                return true;
            }
        }

        // On the call's own thread. An abandoned call's answer goes with it.
        private void Returned<T>(Call<T> call)
        {
            lock (gate)
            {
                call.Returned = true;
                if (call.Abandoned)
                    stuck--;
            }
            call.Done.Set();
        }

        private void Threw(Exception ex)
        {
            if (Interlocked.Exchange(ref threw, 1) == 0)
                Log.Warning(ex, "Language editing: {Addin} ({AddinId}) threw when asked {Question}; it's treated as answering nothing, "
                    + "and later throws are logged at debug", owner.Title, owner.Id, question);
            else
                Log.Debug(ex, "Language editing: {Addin} ({AddinId}) threw again when asked {Question}", owner.Title, owner.Id, question);
        }

        private void RanOver()
        {
            if (Interlocked.Exchange(ref ranOver, 1) == 0)
                Log.Warning("Language editing: {Addin} ({AddinId}) hadn't answered after {Budget} s when asked {Question}; it's treated as "
                    + "answering nothing, and isn't asked again until that call returns and {Rest} s have passed. Later ones are logged at debug",
                    owner.Title, owner.Id, service.Budget.TotalSeconds, question, service.Rest.TotalSeconds);
            else
                Log.Debug("Language editing: {Addin} ({AddinId}) ran over again when asked {Question}", owner.Title, owner.Id, question);
        }

        private sealed class Call<T>
        {
            // Neither is disposed: a call that runs over uses them after its caller has gone. The finaliser closes the event.
            internal ManualResetEvent Done { get; } = new(false);
            internal CancellationTokenSource Stop { get; } = new();
            internal T? Answer { get; private set; }
            internal Exception? Error { get; private set; }
            internal bool Returned { get; set; }   // Under the helper's gate.
            internal bool Abandoned { get; set; }  // Under the helper's gate.

            internal void Run(Func<CancellationToken, T> ask, Action<Call<T>> returned)
            {
                // Caught here, since an exception that leaves a thread ends the process.
                try { Answer = ask(Stop.Token); }
                catch (Exception ex) { Error = ex; }
                returned(this);
            }
        }
    }

    // Each looks the language up on every call, so it follows registrations and withdrawals, and calls the helper outside the
    // registry's lock.
    private sealed class ConditionalCodeReader(AddinLanguageEditingService service, string? languageId) : IConditionalCodeReader
    {
        public string? DefaultTarget(ProjectDefinition project)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return null;
            return registration.ProjectCalls.Ask(_ => reader.DefaultTarget(project), null);
        }

        public bool ServerGreys(ProjectDefinition project)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return false;
            return registration.ProjectCalls.Ask(_ => reader.ServerGreys(project), false);
        }

        public IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return [];
            return registration.ConditionalCodeCalls.Ask(
                stop => CheckedAnswers.Lines(reader.InactiveLines(source, constants, stop), source), []);
        }
    }

    private sealed class BracketReader(AddinLanguageEditingService service, string? languageId) : IBracketReader
    {
        public IReadOnlyList<BracketMark> Brackets(string source)
        {
            if (service.Find(languageId) is not { Brackets: { } reader } registration) return [];
            return registration.BracketsCalls.Ask(_ => CheckedAnswers.Brackets(reader.Brackets(source), source), []);
        }
    }

    private sealed class DeclarationReader(AddinLanguageEditingService service, string? languageId) : IDeclarationReader
    {
        public IReadOnlyList<DocumentSymbol> Declarations(string source)
        {
            if (service.Find(languageId) is not { Declarations: { } reader } registration) return [];
            return registration.DeclarationsCalls.Ask(_ => CheckedAnswers.Declarations(reader.Declarations(source), source), []);
        }
    }

    private sealed class NewNameReader(AddinLanguageEditingService service, string? languageId) : INewNameReader
    {
        public bool IsNewName(string source, int offset)
        {
            if (service.Find(languageId) is not { NewNames: { } reader } registration) return false;
            return registration.NewNamesCalls.Ask(_ => reader.IsNewName(source, offset), false);
        }
    }
}

/// <summary>
/// A helper's answer, copied and trimmed to what the IDE can use before anything else sees it (#6179). The copy is made
/// inside the call's catch and its time budget, so a list whose enumeration throws or never ends is contained too, and nothing
/// the IDE keeps is the helper's own object, which it could change later or subclass.
/// </summary>
internal static class CheckedAnswers
{
    /// <summary>How deep a declaration's children are copied: <see cref="DocumentSymbol.Flatten"/>'s own cap.</summary>
    internal const int MaxDeclarationDepth = 64;

    /// <summary>Only parentheses inside the text, in order of their offsets, as the code window's colouring reads them.</summary>
    internal static IReadOnlyList<BracketMark> Brackets(IReadOnlyList<BracketMark>? marks, string source)
    {
        if (marks is null) return [];
        var kept = new List<BracketMark>();
        foreach (var mark in marks)
            if (mark.Offset >= 0 && mark.Offset < source.Length) kept.Add(mark);
        // Stable, so two marks at one offset keep the helper's order.
        return [.. kept.OrderBy(mark => mark.Offset)];
    }

    /// <summary>Only ranges of the text's lines, each cut at its last line. A range that starts past it, or ends before it starts, goes.</summary>
    internal static IReadOnlyList<LineRange> Lines(IReadOnlyList<LineRange>? ranges, string source)
    {
        if (ranges is null) return [];
        var lines = LineCount(source);
        var kept = new List<LineRange>();
        foreach (var range in ranges)
            if (range.First >= 1 && range.First <= lines && range.Last >= range.First)
                kept.Add(new LineRange(range.First, Math.Min(range.Last, lines)));
        return kept;
    }

    /// <summary>
    /// How many symbols an answer's copy looks at, kept or not: far more than any module declares. A tree can hold one symbol
    /// many times, as its own child twice over, and copied whole to <see cref="MaxDeclarationDepth"/> that's about 2^64.
    /// </summary>
    internal const int MaxDeclarations = 65_536;

    /// <summary>
    /// Only declarations with a name and both ranges, every position inside the text's lines, copied with their children to
    /// <see cref="MaxDeclarationDepth"/>, depth first, until <see cref="MaxDeclarations"/> symbols have been looked at. A
    /// child that fails is dropped and its parent kept.
    /// </summary>
    internal static IReadOnlyList<DocumentSymbol> Declarations(IReadOnlyList<DocumentSymbol>? symbols, string source)
    {
        if (symbols is null) return [];
        var budget = MaxDeclarations;
        return Copy(symbols, LineCount(source), 1, ref budget);
    }

    private static DocumentSymbol[] Copy(IEnumerable<DocumentSymbol?> symbols, int lines, int depth, ref int budget)
    {
        var kept = new List<DocumentSymbol>();
        foreach (var symbol in symbols)
        {
            // Counted before it's checked, so a run of symbols that all fail stops too.
            if (budget-- <= 0) break;
            if (symbol?.Name is not { } name || Copy(symbol.Range, lines) is not { } range
                || Copy(symbol.SelectionRange, lines) is not { } selection)
                continue;
            var children = symbol.Children is { } given && depth < MaxDeclarationDepth
                ? Copy(given, lines, depth + 1, ref budget) : null;
            kept.Add(new DocumentSymbol(name, symbol.Kind, range, selection, symbol.Detail, children));
        }
        return [.. kept];
    }

    // LSP's lines count from 0.
    private static Lsp.Messages.Range? Copy(Lsp.Messages.Range? range, int lines) =>
        range is { Start: { } start, End: { } end } && Inside(start, lines) && Inside(end, lines)
            ? new Lsp.Messages.Range(new Position(start.Line, start.Character), new Position(end.Line, end.Character))
            : null;

    private static bool Inside(Position position, int lines) =>
        position.Line >= 0 && position.Line < lines && position.Character >= 0;

    // As the code window counts them: CR LF, a lone CR and a lone LF each end a line.
    private static int LineCount(string source)
    {
        var lines = 1;
        for (var i = 0; i < source.Length; i++)
            if (source[i] == '\n' || (source[i] == '\r' && (i + 1 == source.Length || source[i + 1] != '\n')))
                lines++;
        return lines;
    }
}
