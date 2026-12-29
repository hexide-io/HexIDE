using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using HexIDE.Imaging;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// VB6's <c>Image</c> control — a lightweight picture holder. Unlike <c>PictureBox</c> it is a windowless
/// control with no drawing methods and no ability to contain anything; the only thing it does is show a
/// picture, optionally stretched.
/// </summary>
public class VBImage : Control, ICustomHitTest
{
    protected override Type StyleKeyOverride => typeof(Control);

    public static readonly StyledProperty<byte[]?> PictureProperty =
        AvaloniaProperty.Register<VBImage, byte[]?>(nameof(Picture));

    public static readonly StyledProperty<bool> StretchProperty =
        AvaloniaProperty.Register<VBImage, bool>(nameof(Stretch));

    static VBImage()
    {
        AffectsRender<VBImage>(PictureProperty, StretchProperty, VBProps.PictureLimitProperty);
        // Before Click, so MouseUp comes first, as for a Label (#974, #861).
        AttachedEvents.AttachMouse<VBImage>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBImage>(AttachedEvents.ClickRelease.OverTheControl);
    }

    // The whole rectangle takes the pointer, picture or not, so the mouse events reach it (#974). It draws nothing a
    // hit test would otherwise find where it has no picture.
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    /// <summary>
    /// The picture, as the bytes the <c>.frx</c> record held. Decoded lazily and cached, because the same
    /// blob may be shared by several controls and decoding is not cheap.
    /// </summary>
    public byte[]? Picture
    {
        get => GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    /// <summary>
    /// True to scale the picture to the control, false to size the control to the picture. VB6's default
    /// is false, which is why an un-stretched Image is exactly as big as what it shows.
    /// </summary>
    public bool Stretch
    {
        get => GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    internal bool IsDesignerPreview { get; set; }

    private static readonly IBrush EmptyDesignerOutline = new SolidColorBrush(Color.FromRgb(100, 100, 100));

    internal VBBorder BorderStyle { get; set; }

    private VBAppearance appearance = VBAppearance._3D;

    // Set in code it changes how the border looks, and not the size (measured, #8907).
    internal VBAppearance Appearance
    {
        get => appearance;
        set
        {
            appearance = value;
            InvalidateVisual();
        }
    }

    // How wide its border is (measured, #8907).
    private int Inset => BorderStyle == VBBorder.None ? 0 : Appearance == VBAppearance.Flat ? 1 : 2;

    private PixelSize? runtimePictureSize;

    internal void SetRuntimePicture(PanelPicture? picture)
    {
        var bytes = picture?.DrawingBytes;
        runtimePictureSize = picture?.PixelSize;
        Picture = bytes;
        FitRuntimePicture();
    }

    internal void SetRuntimeStretch(bool stretch)
    {
        Stretch = stretch;
        FitRuntimePicture();
    }

    // VB6 adds a pixel on each side for a border set in code, whichever it is, and takes it away again. So a sunken one covers the
    // picture's last pixels, until the next picture fits (measured, #8907).
    internal void SetRuntimeBorderStyle(VBBorder border)
    {
        if (border != BorderStyle && !Stretch && Picture is { Length: > 0 })
        {
            var more = border == VBBorder.None ? -2 : 2;
            Width = Math.Max(0, Width + more);
            Height = Math.Max(0, Height + more);
        }
        BorderStyle = border;
        InvalidateVisual();
    }

    private void FitRuntimePicture()
    {
        // VB6 SP6 and RDC measurements: #5010. Empty pictures keep the dimensions; saved pictures load unchanged.
        if (Stretch || runtimePictureSize is not { } size) return;
        Width = size.Width + 2 * Inset;
        Height = size.Height + 2 * Inset;
    }

    private byte[]? decodedFrom;
    private long decodedLimit;
    private Bitmap? decoded;

    /// <summary>What became of the picture's last decode: too large for the limit this control has, for one (#5461).</summary>
    internal PictureDecodeOutcome PictureOutcome { get; private set; } = PictureDecodeOutcome.Undecodable;

    /// <summary>
    /// Decodes the blob to something renderable, or returns null when it cannot.
    ///
    /// The bytes are a <c>StdPicture</c> stream: a 4-byte preamble of 0x0000746C, a 4-byte size, then the
    /// image itself — an .ico, .bmp or .gif exactly as an image file would hold it, which is why handing
    /// the remainder straight to a decoder works. The layout is specified in [MS-OFORMS] §2.4.5.
    ///
    /// Anything else is passed through unchanged: a caller may reasonably hand over raw image bytes, and a
    /// blob that is neither is a picture HexIDE cannot show — which draws nothing rather than throwing,
    /// because a form must still open.
    ///
    /// A picture whose header claims more pixels than this control's limit isn't decoded at all (#5461): the
    /// designer's limit is tight, a running form's looser.
    /// </summary>
    private Bitmap? Decode()
    {
        var bytes = Picture;
        if (bytes is null || bytes.Length == 0)
        {
            PictureOutcome = PictureDecodeOutcome.Undecodable;
            return null;
        }
        var limit = VBProps.GetPictureLimit(this);
        if (ReferenceEquals(bytes, decodedFrom) && limit == decodedLimit) return decoded;

        decodedFrom = bytes;
        decodedLimit = limit;
        decoded = null;
        // Two layers to step over, in order: the .frx record's own framing, then the StdPicture
        // preamble inside it. The bytes are held as the record verbatim so the writer can put them
        // back untouched, which means a reader has to peel both.
        var offset = FrxDeserializer.PayloadOffset(bytes);
        offset += StdPictureHeaderLength(bytes, offset);
        // An unsupported codec (VB6 files carry .ico and .wmf freely) or a malformed blob is Undecodable: the picture
        // is missing, not the form.
        PictureOutcome = offset >= bytes.Length
            ? PictureDecodeOutcome.Undecodable
            : FrxImageHelper.DecodeImage(bytes[offset..], limit, out decoded);
        return decoded;
    }

    /// <summary>
    /// How many bytes to skip before the image itself: 8 for a StdPicture stream, 0 for anything else.
    /// </summary>
    internal static int StdPictureHeaderLength(byte[] bytes, int from = 0) =>
        HexIDE.Imaging.FrxImageHelper.StdPictureHeaderLength(bytes, from);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Inset > 0)
            FrameEdge.Border(context, new Rect(Bounds.Size), isSunken: Inset == 2);
        if (Decode() is not { } bitmap)
        {
            if (PictureOutcome == PictureDecodeOutcome.TooLarge)
            {
                TooLargePicture.Draw(context, default);
                return;
            }
            // VB6 SP6's empty Image: oracle PR #5225 (#860). Invalid pictures keep their existing behaviour.
            if (IsDesignerPreview && Inset == 0 && (Picture is null || Picture.Length == 0) && Bounds.Width >= 1 && Bounds.Height >= 1)
            {
                for (var x = 0d; x < Bounds.Width; x += 6)
                {
                    var width = Math.Min(3, Bounds.Width - x);
                    context.DrawRectangle(EmptyDesignerOutline, null, new Rect(x, 0, width, 1));
                    context.DrawRectangle(EmptyDesignerOutline, null, new Rect(x, Bounds.Height - 1, width, 1));
                }
                for (var y = 0d; y < Bounds.Height; y += 6)
                {
                    var height = Math.Min(3, Bounds.Height - y);
                    context.DrawRectangle(EmptyDesignerOutline, null, new Rect(0, y, 1, height));
                    context.DrawRectangle(EmptyDesignerOutline, null, new Rect(Bounds.Width - 1, y, 1, height));
                }
            }
            return;
        }

        var source = new Rect(bitmap.Size);
        // Stretch fills the control; otherwise the picture is drawn at its own size from the top-left and
        // clipped by the control, which is what VB6 does when the control is smaller than the image.
        double across = Bounds.Width - 2 * Inset, down = Bounds.Height - 2 * Inset;
        if (across <= 0 || down <= 0) return;
        var destination = new Rect(Inset, Inset, across, down);
        if (!Stretch)
        {
            destination = destination.WithWidth(Math.Min(bitmap.Size.Width, across)).WithHeight(Math.Min(bitmap.Size.Height, down));
            source = new Rect(destination.Size);
        }

        context.DrawImage(bitmap, source, destination);
    }
}
