namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// When a control steps again while its arrow or its track is held, in milliseconds. Measured in VB6 with a real press (#8932, the
/// oracle's "When a held arrow or track repeats"), so that an ordinary click, however slow, is one step.
/// </summary>
internal static class HeldScroll
{
    /// <summary>From a scroll bar's first step to its second.</summary>
    public const int First = 400;

    /// <summary>Between a scroll bar's later steps.</summary>
    public const int Next = 63;

    /// <summary>Between all of a Slider's pages.</summary>
    public const int SliderPage = 515;
}

/// <summary>A control that goes on by itself while the mouse button is held on it.</summary>
internal interface IHeldControl
{
    /// <summary>
    /// Ends the hold, as VB6 does when a box or a modal form opens (measured, #8932). The control may never hear of the release: it can
    /// come over the box, and the control then went on stepping behind it, with a new box from its Change after each answer.
    /// </summary>
    void LetGo();
}
