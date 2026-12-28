using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.VisualDesigner.Views;

/// <summary>
/// A menu's caption as the form shows it, with the letter after the <c>&amp;</c> underlined. Only drawn, unlike an access key's text:
/// Alt+F has to go on opening the IDE's own File menu, not the one on the form.
/// </summary>
public class DesignerMenuCaption : TextBlock
{
    public static readonly StyledProperty<string?> CaptionProperty = AvaloniaProperty.Register<DesignerMenuCaption, string?>(nameof(Caption));

    static DesignerMenuCaption() => CaptionProperty.Changed.AddClassHandler<DesignerMenuCaption>((text, _) => text.Write());

    public string? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    private void Write()
    {
        var (shown, key) = VBCaptionText.Parse(Caption ?? "", firstKey: true);
        if (key is not { } at || at >= shown.Length)
        {
            Inlines = null;
            Text = shown;
            return;
        }
        Inlines =
        [
            new Run(shown[..at]),
            new Run(shown[at..(at + 1)]) { TextDecorations = Avalonia.Media.TextDecorations.Underline },
            new Run(shown[(at + 1)..]),
        ];
    }
}
