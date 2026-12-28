using System.Collections.Generic;
using System.Linq;
using HexIDE.Localization;

namespace HexIDE.Projects;

/// <summary>
/// A control of a class HexIDE doesn't have, <paramref name="Name"/> on <paramref name="Document"/>. Its lines stay in
/// the file as they were, and the designer shows a placeholder for it.
/// </summary>
internal readonly record struct MissingControl(string Document, string Name, string Type);

/// <summary>What HexIDE says once a project has been read and not everything in it is as a person would expect.</summary>
internal static class ProjectLoadReport
{
    private const int MaxShown = 10;

    /// <summary>
    /// The text for one message box, or null where there is nothing to say. What <paramref name="unread"/> names comes
    /// first, as something may be amiss with those files. With <paramref name="missing"/> nothing is: a control HexIDE
    /// doesn't have used to be listed under the same heading, which read as if the project were damaged (#8706).
    /// </summary>
    /// <param name="localization">Where the words come from.</param>
    /// <param name="unread">What couldn't be read, each in words.</param>
    /// <param name="missing">The controls HexIDE doesn't have.</param>
    /// <param name="stillBuilds">What can still build the project, in a sentence, or null. It closes the part about the controls.</param>
    public static string? Text(ILocalizationService localization, IReadOnlyList<string> unread, IEnumerable<MissingControl> missing,
        string? stillBuilds = null)
    {
        // The elements of a control array share a name, and one line speaks for them all.
        var controls = missing.Distinct().ToList();
        // Two full lists make a box taller than a small screen.
        var shown = unread.Count > 0 && controls.Count > 0 ? MaxShown / 2 : MaxShown;
        var paragraphs = new List<string>();
        if (unread.Count > 0)
        {
            var text = localization.GetString("Str.ProjectLoad.NotRead") + "\n" + string.Join("\n", unread.Take(shown));
            if (unread.Count > shown)
                text += "\n\n" + string.Format(localization.GetString("Str.ProjectLoad.MoreWarnings"), unread.Count - shown);
            paragraphs.Add(text);
        }

        if (controls.Count > 0)
        {
            var lines = controls.Take(shown).Select(control => $"{control.Document}: {control.Name} ({control.Type})");
            if (controls.Count > shown)
                lines = lines.Append(string.Format(localization.GetString("Str.ProjectLoad.MoreControls"), controls.Count - shown));
            paragraphs.Add(string.Format(localization.GetString("Str.ProjectLoad.MissingControls"), string.Join("\n", lines)));
            if (stillBuilds is not null)
                paragraphs.Add(stillBuilds);
        }

        return paragraphs.Count > 0 ? string.Join("\n\n", paragraphs) : null;
    }
}
