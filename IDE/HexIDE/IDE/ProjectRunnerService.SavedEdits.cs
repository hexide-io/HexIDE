using HexIDE.Debugging;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace HexIDE.IDE;

// Edit and Continue through an external session whose adapter applies the saved sources when it resumes (#7478, #7616).
public partial class ProjectRunnerService
{
    private readonly Func<HexIDE.Projects.IProjectService>? projects;
    private (Guid Session, long Location)? rememberedExternalStop;

    /// <summary>
    /// Records what was already edited when the external session stops, once for each place it stops: a refused resume leaves
    /// the program where it was, and its edits stay to be saved by the next resume.
    /// </summary>
    private void RememberExternalStop()
    {
        if (externalDebugger is not { IsActive: true, State: HexIDE.Dap.DapSessionState.Stopped, Stop: { } stop })
            return;
        var at = (stop.SessionId, stop.NavigationGeneration);
        if (rememberedExternalStop == at)
            return;
        rememberedExternalStop = at;
        runScope.RememberExternalStop();
    }

    /// <summary>
    /// The gate before every resume of an external session whose launch applies saved edits: Continue, a step, Run To Cursor
    /// and Set Next Statement. It saves the modules edited since the stop, as Save does, and holds the resume where it can't.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Code from outside this computer runs through this resume only once the developer has said it may. Every file of the
    /// loaded projects' code that hasn't been allowed is put to the question F5 asks (<see cref="CodeTrust"/>), before
    /// anything is saved or sent, whether or not it is about to be saved: the adapter runs what is on disk, so a module added
    /// during the break and never opened in a code window is asked about too. A module allowed at the start isn't asked about
    /// again. A No holds the resume and saves nothing. The question is never answered through automation.
    /// </para>
    /// <para>
    /// The save never asks a question of its own. A module with no file yet would need the picker, and a save Save would ask
    /// about or refuse is refused here, so each holds the resume, naming the module. Modules saved before one that couldn't be
    /// stay saved: each is the developer's own edit, written as Save writes it, mark and all (#7511).
    /// </para>
    /// <para>
    /// A question already open holds the resume too, whatever asked it.
    /// </para>
    /// </remarks>
    internal async Task<ResumePass?> SaveEditsBeforeResumeAsync()
    {
        var external = externalDebugger!;
        if (trust?.Asking is not null || external.IsAskingBeforeResume)
            return Held(localization.GetString("Str.Debug.SavedEdits.QuestionOpen"));
        var edits = runScope.EditedSinceStop();
        while (true)
        {
            if (edits.FirstOrDefault(edit => edit.Key.AbsolutePath is null) is { Key: { } pathless })
                return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotSaved"), pathless.Name));
            if (trust is null || UnapprovedCode() is not { Files.Count: > 0 } unapproved)
                break;
            if (trust.Asking is not null)
                return Held(localization.GetString("Str.Debug.SavedEdits.QuestionOpen"));
            bool allowed;
            external.SetAskingBeforeResume(true);
            try
            {
                allowed = await trust.AskAsync(unapproved.Name, unapproved.Files);
            }
            finally
            {
                external.SetAskingBeforeResume(false);
            }
            if (!allowed)
                return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotAllowed"),
                    string.Join(", ", unapproved.Files.Select(file => System.IO.Path.GetFileName(file.Path)))));
            // Automation can edit past the question, so what is saved is read again, and anything new is asked about too.
            edits = runScope.EditedSinceStop();
        }
        if (edits.Count == 0)
            return ResumePass.Plain;

        if (projects is null)
            return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotSaved"), edits[0].Key.Name));
        var saved = new List<string>();
        foreach (var (document, _) in edits)
        {
            bool written;
            try
            {
                written = document.Module is { } module
                    ? await projects().SaveModule(module, saveAs: false, interactive: false)
                    : await projects().SaveForm(document.Form!, saveAs: false, interactive: false);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Serilog.Log.Information(exception, "Not resumed: {Document} wasn't saved", document.Display);
                written = false;
            }
            if (!written)
                return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotSaved"), document.Name));
            saved.Add(document.Name);
        }
        runScope.OfferSavedEdits(edits);
        external.ReportResume(string.Format(localization.GetString("Str.Debug.SavedEdits.Saved"), string.Join(", ", saved)), held: false);
        return new ResumePass(true, taken => runScope.FinishResume(applied: taken));

        ResumePass? Held(string line)
        {
            external.ReportResume(line, held: true);
            return null;
        }
    }

    /// <summary>
    /// The files of the loaded projects' code that came from outside this computer and haven't been allowed to run, read as
    /// the external start reads them (<see cref="MayStartExternalSessionAsync"/>, through
    /// <see cref="CodeTrust.Unapproved(ProjectDefinition)"/>), and the name the question gives: the first project holding one.
    /// </summary>
    /// <remarks>
    /// Every one, not only those about to be saved (the supervisor's review of #7616): an adapter that applies the saved
    /// sources can load any file the project names, such as a module added and saved during the break that no code window
    /// ever edited, and which files it reloads is what HexIDE can't see. A file allowed at the start isn't listed again.
    /// </remarks>
    private (string Name, List<UntrustedFile> Files) UnapprovedCode()
    {
        var found = new List<UntrustedFile>();
        string? name = null;
        foreach (var project in projectManager.LoadedProjects)
            foreach (var file in trust!.Unapproved(project))
                if (!found.Any(listed => HostFilePath.Comparer.Equals(listed.Path, file.Path)))
                {
                    found.Add(file);
                    name ??= project.Name;
                }
        return (name ?? "", found);
    }
}
