using HexIDE.Automation;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Projects;

internal static class ToolchainMenuHeaders
{
    /// <summary>
    /// Suffixes the toolchains whose header another toolchain has too, or that looks like one of <paramref name="otherHeaders"/>
    /// (#7720). Every other header stays as it is, and no suffixed one
    /// lands on another toolchain's header or on one of <paramref name="otherHeaders"/>: it takes the next free number instead
    /// (#7638). Nor does it read as the menu's entry for a choice that is gone, which <paramref name="unavailableKey"/> formats.
    /// </summary>
    internal static (IProjectToolchain Toolchain, string Header)[] Disambiguate(
        IEnumerable<(IProjectToolchain Toolchain, string Header)> entries, ILocalizationService localization,
        string unavailableKey, IEnumerable<string>? otherHeaders = null)
    {
        var headers = entries.ToArray();

        // Match what people see and what MenuPath compares, including captions with access keys.
        var groups = headers.Select((entry, index) => (Caption: MenuPath.StripAccessKey(entry.Header), Index: index))
            .GroupBy(entry => entry.Caption, StringComparer.OrdinalIgnoreCase).ToArray();
        var others = (otherHeaders ?? []).Select(MenuPath.StripAccessKey).ToArray();
        var used = groups.Select(group => group.Key).Concat(others).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var looks = others.Select(RunnerNames.Look).ToHashSet();
        foreach (var group in groups.Where(group => group.Count() > 1 || looks.Contains(RunnerNames.Look(group.Key))))
        {
            var differentOwners = group.Select(entry => ProjectToolchains.OwnerOf(headers[entry.Index].Toolchain)?.Id)
                .Distinct(StringComparer.Ordinal).Count() > 1;
            var format = localization.GetString("Str.Menu.ToolchainSuffix");
            var unavailable = localization.GetString(unavailableKey).Split("{0}");
            foreach (var (_, index) in group)
            {
                var (toolchain, caption) = headers[index];
                var suffix = differentOwners ? ProjectToolchains.OwnerOf(toolchain)?.Title ?? toolchain.Id : toolchain.Id;
                var suffixed = string.Format(format, KeepTrailingUnderscore(caption), suffix.Replace("_", "__"));
                // Owner titles and even formatted captions can still collide. Keep all distinct captions intact.
                headers[index] = (toolchain, Unique(suffixed, used, unavailable));
            }
        }
        return headers;
    }

    private static string Unique(string header, HashSet<string> used, string[] unavailable)
    {
        var candidate = header;
        for (var number = 2; ReadsAsUnavailable(candidate, unavailable) || !used.Add(MenuPath.StripAccessKey(candidate)); number++)
            candidate = $"{KeepTrailingUnderscore(header)} {number}";
        return candidate;
    }

    // Judged by its form, not against the choice that is gone: which one that is differs between the menu and run_project's
    // reply, and both must name a toolchain alike. A number at the end keeps a format that ends in text from matching.
    private static bool ReadsAsUnavailable(string header, string[] unavailable) =>
        unavailable is [var before, { Length: > 0 } after]
        && MenuPath.StripAccessKey(header) is var shown
        && shown.StartsWith(before, StringComparison.OrdinalIgnoreCase)
        && shown.EndsWith(after, StringComparison.OrdinalIgnoreCase);

    private static string KeepTrailingUnderscore(string caption) =>
        (caption.Length - caption.TrimEnd('_').Length) % 2 == 1 ? caption + "_" : caption;
}
