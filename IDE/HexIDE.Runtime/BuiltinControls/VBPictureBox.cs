using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.Serialization;
using HexIDE.Imaging;
using HexIDE.Runtime.AvaloniaInterop;

namespace HexIDE.Runtime.BuiltinControls;

public class VBPictureBox : TemplatedControl, IVBContainerControl
{
    /// <summary>
    /// The Canvas this PictureBox's contained controls live on — the same owned-property seam VBFrame uses,
    /// and for the same reason: children are placed before any template has been applied, so there is no
    /// part to look up at the moment they arrive.
    ///
    /// Unlike a Frame's, this host sits INSIDE the border decorator, so its origin is the client origin by
    /// construction rather than by arithmetic that could drift from what is drawn.
    /// </summary>
    public static readonly StyledProperty<Canvas?> ChildHostProperty =
        AvaloniaProperty.Register<VBPictureBox, Canvas?>(nameof(ChildHost));

    public Canvas? ChildHost
    {
        get => GetValue(ChildHostProperty);
        set
        {
            SetValue(ChildHostProperty, value);
            if (value is not null)
                VBEnabled.SetOwner(value, this);
        }
    }

    /// <summary>
    /// How the border is drawn, translated from VB6's <c>BorderStyle</c> and <c>Appearance</c> by the
    /// component class. Runtime changes to <c>BorderStyle</c> on an AutoSize box with a picture use the
    /// same translation with the saved <c>Appearance</c> (#922). The previous template hardcoded
    /// <c>Sunken</c>/<c>2</c>, which drew a 3-D border around a PictureBox the file said was flat and borderless.
    /// </summary>
    public static readonly StyledProperty<ClassicBorderStyle> ClientBorderStyleProperty =
        AvaloniaProperty.Register<VBPictureBox, ClassicBorderStyle>(nameof(ClientBorderStyle), ClassicBorderStyle.Sunken);

    public ClassicBorderStyle ClientBorderStyle
    {
        get => GetValue(ClientBorderStyleProperty);
        set => SetValue(ClientBorderStyleProperty, value);
    }

    /// <summary>
    /// The border's thickness, which is also the client inset — one number, because the decorator insets its
    /// child by exactly what it draws. That is the whole point of hosting children inside it: the offset a
    /// contained control is laid out at cannot disagree with the border the user can see.
    /// </summary>
    public static readonly StyledProperty<Thickness> ClientInsetProperty =
        AvaloniaProperty.Register<VBPictureBox, Thickness>(nameof(ClientInset), new Thickness(2));

    public Thickness ClientInset
    {
        get => GetValue(ClientInsetProperty);
        set => SetValue(ClientInsetProperty, value);
    }

    public static readonly StyledProperty<byte[]?> PictureDataProperty =
        AvaloniaProperty.Register<VBPictureBox, byte[]?>(nameof(PictureData));

    public static readonly StyledProperty<IImage?> PictureProperty =
        AvaloniaProperty.Register<VBPictureBox, IImage?>(nameof(Picture));

    public bool AutoSize { get; set; }
    internal VBBorder BorderStyle { get; private set; } = VBBorder.FixedSingle;
    internal VBAppearance Appearance { get; private set; } = VBAppearance._3D;
    /// <summary>Whether its form's file leaves it unaligned. <see cref="LoadedAlign"/> can't say for a box inside another control.</summary>
    internal bool IsSavedUnaligned { get; init; }
    internal VBAlign? LoadedAlign { get; set; }
    internal bool IsInFrame => Parent is Canvas host && VBEnabled.ContainerOrParent(host) is VBFrame;
    private bool pictureClearedWithNothing;

    // During Load a box in a Frame isn't in its form's tree yet, so the form that declares it answers.
    private IFormView? OwningForm => RuntimePaint.Form(this) ?? FormRoot.View((ControlEvents.DeclaringRoot(this) as VBWindowContext)?.Window);
    private bool IsOnMdiForm => OwningForm is MdiChildFrame or { Context.IsMdiForm: true };

    // Where #922 measured clearing the picture: an ordinary form's box that isn't aligned, or is at its top.
    private bool IsWhereMeasured => !IsOnMdiForm && (LoadedAlign == VBAlign.vbNone || LoadedAlign is null && IsSavedUnaligned
        || LoadedAlign == VBAlign.vbAlignTop && FormPictureBoxLayout.Of(this) is not null);

    /// <summary>The picture as a program reads it, by name or as the box's own value.</summary>
    /// <exception cref="NotImplementedException">It was cleared with Nothing, after which VB6's answer isn't measured.</exception>
    internal byte[]? PictureForProgram => !pictureClearedWithNothing ? PictureData
        : throw new NotImplementedException("Reading PictureBox.Picture after Set Picture = Nothing is not implemented (#922)");

    private bool applyingBounds;

    // VB6 raises Resize when this changes, in whole pixels, and not when the outer size does: from 1500 twips, 1493 to 1507 raise none, and
    // neither does a flat box that goes from 15 to 30, which has no room inside either way (measured, #9117).
    private (double Width, double Height) Inside => RuntimeScale.PictureInside(Width, Height, ClientInset);

    // Move and AutoSize set both dimensions before the one Resize. Its handler can resize the box again (#9117).
    internal IDisposable ResizeOnce()
    {
        applyingBounds = true;
        return new ResizeScope(this, Inside, Width, Height);
    }

    private sealed class ResizeScope(VBPictureBox box, (double, double) inside, double width, double height) : IDisposable
    {
        public void Dispose()
        {
            box.applyingBounds = false;
            if (box.Inside != inside)
                box.Resized(box.Width > width || box.Height > height);
        }
    }

    internal void SetAlignedBounds(Rect bounds)
    {
        applyingBounds = true;
        try
        {
            Canvas.SetLeft(this, bounds.X);
            Canvas.SetTop(this, bounds.Y);
            Width = bounds.Width;
            Height = bounds.Height;
        }
        finally
        {
            applyingBounds = false;
        }
    }

    public byte[]? PictureData
    {
        get => GetValue(PictureDataProperty);
        set
        {
            // Validate before replacing the picture. Initial loading sets AutoSize afterwards (#922).
            if (AutoSize)
                MdiFormLayout.Of(this)?.RefuseRightBoxChange(this, "AutoSize");
            var size = AutoSize ? PictureBoxComponentClass.AutoSizePixels(value, ClientBorderStyle) : null;
            pictureClearedWithNothing = false;
            SetValue(PictureDataProperty, value);
            ApplyAutoSize(size);
        }
    }

    internal bool TryClearRuntimePicture()
    {
        if (!IsWhereMeasured)
            return false;
        PictureData = null;
        pictureClearedWithNothing = true;
        return true;
    }

    internal void SetRuntimeAutoSize(bool value)
    {
        MdiFormLayout.Of(this)?.RefuseRightBoxChange(this, "AutoSize");
        var size = value && !AutoSize ? PictureBoxComponentClass.AutoSizePixels(PictureData, ClientBorderStyle) : null;
        AutoSize = value;
        ApplyAutoSize(size);
    }

    internal void SetBorder(VBBorder border, VBAppearance appearance)
    {
        var (style, inset) = PictureBoxComponentClass.ClientBorder(border, appearance);
        var refit = AutoSize && border != BorderStyle;
        var size = refit ? PictureBoxComponentClass.AutoSizePixels(PictureData, style) : null;
        BorderStyle = border;
        Appearance = appearance;
        ClientBorderStyle = style;
        if (ClientInset == inset)
            return;
        var before = Inside;
        ClientInset = inset;
        // The client changes first. On a fitted box the new outer size raises a second Resize (#922).
        if (Inside != before)
            Resized(grew: false);
        ApplyAutoSize(size);
    }

    private void ApplyAutoSize(Size? size)
    {
        if (size is not { } fitted)
            return;
        if (FormPictureBoxLayout.Of(this)?.TryFitTopBox(this, fitted.Height) == true)
            return;
        using var resize = ResizeOnce();
        Width = fitted.Width;
        Height = fitted.Height;
    }

    public IImage? Picture
    {
        get => GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    static VBPictureBox()
    {
        // Before Click, so MouseUp comes first, as VB6 raises them (#974).
        AttachedEvents.AttachMouse<VBPictureBox>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBPictureBox>(AttachedEvents.ClickRelease.OverTheControl);
        // A PictureBox takes the focus, whether or not it holds controls (measured, #1101).
        FocusableProperty.OverrideDefaultValue<VBPictureBox>(true);
        AttachedEvents.AttachFocusEvents<VBPictureBox>();
        ControlKeyEvents.Attach<VBPictureBox>();
        PictureDataProperty.Changed.AddClassHandler<VBPictureBox>((box, _) => box.OnPictureDataChanged());
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // A picture is decoded as it's set, before the control is placed, so under the preview limit. Placed on a running
        // form, the control inherits the run's limit and decodes again a picture that was too large before (#5461).
        if (change.Property == VBProps.PictureLimitProperty && PictureOutcome == PictureDecodeOutcome.TooLarge)
        {
            OnPictureDataChanged();
            return;
        }
        if (applyingBounds || (change.Property != WidthProperty && change.Property != HeightProperty))
            return;
        var old = change.GetOldValue<double>();
        var before = change.Property == WidthProperty ? RuntimeScale.PictureInside(old, Height, ClientInset) : RuntimeScale.PictureInside(Width, old, ClientInset);
        if (Inside != before)
            Resized(change.GetNewValue<double>() > old);
    }

    private void Resized(bool grew)
    {
        if (OwningForm is not { } form)
            return;
        var shown = form.IsShown;
        this.ExecuteSub(RuntimePaint.ResizeEvent);
        if (shown && grew)
            RuntimePaint.Post(this);
    }

    /// <summary>What became of the picture's last decode: too large for the limit this control has, for one (#5461).</summary>
    internal PictureDecodeOutcome PictureOutcome { get; private set; } = PictureDecodeOutcome.Undecodable;

    private void OnPictureDataChanged()
    {
        // A PNG comes only from RDCore's LoadPicture, in a run that takes its additions (#4967).
        PictureOutcome = FrxImageHelper.Decode(PictureData, VBProps.GetPictureLimit(this), out var bmp,
            png: VBProps.GetRDCoreAdditions(this));
        SetValue(PictureProperty, PictureOutcome == PictureDecodeOutcome.TooLarge ? TooLargePicture.Instance : bmp);
    }
}
