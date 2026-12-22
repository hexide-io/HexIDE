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
    /// Code from outside this computer runs through this resume only once the developer has said it may: the modules about to
    /// be saved are put to the question F5 asks (<see cref="CodeTrust"/>), before anything is saved or sent. A module added
    /// during the break was never asked about at the start. A No holds the resume and saves nothing. The question is never
    /// answered through automation.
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
        if (edits.Count == 0)
            return ResumePass.Plain;
        while (true)
        {
            if (edits.FirstOrDefault(edit => edit.Key.AbsolutePath is null) is { Key: { } pathless })
                return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotSaved"), pathless.Name));
            if (trust is null || UnapprovedAmong(edits) is not { Count: > 0 } unapproved)
                break;
            if (trust.Asking is not null)
                return Held(localization.GetString("Str.Debug.SavedEdits.QuestionOpen"));
            bool allowed;
            external.SetAskingBeforeResume(true);
            try
            {
                allowed = await trust.AskAsync(edits[0].Key.Project.Name, unapproved);
            }
            finally
            {
                external.SetAskingBeforeResume(false);
            }
            if (!allowed)
                return Held(string.Format(localization.GetString("Str.Debug.SavedEdits.NotAllowed"),
                    string.Join(", ", unapproved.Select(file => System.IO.Path.GetFileName(file.Path)))));
            // Automation can edit past the question, so what is saved is read again, and anything new is asked about too.
            edits = runScope.EditedSinceStop();
            if (edits.Count == 0)
                return ResumePass.Plain;
        }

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
    /// Which of the files about to be saved came from outside this computer and haven't been allowed to run, read as the start
    /// reads them (<see cref="CodeTrust.Unapproved(ProjectDefinition)"/>): with its rule for a folder that leads elsewhere, and
    /// the Office document a project was read from, whose modules are its code.
    /// </summary>
    private List<UntrustedFile> UnapprovedAmong(IReadOnlyList<KeyValuePair<DocumentIdentity, string>> edits)
    {
        var found = new List<UntrustedFile>();
        foreach (var project in edits.Select(edit => edit.Key.Project).Distinct())
        {
            var saving = edits.Where(edit => edit.Key.IsIn(project) && edit.Key.AbsolutePath is not null)
                .Select(edit => LocalPath.Comparable(edit.Key.AbsolutePath!)).ToHashSet(HostFilePath.Comparer);
            foreach (var file in trust!.Unapproved(project))
                if ((file.Origin == CodeOrigin.OfficeDocument || saving.Contains(file.Path))
                    && !found.Any(listed => HostFilePath.Comparer.Equals(listed.Path, file.Path)))
                    found.Add(file);
        }
        return found;
    }
}
