using System;
using HexIDE.IDE;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Where an error stopped the program, the procedure included: what <c>HexIDE.Standalone --headless</c> prints and the project
/// smoke checks record, since neither has a code window to show the place in (#6609).
/// </summary>
/// <param name="Location">The module and line, as <see cref="ErrorLocation"/> holds them.</param>
/// <param name="Procedure">
/// The procedure that was running, an accessor as <c>Total(Get)</c>, empty for a line outside any procedure, and null where it isn't known: a
/// module that doesn't parse has no procedures to name.
/// </param>
internal readonly record struct ErrorPlace(ErrorLocation Location, string? Procedure)
{
    private const string Key = "HexIDE.ErrorPlace";

    /// <summary>Where <paramref name="error"/> was raised, or null when nothing it passed noted it.</summary>
    /// <remarks>The procedure is given only beside the location it was noted with, so one is never put to another's line.</remarks>
    public static ErrorPlace? Of(Exception? error)
    {
        if (ErrorLocation.Of(error) is not { } at)
            return null;
        for (var each = error; each is not null; each = each.InnerException)
            if (each.Data[Key] is ErrorPlace place && place.Location == at)
                return place;
        return new ErrorPlace(at, null);
    }

    /// <summary>
    /// Notes where <paramref name="error"/> was raised, as <see cref="ErrorLocation.Note"/> does, with the procedure. Answers
    /// false, for an exception filter that only looks.
    /// </summary>
    public static bool Note(Exception error, string module, int line, string? procedure, string? statement = null)
    {
        try
        {
            if (!error.Data.Contains(Key))
                error.Data[Key] = new ErrorPlace(new ErrorLocation(module, line), procedure);
        }
        catch (Exception)
        {
            // As ErrorLocation.Note has it: the error goes without a place rather than changing what the run does.
        }
        return ErrorLocation.Note(error, module, line, statement);
    }

    /// <summary>Says whose line <paramref name="error"/> was noted at, where that wasn't known as it was noted.</summary>
    public static void NameProcedure(Exception error, string procedure)
    {
        if (error.Data[Key] is ErrorPlace { Procedure: null } place)
            error.Data[Key] = place with { Procedure = procedure };
    }

    /// <summary>The place in a few English words, for a script to read. What isn't known is said, never guessed.</summary>
    public static string Describe(Exception error) => Of(error) switch
    {
        null => "not known",
        { Procedure: null, Location: var at } => FormattableString.Invariant($"module {at.Module}, procedure not known, line {at.Line}"),
        { Procedure: "", Location: var at } => FormattableString.Invariant($"module {at.Module}, outside any procedure, line {at.Line}"),
        { Procedure: var procedure, Location: var at } => FormattableString.Invariant($"module {at.Module}, procedure {procedure}, line {at.Line}"),
    };
}
