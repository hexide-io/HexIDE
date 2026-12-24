using System.IO;
using System.Threading.Tasks;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// The question a carried file's tab asks when the file changed outside HexIDE and the tab holds an unsaved edit: which of the two
/// to keep (#8288). It remembers the version of the file and the text it was asked about, and an answer is about those alone.
/// </summary>
internal sealed class CarriedFileQuestion(RelatedDocumentEditorViewModel editor, string path, byte[] version, string text)
{
    internal enum Answer
    {
        /// <summary>Cancelled, or closed without a choice.</summary>
        None,
        Keep,
        Reload,

        /// <summary>By the time it could be shown there was nothing to ask, or something else.</summary>
        LookAgain,

        /// <summary>A save took it over before it was shown.</summary>
        TakenOver,
    }

    private readonly TaskCompletionSource<Answer> answer = new();

    internal string Path => path;
    internal string Name { get; } = editor.RelatedDocument?.Name ?? System.IO.Path.GetFileName(path);
    internal byte[] Version { get; private set; } = version;
    internal string Text { get; private set; } = text;

    /// <summary>Whether the developer has it in front of them. Until then it waits for the window, or for another question.</summary>
    internal bool Shown { get; private set; }

    internal Task<Answer> Answered => answer.Task;

    internal void Give(Answer given) => answer.TrySetResult(given);

    /// <summary>
    /// Says it's about to be shown. The file and the text can have changed while it waited, so it's about them as they are now.
    /// False where there's nothing left to ask, which is then its answer.
    /// </summary>
    internal bool Show()
    {
        if (answer.Task.IsCompleted) return false;
        try
        {
            if (editor.ConflictNow() is not { } now)
            {
                Give(Answer.LookAgain);
                return false;
            }
            (Version, Text) = now;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It can't be read just now, so the question is about the version that could be. After an answer it's looked at again.
        }
        return Shown = true;
    }
}
