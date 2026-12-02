using System;

namespace HexIDE.IDE;

/// <summary>
/// The last runtime error a program raised, kept after its dialog has gone.
/// </summary>
/// <remarks>
/// <para>The error's only representation used to be a modal dialog, and <c>stop_project</c> and
/// <c>shutdown_ide</c> both close open dialogs — so the ordinary run → stop → look rhythm destroyed the
/// evidence before anything could read it. A run whose form silently did nothing was indistinguishable
/// from a run whose error dialog had been dismissed a moment earlier.</para>
///
/// <para>That is not hypothetical: a runtime error raised inside a <c>.bas</c> module was swallowed
/// entirely (the handler threw before it could show the dialog), and the automated symptom — a form that
/// runs and does nothing — looked exactly like success. It surfaced only because a human happened to see
/// something flash on screen.</para>
///
/// <para><b>Sequence, not just a message.</b> A caller needs to distinguish "no error this run" from "the
/// same error as last time", and comparing message text cannot do that — a loop can raise the identical
/// error twice. The counter only ever increases, so a caller that notes it before a run can tell exactly
/// whether that run added anything.</para>
/// </remarks>
public sealed class RuntimeErrorLog(TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private string? _message;
    private ErrorLocation? _where;
    private string? _parserDetail;
    private DateTimeOffset _at;
    private int _sequence;

    /// <summary>Records an error, with where it was raised when a statement raised it (#955).</summary>
    public void Record(string message, ErrorLocation? where = null, string? parserDetail = null)
    {
        lock (_gate)
        {
            _message = message;
            _where = where;
            _parserDetail = parserDetail;
            // UTC, as every other stamp on the automation surface is: a local one could be lined up against
            // list_lsp_messages only by converting offsets by hand (#956).
            _at = _clock.GetUtcNow();
            _sequence++;
        }
    }

    /// <summary>
    /// The most recent error, or null when none has been raised since the last <see cref="Clear"/>.
    /// </summary>
    public (string Message, DateTimeOffset At, int Sequence, ErrorLocation? Where, string? ParserDetail)? Last
    {
        get
        {
            lock (_gate)
                return _message is null ? null : (_message, _at, _sequence, _where, _parserDetail);
        }
    }

    /// <summary>
    /// How many errors have been recorded, ever. Kept apart from <see cref="Last"/>, which is null after a
    /// <see cref="Clear"/>: a caller comparing sequences across runs needs the count whether or not this run
    /// raised, and reading it through <see cref="Last"/> turned an error-free run into a sequence of 0. (#667)
    /// </summary>
    public int Sequence
    {
        get
        {
            lock (_gate)
                return _sequence;
        }
    }

    /// <summary>
    /// Forgets the message but <b>keeps the sequence</b>, so a starting run reads as "nothing yet" while a
    /// caller holding an older sequence can still see that something has happened since.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _message = null;
            _parserDetail = null;
        }
    }
}
