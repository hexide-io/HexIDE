using System;

namespace HexIDE.Projects;

internal sealed class OuterLineResizeRefusal(string forms)
    : OperationCanceledException($"Nothing was saved. Undo the size change in {forms} before saving (#6736).")
{
    internal string Forms { get; } = forms;
}
