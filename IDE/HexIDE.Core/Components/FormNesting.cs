namespace HexIDE.Runtime.Components;

public static class FormNesting
{
    // VB6 SP6 allows 24 control levels below the form, measured in #5942 and #5948.
    public const int MaxControlLevel = 24;

    // HexIDE's cross-file UserControl limits (#6584). VB6's limits here are unmeasured.
    public const int MaxUserControlHeight = 24;
    public const int MaxExpandedControls = 10_000;
}
