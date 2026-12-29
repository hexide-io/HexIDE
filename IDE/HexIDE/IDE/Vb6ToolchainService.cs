using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;
using Serilog;
using HexIDE.Debugging;

namespace HexIDE.IDE;

/// <summary>
/// Make with VB6 and Run > Start with VB6 as a user meets them (#3411 slice 2.8, #5621): the dialogs, the trust prompts, the
/// compiler's diagnostics in the editor, the last-run record, and starting what was made.
/// </summary>
/// <remarks>
/// <para>
/// The build is the project type's first toolchain that can start what it made and is installed here (#6812): for VB6's
/// type, the Basic provider's VB6 compiler, which finds <c>VB6.EXE</c>, builds and reads its log. With none, neither command
/// is offered. Nothing here names a provider or a toolchain: Make With and Start Once With replace both commands later.
/// </para>
/// <para>
/// <b>Code from outside this computer is asked about before a build that may run it.</b> Run with VB6 always asks, since it
/// starts the program. Make with VB6 asks when the toolchain's build may run the project's code
/// (<see cref="ProjectToolchains.RunsCode"/>), as VB6's compiler declares it may.
/// </para>
/// <para>
/// <b>A build is of what the IDE shows</b> (#749). With something unsaved, the toolchain is given a copy of the project file
/// holding it (<see cref="IVb6BuildSources"/>), written only once every question before the build has been answered. Nothing
/// else here is ever the copy's: the program, the record of the last run and what a Make reports are the project's own.
/// </para>
/// </remarks>
public class Vb6ToolchainService : IVb6ToolchainService
{
    private readonly ILspClient lspClient;
    private readonly IEventBus eventBus;
    private readonly IWindowManager windowManager;
    private readonly ILocalizationService _localization;
    private readonly CodeTrust trust;
    private readonly ProjectRunRecords runRecords;
    private readonly ProjectMakers makers;
    private readonly ProjectToolchains toolchains;
    private readonly NetworkOutputConsent networkOutput;
    private readonly ProgramPlaces places;
    private readonly BuildGuard builds;
    private readonly IVb6BuildSources sources;

    // More than anyone could read before answering, so it's refused rather than cut: what was cut could be what matters.
    private const int MostSwitchText = 4096;

    /// <summary>Whether a build of any kind holds the IDE's <see cref="BuildGuard"/>, a packaged Make's included (#7549).</summary>
    public bool IsBuilding => builds.IsHeld;

    public event Action? IsBuildingChanged
    {
        add => builds.Changed += value;
        remove => builds.Changed -= value;
    }

    public Vb6ToolchainService(ILspClient lspClient, IEventBus eventBus, IWindowManager windowManager, ILocalizationService localization,
        CodeTrust trust, ProjectRunRecords runRecords, ContributedProjects contributed, NetworkOutputConsent networkOutput,
        BuildGuard builds, IProjectManager projects, IVb6BuildSources sources)
    {
        places = new ProgramPlaces(networkOutput, windowManager, localization, projects);
        this.sources = sources;
        this.builds = builds;
        this.trust = trust;
        this.networkOutput = networkOutput;
        this.runRecords = runRecords;
        this.lspClient = lspClient;
        this.eventBus = eventBus;
        this.windowManager = windowManager;
        _localization = localization;
        makers = contributed.Makers;
        toolchains = contributed.Toolchains;
    }

    /// <summary>Whether a file exists; for tests, which record every path asked about (#5930).</summary>
    internal Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>Opens a made program to hash it; for tests, which record every path touched (#5930).</summary>
    internal Func<string, Stream> OpenRead { get; init; } = File.OpenRead;

    public bool IsAvailableFor(ProjectDefinition? project) => toolchains.StartingToolchainFor(project) is not null;

    public Task<bool> MakeWithVb6Async(ProjectDefinition project) =>
        WithBuildGuardAsync(async () => (await BuildAsync(project, forRun: false)).Built is not null, () => RefuseMake(project));

    public Task<bool> MakeInPlaceAsync(ProjectDefinition project, IProjectToolchain toolchain) =>
        WithBuildGuardAsync(async () => (await BuildAsync(project, forRun: false, toolchain)).Built is not null,
            () => RefuseMake(project));

    private Task<T> WithBuildGuardAsync<T>(Func<Task<T>> build, Func<T> busy) =>
        builds.RunAsync(build, () =>
        {
            eventBus.Publish(new StatusMessageEvent(_localization.GetString("Str.StatusBar.BuildInProgress")));
            return busy();
        });

    private static List<string> Leading(string projectFile, IReadOnlyList<string> files) =>
        [.. files.Select(file => NetworkOutputConsent.Leads(projectFile, file)).Distinct(HexIDE.IO.HostFilePath.Comparer)];

    // A message box doesn't scroll, so only the first few are named, each on a line that nothing in it can end.
    private static string Listed(IReadOnlyList<string> files, string before, string between)
    {
        const int most = 10;
        var lines = files.Take(most).Select(file => before + CodeTrust.Shown(file, most: 300)).ToList();
        if (files.Count > most)
            lines.Add(before + "…");
        return string.Join(between, lines);
    }

    // A Make refused while another build runs says why, as File > Make's packaged route does (#7549), so automation that
    // started it from the menu isn't left with no outcome (#7550).
    private static bool RefuseMake(ProjectDefinition project)
    {
        MakeOutcomes.Begin().NotMade($"another build is running, so {project.Name} wasn't made and nothing was written", false);
        return false;
    }

    /// <summary>
    /// What was at the program's path just before VB6 started. Run with VB6 starts the program only if the build changed it,
    /// so a file left there earlier, or planted, is never started on the strength of a build that didn't write it (#6666).
    /// </summary>
    private sealed record ProgramBefore(bool Existed, string? Hash);

    /// <summary>
    /// A build that succeeded: the program's path, what was there before it, and the project file it was built from, read
    /// when the build began. The project can be saved under another name while it builds; its record stays with the file that
    /// was built (#7549).
    /// </summary>
    private sealed record Built(string Program, ProgramBefore Before, IProjectToolchain Toolchain, string ProjectFile);

    private async Task<(Built? Built, bool Unavailable)> BuildAsync(ProjectDefinition project, bool forRun, IProjectToolchain? selected = null)
    {
        // The menu command can return at the first await, when automation looks for the Make it started (#7550).
        var make = forRun ? null : MakeOutcomes.Begin();
        try
        {
            return await BuildCoreAsync(project, forRun, selected, make);
        }
        catch (Exception) when (make is { Ended.IsCompleted: false })
        {
            make.NotMade("the build threw an exception while preparing or reporting the result", false);
            throw;
        }
    }

    private async Task<(Built? Built, bool Unavailable)> BuildCoreAsync(ProjectDefinition project, bool forRun,
        IProjectToolchain? selected, MakeOutcomes.Make? make)
    {
        // Found once, so the toolchain whose declaration decides the trust question below is the one that builds.
        if (makers.For(project) is not { } maker
            || (selected ?? toolchains.StartingToolchainFor(project)) is not { } toolchain)
        {
            make?.NotMade("no toolchain could be used to build this project", true);
            await windowManager.MessageBox(
                _localization.GetString("Str.Vb6Toolchain.Vb6NotFound"),
                _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Error);
            return default;
        }

        if (selected is not null && ProjectToolchains.BuildsPackagedCopy(toolchain))
            throw new ArgumentException("The selected toolchain cannot build the project in place.", nameof(selected));

        if (project.AbsolutePath is not { } projectFile)
        {
            make?.NotMade("the project has not been saved", true);
            await windowManager.MessageBox(
                _localization.GetString("Str.Vb6Toolchain.ProjectNotSaved"),
                _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return default;
        }

        // What the build would open on another computer, whatever HexIDE opened (#7806). Code there is refused before anything is
        // asked, as the load refused it. The rest is asked about below.
        ToolchainReads reads;
        try
        {
            reads = toolchain.ReadsElsewhere(projectFile);
        }
        catch (Exception ex)
        {
            await ReportThrownAsync(ex, project, make);
            return default;
        }
        if (reads.Refused.Count > 0)
        {
            Log.Warning("Not building {Project}: {Count} of the files it compiles aren't on this computer", project.Name, reads.Refused.Count);
            make?.NotMade("the project file names code on another computer, a device or a file stream, which HexIDE doesn't open, so "
                + $"nothing was built ({Listed(reads.Refused, "", ", ")})", true);
            await windowManager.MessageBox(
                string.Format(_localization.GetString("Str.Dialog.BuildReads.Refused"), CodeTrust.Shown(project.Name),
                    Listed(reads.Refused, "  • ", "\n")),
                _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return default;
        }

        // A build that may run the project's code asks about code from outside this computer first, and a No builds nothing
        // (#6812). Run with VB6 asked before it came here, whatever the toolchain declares, since it starts the program; a Yes
        // there is remembered, so this asks again only about a file that arrived since.
        if (ProjectToolchains.RunsCode(toolchain) && trust.Unapproved(project) is { Count: > 0 } files)
        {
            // The question isn't asked over one already open, so nobody declined this build.
            if (trust.Asking is not null)
            {
                make?.NotMade(CodeTrust.AlreadyAsking, false);
                return default;
            }
            make?.AskingTrust(files);
            if (!await trust.AskAsync(project.Name, files, forRun ? CodeUse.Run : CodeUse.Build))
            {
                make?.NotMade("permission to build code from outside this computer was declined", false);
                return default;
            }
            make?.Reached(MakeOutcomes.Stage.Started);
        }

        // The project file can also hand the compiler switches of its own, and one can name a file to write, whatever the project
        // calls its program. So any the toolchain can't vouch for are shown and agreed to, before every build: a Yes isn't kept.
        IReadOnlyList<string> switches;
        try
        {
            switches = toolchain.SwitchesToAgree(projectFile);
        }
        catch (Exception ex)
        {
            await ReportThrownAsync(ex, project, make);
            return default;
        }
        if (switches.Count > 0)
        {
            if (switches.Sum(line => CodeTrust.Whole(line).Length) > MostSwitchText)
            {
                make?.NotMade("the project file gives the compiler more switches than the question about them can show", true);
                await windowManager.MessageBox(
                    string.Format(_localization.GetString("Str.Dialog.BuildSwitches.TooLong"), CodeTrust.Shown(project.Name),
                        CodeTrust.Shown(projectFile, most: 1024)),
                    _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
                return default;
            }
            make?.AskingSwitches(switches);
            if (!await windowManager.ShowDialog(ProgramPlacesViewModel.ForSwitches(project.Name, switches, _localization)))
            {
                make?.NotMade("permission to build with the project file's compiler switches was declined", false);
                return default;
            }
            make?.Reached(MakeOutcomes.Stage.Started);
        }

        // Each file on another computer that the build opens is asked about once for the project, in one question, and a Yes is kept
        // (#7806). Nothing has touched any of them.
        var elsewhere = Leading(projectFile, reads.ToAgree);
        var unagreed = elsewhere.Where(file => !networkOutput.AllowsRead(projectFile, file)).ToList();
        if (unagreed.Count > 0)
        {
            make?.AskingReads(unagreed);
            if (!await windowManager.ShowDialog(ProgramPlacesViewModel.ForReads(project.Name, unagreed, _localization)))
            {
                make?.NotMade("permission to open files on another computer for the build was declined", false);
                return default;
            }
            make?.Reached(MakeOutcomes.Stage.Started);
            foreach (var file in unagreed)
                networkOutput.GrantRead(projectFile, file);
        }

        // The program's name comes from the project. VB6 writes it where a path there points when it builds in place, and
        // the build would move it there, and Start with VB6 would start it there, so one that isn't a plain file name is
        // refused before VB6 starts (#5622).
        string exePath;
        try
        {
            if (maker.RefusedProgramName(project) is { } refused)
            {
                make?.NotMade($"{refused.Field} is '{refused.Value}', which is not a file name and could put the program outside its folder",
                    true);
                await windowManager.MessageBox(
                    string.Format(_localization.GetString("Str.Naming.Msg.NotAFileName"), project.Name, refused.Field, refused.Value),
                    _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
                return default;
            }
            exePath = maker.ProgramPath(project);
        }
        catch (Exception ex)
        {
            await ReportThrownAsync(ex, project, make);
            return default;
        }

        // A Path32 can name a folder on another computer, and a download can carry the project, so writing there, or
        // starting the program from there, is asked about before anything touches it (#5930). Run asks once, for both.
        if (!await networkOutput.MayUseAsync(windowManager, _localization, project, exePath,
                forRun ? NetworkOutputUse.Run : NetworkOutputUse.Make, make))
        {
            make?.NotMade("permission to make the program in the output folder was declined", false);
            return default;
        }

        // No save dialog showed the path, so a program made outside the project's folder and its group's is asked about, with
        // the replacing of what's there in the same question. The Yes is kept for that folder.
        var place = places.Judge(projectFile, exePath);
        var exists = FileExists(exePath);
        var replaces = exists && !(forRun && IsLastRunExe(projectFile, exePath, toolchain));
        var landsIn = Path.GetDirectoryName(place.Lands) ?? place.Lands;
        if (place.Place == ProgramPlace.Outside && !networkOutput.AllowsOutside(projectFile, landsIn))
        {
            if (!await places.AskAsync([place.Lands], replaces ? [place.Lands] : [], security: true, make))
            {
                make?.NotMade("permission to make the program outside the project's folder was declined", false);
                return default;
            }
            networkOutput.GrantOutside(projectFile, landsIn);
        }
        else if (replaces)
        {
            // Away from the project's folder the question gives the whole path, and only a person answers it.
            var away = place.Place != ProgramPlace.Inside;
            if (away)
                make?.AskingPlaces([exePath]);
            else
                make?.Asking(exePath);
            if (await windowManager.MessageBox(
                    string.Format(_localization.GetString("Str.FilePicker.ReplaceExisting"),
                        away ? CodeTrust.Shown(exePath, most: 1024) : Path.GetFileName(exePath)),
                    buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                    layout: MessageBoxLayout.SecondButtonDefault | (away ? MessageBoxLayout.SecurityPrompt : 0)) != MessageBoxResult.Yes)
            {
                make?.NotMade($"replacing {exePath} was declined", false);
                return default;
            }
            // Answered: Make no longer waits on the question, so automation doesn't report one that has closed (#7550).
            make?.Reached(MakeOutcomes.Stage.Started);
        }

        // Open editors' text goes into the model, so what's unsaved can be told apart from what's saved.
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        await Task.Delay(150);

        // The project's own file, or a copy beside it holding what isn't saved (#749). Written only here, after the trust
        // question, the program's name and folder, and the replace question. Null when something refused the build, which has
        // said why.
        Vb6BuildSource? source;
        try
        {
            // Those questions were about the project as it was when each was asked. A copy is rendered from the project as it
            // is now: VB6 building in place writes where the copy says, and builds the code it lists. So one whose program
            // would go elsewhere, or that holds code from outside this computer nobody was asked about, isn't built. Run asks
            // about that code whatever the toolchain declares, so this does too. A copy is written with nothing awaited from
            // here.
            if (project.AbsolutePath != projectFile
                || !HexIDE.IO.HostFilePath.Comparer.Equals(maker.ProgramPath(project), exePath)
                || (forRun || ProjectToolchains.RunsCode(toolchain)) && trust.Unapproved(project).Count > 0)
                throw new InvalidOperationException(
                    $"{project.Name} changed while its build was being prepared, so nothing was built. Build it again.");
            source = await sources.PrepareVb6BuildAsync(project, exePath, unsaved => BuildSavedFilesAsync(project, unsaved),
                (whyNot, boxOpen) => make?.NotMade(whyNot, boxOpen));
        }
        catch (Exception ex)
        {
            await ReportThrownAsync(ex, project, make);
            return default;
        }
        if (source is null)
            return default;

        string? recovery = null;
        ProgramBefore before;
        bool changed;
        ToolchainResult? outcome;
        try
        {
            try
            {
                if (forRun && selected is not null && toolchain.Availability != ToolchainAvailability.Installed)
                    return (null, true);
                // The switches agreed to were read from the project's own file, and a copy holds the project as it's open here. They
                // differ when that file changed after it was opened. The toolchain refuses such a copy too, but in words that
                // blame whoever is building.
                if (source.IsCopy && !SwitchesOfCopy(toolchain, project, source.ProjectFile).SequenceEqual(switches))
                    throw new InvalidOperationException(
                        $"{project.Name}'s project file has changed since it was opened, and gives VB6 other compiler or linker switches than "
                        + "the project does here, so nothing was built. Open the project again, or save it, and build it again.");
                // The same for the files it opens elsewhere, which work not yet saved can add to.
                if (source.IsCopy && toolchain.ReadsElsewhere(source.ProjectFile) is var copied
                    && (copied.Refused.Count > 0 || copied.ToAgree.Except(reads.ToAgree, HexIDE.IO.HostFilePath.Comparer).Any()))
                    throw new InvalidOperationException(
                        $"{project.Name}'s unsaved work names files on another computer that its saved files don't, so nothing was built. "
                        + "Save the project and build it again.");
                make?.Reached(MakeOutcomes.Stage.Writing);
                var request = new ToolchainBuildRequest(project, source.ProjectFile, exePath, null, path => recovery = path)
                {
                    AgreedSwitches = switches,
                    AgreedReads = reads.ToAgree,
                    CopiedMembers = source.CopiedMembers,
                };

                // Read last, after the copy is written and just before VB6 starts, so nothing the IDE does first can put a
                // file there unseen. Judged again before it's read, too: the folder can have become a link since the
                // question, or a file come that nobody agreed to replace. Nothing goes between this and the build.
                var moved = places.Judge(projectFile, exePath) != place;
                // A link on the way to a file it opens elsewhere can have been pointed at another one since the question too.
                if (!Leading(projectFile, reads.ToAgree).SequenceEqual(elsewhere, HexIDE.IO.HostFilePath.Comparer))
                    throw new InvalidOperationException(
                        $"where some of the files {project.Name} opens on another computer lead has changed since they were agreed to, so "
                        + "nothing was built. Build it again.");
                before = !moved && FileExists(exePath) ? new ProgramBefore(true, HashOf(exePath)) : new ProgramBefore(false, null);
                changed = moved || before.Existed && !exists;
                outcome = changed ? null : await toolchain.BuildAsync(request);
            }
            finally
            {
                // Gone once vb6.exe is, and before any box about the build waits: a timeout has killed it by now (#749).
                source.Dispose();
            }
            if (!source.IsCopy && outcome is not null)
            {
                // The build is over, and nothing that goes wrong here makes it a failed one.
                try { await sources.TakeBuiltProjectFileAsync(project, source); }
                catch (Exception ex) { Log.Warning(ex, "What the build wrote into {Path} couldn't be taken over", projectFile); }
            }
        }
        catch (Exception ex)
        {
            await lspClient.ClearDiagnosticsFromAsync(DiagnosticOwner.Vb6Compiler);
            await ReportThrownAsync(ex, project, make);
            // A build that threw after VB6 began writing in place has kept the program it replaced, so the user is told
            // where, as after a failed build.
            await ReportRecoveryAsync();
            return default;
        }

        if (changed)
        {
            make?.NotMade($"where {exePath} leads, or what is there, changed after it was asked about, so nothing was written", true);
            await windowManager.MessageBox(
                string.Format(_localization.GetString("Str.Dialog.ProgramPlace.Changed"), CodeTrust.Shown(exePath, most: 1024)),
                _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return default;
        }

        // A successful build's outcome is settled before anything that reports on the build can fail, so a later throw
        // can't turn a program that was made into "nothing was made" (#7550).
        if (make is not null && outcome is { Succeeded: true })
            await SettleMadeAsync(make, project, exePath, projectFile, before);

        // The previous build's errors expire here, whatever this one did — including a timeout, which used
        // to return before this point and so was the one path that left them on screen indefinitely.
        //
        // It clears what THIS source published and nothing else. It used to send an empty diagnostic set
        // for every form in the project, which the channel could not tell apart from "this document is
        // clean", so a build deleted whatever a language server had published for those forms and the
        // marks only returned on the next keystroke (#358). Driving it from what the compiler itself
        // published also reaches a form renamed since the last build, which a walk over the project's
        // current forms does not (the other half of #269).
        await lspClient.ClearDiagnosticsFromAsync(DiagnosticOwner.Vb6Compiler);

        if (outcome is null)
        {
            Log.Warning("Vb6ToolchainService: the VB6 build of {Project} ran too long and was stopped", project.Name);
            make?.NotMade("the build ran too long and was stopped", true);
            await windowManager.MessageBox(
                _localization.GetString("Str.Vb6Toolchain.CompilationTimedOut"),
                _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Error);
            await ReportRecoveryAsync();
            return default;
        }

        if (!outcome.Succeeded)
        {
            // The toolchain read its own output into these (#6812): the IDE parses no compiler's text.
            var byUri = outcome.Diagnostics
                .GroupBy(x => x.Uri)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Diagnostic).ToArray());

            foreach (var (uri, diags) in byUri)
                await lspClient.InjectDiagnosticsAsync(uri, diags, DiagnosticOwner.Vb6Compiler);

            var showBuildOutput = byUri.Count == 0;
            make?.NotMade(showBuildOutput
                ? "the toolchain reported a build failure"
                : "the toolchain reported a build failure. See the build diagnostics in the editor", showBuildOutput || recovery is not null);
            // If we couldn't parse any structured errors, surface the raw output, naming the developer's files, not a copy's.
            if (showBuildOutput)
            {
                var output = source.MapOutput(outcome.Output);
                var msg = string.IsNullOrWhiteSpace(output)
                    ? _localization.GetString("Str.Vb6Toolchain.CompilationFailedNoOutput")
                    : string.Format(_localization.GetString("Str.Vb6Toolchain.CompilationFailed"), output);
                await windowManager.MessageBox(msg, _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Error);
            }
        }

        await ReportRecoveryAsync();
        return (outcome.Succeeded ? new Built(exePath, before, toolchain, projectFile) : null, false);

        async Task ReportRecoveryAsync()
        {
            if (recovery is not null)
                await windowManager.MessageBox(
                    string.Format(_localization.GetString("Str.Vb6Toolchain.PreviousOutputKept"), exePath, recovery),
                    _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        }
    }

    // An AutoIncrementVer=1 project with something unsaved builds its saved files once the developer says OK (#749): VB6 writes
    // the new revision back into the project file it builds, and what its own IDE does with unsaved work isn't measured yet.
    private async Task<bool> BuildSavedFilesAsync(ProjectDefinition project, string unsaved) =>
        await windowManager.MessageBox(
            string.Format(_localization.GetString("Str.Vb6Toolchain.AutoIncrementBuildsSaved"), project.Name, unsaved),
            Distribution.DisplayName, MessageBoxButtons.OkCancel, MessageBoxIcon.Warning) == MessageBoxResult.Ok;

    /// <summary>
    /// Says a Make made its program only once it can show it (#7550). A toolchain's success isn't enough: VB6 names the
    /// program by its own rules and can leave the file as it was (#6647, #6654). So the program must be there, and new or
    /// changed, as Run with VB6 requires before it starts one (#6666). Nothing reads the path until its folder has been
    /// checked again, as Run checks it, since the project, or a link on the way, may now send it to another computer (#5930).
    /// </summary>
    private async Task SettleMadeAsync(MakeOutcomes.Make make, ProjectDefinition project, string exePath, string projectFile,
        ProgramBefore before)
    {
        if (!await networkOutput.MayUseAsync(windowManager, _localization, project, exePath, NetworkOutputUse.Make, make))
        {
            make.NotMade($"the build finished, but {Path.GetDirectoryName(exePath)} now leads to another computer and reading it "
                + "there was declined, so what the build wrote wasn't checked", false);
            return;
        }
        if (!FileExists(exePath) || HashOf(exePath) is not { } hash
            || before.Existed && (before.Hash is null || before.Hash == hash))
        {
            make.NotMade($"the toolchain reported success, but it didn't write {exePath} or leave it changed", false);
            return;
        }
        make.Made(exePath, projectFile, before.Existed, inPlace: true);
    }

    private Task<bool> ReportThrownAsync(Exception ex, ProjectDefinition project, MakeOutcomes.Make? make)
    {
        if (make is { Ended.IsCompleted: false })
            make.NotMade("the build threw an exception", true);
        return ReportThrownAsync(ex, project);
    }

    // The project's own file was read before the questions. So where the copy is refused, that file was mended after it was opened,
    // and the refusal is about a line that's no longer in it.
    private static IReadOnlyList<string> SwitchesOfCopy(IProjectToolchain toolchain, ProjectDefinition project, string copy)
    {
        try
        {
            return toolchain.SwitchesToAgree(copy);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException(
                $"{project.Name}'s project file has changed since it was opened, so nothing was built. Save your work, open the project again, "
                + "and build it again.", ex);
        }
    }

    // A maker that throws is a failed build: the IDE says so and stays usable, and nothing is started (#5621).
    private async Task<bool> ReportThrownAsync(Exception ex, ProjectDefinition project)
    {
        Log.Warning(ex, "Vb6ToolchainService: the toolchain for {Type} projects threw while building {Project}",
            project.ContributedBy, project.Name);
        await windowManager.MessageBox(
            string.Format(_localization.GetString("Str.Vb6Toolchain.CompilationFailed"), ex.Message),
            _localization.GetString("Str.Vb6Toolchain.BuildFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Error);
        return false;
    }

    public Task<MakeAndStartOutcome> MakeAndStartAsync(ProjectDefinition project, IProjectToolchain toolchain) =>
        RunAndStartAsync(project, toolchain);

    public Task RunWithVb6Async(ProjectDefinition project) => RunAndStartAsync(project, null);

    private Task<MakeAndStartOutcome> RunAndStartAsync(ProjectDefinition project, IProjectToolchain? selected) =>
        WithBuildGuardAsync(() => BuildAndStartAsync(project, selected), () => MakeAndStartOutcome.Busy);

    private async Task<MakeAndStartOutcome> BuildAndStartAsync(ProjectDefinition project, IProjectToolchain? selected)
    {
        // The project's maker knows whether its build produces a program to start (#6654).
        bool makesNoProgram;
        try
        {
            makesNoProgram = makers.For(project)?.RefusedProgramType(project)?.Reason == MakeRefusalReason.NoProgram;
        }
        catch (Exception ex)
        {
            await ReportThrownAsync(ex, project);
            return MakeAndStartOutcome.Accepted;
        }

        if (makesNoProgram)
        {
            var menuPath = ToolchainMenuHeaders.MakeWithPath(toolchains, project, selected ?? toolchains.StartingToolchainFor(project), _localization);
            await windowManager.MessageBox(
                string.Format(_localization.GetString("Str.Vb6Toolchain.RunNotAProgram"), project.Name, menuPath),
                _localization.GetString("Str.Vb6Toolchain.RunFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return MakeAndStartOutcome.Accepted;
        }

        // VB6 runs the code it makes, so code from outside this computer is asked about first, as F5 asks (#1121). Asked
        // here, before anything of the toolchain's runs.
        if (trust.Unapproved(project) is { Count: > 0 } files && !await trust.AskAsync(project.Name, files))
            return MakeAndStartOutcome.Accepted;
        var (built, unavailable) = await BuildAsync(project, forRun: true, selected);
        if (unavailable)
            return MakeAndStartOutcome.Unavailable;
        if (built is null)
            return MakeAndStartOutcome.Accepted;

        // /make uses Path32 only with ExeName32; otherwise the EXE sits beside the .vbp (#4538). The build just refused a
        // name that would put it elsewhere (#5622).
        string exePath;
        try
        {
            exePath = makers.For(project)?.ProgramPath(project) ?? throw new InvalidOperationException("Its maker has gone.");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Vb6ToolchainService: {Project}'s program couldn't be found after its build", project.Name);
            return MakeAndStartOutcome.Accepted;
        }

        // Asked by the build already. Asked again in case the project changed where its program goes while it built.
        if (!await networkOutput.MayUseAsync(windowManager, _localization, project, exePath, NetworkOutputUse.Run))
            return MakeAndStartOutcome.Accepted;

        if (!FileExists(exePath))
        {
            await windowManager.MessageBox(
                string.Format(_localization.GetString("Str.Vb6Toolchain.ExeNotFound"), exePath),
                _localization.GetString("Str.Vb6Toolchain.RunFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return MakeAndStartOutcome.Accepted;
        }

        // A build that reports success has not necessarily written the program: VB6 names it by its own rules, which can
        // differ from where HexIDE looks (#6647, #6654), and a staged build that made the same bytes leaves the file as it
        // was. So the program is started only if this build changed it: the same path the build watched, readable now, and
        // either new or different from what was there before (#6666). Equal bytes are refused too, since a build that
        // wrote nothing and one that wrote the same bytes look alike from here, and a file planted there could be either.
        var hash = HashOf(exePath);
        if (!HexIDE.IO.HostFilePath.Comparer.Equals(exePath, built.Program) || hash is null ||
            built.Before.Existed && (built.Before.Hash is null || built.Before.Hash == hash))
        {
            Log.Warning("Vb6ToolchainService: {Project}'s build reported success but didn't change {Path}, so it wasn't started",
                project.Name, exePath);
            await windowManager.MessageBox(
                string.Format(_localization.GetString("Str.Vb6Toolchain.RunNotBuilt"), project.Name, exePath),
                _localization.GetString("Str.Vb6Toolchain.RunFailedTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            return MakeAndStartOutcome.Accepted;
        }

        // Recorded only now, once the build is known to have written it, so the exemption from the replace question is
        // never earned by a file this build didn't make (#6666).
        if (toolchains.OwnerIdOf(built.Toolchain) is { } owner)
            runRecords.RecordLastRunExe(built.ProjectFile, new LastRunExe(Path.GetFileName(exePath), hash)
            {
                Owner = owner,
                Toolchain = built.Toolchain.Id,
            });
        StartExe(exePath);
        return MakeAndStartOutcome.Accepted;
    }

    internal virtual void StartExe(string exePath) =>
        Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });

    // The record is the user's profile's, never the sidecar's: a download can carry a sidecar naming the program it ships,
    // which would let the first Run with VB6 replace it unasked (#5922).
    private bool IsLastRunExe(string projectFile, string exePath, IProjectToolchain toolchain) =>
        toolchains.OwnerIdOf(toolchain) is { } owner &&
        runRecords.LastRunExes(projectFile).FirstOrDefault(previous => previous.Owner == owner && previous.Toolchain == toolchain.Id)
            is { } previous &&
        HexIDE.IO.HostFilePath.Comparer.Equals(previous.FileName, Path.GetFileName(exePath)) &&
        HashOf(exePath) is { } hash && hash == previous.Hash;

    private string? HashOf(string exePath)
    {
        try
        {
            using var stream = OpenRead(exePath);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not hash VB6 output {Path}", exePath);
            return null;
        }
    }
}
