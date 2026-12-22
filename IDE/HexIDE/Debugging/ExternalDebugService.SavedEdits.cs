using HexIDE.Dap;
using System;
using System.Threading.Tasks;

namespace HexIDE.Debugging;

/// <summary>
/// A resume the gate let through: whether it carries saved edits, and what to tell once the adapter has answered it, true
/// when the adapter took it.
/// </summary>
internal sealed record ResumePass(bool CarriesEdits, Action<bool> Answered)
{
    /// <summary>A resume with nothing saved for it, as every resume of a session whose launch doesn't apply saved edits is.</summary>
    internal static readonly ResumePass Plain = new(false, _ => { });
}

// Edit and Continue for a session whose adapter applies the saved sources when the program resumes (#7478, #7616).
public sealed partial class ExternalDebugService
{
    /// <summary>
    /// Whether this session's launch says its adapter applies the saved sources when the program resumes
    /// (<c>appliesSavedEditsOnResume</c>). False for every other session, and once the session ends.
    /// </summary>
    public bool AppliesSavedEditsOnResume { get; private set; }

    /// <summary>
    /// Whether an edit made now is taken on the next resume, so it lands without the reset prompt: stopped, with no resume
    /// or question pending, in a session whose launch says <see cref="AppliesSavedEditsOnResume"/>.
    /// </summary>
    public bool TakesEditsAtStop => IsActive && AppliesSavedEditsOnResume && State == DapSessionState.Stopped && !IsBusy
        && Stop is { } stop && IsCurrent(stop);

    /// <summary>
    /// Runs before every resume of a session whose launch says <see cref="AppliesSavedEditsOnResume"/>, before anything is
    /// sent: Continue, a step, Run To Cursor and Set Next Statement all come through it. Null from it holds the resume, and
    /// nothing is sent. The project runner sets it; with none set, every such resume is held, so a session can't resume past
    /// saves nobody made.
    /// </summary>
    internal Func<Task<ResumePass?>>? ResumeGate { get; set; }

    /// <summary>True while the gate waits on the developer's answer to a question it asked, for automation to report.</summary>
    public bool IsAskingBeforeResume { get; private set; }

    /// <summary>
    /// A line for Immediate about a resume's saves: what was saved, or why the resume was held, with true when it was held
    /// and nothing was sent.
    /// </summary>
    public event Action<string, bool>? ResumeNotice;

    /// <summary>
    /// The adapter refused a resume that carried saved edits, with its message. The program is still stopped, and the edits
    /// are saved; the reset prompt asks next, as it does for the interpreter (#7478 section 3).
    /// </summary>
    public event Action<string>? EditsRefused;

    internal void ReportResume(string line, bool held) => ResumeNotice?.Invoke(line, held);

    internal void SetAskingBeforeResume(bool asking)
    {
        if (IsAskingBeforeResume == asking) return;
        IsAskingBeforeResume = asking;
        Changed?.Invoke();
    }

    /// <summary>
    /// What the resume about to be sent from <paramref name="stop"/> may do: null holds it. The gate awaits a question and
    /// saves, so the session is checked again after it: a resume from a stop that has gone is not sent.
    /// </summary>
    private async Task<ResumePass?> BeforeResumeAsync(DapSession current, DapStop stop)
    {
        if (!AppliesSavedEditsOnResume) return ResumePass.Plain;
        if (ResumeGate is not { } gate)
        {
            Serilog.Log.Warning("A resume of {Adapter} was held: its launch applies saved edits, and nothing saves them",
                Connection?.DisplayName);
            return null;
        }
        var pass = await gate();
        if (pass is not null && (session != current || !current.IsCurrent(stop)))
        {
            pass.Answered(false);
            return null;
        }
        return pass;
    }

    /// <summary>
    /// Reports a failed resume. Once the gate let it through, the pass is told it wasn't taken; one the adapter refused
    /// with saved edits on it is an edit refusal, and anything else is reported as before.
    /// </summary>
    private void ReportResumeFailure(ResumePass? pass, bool sent, string message)
    {
        pass?.Answered(false);
        if (sent && pass is { CarriesEdits: true } && EditsRefused is { } refused)
            refused(message);
        else
            Failed?.Invoke(message);
    }
}
