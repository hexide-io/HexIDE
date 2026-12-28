using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A UserControl's client area. In a transparent one a click on a disabled Label is the control's, as one on a filled Shape is, though the Label itself takes
/// none (measured, #7936: docs/vb6-fidelity-oracle/a-usercontrols-own-mouse-events.md).
/// </summary>
internal sealed class UserControlClient : Canvas, ICustomHitTest
{
    protected override Type StyleKeyOverride => typeof(Canvas);

    /// <summary>Whether a click anywhere on it is the control's.</summary>
    internal bool TakesClicks { get; set; } = true;

    public bool HitTest(Point point) => TakesClicks
        ? new Rect(Bounds.Size).Contains(point)
        : Children.Any(child => child is VBLabel { IsVisible: true, IsEffectivelyEnabled: false } && child.Bounds.Contains(point));
}
