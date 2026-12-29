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

        /// <summary>Nothing was chosen, there's no file to take in place of the text that was given up, or the tab has closed.</summary>
        Unanswered,
    }

    // The version of the file that the text here was made from: the one last read, written, or kept over.
    private string? diskHash;

    // The version of the file whose question was closed with neither choice made. It doesn't bring the question back by itself, and a
    // save asks (#8635).
    private string? undecided;

    // After a Keep: what the text was read from, and what was kept, each with its version of the file.
    private (string Text, string? Version)? readFrom;
    private (string Text, string Version)? kept;

    // The text the developer gave up for the file's, until the file can be read in its place.
    private string? givenUp;

    // The look that's under way, how it asks, and the question it's waiting on. One at a time, so nothing changes under a question.
    private Task<DiskAgreement>? agreeing;
    private Func<CarriedFileQuestion, Task<CarriedFileQuestion.Answer>>? asker;
    private CarriedFileQuestion? question;
    private bool closed;

    /// <summary>Whether a look is under way. It ends by looking once more, so a change that comes meanwhile needs none of its own.</summary>
    internal bool IsAgreeingWithDisk => agreeing is not null;

    /// <summary>
    /// Looks at the file until the tab and it agree, each time from the file as it is then:
    /// <list type="number">
    /// <item>It's gone: there's nothing to do.</item>
    /// <item>Nothing here is unsaved, or the file holds the text that's here, whoever wrote it: the tab takes the file's text.</item>
    /// <item>It holds the version the text was made from: there's nothing to do.</item>
    /// <item>Otherwise the developer is asked. Keep accepts the version they were asked about, and it looks again. From then on nothing
    /// here is saved until the file is seen to hold it, or a save writes it. Reload gives the text here up, and takes the file as it is by
    /// then, unless something was typed since: that wasn't asked about, so it's asked about in its turn.</item>
    /// </list>
    /// Where neither is chosen, the edit stays, and only a save or a later version asks again.
    /// A file that's there and can't be read is no version at all. That throws, with the text and what's known of the file as they were,
    /// so the next look still sees the change.
    /// </summary>
    internal async Task<DiskAgreement> AgreeWithDiskAsync(Func<CarriedFileQuestion, Task<CarriedFileQuestion.Answer>> ask)
    {
        if (agreeing is { } underWay) return await underWay;
        var over = new TaskCompletionSource<DiskAgreement>();
        agreeing = over.Task;
        asker = ask;
        try
        {
            var agreement = await LookUntilAgreedAsync();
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

    private async Task<DiskAgreement> LookUntilAgreedAsync()
    {
        for (var asked = false; !closed; asked = true)
        {
            var found = LoadError is null ? ReadFile() : null;
            if (found is null && givenUp is not null) break;
            var changed = found is not null && FileHasher.Hash(found) != diskHash;
            if (found is not null && (changed || IsDirty) && ShouldTake(found))
            {
                Show(found);
                return DiskAgreement.Taken;
            }
            if (!changed) return asked ? DiskAgreement.AgreedAfterAsking : DiskAgreement.Agreed;

            if (undecided == FileHasher.Hash(found!) && asker != AskNowAsync) return DiskAgreement.Unanswered;

            var asking = question = new CarriedFileQuestion(this, document!.AbsolutePath!, found!, Document.Text);
            var answer = await asker!(asking);
            question = null;
            if (closed) break;
            switch (answer)
            {
                case CarriedFileQuestion.Answer.Keep:
                    if (savedText is { } read) readFrom = (read, diskHash);
                    diskHash = FileHasher.Hash(asking.Version);
                    kept = (Document.Text, diskHash);
                    savedText = null;
                    CompareWithSaved();
                    break;
                case CarriedFileQuestion.Answer.Reload when asking.Text == Document.Text:
                    givenUp = asking.Text;
                    break;
                case CarriedFileQuestion.Answer.Reload or CarriedFileQuestion.Answer.LookAgain:
                    break;
                default:
                    undecided = FileHasher.Hash(asking.Version);
                    return DiskAgreement.Unanswered;
            }
        }
        return DiskAgreement.Unanswered;
    }

    private bool ShouldTake(byte[] found) =>
        !IsDirty || givenUp == Document.Text || string.Equals(Read(found).Text, Document.Text, StringComparison.Ordinal);

    /// <summary>
    /// The same before a save, whose question has a Cancel. A look that's under way is waited for, and its answer is this one's too. From
    /// here on it asks as a save does: a question still waiting to be shown, as while HexIDE is minimised, could keep a sign-out waiting
    /// for good.
    /// </summary>
    private async Task<DiskAgreement> AgreeBeforeSavingAsync()
    {
        while (agreeing is { } underWay)
        {
            asker = AskNowAsync;
            if (question is { Shown: false } waiting) waiting.Give(CarriedFileQuestion.Answer.LookAgain);
            try
            {
                var agreement = await underWay;
                return agreement is DiskAgreement.Agreed ? DiskAgreement.AgreedAfterAsking : agreement;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The file couldn't be read then, so this save looks for itself.
            }
        }
        givenUp = null;   // they want it saved after all
        return await AgreeWithDiskAsync(AskNowAsync);
    }

    private async Task<CarriedFileQuestion.Answer> AskNowAsync(CarriedFileQuestion asking)
    {
        if (!asking.Show()) return await asking.Answered;
        var dialog = new FileConflictViewModel();
        dialog.Add(asking.Name);
        var chosen = windowManager.ShowDialog(dialog);
        // The tab closing is an answer too.
        if (await Task.WhenAny(chosen, asking.Answered) == asking.Answered) return await asking.Answered;
        if (!await chosen) return CarriedFileQuestion.Answer.None;
        return dialog.ReloadChosen ? CarriedFileQuestion.Answer.Reload : CarriedFileQuestion.Answer.Keep;
    }

    /// <summary>The version of the file and the text here that a question would be about now, or null where there's nothing to ask.</summary>
    internal (byte[] Version, string Text)? ConflictNow() =>
        !closed && LoadError is null && ReadFile() is { } found && FileHasher.Hash(found) != diskHash && !ShouldTake(found)
            ? (found, Document.Text) : null;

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
        (var text, encoding) = Read(bytes);
        savedText = text;
        (readFrom, kept) = (null, null);
        diskHash = FileHasher.Hash(bytes);

        // Only what differs is replaced, so the caret and the folds elsewhere stay where they were.
        var old = Document.Text;
        var start = 0;
        while (start < old.Length && start < text.Length && old[start] == text[start]) start++;
        var end = 0;
        while (end < old.Length - start && end < text.Length - start && old[^(end + 1)] == text[^(end + 1)]) end++;
        if (start + end < old.Length || start + end < text.Length)
        {
            Document.Replace(start, old.Length - start - end, text.Substring(start, text.Length - start - end));
            // As a module's reload: undoing back across it would bring back text the file no longer has (#673).
            Document.UndoStack.ClearAll();
        }
        givenUp = null;
        IsDirty = false;
    }

    // An answer to keep the text was about an edit. Where an Undo brings back the text before that, nobody has chosen to write it over the other program's version, and
    // what is typed from there on is no choice either. So it's that text's own version again, and a save asks. A Redo to what was kept brings the answer back.
    private void SeeWhetherTheKeptIsUndone()
    {
        if (readFrom is not { } before || kept is not { } answered) return;
        if (Document.Text == before.Text) (diskHash, undecided) = (before.Version, answered.Version);
        else if (Document.Text == answered.Text) (diskHash, undecided) = (answered.Version, null);
    }

    private void CompareWithSaved() => IsDirty = !string.Equals(Document.Text, savedText, StringComparison.Ordinal);

    /// <summary>Ends a question that's still up or waiting, without an answer: there's no tab left for one.</summary>
    public override void Dispose()
    {
        closed = true;
        question?.Give(CarriedFileQuestion.Answer.None);
        base.Dispose();
    }
}
