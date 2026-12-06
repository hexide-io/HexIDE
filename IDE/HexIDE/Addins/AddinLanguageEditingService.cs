using System.Threading;
using HexIDE.Language;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Addins;

/// <summary>
/// The editing helpers each language's owner registered (#5403): which lines an <c>#If</c> leaves out, where the parentheses
/// are, and what a module declares. The code window, the archive view, the Object Browser and the Watch dialog ask here by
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
/// <b>Its answers are checked before they're used</b> (#6179): copied and trimmed by <see cref="CheckedAnswers"/>. A helper
/// that never returns isn't contained (#6180); only owners HexIDE signs hold the grant.
/// </para>
/// </remarks>
internal sealed class AddinLanguageEditingService : ILanguageEditing
{
    /// <summary>Who may register what. HexIDE's own table; a test gives its own owners grants here.</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    private readonly Lock gate = new();
    private readonly Dictionary<string, Registration> served = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;

    public IConditionalCodeReader ConditionalCodeFor(string? languageId) => new ConditionalCodeReader(this, languageId);

    public IBracketReader BracketsFor(string? languageId) => new BracketReader(this, languageId);

    public IDeclarationReader DeclarationsFor(string? languageId) => new DeclarationReader(this, languageId);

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
            registration = new Registration(this, origin, languages, editing.ConditionalCode, editing.Brackets, editing.Declarations);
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
        IConditionalCodeReader? conditionalCode, IBracketReader? brackets, IDeclarationReader? declarations) : IDisposable
    {
        private int disposed;
        private int conditionalCodeThrew;
        private int bracketsThrew;
        private int declarationsThrew;

        internal AddinOrigin Owner => owner;
        internal string[] Languages => languages;
        internal IConditionalCodeReader? ConditionalCode => conditionalCode;
        internal IBracketReader? Brackets => brackets;
        internal IDeclarationReader? Declarations => declarations;

        internal void ConditionalCodeThrew(Exception ex) => Report(ref conditionalCodeThrew, "which lines an #If leaves out", ex);
        internal void BracketsThrew(Exception ex) => Report(ref bracketsThrew, "where the parentheses are", ex);
        internal void DeclarationsThrew(Exception ex) => Report(ref declarationsThrew, "what a module declares", ex);

        private void Report(ref int threw, string question, Exception ex)
        {
            if (Interlocked.Exchange(ref threw, 1) == 0)
                Log.Warning(ex, "Language editing: {Addin} ({AddinId}) threw when asked {Question}; it's treated as answering nothing, "
                    + "and later throws are logged at debug", owner.Title, owner.Id, question);
            else
                Log.Debug(ex, "Language editing: {Addin} ({AddinId}) threw again when asked {Question}", owner.Title, owner.Id, question);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                service.Withdraw(this);
        }
    }

    // Each looks the language up on every call, so it follows registrations and withdrawals, and calls the helper outside the
    // registry's lock.
    private sealed class ConditionalCodeReader(AddinLanguageEditingService service, string? languageId) : IConditionalCodeReader
    {
        public string? DefaultTarget(ProjectDefinition project)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return null;
            try
            {
                return reader.DefaultTarget(project);
            }
            catch (Exception ex)
            {
                registration.ConditionalCodeThrew(ex);
                return null;
            }
        }

        public bool ServerGreys(ProjectDefinition project)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return false;
            try
            {
                return reader.ServerGreys(project);
            }
            catch (Exception ex)
            {
                registration.ConditionalCodeThrew(ex);
                return false;
            }
        }

        public IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants)
        {
            if (service.Find(languageId) is not { ConditionalCode: { } reader } registration) return [];
            try
            {
                return CheckedAnswers.Lines(reader.InactiveLines(source, constants), source);
            }
            catch (Exception ex)
            {
                registration.ConditionalCodeThrew(ex);
                return [];
            }
        }
    }

    private sealed class BracketReader(AddinLanguageEditingService service, string? languageId) : IBracketReader
    {
        public IReadOnlyList<BracketMark> Brackets(string source)
        {
            if (service.Find(languageId) is not { Brackets: { } reader } registration) return [];
            try
            {
                return CheckedAnswers.Brackets(reader.Brackets(source), source);
            }
            catch (Exception ex)
            {
                registration.BracketsThrew(ex);
                return [];
            }
        }
    }

    private sealed class DeclarationReader(AddinLanguageEditingService service, string? languageId) : IDeclarationReader
    {
        public IReadOnlyList<DocumentSymbol> Declarations(string source)
        {
            if (service.Find(languageId) is not { Declarations: { } reader } registration) return [];
            try
            {
                return CheckedAnswers.Declarations(reader.Declarations(source), source);
            }
            catch (Exception ex)
            {
                registration.DeclarationsThrew(ex);
                return [];
            }
        }
    }
}

/// <summary>
/// A helper's answer, copied and trimmed to what the IDE can use before anything else sees it (#6179). The copy is made
/// inside the call's catch, so a list whose enumeration throws is contained too, and nothing the IDE keeps is the helper's
/// own object, which it could change later or subclass.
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
