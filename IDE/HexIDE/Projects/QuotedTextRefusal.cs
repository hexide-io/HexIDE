using System;

namespace HexIDE.Projects;

internal sealed class QuotedTextRefusal(string places)
    : OperationCanceledException(
        $"Nothing was saved. A line break or a NUL character in {places} can't be written to the form file. Change the text before saving (#6771).")
{
    internal string Places { get; } = places;
}
