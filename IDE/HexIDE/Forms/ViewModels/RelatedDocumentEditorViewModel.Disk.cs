using System.IO;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// The one place that brings a carried file's tab and the file itself together (#8288). The watcher comes here when the file changes,
/// and a save before it writes. Nothing else holds a version of the file, or decides about one.
/// </summary>
public partial class RelatedDocumentEditorViewModel
{
    /// <summary>What a tab and its file have come to.</summary>
    internal enum DiskAgreement
    {
        /// <summary>The text was made from what the file holds, or is kept over that, or there's no file. A save may write.</summary>
        Agreed,

        /// <summary>The same, once a question was answered. That can have taken any time, so what was judged before it is judged again.</summary>
        AgreedAfterAsking,

        /// <summary>The tab shows the file's text.</summary>
        Taken,

        /// <summary>Nothing was chosen, or the tab has closed.</summary>
        Unanswered,

        /// <summary>A save has taken the question over.</summary>
        TakenOver,
    }

    // The version of the file that the text here was made from: the one last read, written, or kept over.
    private string? diskHash;

    // The look that's under way, and the question it's waiting on. One at a time, so nothing changes under a question.
    private Task<DiskAgreement>? agreeing;
    private CarriedFileQuestion? question;
    private bool closed;

    /// <summary>Whether a look is under way. It ends by looking once more, so a change that comes meanwhile needs none of its own.</summary>
    internal bool IsAgreeingWithDisk => agreeing is not null;

    /// <summary>
    /// Looks at the file until the tab and it agree, each time from the file as it is then:
    /// <list type="number">
    /// <item>It holds the version the text was made from, or it's gone: there's nothing to do.</item>
    /// <item>It holds the text that's here: that's saved, whoever wrote it. HexIDE's own write ends here or above, by what the file holds.</item>
    /// <item>Nothing here is unsaved: the tab takes the file's text.</item>
    /// <item>Otherwise the developer is asked. Keep accepts the version they were asked about, and it looks again. Reload takes the file
    /// as it is by then, unless something was typed since: that wasn't asked about, so it looks again.</item>
    /// </list>
    /// A file that's there and can't be read is no version at all. That throws, with the text and what's known of the file as they were,
    /// so the next look still sees the change.
    /// </summary>
    internal async Task<DiskAgreement> AgreeWithDiskAsync(Func<CarriedFileQuestion, Task<CarriedFileQuestion.Answer>> ask)
    {
        if (agreeing is { } underWay) return await underWay;
        var over = new TaskCompletionSource<DiskAgreement>();
        agreeing = over.Task;
        try
        {
            var agreement = await LookUntilAgreedAsync(ask);
            agreeing = null;
            over.SetResult(agreement);
            return agreement;
        }
        catch (Exception ex)
        {
            agreeing = null;
            over.SetException(ex);
            _ = over.Task.Exception;   // seen, whether or not anybody else was waiting for it
            throw;
        }
    }

    private async Task<DiskAgreement> LookUntilAgreedAsync(Func<CarriedFileQuestion, Task<CarriedFileQuestion.Answer>> ask)
    {
        var kept = false;
        for (var asked = false; !closed; asked = true)
        {
            if (ChangedVersion() is not { } found) return asked ? DiskAgreement.AgreedAfterAsking : DiskAgreement.Agreed;
            if (!IsDirty && !kept || HoldsTheTextHere(found))
            {
                Show(found);
                return DiskAgreement.Taken;
            }

            // What's here is in no file. Kept over a version that held the same text, it would pass for saved.
            IsDirty = true;
            var asking = question = new CarriedFileQuestion(this, document!.AbsolutePath!, found, Document.Text);
            var answer = await ask(asking);
            question = null;
            if (closed) break;
            switch (answer)
            {
                case CarriedFileQuestion.Answer.Keep:
                    KeepOver(asking.Version);
                    kept = true;
                    break;
                case CarriedFileQuestion.Answer.Reload when asking.Text == Document.Text:
                    if (ReadFile() is not { } now) return DiskAgreement.Unanswered;
                    Show(now);
                    return DiskAgreement.Taken;
                case CarriedFileQuestion.Answer.Reload or CarriedFileQuestion.Answer.LookAgain:
                    break;
                case CarriedFileQuestion.Answer.TakenOver:
                    return DiskAgreement.TakenOver;
                default:
                    return DiskAgreement.Unanswered;
            }
        }
        return DiskAgreement.Unanswered;
    }

    /// <summary>
    /// The same before a save, whose question has a Cancel. One that the developer has in front of them already is waited for, and its
    /// answer is this one's too. One still waiting to be shown, as while HexIDE is minimised, could keep a sign-out waiting for good, so
    /// it's taken over and asked here.
    /// </summary>
    private async Task<DiskAgreement> AgreeBeforeSavingAsync()
    {
        while (agreeing is { } underWay)
        {
            if (question is { Shown: false } waiting) waiting.Give(CarriedFileQuestion.Answer.TakenOver);
            DiskAgreement agreement;
            try
            {
                agreement = await underWay;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;   // the file couldn't be read then, so this save looks for itself
            }
            if (agreement is DiskAgreement.Agreed) return DiskAgreement.AgreedAfterAsking;
            if (agreement is not DiskAgreement.TakenOver) return agreement;
        }
        return await AgreeWithDiskAsync(AskNowAsync);
    }

    private async Task<CarriedFileQuestion.Answer> AskNowAsync(CarriedFileQuestion asking)
    {
        if (!asking.Show()) return await asking.Answered;
        var dialog = new FileConflictViewModel { CanCancel = true };
        dialog.Add(asking.Name);
        if (!await windowManager.ShowDialog(dialog)) return CarriedFileQuestion.Answer.None;
        return dialog.ReloadChosen ? CarriedFileQuestion.Answer.Reload : CarriedFileQuestion.Answer.Keep;
    }

    /// <summary>The version of the file and the text here that a question would be about now, or null where there's nothing to ask.</summary>
    internal (byte[] Version, string Text)? ConflictNow() =>
        !closed && ChangedVersion() is { } found && !HoldsTheTextHere(found) ? (found, Document.Text) : null;

    private byte[]? ChangedVersion() =>
        LoadError is null && ReadFile() is { } found && FileHasher.Hash(found) != diskHash ? found : null;

    private bool HoldsTheTextHere(byte[] bytes) => string.Equals(Read(bytes).Text, Document.Text, StringComparison.Ordinal);

    // Null where there's no file. Judged before it's read, as when it was opened (#7147): its folder can have become a link to
    // another computer.
    private byte[]? ReadFile()
    {
        if (document is not { AbsolutePath: { } path } carried || !ProjectPathReach.Exists(path, ProjectFolder(carried)))
            return null;
        try
        {
            return RegularFile.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static string? ProjectFolder(RelatedDocumentDefinition carried) =>
        carried.Owner.AbsolutePath is { } projectFile ? Path.GetDirectoryName(LocalPath.FullPath(projectFile)) : null;

    // Shows the file's text in place of what's here, whether or not that was saved.
    private void Show(byte[] bytes)
    {
        (savedText, encoding) = Read(bytes);
        diskHash = FileHasher.Hash(bytes);

        // Only what differs is replaced, so the caret and the folds elsewhere stay where they were.
        var old = Document.Text;
        var start = 0;
        while (start < old.Length && start < savedText.Length && old[start] == savedText[start]) start++;
        var end = 0;
        while (end < old.Length - start && end < savedText.Length - start && old[^(end + 1)] == savedText[^(end + 1)]) end++;
        if (start + end < old.Length || start + end < savedText.Length)
        {
            Document.Replace(start, old.Length - start - end, savedText.Substring(start, savedText.Length - start - end));
            // As a module's reload: undoing back across it would bring back text the file no longer has (#673).
            Document.UndoStack.ClearAll();
        }
        IsDirty = false;
    }

    // Keeps the edit over the version that was asked about, so that one isn't asked about again. The text on disk is now this one, so
    // an edit undone back to what HexIDE first read is still unsaved.
    private void KeepOver(byte[] bytes)
    {
        savedText = Read(bytes).Text;
        diskHash = FileHasher.Hash(bytes);
        IsDirty = !string.Equals(Document.Text, savedText, StringComparison.Ordinal);
    }

    /// <summary>Ends a question that's still up or waiting, without an answer: there's no tab left for one.</summary>
    public override void Dispose()
    {
        closed = true;
        question?.Give(CarriedFileQuestion.Answer.None);
        base.Dispose();
    }
}
