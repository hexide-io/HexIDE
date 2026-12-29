using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Sidecar;

// Two HexIDEs can have one project open, and both write this file (#8733). Each writes only what was changed in it, so a mark set
// or removed in the other stays set or removed. Neither shows the other's: which marks a window has is up to whoever sits at it.
public partial class UserSidecarService
{
    /// <summary>
    /// Turns the marks this session has into what the file is to hold: what it holds now, less the marks removed here since this
    /// session last read or wrote it, and with those added here. Where nobody else has written it, that's this session's marks.
    /// </summary>
    /// <remarks>
    /// Only for names this session owns; <see cref="Carry"/> sees to the others. A document that was renamed or removed here has
    /// no marks any more, so of its old entry only what another session put there is left.
    /// </remarks>
    private static void KeepOthersChanges(ProjectDefinition project, ProjectState state, UserSidecarData onFile, bool header,
        Dictionary<string, List<int>> bookmarks, Dictionary<string, List<int>> breakpoints,
        Dictionary<string, Dictionary<int, string>> conditions)
    {
        var (fileBookmarks, fileBreakpoints, fileConditions) = Of(onFile, header);
        var (knownBookmarks, knownBreakpoints, knownConditions) = (header ? state.WroteHeader : state.Wrote) is { } wrote
            ? (wrote.Bookmarks, wrote.Breakpoints, wrote.Conditions)
            : state.Read is { } read ? Of(read, header) : default;
        var documents = DocumentLookup.DocumentsOf(project).ToLookup(document => document.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var name in documents.Select(document => document.Key)
                     .Concat((fileBookmarks?.Keys ?? Enumerable.Empty<string>()).Concat(fileBreakpoints?.Keys ?? Enumerable.Empty<string>()).Select(NameIn))
                     .Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
        {
            if (state.Owned?.Contains(name) == false || !documents[name].All(CountsAsTheFileDoes))
                continue;
            Merge(bookmarks, fileBookmarks, knownBookmarks);
            Merge(breakpoints, fileBreakpoints, knownBreakpoints);

            // A breakpoint's condition goes with it, and one changed here wins.
            var own = conditions.GetValueOrDefault(name);
            var merged = new Dictionary<int, string>();
            foreach (var line in breakpoints.GetValueOrDefault(name) ?? [])
            {
                var mine = own?.GetValueOrDefault(line);
                if ((mine != ConditionOf(knownConditions, name, line) ? mine : ConditionOf(fileConditions, name, line)) is { } condition)
                    merged[line] = condition;
            }
            if (merged.Count > 0) conditions[name] = merged;
            else conditions.Remove(name);

            void Merge(Dictionary<string, List<int>> marks, Dictionary<string, List<int>>? file, Dictionary<string, List<int>>? known)
            {
                var mine = marks.GetValueOrDefault(name) ?? [];
                var before = LinesOf(known, name);
                var lines = LinesOf(file, name).Where(line => mine.Contains(line) || !before.Contains(line))
                    .Union(mine.Where(line => !before.Contains(line))).Order().ToList();
                if (lines.Count > 0) marks[name] = lines;
                else marks.Remove(name);
            }
        }

        // Marks of a module whose header lines were collected on loading count otherwise than those of a build that didn't know that.
        // What was read in the older numbers can't be compared, so then this session's own marks are written, as before.
        bool CountsAsTheFileDoes(DocumentIdentity document) => document.Module?.LoadedLineMap is null
            || (IsCollected(onFile.CollectedModuleHeaders, document)
                && (IsCollected(state.Read?.CollectedModuleHeaders, document)
                    || LinesOf(knownBookmarks, document.Name).Count + LinesOf(knownBreakpoints, document.Name).Count == 0));
    }

    private static (Dictionary<string, List<int>>? Bookmarks, Dictionary<string, List<int>>? Breakpoints,
        Dictionary<string, Dictionary<int, string>>? Conditions) Of(UserSidecarData data, bool header) => header
        ? (data.HeaderBookmarks, data.HeaderBreakpoints, data.HeaderBreakpointConditions)
        : (data.CodeBookmarks, data.CodeBreakpoints, data.CodeBreakpointConditions);

    // Two keys can name one document.
    private static HashSet<int> LinesOf(Dictionary<string, List<int>>? marks, string name) =>
        [.. (marks ?? []).Where(entry => Names(entry.Key, name)).SelectMany(entry => entry.Value ?? [])];

    private static string? ConditionOf(Dictionary<string, Dictionary<int, string>>? conditions, string name, int line) =>
        (conditions ?? []).Where(entry => Names(entry.Key, name)).Select(entry => entry.Value?.GetValueOrDefault(line))
            .FirstOrDefault(condition => condition is not null);

    private static bool Names(string key, string name) => NameIn(key).Equals(name, StringComparison.OrdinalIgnoreCase);
}
