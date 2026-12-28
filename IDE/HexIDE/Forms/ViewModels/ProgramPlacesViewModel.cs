using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// Asks whether to make programs where no save dialog showed they go (<see cref="HexIDE.Projects.ProgramPlaces"/>): the ones
/// that land outside their project's folder, then the files that would be replaced, each by its full path. A dialog of its own,
/// not a message box, because a group can list many: the lists scroll, and the question and its buttons stay in view.
/// </summary>
internal sealed partial class ProgramPlacesViewModel : ObservableObject, IDialog, ISecurityPrompt
{
    /// <param name="security">Whether only a person may answer it, as when anything lands outside its project's folder.</param>
    public ProgramPlacesViewModel(IReadOnlyList<string> outside, IReadOnlyList<string> replaced, bool security, ILocalizationService localization)
    {
        IsSecurityPrompt = security;
        var sections = new List<ProgramPlacesSection>();
        if (outside.Count > 0)
            sections.Add(Counted("Str.Dialog.ProgramPlace.Outside", outside));
        if (replaced.Count > 0)
            sections.Add(Counted("Str.Dialog.ProgramPlace.Replaced", replaced));
        Sections = sections;
        // The second list can be out of view below the first, so the question names all that a Yes agrees to.
        Question = localization.GetString(outside.Count == 0 ? "Str.Dialog.ProgramPlace.AskReplace"
            : replaced.Count == 0 ? "Str.Dialog.ProgramPlace.AskOutside"
            : "Str.Dialog.ProgramPlace.AskOutsideAndReplace");

        // How many are in it: the lists scroll, and the count says there is more below.
        ProgramPlacesSection Counted(string heading, IReadOnlyList<string> paths) =>
            new(string.Format(localization.GetString(heading), paths.Count), Lines(paths));
    }

    private ProgramPlacesViewModel(ProgramPlacesSection section, string question)
    {
        IsSecurityPrompt = true;
        Sections = [section];
        Question = question;
    }

    /// <summary>
    /// The question about the switches a project file gives its compiler (<see cref="IProjectToolchain.SwitchesToAgree"/>), which can
    /// also decide where files are written. Each line is shown whole, since the end of one can undo its start, under how many
    /// switches they hold and the project's name, quoted, on a line of its own, as <see cref="CodeTrust"/>'s question has it.
    /// </summary>
    internal static ProgramPlacesViewModel ForSwitches(string project, IReadOnlyList<string> switches, ILocalizationService localization) =>
        new(new(string.Format(localization.GetString("Str.Dialog.BuildSwitches.Heading"),
                CodeTrust.Shown(project, CodeTrust.MostOfAName), switches.Sum(SwitchesIn)),
            [.. switches.Select(CodeTrust.Whole)]),
            localization.GetString("Str.Dialog.BuildSwitches.Question"));

    /// <summary>The question about the files on another computer that a build would open
    /// (<see cref="IProjectToolchain.ReadsElsewhere"/>), each by where it leads, a link followed (#7806).</summary>
    internal static ProgramPlacesViewModel ForReads(string project, IReadOnlyList<string> files, ILocalizationService localization) =>
        new(new(string.Format(localization.GetString("Str.Dialog.BuildReads.Heading"), CodeTrust.Shown(project)), Lines(files)),
            localization.GetString("Str.Dialog.BuildReads.Question"));

    // What a line gives the compiler, after its key: each part between spaces or tabs, except inside quotes. A line is shown because
    // it gives something, so it counts as one at least.
    private static int SwitchesIn(string line)
    {
        var (count, quoted, inside) = (0, false, false);
        foreach (var c in line.AsSpan(line.IndexOf('=') + 1))
        {
            if (c == '"')
                quoted = !quoted;
            var gap = !quoted && c is ' ' or '\t';
            if (!gap && !inside)
                count++;
            inside = !gap;
        }
        return Math.Max(count, 1);
    }

    // Each path on a line of its own, with nothing in it that could start another or read as HexIDE's own words.
    private static IReadOnlyList<string> Lines(IEnumerable<string> paths) => [.. paths.Select(path => CodeTrust.Shown(path, most: 1024))];

    public string Title => Distribution.DisplayName;
    public bool CanResize => false;
    public bool IsSecurityPrompt { get; }
    public IReadOnlyList<ProgramPlacesSection> Sections { get; }
    public string Question { get; }
    public event Action<bool>? CloseRequested;

    [RelayCommand] private void Yes() => CloseRequested?.Invoke(true);

    [RelayCommand] private void No() => CloseRequested?.Invoke(false);
}

/// <summary>One list in the question: what it is a list of, and the full paths.</summary>
internal sealed record ProgramPlacesSection(string Heading, IReadOnlyList<string> Paths);
