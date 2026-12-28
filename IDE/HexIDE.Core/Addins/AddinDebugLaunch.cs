using System.Text.Json;

namespace HexIDE.Addins;

/// <summary>
/// A way to run a project that an add-in contributes: a launch configuration for the External Debug Session, made
/// for the project when the user asks for a run, and never when a project opens.
/// </summary>
/// <remarks>
/// <para>
/// <b>The user chooses what F5 runs.</b> The first F5 in a project the IDE's interpreter runs, and that a launch says
/// it runs too, asks which to use. F5 also asks for a project only add-ins can run when two or more launches claim it
/// (#6238). An existing choice or an applicable profile runner answers for the project. F5 keeps the user's answer
/// for that user and project. Cancelling it starts nothing and keeps nothing. Run &gt; F5 Runs changes the choice later,
/// and Run &gt; Start Once With runs a launch once without touching F5.
/// </para>
/// <para>
/// <b>The breakpoints are the IDE's.</b> The session is given the gutter marks saved for the project, with their
/// conditions refused as an external session refuses them, so the configuration carries none.
/// </para>
/// </remarks>
/// <param name="Title">What the Run menu's F5 Runs and Start Once With call it, such as <c>"RDCore"</c>.</param>
public sealed record AddinDebugLaunch(string Title)
{
    /// <summary>
    /// Whether this launch can run the project. Every project, unless the add-in says otherwise.
    /// </summary>
    /// <remarks>
    /// The answer must depend only on the <see cref="AddinProjectInfo"/> it is given. The Run menu asks each time it opens
    /// and a run asks as it starts, but F5 keeps its answer for a project the user chose this launch for, and asks again
    /// only when something in the <see cref="AddinProjectInfo"/> changes.
    /// </remarks>
    public Func<AddinProjectInfo, bool> Claims { get; init; } = _ => true;

    /// <summary>
    /// The launch arguments that make the program stop where its code begins, a JSON object, as in <c>{ "stopOnEntry": true }</c>
    /// (#8927). Null when the debugger can't do that. F8 starts the program with them: each is set in the configuration's
    /// <see cref="AddinLaunchConfiguration.Launch"/>, in place of one with the same name.
    /// </summary>
    /// <remarks>
    /// DAP has no name of its own for this, so only whoever brings the debugger can tell. It's part of the registration, as HexIDE
    /// has to know at any time whether F8 can start the project. The element is copied when the launch is registered.
    /// </remarks>
    public JsonElement? StopAtStartArguments { get; init; }

    /// <summary>
    /// The configuration for one run of the project, made when the run starts. The token is cancelled when the user
    /// ends the session before it has started. One that throws ends the run with its message.
    /// </summary>
    public required Func<AddinProjectInfo, CancellationToken, Task<AddinLaunchConfiguration>> CreateConfigurationAsync { get; init; }
}

/// <summary>
/// What starts a debug adapter and launches the program under it: the fields of a launch configuration file, as
/// <c>docs/debug-launch.md</c> describes them, without its breakpoints.
/// </summary>
/// <remarks>
/// Paths are taken as they are, not against a file's folder as a configuration file's are: <see cref="Executable"/>
/// and <see cref="WorkingDirectory"/> are fully qualified, or the run is refused.
/// </remarks>
public sealed record AddinLaunchConfiguration
{
    /// <summary>The debug adapter's executable, fully qualified.</summary>
    public required string Executable { get; init; }

    /// <summary>Its arguments, each passed as it is.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Its working directory, fully qualified; the executable's folder when null.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Variables set for it, or removed when null, on top of the IDE's own environment.</summary>
    public IReadOnlyDictionary<string, string?> Environment { get; init; } = new Dictionary<string, string?>();

    /// <summary>The adapter's id, sent in <c>initialize</c> and shown as the session's name.</summary>
    public required string AdapterId { get; init; }

    /// <summary>The <c>launch</c> request's arguments, a JSON object passed to the adapter as it is.</summary>
    public required JsonElement Launch { get; init; }

    /// <summary>
    /// Whether the adapter applies the saved sources when the program resumes, false by default (#7478, #7616). While a
    /// session that says so is stopped, an edit lands without the reset prompt. Before each resume, HexIDE saves the
    /// modules edited since the stop, as Save does, after asking whether any whose code came from outside this computer
    /// may run. A save that can't complete, or a No, leaves the program stopped.
    /// </summary>
    public bool AppliesSavedEditsOnResume { get; init; }

    /// <summary>
    /// Which of the adapter's exception filters go with the Error Trapping choices in HexIDE's Options (#8925), or null for the
    /// adapter's own defaults, whatever the choice.
    /// </summary>
    public AddinExceptionFilters? ExceptionFilters { get; init; }
}
