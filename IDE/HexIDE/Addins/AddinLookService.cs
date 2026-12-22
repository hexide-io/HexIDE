using System.Reflection;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using Serilog;

namespace HexIDE.Addins;

/// <summary>A look an owner registered this run, checked (#7491).</summary>
/// <param name="Id">Its id, as <c>hexide.basic/retro</c>.</param>
/// <param name="NameKey">The text key of its name.</param>
/// <param name="Origin">Who registered it.</param>
/// <param name="Themes">Its control themes by the type each styles: the very ones that were checked, so what's applied later is
/// what was read.</param>
/// <param name="Source">The assembly its dictionary is in, whose package's versions are checked before it's applied.</param>
internal sealed record RegisteredLook(string Id, string NameKey, AddinOrigin Origin, IReadOnlyDictionary<Type, ControlTheme> Themes, Assembly Source);

/// <summary>
/// The looks add-ins offer (#7491, <c>ide-looks</c>). <see cref="IHexIdeHost.RegisterLook"/> is the only way in, and registering
/// one changes nothing the IDE shows: it's recorded here, for the setting that selects one.
/// </summary>
/// <remarks>
/// <b>Deny by default,</b> as <see cref="AddinResourceService"/>: only an owner HexIDE's grant table gives the look's id may
/// register it, every key and setter is read first, and one refusal refuses the whole look. A look is the one registration that
/// may hold themes for the IDE's own controls, so its themes never go into the application's resources, where they would reach a
/// running program and the trust dialogs.
/// </remarks>
internal sealed class AddinLookService
{
    /// <summary>What a look's name key starts with.</summary>
    internal const string NameKeys = "Str.Look.";

    private readonly List<RegisteredLook> looks = [];

    /// <summary>Who may register what. HexIDE's own table; a test gives its own owners grants here.</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    /// <summary>The looks registered now, in the order they came.</summary>
    internal IReadOnlyList<RegisteredLook> Looks => looks;

    /// <summary>Records <paramref name="look"/> for <paramref name="origin"/>, whose code in <paramref name="caller"/> asked.</summary>
    /// <exception cref="ArgumentException">Its dictionary isn't an <c>avares://</c> address in <paramref name="caller"/>, or not
    /// a resource dictionary.</exception>
    /// <exception cref="InvalidOperationException">The owner holds no grant for its id, or a key or setter is refused; the message
    /// names each.</exception>
    internal IDisposable Register(AddinLook look, AddinOrigin origin, Assembly caller)
    {
        ArgumentNullException.ThrowIfNull(look);
        Dispatcher.UIThread.VerifyAccess();

        var (id, nameKey, address) = look;
        ArgumentNullException.ThrowIfNull(address);

        if (RegistrationGrants.For(origin, Grants) is not { } grant || !grant.Looks.Contains(id, StringComparer.Ordinal))
            throw Refuse($"{origin.Title} isn't one HexIDE lets register the look '{id}'.", "it holds no grant for that id");
        // So one that registers can be chosen, saved and read back.
        if (!LookRules.IsLookId(id))
            throw Refuse($"{origin.Title} can't register the look '{id}': an id is its owner's and a name, in lower case, as hexide.basic/retro.",
                "its id isn't an owner's id and a name");
        if (looks.FirstOrDefault(other => other.Id == id) is { } held)
            throw Refuse($"The look '{id}' is already registered by {held.Origin.Title}.", $"already registered by {held.Origin.Title}");
        // Its name is shown beside the setting that turns it off, so it can't borrow the IDE's words, or another look's: only a
        // look's name its owner is granted.
        if (nameKey is null || !nameKey.StartsWith(NameKeys, StringComparison.Ordinal) || !grant.CoversLanguagePackKey(nameKey))
            throw Refuse($"{origin.Title} can't name the look '{id}' by {nameKey ?? "no key"}: it isn't a {NameKeys}* key its grant names.",
                $"{nameKey ?? "no key"} isn't a {NameKeys}* key its grant names");

        var assembly = caller.GetName().Name;
        if (!address.IsAbsoluteUri || address.Scheme != "avares"
            || !string.Equals(address.Host, assembly, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(
                $"{origin.Title} can register a look only from its own assembly, as avares://{assembly}/…; it named {address}.", nameof(look));

        var refusals = new List<string>();
        var themes = new Dictionary<Type, ControlTheme>();
        try
        {
            Collect(new ResourceInclude((Uri?)null) { Source = address }.Loaded, LookRules.CoreThemes(), themes, refusals,
                new HashSet<object>(ReferenceEqualityComparer.Instance));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new ArgumentException($"{address} is not a look {origin.Title} can register: {ex.Message}", nameof(look), ex);
        }

        if (themes.Count == 0 && refusals.Count == 0)
            refusals.Add("it holds no control theme");
        if (refusals.Count > 0)
        {
            foreach (var refusal in refusals)
                Log.Warning("Looks: refused {Look} from {Addin} ({AddinId}): {Refusal}", id, origin.Title, origin.Id, refusal);
            throw new InvalidOperationException($"{origin.Title} can't register the look '{id}': " + string.Join("; ", refusals) + ".");
        }

        var registered = new RegisteredLook(id, nameKey, origin, themes, caller);
        looks.Add(registered);
        Log.Information("Looks: {Addin} ({AddinId}) registered {Look} with {Count} control theme(s)", origin.Title, origin.Id, id, themes.Count);
        return new HexIDE.Utils.ActionDisposable(() => Dispatcher.UIThread.Invoke(() => { looks.Remove(registered); }));

        InvalidOperationException Refuse(string message, string reason)
        {
            Log.Warning("Looks: refused {Look} from {Addin} ({AddinId}): {Refusal}", id, origin.Title, origin.Id, reason);
            return new InvalidOperationException(message);
        }
    }

    // Unlike a resource registration's, a look's values are built here, since its setters are what's checked.
    private static void Collect(IResourceDictionary dictionary, IReadOnlySet<ControlTheme> core, Dictionary<Type, ControlTheme> themes,
        List<string> refusals, HashSet<object> seen)
    {
        if (!seen.Add(dictionary))
            return;
        if (dictionary.ThemeDictionaries.Count > 0)
            refusals.Add("a dictionary for one theme variant; a look takes its colours from the colour theme");

        // Merged ones first, so that a dictionary's own theme for a type stands over a merged one's, as it does when looked up.
        foreach (var merged in dictionary.MergedDictionaries)
        {
            switch (merged)
            {
                case ResourceInclude include:
                    Collect(include.Loaded, core, themes, refusals, seen);
                    break;
                case IResourceDictionary nested:
                    Collect(nested, core, themes, refusals, seen);
                    break;
                default:
                    refusals.Add($"a nested {merged.GetType().FullName}, whose keys can't be read");
                    break;
            }
        }

        foreach (var key in dictionary.Keys.ToList())
        {
            if (key is not Type type)
                refusals.Add($"the key \"{key}\"; a look holds only control themes keyed by the type they style");
            else if (!LookRules.ThemeTypes.Contains(type))
                refusals.Add($"a theme for {type.FullName}, which a look may not restyle");
            else if (dictionary[key] is not ControlTheme theme || theme.GetType() != typeof(ControlTheme))
                refusals.Add($"{type.Name}: not a control theme");
            else
            {
                refusals.AddRange(LookRules.Refusals(type, theme, core));
                themes[type] = theme;
            }
        }
    }
}
