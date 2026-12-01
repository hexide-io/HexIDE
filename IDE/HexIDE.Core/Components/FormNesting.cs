namespace HexIDE.Runtime.Components;

internal static class FormNesting
{
    // VB6 SP6 allows 24 control levels below the form, measured in #5942 and #5948.
    internal const int MaxControlLevel = 24;
}
