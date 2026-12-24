using System.Globalization;
using HexIDE.Projects;

namespace HexIDE.Desktop.Server;

/// <summary>
/// What a Make started from the menu ended with, for <c>invoke_menu_item</c>'s reply (#2671). The menu command returns as
/// soon as Make starts, so the reply used to say only "Invoked" whether a program was made or not.
/// </summary>
internal static class MakeReply
{
    /// <summary>How long a Make is given to finish. Most of it is copying the standalone runner, a single file of
    /// .NET and the runtime's assemblies.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>How long Make may sit at its save dialog, or its question, before the reply says it waits there. An answer
    /// armed with answer_next_file_dialog is given at once, so only a dialog nothing answered stays open this long, and
    /// the question's box is open by then.</summary>
    internal static readonly TimeSpan PickerGrace = TimeSpan.FromSeconds(1);

    internal const string AtPicker =
        "Make is waiting at its save dialog, which no answer was armed for. The dialog is the operating system's, which no "
        + "tool reaches, so it stays open until someone answers it. To make a program from automation, call "
        + "answer_next_file_dialog with the program's path, then Make.";

    /// <summary>The reply while Make asks whether to replace <paramref name="archivePath"/> (#2718). It used to wait out
    /// <see cref="Limit"/> and say Make was still writing.</summary>
    internal static string Asking(string archivePath) =>
        $"Make is asking whether to replace {archivePath}, which is already there, and waits on that Yes/No message box: "
        + "answer it with interact. Yes makes the program, writing over it; No makes nothing.";

    /// <summary>
    /// The reply while Make waits on the security prompt before a build that may run code from outside this computer (#7715).
    /// It used to wait until the caller gave up. As <see cref="HexIdeTools.AskingToRunReply"/> does, it describes the prompt
    /// and doesn't say how to answer it.
    /// </summary>
    internal static string AskingTrust(IReadOnlyList<HexIDE.IDE.UntrustedFile> files) =>
        "No program has been made: a security prompt is open, asking the person whether to build code that came from outside this "
        + "computer, since the build may run it (" + string.Join(", ", files.Select(HexIdeTools.NamedWithOrigin))
        + "). Whether to build it is their security decision. Make goes on by itself if they allow it, after this reply; if "
        + "they decline, nothing is built, and the next Make asks again.";

    /// <summary>
    /// The reply while Make waits on the security prompt before it uses a program folder on another computer (#5930, #7715).
    /// Make asks it before the build, and again after one whose folder has come to lead elsewhere, so this doesn't say whether
    /// a program was made. It doesn't say how to answer either.
    /// </summary>
    internal static string AskingFolder(string folder) =>
        $"Make hasn't finished: a security prompt is open, asking the person whether to use the program's folder, {folder}, which "
        + "may be on another computer. Whether to use it is their security decision. Make goes on by itself if they allow it, "
        + "after this reply; if they decline, it stops there, and the next Make asks again.";

    /// <summary>
    /// The reply while Make waits on the security prompt before it writes <paramref name="files"/>, some of them outside their
    /// project's folder. It doesn't say how to answer either.
    /// </summary>
    internal static string AskingPlaces(IReadOnlyList<string> files) =>
        "Make hasn't finished: a security prompt is open, asking the person whether to write where the project file says, outside "
        + "the project's folder (" + string.Join(", ", files) + "). Whether to is their security decision. Make goes on by itself if "
        + "they allow it, after this reply; if they decline, nothing is written, and the next Make asks again.";

    /// <summary>
    /// The reply while Make waits on the security prompt before it passes the project file's own switches to the compiler. It
    /// doesn't say how to answer either.
    /// </summary>
    internal static string AskingSwitches(IReadOnlyList<string> switches) =>
        "No program has been made: a security prompt is open, asking the person whether to build with the compiler switches in the "
        + "project file (" + string.Join(", ", switches.Select(line => HexIDE.IDE.CodeTrust.Shown(line, most: 200)))
        + "), since a switch can make the build write a file anywhere. Whether to is their security decision. Make goes on by itself "
        + "if they allow it, after this reply; if they decline, nothing is built, and the next Make asks again.";

    /// <summary>
    /// The reply while Make waits on the security prompt before a build that opens <paramref name="files"/> on another computer
    /// (#7806). It doesn't say how to answer either.
    /// </summary>
    internal static string AskingReads(IReadOnlyList<string> files) =>
        "No program has been made: a security prompt is open, asking the person whether the build may open files on another computer ("
        + string.Join(", ", files.Take(MostReads).Select(file => HexIDE.IDE.CodeTrust.Shown(file, most: 200)))
        + (files.Count > MostReads ? $", and {files.Count - MostReads} more" : "")
        + "), which offers that computer their sign-in. Whether to is their security decision. Make goes on by itself if they allow it, "
        + "after this reply; if they decline, nothing is built, and the next Make asks again.";

    // A project can name any number, and a reply is read by a model.
    private const int MostReads = 10;

    public static async Task<string> AwaitAsync(MakeOutcomes.Make make, CancellationToken ct, TimeSpan? limit = null)
    {
        var wait = limit ?? Limit;
        var deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (!make.Ended.IsCompleted)
        {
            if (make.Current == MakeOutcomes.Stage.AtPicker && make.InStage >= PickerGrace)
                return AtPicker;
            if (make.Current == MakeOutcomes.Stage.Asking && make.InStage >= PickerGrace && make.Replacing is { } archive)
                return Asking(archive);
            if (make.Current == MakeOutcomes.Stage.AskingTrust && make.InStage >= PickerGrace && make.AskedAbout is { } files)
                return AskingTrust(files);
            if (make.Current == MakeOutcomes.Stage.AskingFolder && make.InStage >= PickerGrace && make.AskedFolder is { } folder)
                return AskingFolder(folder);
            if (make.Current == MakeOutcomes.Stage.AskingPlaces && make.InStage >= PickerGrace && make.AskedPlaces is { } places)
                return AskingPlaces(places);
            if (make.Current == MakeOutcomes.Stage.AskingSwitches && make.InStage >= PickerGrace && make.AskedSwitches is { } switches)
                return AskingSwitches(switches);
            if (make.Current == MakeOutcomes.Stage.AskingReads && make.InStage >= PickerGrace && make.AskedReads is { } reads)
                return AskingReads(reads);
            if (Environment.TickCount64 >= deadline)
                return $"Make hasn't finished after {wait.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s, and "
                       + (make.Current == MakeOutcomes.Stage.Writing
                           ? "is still writing the program."
                           : "is still checking the project.")
                       + " A message box it opens appears in dump_visual_tree.";
            await Task.WhenAny(make.Ended, Task.Delay(100, ct));
        }
        return Describe(await make.Ended);
    }

    /// <summary>
    /// What a Make that was <paramref name="asking"/> did once an action answered its question (#2718): its ending, as
    /// <see cref="AwaitAsync"/> gives it. Null when there was no question, or it is still open, as after an action that
    /// did not answer it. Otherwise a caller who answered the box was never told whether a program was made.
    /// </summary>
    internal static async Task<string?> AfterAnswerAsync(MakeOutcomes.Make? asking, CancellationToken ct, TimeSpan? limit = null)
    {
        if (asking is null)
            return null;
        // The answer reaches Make on a later turn of the UI thread, so it is given a moment to move on.
        var deadline = Environment.TickCount64 + (long)PickerGrace.TotalMilliseconds;
        while (StillAsking(asking) && Environment.TickCount64 < deadline)
            await Task.Delay(50, ct);
        return StillAsking(asking) ? null : await AwaitAsync(asking, ct, limit);

        static bool StillAsking(MakeOutcomes.Make make) =>
            make.Current == MakeOutcomes.Stage.Asking && !make.Ended.IsCompleted;
    }

    internal static string Describe(MakeOutcomes.Outcome outcome)
    {
        if (outcome.WhyNot is { } why)
            return $"No program was made: {why}."
                   + (outcome.BoxOpen ? " A message box saying so is open, and Make waits on it: answer it with interact." : "");

        var made = $"Made {outcome.ProgramPath} ({Bytes(outcome.ProgramSize)})"
                   + (outcome.Replaced ? ", writing over the file that was there" : "");
        if (outcome.InPlace)
            return made + $". The toolchain built in place from {outcome.ProjectPath} ({Bytes(outcome.ProjectSize)}).";

        // What the two files are, which a first-contact caller couldn't tell from their names.
        return made + $". It is the standalone runner, which carries .NET, and it runs the project zipped beside it in "
                    + $"{outcome.ProjectPath} ({Bytes(outcome.ProjectSize)}).";
    }

    private static string Bytes(long n) => n.ToString("N0", CultureInfo.InvariantCulture) + " bytes";
}
