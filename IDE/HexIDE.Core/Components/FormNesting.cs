namespace HexIDE.Runtime.Components;

public static class FormNesting
{
    // VB6 SP6 allows 24 control levels below the form, measured in #5942 and #5948.
    public const int MaxControlLevel = 24;
}
