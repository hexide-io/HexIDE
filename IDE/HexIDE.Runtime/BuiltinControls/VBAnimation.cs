using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Media;

namespace HexIDE.Runtime.BuiltinControls;

// MSCOMCT2 Animation, groups 1–2 of the VB6 SP6 native/p-code measurements (#1096).
public sealed class VBAnimation : Control, ICSharpPropertyBag, ICustomHitTest
{
    private AnimationClip? clip;
    private WriteableBitmap? frameBitmap;
    private Size? windowSize;
    private readonly DispatcherTimer timer = new();
    private bool autoPlay, center;
    private int backStyle, dropMode;
    private long backColor = unchecked((int)0x8000000F);
    private int endFrame, firstFrame;
    private double repeats;
    private Task decoding = Task.CompletedTask;
    private CancellationTokenSource? seekCancellation;
    private int seekGeneration;
    private bool playAfterSeek;
    private InputElement? pointerParent;
    internal int CurrentFrame { get; private set; }
    internal bool IsPlaying => timer.IsEnabled;
    internal TimeSpan FrameDuration => timer.Interval;
    internal AnimationClip? LoadedClip => clip;
    internal Task Seeking { get; private set; } = Task.CompletedTask;

    static VBAnimation()
    {
        // Group 2: MouseDown precedes focus; a double click has no second MouseUp (#1096).
        AttachedEvents.AttachMouse<VBAnimation>(AttachedEvents.DblClick.InPlaceOfMouseDown, suppressSecondMouseUp: true);
        AttachedEvents.AttachFocusEvents<VBAnimation>();
        PointerPressedEvent.AddClassHandler<VBAnimation>((control, e) =>
        {
            if (AttachedEvents.OwnsThePointerEvent(control, e.Source)
                && e.GetCurrentPoint(control).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                control.Focus(NavigationMethod.Pointer, e.KeyModifiers);
        }, handledEventsToo: true);
        AttachedEvents.AttachClick<VBAnimation>(AttachedEvents.ClickRelease.OverTheControl);
    }

    // The OCX resizes its window without updating the extender's Width and Height (#1096 group 2).
    protected override Size MeasureCore(Size availableSize) => windowSize ?? base.MeasureCore(availableSize);

    protected override void ArrangeCore(Rect finalRect)
    {
        base.ArrangeCore(finalRect);
        if (windowSize is { } size) Bounds = new Rect(finalRect.Position, size);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var area = new Rect(Bounds.Size);
        using var clipScope = context.PushClip(area);
        context.FillRectangle(VBColor.FromOle(backColor).ToBrush(), area);
        if (clip is null || frameBitmap is null) return;
        var destination = new Rect(center ? (Bounds.Width - clip.Width) / 2 : 0,
            center ? (Bounds.Height - clip.Height) / 2 : 0, clip.Width, clip.Height);
        context.DrawImage(frameBitmap, new Rect(0, 0, clip.Width, clip.Height), destination);
    }

    private void ShowFrame()
    {
        if (clip is null) return;
        frameBitmap ??= new WriteableBitmap(new PixelSize(clip.Width, clip.Height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        // A row at a time through one row's buffer, so showing a frame holds no second copy of it (#6471).
        var pixels = clip.Frame(CurrentFrame);
        var key = clip.BackgroundKey;
        var row = new byte[clip.Width * 4];
        using (var buffer = frameBitmap.Lock())
            for (int y = 0; y < clip.Height; y++)
            {
                pixels.Slice(y * row.Length, row.Length).CopyTo(row);
                if (backStyle == 0)
                    for (int i = 0; i < row.Length; i += 4)
                        if (row[i] == key.Blue && row[i + 1] == key.Green && row[i + 2] == key.Red)
                            row[i + 3] = 0;
                Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
            }
        InvalidateVisual();
    }

    private void ClearFrame()
    {
        frameBitmap?.Dispose();
        frameBitmap = null;
        InvalidateVisual();
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        pointerParent = this.GetVisualParent() as InputElement;
        pointerParent?.AddHandler(PointerPressedEvent, BeforePointerFocus, RoutingStrategies.Tunnel);
    }

    private void BeforePointerFocus(object? sender, PointerPressedEventArgs e)
    {
        // FocusManager runs at the source during tunnelling. Defer its focus change until after MouseDown.
        if (AttachedEvents.OwnsThePointerEvent(this, e.Source)) e.Handled = true;
    }

    public VBAnimation()
    {
        Focusable = true;
        Tag = "";
        timer.Tick += (_, _) => AdvanceFrame();
    }

    internal void AdvanceFrame()
    {
        if (clip is null || !IsPlaying) return;
        if (CurrentFrame < endFrame) CurrentFrame++;
        else if (repeats < 0 || repeats > 1)
        {
            if (repeats > 1) repeats--;
            CurrentFrame = firstFrame;
        }
        else timer.Stop();
        ShowFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        pointerParent?.RemoveHandler(PointerPressedEvent, BeforePointerFocus);
        pointerParent = null;
        Stop();
        base.OnDetachedFromVisualTree(e);
    }

    internal Vb6Value Call(string method, IReadOnlyList<Vb6Value> args)
    {
        switch (method.ToLowerInvariant())
        {
            case "open":
                if (args.Count != 1 || args[0].Type != Vb6Value.ValueType.String) throw Unimplemented("Open arguments");
                Open((string)args[0].WithoutOddBytes("VBAnimation argument").Value!);
                break;
            case "play": Play(args); break;
            case "stop":
                if (args.Count != 0) throw Unimplemented("Stop arguments");
                Stop();
                break;
            case "close":
                if (args.Count != 0) throw Unimplemented("Close arguments");
                timer.Stop();
                CancelSeek();
                if (clip is not null)
                {
                    Width = Height = 0;
                    windowSize = new Size(0, 0);
                    InvalidateMeasure();
                }
                ClearFrame();
                clip = null;
                break;
            default: throw Unimplemented(method);
        }
        return Vb6Value.Nothing;
    }

    private void Open(string filename)
    {
        timer.Stop();
        CancelSeek();
        ClearFrame();
        var replacing = clip is not null;
        clip = null;
        if (filename.Length == 0) throw Error(52, "Bad file name or number");
        if (!File.Exists(filename)) throw new VBRunTimeException(VBStandardError.FileNotFound);
        try { clip = AnimationClip.Read(File.ReadAllBytes(filename)); }
        catch (AnimationClipException e)
        {
            throw Error(e.ErrorNumber, e.ErrorNumber == 35752 ? "Unable to open AVI file"
                : "Automation error / The object invoked has disconnected from its clients");
        }
        windowSize = center ? null : new Size(clip.Width, clip.Height);
        InvalidateMeasure();
        CurrentFrame = 0;
        timer.Interval = clip.FrameDuration;
        if (autoPlay)
        {
            if (replacing) Width = Height = 0;
            Play([]);
        }
    }

    private void Play(IReadOnlyList<Vb6Value> args)
    {
        if (clip is null) throw Error(35755, "Must open AVI file first");
        if (args.Count > 3) throw Unimplemented("Play arguments");
        var count = Number(args, 0, -1);
        var start = Number(args, 1, 0);
        var end = Number(args, 2, -1);
        if (start < 0) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (start != Math.Truncate(start) || end != Math.Truncate(end)) throw Unimplemented("fractional frame conversion");
        if (count < 0 && count != -1 || end < -1) throw Unimplemented("Play range");
        timer.Stop();
        firstFrame = (int)Math.Min(start, clip.FrameCount - 1);
        endFrame = end == -1 ? clip.FrameCount - 1 : (int)Math.Min(end, clip.FrameCount - 1);
        CurrentFrame = firstFrame;
        repeats = count;
        Seek(clip, firstFrame, count != 1 && firstFrame < endFrame);
    }

    private void Stop()
    {
        playAfterSeek = false;
        timer.Stop();
    }

    // Open and Close needn't wait for a seek's decode: it holds its own reference to its clip, and nothing frees or
    // reuses a clip's buffers. They drop the field, and the bumped counter drops the seek's landing.
    private void CancelSeek()
    {
        seekGeneration++;
        seekCancellation?.Cancel();
        seekCancellation = null;
    }

    private void Seek(AnimationClip clip, int start, bool markFirstFrame)
    {
        CancelSeek();
        playAfterSeek = true;
        var cancellation = seekCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var previous = decoding;
        var decodeTo = SeekDecode;
        decoding = Task.Run(async () =>
        {
            // The previous seek owns the clip until its background step ends.
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            try
            {
                token.ThrowIfCancellationRequested();
                decodeTo(clip, start, markFirstFrame, token);
            }
            catch (OperationCanceledException) { }
        });
        var landed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Seeking = landed.Task;
        _ = PostSeekLanding(decoding, cancellation, seekGeneration, landed);
    }

    /// <summary>A seek's background step. Tests swap it for one that throws (#6502).</summary>
    internal Action<AnimationClip, int, bool, CancellationToken> SeekDecode { get; set; } = DecodeTo;

    private static void DecodeTo(AnimationClip clip, int start, bool markFirstFrame, CancellationToken cancel)
    {
        // A range that repeats comes back to its first frame each time: keep a copy, rather than decode up to it again.
        if (markFirstFrame) clip.Mark(start, cancel);
        clip.Frame(start, cancel);
    }

    private async Task PostSeekLanding(Task decode, CancellationTokenSource cancellation, int generation,
        TaskCompletionSource landed)
    {
        await decode.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                cancellation.Dispose();
                // No VB code is on the stack here, so a decode's exception mustn't escape: thrown from a posted callback,
                // it would end the IDE (#643). Log it, and show no frame (#6502).
                var failure = decode.Exception?.GetBaseException();
                if (failure is not null) Serilog.Log.Error(failure, "An Animation's seek to its start frame failed");
                if (generation != seekGeneration) return;
                seekCancellation = null;
                if (failure is not null)
                {
                    ClearFrame();
                    return;
                }
                ShowFrame();
                if (playAfterSeek && firstFrame < endFrame) timer.Start();
            }
            finally { landed.SetResult(); }
        });
    }

    private static double Number(IReadOnlyList<Vb6Value> args, int index, double fallback)
    {
        if (index >= args.Count || args[index].IsMissing) return fallback;
        var value = args[index];
        if (value.IsNull) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (value.Type == Vb6Value.ValueType.String)
        {
            if (!double.TryParse((string)value.WithoutOddBytes("VBAnimation text use").Value!, System.Globalization.NumberStyles.Float,
                    VbLocale.Current, out _)) throw new VBRunTimeException(VBStandardError.TypeMismatch);
            throw Unimplemented("numeric String conversion");
        }
        if (value.Type != Vb6Value.ValueType.Integer && value.Type != Vb6Value.ValueType.Long && value.Type != Vb6Value.ValueType.Single && value.Type != Vb6Value.ValueType.Double)
            throw Unimplemented("numeric conversion");
        return Convert.ToDouble(value.Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    internal void LoadProperties(List<(string Property, Vb6Value Value)> properties)
    {
        foreach (var (property, value) in properties)
        {
            double Pixels() => Convert.ToDouble(value.Value, CultureInfo.InvariantCulture) / 15;
            switch (property.ToLowerInvariant())
            {
                case "center": center = Boolean(value); break;
                case "backstyle": backStyle = (int)Number([value], 0, 0); break;
                case "backcolor": backColor = Convert.ToInt64(value.Value, CultureInfo.InvariantCulture); break;
                case "autoplay" or "enabled" or "oledropmode": TrySetProperty(property, value); break;
                case "left": Canvas.SetLeft(this, Pixels()); break;
                case "top": Canvas.SetTop(this, Pixels()); break;
                case "width": Width = Pixels(); break;
                case "height": Height = Pixels(); break;
                case "tabindex": Avalonia.Input.KeyboardNavigation.SetTabIndex(this, Convert.ToInt32(value.Value, CultureInfo.InvariantCulture)); break;
                case "visible": IsVisible = Boolean(value); break;
                case "_version" or "_extentx" or "_extenty" or "fullwidth" or "fullheight": break;
                default: throw Unimplemented("saved " + property);
            }
        }
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        // #7691: whether Enabled reads through a disabled container is unmeasured for an Animation. An UpDown's
        // and a FlatScrollBar's do (#7537).
        value = name.ToLowerInvariant() switch
        {
            "autoplay" => new Vb6Value(autoPlay), "center" => new Vb6Value(center),
            "backstyle" => new Vb6Value((long)backStyle), "enabled" => new Vb6Value(IsEnabled),
            "backcolor" => new Vb6Value(backColor), "oledropmode" => new Vb6Value((long)dropMode),
            "causesvalidation" => new Vb6Value(true), "helpcontextid" => new Vb6Value(0L),
            "hwnd" or "oledrag" or "aboutbox" => throw Unimplemented(name),
            _ => default,
        };
        return name.ToLowerInvariant() is "autoplay" or "center" or "backstyle" or "enabled" or "backcolor"
            or "oledropmode" or "causesvalidation" or "helpcontextid";
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "autoplay": autoPlay = Boolean(value); break;
            case "enabled": IsEnabled = Boolean(value); break;
            case "center" or "backstyle": throw Error(382, "Set not supported at runtime");
            case "hwnd": throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            case "oledropmode":
                var mode = Number([value], 0, 0);
                if (mode is not (0 or 1)) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                dropMode = (int)mode;
                break;
            case "backcolor" or "causesvalidation" or "helpcontextid" or "oledrag" or "aboutbox": throw Unimplemented(name);
            default: return false;
        }
        return true;
    }

    private static bool Boolean(Vb6Value value)
    {
        if (value.Type == Vb6Value.ValueType.Boolean) return (bool)value.Value!;
        if (value.Type != Vb6Value.ValueType.Integer && value.Type != Vb6Value.ValueType.Long
            && value.Type != Vb6Value.ValueType.Single && value.Type != Vb6Value.ValueType.Double)
            throw Unimplemented("Boolean conversion");
        return Number([value], 0, 0) != 0;
    }
    private static VBRunTimeException Error(int number, string description) => new(new VBStandardError(number, description));
    private static NotImplementedException Unimplemented(string member) => new($"Animation {member} is not implemented (#1096)");
}
