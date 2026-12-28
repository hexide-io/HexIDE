namespace HexIDE.Projects;

/// <summary>
/// What each Make did, for automation that starts one from the menu (#2671). The menu's command discards Make's task,
/// and a Make that fails ends at a message box it waits on, so a caller can neither await it nor see its result once
/// it is over. Make reports here instead: where it has got to, and then the program it wrote or why it wrote none,
/// before any box that says so opens.
/// </summary>
public static class MakeOutcomes
{
    /// <summary>Where a Make has got to. <see cref="Asking"/> is the Yes/No box that asks before replacing the program
    /// or its archive (#2718, #4505); a Yes continues the build. <see cref="AskingTrust"/> is the security prompt before a
    /// build that may run code from outside this computer (#7715), and <see cref="AskingFolder"/> the one before using a program
    /// folder on another computer (#5930). <see cref="AskingPlaces"/> is the one before making a program outside its project's
    /// folder, <see cref="AskingSwitches"/> the one before passing on compiler switches from the project file, and <see cref="AskingReads"/>
    /// the one before a build that opens files on another computer (#7806). A person answers all five.</summary>
    public enum Stage { Started, AtPicker, Writing, Asking, AskingTrust, AskingFolder, AskingPlaces, AskingSwitches, AskingReads, Finished }

    /// <summary>What a Make ended with: the program and project it wrote, or <see cref="WhyNot"/>.</summary>
    /// <param name="Replaced">A file was already at <see cref="ProgramPath"/> and Make wrote over it.</param>
    /// <param name="BoxOpen">A message box saying why is open, and Make waits on it.</param>
    public sealed record Outcome(string? ProgramPath, long ProgramSize, string? ProjectPath, long ProjectSize,
        bool Replaced, string? WhyNot, bool BoxOpen)
    {
        internal bool InPlace { get; init; }
    }

    /// <summary>One Make, from its start to its outcome. The first outcome reported is the one that stands.</summary>
    public sealed class Make
    {
        private readonly TaskCompletionSource<Outcome> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int stage;
        private long stageSince = Environment.TickCount64;
        private string? replacing;
        private IReadOnlyList<HexIDE.IDE.UntrustedFile>? askedAbout;
        private string? askedFolder;
        private IReadOnlyList<string>? askedPlaces;
        private IReadOnlyList<string>? askedSwitches;
        private IReadOnlyList<string>? askedReads;

        internal Make(int number) => Number = number;

        /// <summary>Counts every Make this process has started, from 1.</summary>
        public int Number { get; }

        public Stage Current => (Stage)Volatile.Read(ref stage);

        /// <summary>How long Make has been at <see cref="Current"/>.</summary>
        public TimeSpan InStage => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref stageSince));

        public Task<Outcome> Ended => ended.Task;

        /// <summary>The file Make asks whether to replace, once it has asked.</summary>
        public string? Replacing => Volatile.Read(ref replacing);

        /// <summary>The files the security prompt before the build lists, once it has asked.</summary>
        internal IReadOnlyList<HexIDE.IDE.UntrustedFile>? AskedAbout => Volatile.Read(ref askedAbout);

        /// <summary>The folder on another computer that the security prompt names, once it has asked.</summary>
        internal string? AskedFolder => Volatile.Read(ref askedFolder);

        /// <summary>The files the question about writing outside a project's folder names, once it has asked.</summary>
        internal IReadOnlyList<string>? AskedPlaces => Volatile.Read(ref askedPlaces);

        /// <summary>The compiler switches the question before the build shows, once it has asked.</summary>
        internal IReadOnlyList<string>? AskedSwitches => Volatile.Read(ref askedSwitches);

        /// <summary>The files on another computer that the question before the build lists, once it has asked.</summary>
        internal IReadOnlyList<string>? AskedReads => Volatile.Read(ref askedReads);

        internal void Reached(Stage next)
        {
            Interlocked.Exchange(ref stageSince, Environment.TickCount64);
            Volatile.Write(ref stage, (int)next);
        }

        internal void Asking(string path)
        {
            Volatile.Write(ref replacing, path);
            Reached(Stage.Asking);
        }

        /// <summary>Make is about to ask whether to build <paramref name="files"/>, and waits on the answer.</summary>
        internal void AskingTrust(IReadOnlyList<HexIDE.IDE.UntrustedFile> files)
        {
            Volatile.Write(ref askedAbout, files);
            Reached(Stage.AskingTrust);
        }

        /// <summary>Make is about to ask whether to use <paramref name="folder"/>, on another computer, and waits on the answer.</summary>
        internal void AskingFolder(string folder)
        {
            Volatile.Write(ref askedFolder, folder);
            Reached(Stage.AskingFolder);
        }

        /// <summary>Make is about to ask whether to write <paramref name="files"/>, some of them outside their project's folder,
        /// and waits on the answer.</summary>
        internal void AskingPlaces(IReadOnlyList<string> files)
        {
            Volatile.Write(ref askedPlaces, files);
            Reached(Stage.AskingPlaces);
        }

        /// <summary>Make is about to ask whether to build with <paramref name="switches"/>, and waits on the answer.</summary>
        internal void AskingSwitches(IReadOnlyList<string> switches)
        {
            Volatile.Write(ref askedSwitches, switches);
            Reached(Stage.AskingSwitches);
        }

        /// <summary>Make is about to ask whether the build may open <paramref name="files"/>, on another computer, and waits on the
        /// answer.</summary>
        internal void AskingReads(IReadOnlyList<string> files)
        {
            Volatile.Write(ref askedReads, files);
            Reached(Stage.AskingReads);
        }

        internal void Made(string programPath, string projectPath, bool replaced, bool inPlace = false)
        {
            Reached(Stage.Finished);
            ended.TrySetResult(new Outcome(programPath, Length(programPath), projectPath, Length(projectPath), replaced,
                null, false) { InPlace = inPlace });
        }

        internal void NotMade(string why, bool boxOpen)
        {
            Reached(Stage.Finished);
            ended.TrySetResult(new Outcome(null, 0, null, 0, false, why, boxOpen));
        }

        // Read through the file, so a link reports its target's size: FileInfo.Length gives the link's own (#7550).
        private static long Length(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return stream.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    private static Make? latest;
    private static int started;

    /// <summary>The Make started last, or null when none has been.</summary>
    public static Make? Latest => Volatile.Read(ref latest);

    /// <summary>How many Makes have started; a caller reads it before acting, and a Make numbered past it is the
    /// one its action started.</summary>
    public static int Started => Volatile.Read(ref started);

    internal static Make Begin()
    {
        var make = new Make(Interlocked.Increment(ref started));
        Volatile.Write(ref latest, make);
        return make;
    }
}
