using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The caption of a CheckBox, an OptionButton or a Frame whose own <c>Enabled</c> is False, as VB6 SP6 draws it: in the edge's shadow
/// colour, over a copy in its highlight colour one pixel right and down. A set <c>ForeColor</c> has no say (#7848):
/// docs/vb6-fidelity-oracle/a-commandbuttons-caption-where-it-sits-and-how-it-draws-disabled.md.
/// </summary>
/// <remarks>On one that's drawn as a button it's the system's grey text, with no copy (#8902). Its own <c>Enabled</c> and not its container's: VB6 draws a control in a disabled Frame as if it were enabled (#7788).</remarks>
internal static class DisabledCaption
{
    internal static void Update(Control owner, Control? caption, bool plain = false)
    {
        if (caption is null)
            return;
        if (owner.IsEnabled)
        {
            caption.ClearValue(TextElement.ForegroundProperty);
            caption.Effect = null;
            return;
        }
        if (plain)
        {
            caption[!TextElement.ForegroundProperty] = caption.GetResourceObservable(VbSystemColor.Graytext.GetKey()).ToBinding();
            return;
        }
        if (caption.Effect is not null)
            return;
        // A drop shadow draws the copy, so there's still one caption for automation and access keys.
        var copy = new DropShadowEffect { OffsetX = 1, OffsetY = 1, BlurRadius = 0, Opacity = 1 };
        copy[!DropShadowEffectBase.ColorProperty] = caption.GetResourceObservable(VbSystemColor.Btnhighlight.GetKey(),
            brush => brush is ISolidColorBrush { Color: var color } ? color : Colors.Transparent).ToBinding();
        caption.Effect = copy;
        caption[!TextElement.ForegroundProperty] = caption.GetResourceObservable(VbSystemColor.Btnshadow.GetKey()).ToBinding();
    }
}
