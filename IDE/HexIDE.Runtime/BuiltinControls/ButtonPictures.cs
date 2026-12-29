using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>A CommandButton, CheckBox or OptionButton, which shows a picture when its <c>Style</c> is 1.</summary>
internal interface IPictureButton
{
    ButtonPictures Pictures { get; }
}

/// <summary>
/// The pictures of a button with <c>Style</c> 1, and how VB6 SP6 draws them (#8896):
/// docs/vb6-fidelity-oracle/pictures-and-long-captions-on-buttons.md. With <c>Style</c> 0 it keeps them and shows none.
/// </summary>
internal sealed class ButtonPictures(Control owner, Action changed)
{
    internal enum Kind { Normal, Down, Disabled }

    private readonly byte[]?[] saved = new byte[]?[3];
    private readonly PanelPicture?[] pictures = new PanelPicture?[3];

    // What was drawn last, for the picture and the settings it was made from.
    private (PanelPicture Picture, VBColor? Mask, (Color Dark, Color Light, Color White)? TwoColours, Bitmap? Bitmap) drawn;

    internal static ButtonPictures? Of(object? control) => (control as IPictureButton)?.Pictures;

    internal static Kind? KindOf(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.PictureProperty) ? Kind.Normal
        : ReferenceEquals(property, ButtonPictureProperties.DownPictureProperty) ? Kind.Down
        : ReferenceEquals(property, ButtonPictureProperties.DisabledPictureProperty) ? Kind.Disabled : null;

    internal static PropertyClass? PropertyNamed(string name) =>
        name.Equals("Picture", StringComparison.OrdinalIgnoreCase) ? VBProperties.PictureProperty
        : name.Equals("DownPicture", StringComparison.OrdinalIgnoreCase) ? ButtonPictureProperties.DownPictureProperty
        : name.Equals("DisabledPicture", StringComparison.OrdinalIgnoreCase) ? ButtonPictureProperties.DisabledPictureProperty : null;

    internal VBColor MaskColor
    {
        get;
        set
        {
            field = value;
            changed();
        }
    } = ButtonPictureProperties.DefaultMaskColor;

    internal bool UseMaskColor
    {
        get;
        set
        {
            field = value;
            changed();
        }
    }

    internal void Load(ComponentInstance instance)
    {
        saved[(int)Kind.Normal] = instance.GetPropertyOrDefault(VBProperties.PictureProperty);
        saved[(int)Kind.Down] = instance.GetPropertyOrDefault(ButtonPictureProperties.DownPictureProperty);
        saved[(int)Kind.Disabled] = instance.GetPropertyOrDefault(ButtonPictureProperties.DisabledPictureProperty);
        MaskColor = instance.GetPropertyOrDefault(ButtonPictureProperties.MaskColorProperty);
        UseMaskColor = instance.GetPropertyOrDefault(ButtonPictureProperties.UseMaskColorProperty);
    }

    /// <summary>The picture a program reads. One that isn't there is a picture of Type 0, as on an Image.</summary>
    internal PanelPicture Read(Kind kind) => pictures[(int)kind] ??= SSTabMembers.ControlPicture(saved[(int)kind],
        png: VBProps.GetRDCoreAdditions(owner), limit: VBProps.GetPictureLimit(owner));

    internal void Give(Kind kind, PanelPicture? picture)
    {
        picture?.RequireDrawable();
        pictures[(int)kind] = picture ?? new PanelPicture([]);
        saved[(int)kind] = null;
        changed();
    }

    /// <summary>
    /// What the button shows in this state, ready to draw, or null when that's only its caption. A button that's down or disabled has
    /// a picture of its own for it, or else the ordinary one, which a disabled button shows in two colours.
    /// </summary>
    internal Bitmap? Shown(bool enabled, bool down)
    {
        var own = enabled ? down ? Drawable(Kind.Down) : null : Drawable(Kind.Disabled);
        if ((own ?? Drawable(Kind.Normal)) is not { } picture)
            return null;
        VBColor? mask = UseMaskColor ? MaskColor : null;
        (Color, Color, Color)? colours = enabled || own is not null ? null
            : (ColourOf(VbSystemColor.Btnshadow), ColourOf(VbSystemColor.Btnface), ColourOf(VbSystemColor.Btnhighlight));
        if (!ReferenceEquals(drawn.Picture, picture) || !Equals(drawn.Mask, mask) || drawn.TwoColours != colours)
            drawn = (picture, mask, colours, Prepare(picture.Bitmap!, mask, colours));
        return drawn.Bitmap;
    }

    // A form must still be drawn when its picture can't be, so one that isn't read is left out here. A program that reads it is told.
    private PanelPicture? Drawable(Kind kind)
    {
        if (pictures[(int)kind] is null && saved[(int)kind] is not { Length: > 0 })
            return null;
        try
        {
            return Read(kind) is { FileBytes.Length: > 0, Bitmap: not null } picture ? picture : null;
        }
        catch (Exception e) when (e is NotImplementedException or VBRunTimeException)
        {
            return null;
        }
    }

    private Color ColourOf(VbSystemColor colour) =>
        (owner.FindResource(colour.GetKey()) as ISolidColorBrush ?? VBColor.FromSystemColor(colour).ToBrush() as ISolidColorBrush)!.Color;

    private static Bitmap Prepare(Bitmap picture, VBColor? mask, (Color Dark, Color Light, Color White)? twoColours)
    {
        if (mask is null && twoColours is null || picture.Format != PixelFormat.Bgra8888 && picture.Format != PixelFormat.Rgba8888)
            return picture;
        var (width, height) = (picture.PixelSize.Width, picture.PixelSize.Height);
        var pixels = new byte[width * height * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new PixelRect(picture.PixelSize), handle.AddrOfPinnedObject(), pixels.Length, width * 4);
        }
        finally
        {
            handle.Free();
        }
        var red = picture.Format == PixelFormat.Bgra8888 ? 2 : 0;
        if (mask is { } colour && ((ISolidColorBrush)colour.ToBrush()).Color is var clear)
            for (var at = 0; at < pixels.Length; at += 4)
                if (pixels[at + red] == clear.R && pixels[at + 1] == clear.G && pixels[at + 2 - red] == clear.B)
                    Array.Clear(pixels, at, 4);
        if (twoColours is { } two)
            pixels = InTwoColours(pixels, width, red, two.Dark, two.Light, two.White);

        var made = new WriteableBitmap(picture.PixelSize, new Vector(96, 96), picture.Format, AlphaFormat.Premul);
        using var buffer = made.Lock();
        for (var y = 0; y < height; y++)
            Marshal.Copy(pixels, y * width * 4, buffer.Address + y * buffer.RowBytes, width * 4);
        return made;
    }

    // A pixel nearer to black than to white is dark, and a clear one is light. The dark part has a white edge a pixel right of and below
    // it, where the picture has room for it (measured).
    private static byte[] InTwoColours(byte[] pixels, int width, int red, Color dark, Color light, Color white)
    {
        bool IsDark(int x, int y) => x >= 0 && y >= 0 && (y * width + x) * 4 is var at && pixels[at + 3] >= 128
            && pixels[at] + pixels[at + 1] + pixels[at + 2] < 383;
        var made = new byte[pixels.Length];
        for (var at = 0; at < made.Length; at += 4)
        {
            var (x, y) = (at / 4 % width, at / 4 / width);
            var colour = IsDark(x, y) ? dark : IsDark(x - 1, y - 1) ? white : light;
            (made[at + red], made[at + 1], made[at + 2 - red], made[at + 3]) = (colour.R, colour.G, colour.B, 255);
        }
        return made;
    }

    /// <summary>
    /// Draws it between the border and the caption, which stands at the bottom then. What doesn't fit is cut at the 2 pixel edge.
    /// </summary>
    /// <param name="text">The height of the caption's lines, 0 without a caption.</param>
    /// <param name="border">2 pixels, or 3 with the black frame round the button.</param>
    /// <param name="down">Whether the button is down, which moves its picture a pixel right and down.</param>
    internal static void Draw(DrawingContext context, Bitmap picture, Size button, double text, int border, bool down)
    {
        var (width, height, shift) = (picture.PixelSize.Width, picture.PixelSize.Height, down ? 1 : 0);
        var place = new Rect(Math.Truncate((button.Width - width) / 2) + shift,
            border + Math.Truncate((CaptionTop(button, text) - border - height) / 2) + shift, width, height);
        using (context.PushClip(new Rect(2, 2, Math.Max(0, button.Width - 4), Math.Max(0, button.Height - 4))))
            context.DrawImage(picture, new Rect(0, 0, width, height), place);
    }

    /// <summary>Where the caption's first line begins under a picture.</summary>
    internal static double CaptionTop(Size button, double text) => button.Height - 4 - text;
}
