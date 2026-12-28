using System.Collections.Generic;

namespace HexIDE.Addins;

/// <summary>
/// Which of a debug adapter's exception filters stop it at every error, and which only at an unhandled one (#8925). Each
/// adapter names its filters itself, in the <c>exceptionBreakpointFilters</c> of its capabilities, so only whoever brings it can
/// tell. HexIDE sends the ones for the Error Trapping choice in its Options.
/// </summary>
/// <remarks>
/// For each, null means that it isn't said, and the adapter's own defaults stay. An empty list means that no filter is to be set.
/// A name the adapter doesn't list is left out.
/// </remarks>
public sealed record AddinExceptionFilters
{
    /// <summary>The filters to stop at every error, also one the program handles.</summary>
    public IReadOnlyList<string>? All { get; init; }

    /// <summary>The filters to stop only at an error that nothing handles.</summary>
    public IReadOnlyList<string>? Unhandled { get; init; }
}
