using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Utils;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A UserControl's own members, in its own code: <c>UserControl.BackColor</c>, and <c>BackColor</c> with nothing in front, which VB6 takes as the same
/// (#7123, measured: docs/vb6-fidelity-oracle/a-usercontrols-own-members.md). Which names those are is VB6's own list, <see cref="VB6FormMembers"/>.
/// One that isn't here is refused by name.
/// </summary>
internal sealed partial class VBUserControl
{
    private bool sited, beforeContents;
    // Its own, from its own file. The one the form gives it is another, which Extender.Tag and u1.Tag read (measured, #9085).
    private string ownTag = "";
    // The template of an element Load is making: ReadProperties already sees its size (measured).
    private Control? loadedLike;

    internal Vb6Value ReadOwn(string name)
    {
        if (RuntimeScale.TryGet(this, name, out var value) || RuntimeDrawing.TryGet(this, name, out value) || FontMembers.TryGet(this, name, out value))
            return value;
        switch (name.ToLowerInvariant())
        {
            case "containedcontrols": return new Vb6Value(new ContainedControls(this));
            case "accesskeys": return new Vb6Value(AccessKeys);
            case "tag": return new Vb6Value(ownTag);
            case "ambient": return new Vb6Value(ambient);
            case "extender": return Context!.ExecutionContext.State[extenderSlot];
            case "font": return new Vb6Value(ControlFont.Get(this));
            case "backcolor": return new Vb6Value((long)backColor.ToOle());
            case "forecolor": return new Vb6Value((long)foreColor.ToOle());
            case "backstyle": return new Vb6Value((int)backStyle);
            case "borderstyle": return new Vb6Value(borderStyle);
            case "appearance": return new Vb6Value(appearance);
            case "enabled": return new Vb6Value(IsEnabled);
            // Never Nothing: with no icon it's a Picture whose Handle is 0 (measured).
            case "mouseicon":
                return new Vb6Value(Context!.FormInstance!.FormMouseIconPicture ??= FormMembers.SavedMouseIcon(Context.FormInstance, VBLoader.FormComponentOf(definition)));
            case "name": return new Vb6Value(Context!.FormInstance!.ClassName);
            case "hasdc": return new Vb6Value(true);
            // In twips, whatever the form's own ScaleMode.
            case "width": return new Vb6Value((float)(((loadedLike as VBUserControl) ?? this).OwnSize.Width * VBScaleModeExtensions.PixelToTwips));
            case "height": return new Vb6Value((float)(((loadedLike as VBUserControl) ?? this).OwnSize.Height * VBScaleModeExtensions.PixelToTwips));
            case "mousepointer" when AvaloniaInteroperability.TryGet(this, VBProperties.MousePointerProperty, out value): return value;
            case "parent" when !sited: throw new VBRunTimeException(new VBStandardError(398, "Client Site not available"));
            case "parent" when eventContainer is { } parent: return Vb6Value.NewObject(parent);
            case "controls" when Context!.FormInstance!.Controls is { } controls: return new Vb6Value(controls);
            case "count" when Context!.FormInstance!.Controls is { } controls: return new Vb6Value(controls.All.Count());
            default: throw Refused(name);
        }
    }

    internal void WriteOwn(string name, Vb6Value value)
    {
        if (RuntimeScale.TrySet(this, name, value) || FontMembers.TrySet(this, name, value))
            return;
        if (RuntimeDrawing.TrySet(this, name, value))
            return;
        switch (name.ToLowerInvariant())
        {
            case "extender": throw Extender.Refused("Assignment to Extender");
            case "backcolor":
                void Assign() => SetBackColor(VBColor.FromOle(AvaloniaInteroperability.OleColor(value)));
                if (RuntimeDrawing.Of(this) is { } drawing) drawing.ChangeBackColor(value, Assign);
                else Assign();
                break;
            case "forecolor": SetForeColor(VBColor.FromOle(AvaloniaInteroperability.OleColor(value))); break;
            case "backstyle":
                backStyle = (BackStyles)ZeroOrOne(value);
                ApplyBackground();
                break;
            case "borderstyle":
                SetBorderStyle(ZeroOrOne(value));
                break;
            case "appearance":
                SetAppearance(ZeroOrOne(value));
                break;
            case "mouseicon":
                FormMembers.WriteMouseIcon(Context!.FormInstance!, value, directOperand: false);
                break;
            case "enabled":
                IsEnabled = (bool)AvaloniaInteroperability.ConvertForAssignment(VBProperties.EnabledProperty, value)!;
                break;
            case "mousepointer":
                AvaloniaInteroperability.TrySet(this, VBProperties.MousePointerProperty, value);
                break;
            case "width": SetOwnSize(Pixels(value, VBStandardError.InvalidPropertyValue), OwnSize.Height); break;
            case "height": SetOwnSize(OwnSize.Width, Pixels(value, VBStandardError.InvalidPropertyValue)); break;
            case "tag": ownTag = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).Value!; break;
            case "accesskeys":
                AccessKeys = value.WithoutOddBytes("VBUserControl text use").Type == Vb6Value.ValueType.String
                    ? (string)value.Value! : throw new NotImplementedException("UserControl.AccessKeys conversion is not measured (#7123)");
                break;
            default: throw Refused(name);
        }
    }

    internal Vb6Value CallOwn(string name, IReadOnlyList<Vb6Value> args)
    {
        if (name.Equals("Extender", StringComparison.OrdinalIgnoreCase))
            throw Extender.Refused("Extender as a method");
        // #6555 applies the measured bare PropertyChanged no-op (#4741) to the qualified call.
        if (name.Equals("PropertyChanged", StringComparison.OrdinalIgnoreCase) && args.Count <= 1)
            return Vb6Value.Nothing;
        if (RuntimeDrawing.IsMethod(name))
        {
            // The Paint it runs is the one that was still to come, too. One that the handler asks for comes after it (measured).
            if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase))
                (painted, paintAll) = (OwnSize, false);
            return RuntimeDrawing.Call(this, name, args);
        }
        if (name.Equals("Size", StringComparison.OrdinalIgnoreCase) && args.Count == 2)
        {
            // One Resize for the two, and 5 for a negative one, where Width and Height raise 380 (measured).
            SetOwnSize(Pixels(args[0], VBStandardError.InvalidProcedureCall), Pixels(args[1], VBStandardError.InvalidProcedureCall));
            return Vb6Value.Nothing;
        }
        if (name.Equals("SetFocus", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
            return AvaloniaMethodsInteroperability.Call(this, name, args);
        throw Refused(name);
    }

    /// <summary><c>Set UserControl.name = value</c>, but for its Font.</summary>
    internal void SetOwn(string name, Vb6Value value)
    {
        CheckOwn(name);
        if (!name.Equals("MouseIcon", StringComparison.OrdinalIgnoreCase))
            throw Refused(name);
        FormMembers.WriteMouseIcon(Context!.FormInstance!, value, directOperand: false);
    }

    /// <summary>Whether <c>UserControl.name</c> compiles: VB6's own list, and the names HexIDE's checks add.</summary>
    internal static void CheckOwn(string name)
    {
        if (!VB6FormMembers.TryGetUserControl(name, out _))
            throw new VBMethodOrDataMemberNotFoundException(name, Vb6Value.ValueType.CSharpProxyObject);
    }

    private static NotImplementedException Refused(string name) => new($"UserControl.{name} is not implemented (#7123)");

    // An Integer, half to even, and 380 for any but 0 and 1 (measured).
    private static int ZeroOrOne(Vb6Value value)
    {
        var number = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value);
        return number is 0 or 1 ? number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    // Twips to the nearest whole pixel (measured: 3007 is 3000, and 2408 is 2415).
    private static double Pixels(Vb6Value value, VBStandardError negative)
    {
        var twips = Convert.ToDouble(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value);
        return twips >= 0 ? Math.Round(twips / VBScaleModeExtensions.PixelToTwips) : throw new VBRunTimeException(negative);
    }

    // Its own size is whole pixels, and the form's Width and Height keep the twips they were given. Placed or moved, each of its edges goes to a whole pixel,
    // so that 100 twips more to the left can make it a pixel wider. Given a Width or a Height alone, its size is rounded instead (measured, #7123).
    private (double Width, double Height, Avalonia.Size Own) sized;

    /// <summary>What its own Width and Height read, in pixels: whole ones, whatever the form gave it.</summary>
    internal Avalonia.Size OwnSize => sized.Width.Equals(Width) && sized.Height.Equals(Height) ? sized.Own : BetweenEdges();

    private Avalonia.Size BetweenEdges()
    {
        double left = Canvas.GetLeft(this).OrZero(), top = Canvas.GetTop(this).OrZero();
        return new(Math.Round(left + Width) - Math.Round(left), Math.Round(top + Height) - Math.Round(top));
    }

    internal void SetRuntimeLeft(double left)
    {
        using var moving = Moving();
        Canvas.SetLeft(this, left);
    }

    internal void SetRuntimeTop(double top)
    {
        using var moving = Moving();
        Canvas.SetTop(this, top);
    }

    // Its own Width and Height. A new size puts its corner on a whole pixel too, and nothing happens when it's the size it has (measured).
    private void SetOwnSize(double width, double height)
    {
        if (OwnSize == new Avalonia.Size(width, height))
            return;
        Canvas.SetLeft(this, Math.Round(Canvas.GetLeft(this).OrZero()));
        Canvas.SetTop(this, Math.Round(Canvas.GetTop(this).OrZero()));
        (Width, Height) = (width, height);
        Resized();
    }

    // Resize is for a new size in whole pixels. Made larger by the form it has its Paint, though its Resize makes it small again (measured).
    private void SetFormSize(double width, double height)
    {
        if (holdingResize)
        {
            (Width, Height) = (width, height);
            return;
        }
        // The size it has, to the twip: nothing happens, though the one it has in pixels came from its edges (measured).
        if (Twips(width) == Twips(Width) && Twips(height) == Twips(Height))
            return;
        Take(width, height, new(Math.Round(width), Math.Round(height)), OwnSize);
    }

    private static double Twips(double pixels) => Math.Round(pixels * VBScaleModeExtensions.PixelToTwips);

    private void Take(double width, double height, Avalonia.Size own, Avalonia.Size before)
    {
        (Width, Height) = (width, height);
        sized = (width, height, own);
        if (own != before)
            Resized(repaint: own.Width > before.Width || own.Height > before.Height);
    }

    // Resize runs inside the statement. Paint comes once it's over, if there's then more to paint than there was (measured).
    private void Resized(bool repaint = false)
    {
        if (!containerEventsConnected)
            return;
        RuntimeDrawing.Of(this)?.Resized();
        ExecuteSub("UserControl_Resize");
        PostPaint(repaint);
    }

    private bool holdingResize;

    /// <summary>A Move, until disposed, that raises one Resize at most. Null inside another.</summary>
    internal IDisposable? Moving()
    {
        if (holdingResize)
            return null;
        holdingResize = true;
        return new Held(this, OwnSize);
    }

    private sealed class Held(VBUserControl control, Avalonia.Size before) : IDisposable
    {
        public void Dispose()
        {
            control.holdingResize = false;
            control.Take(control.Width, control.Height, control.BetweenEdges(), before);
        }
    }

    private Avalonia.Size painted;

    /// <summary>It's painted as it is now, whoever asked for it.</summary>
    internal void TakePainted() => painted = OwnSize;

    private bool paintPosted, paintAll;

    private void PostPaint(bool all)
    {
        paintAll |= all;
        if (paintPosted)
            return;
        paintPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            paintPosted = false;
            var more = paintAll || OwnSize.Width > painted.Width || OwnSize.Height > painted.Height;
            paintAll = false;
            painted = OwnSize;
            if (more && painted.Width > 0 && painted.Height > 0 && RuntimePaint.Form(this) is { IsShown: true } && VBVisibility.Get(this))
                RuntimePaint.Raise(this);
        }, DispatcherPriority.Background);
    }

    /// <summary>AutoRedraw went off with a drawing not shown yet, so what's to be seen is Paint's again.</summary>
    internal void PaintOverKept()
    {
        if (containerEventsConnected)
            PostPaint(all: true);
    }

    /// <summary>What the border takes on each side: 2 pixels, or 1 when Appearance is flat (measured).</summary>
    internal double ClientInset => borderStyle == 0 ? 0 : appearance == 0 ? 1 : 2;

    private void SetBorderStyle(int style)
    {
        if (style == borderStyle)
            return;
        borderStyle = style;
        ApplyBorder();
        Resized(repaint: true);
    }

    // It raises no Paint (measured).
    private void SetBackColor(VBColor color)
    {
        backColor = color;
        SetValue(AttachedProperties.BackColorProperty, color);
        ApplyBackground();
    }

    private void SetForeColor(VBColor color)
    {
        foreColor = color;
        SetValue(AttachedProperties.ForeColorProperty, color);
    }

    // Both colours go back to the look's own, though it had that look already, and a border changes its width (measured).
    private void SetAppearance(int look)
    {
        appearance = look;
        void Assign() => SetBackColor(VBColor.FromSystemColor(look == 0 ? VbSystemColor.Window : VbSystemColor.Btnface));
        if (RuntimeDrawing.Of(this) is { } drawing) drawing.Wipe(Assign);
        else Assign();
        SetForeColor(VBColor.FromSystemColor(look == 0 ? VbSystemColor.Windowtext : VbSystemColor.Btntext));
        ApplyBorder();
        if (borderStyle != 0)
            Resized(repaint: true);
        else if (containerEventsConnected)
            PostPaint(all: true);
    }

    // The edge's four colours, as a PictureBox's.
    private void ColourEdge()
    {
        void Edge(AvaloniaProperty brush, VbSystemColor colour) => frame[!brush] = frame.GetResourceObservable(colour.GetKey()).ToBinding();
        Edge(Classic.Avalonia.Theme.ClassicBorderDecorator.BorderDarkBrushProperty, VbSystemColor.Btnshadow);
        Edge(Classic.Avalonia.Theme.ClassicBorderDecorator.BorderDarkDarkBrushProperty, VbSystemColor._3DDKSHADOW);
        Edge(Classic.Avalonia.Theme.ClassicBorderDecorator.BorderLightBrushProperty, VbSystemColor._3DLIGHT);
        Edge(Classic.Avalonia.Theme.ClassicBorderDecorator.BorderLightLightBrushProperty, VbSystemColor.Btnhighlight);
    }

    private void ApplyBorder()
    {
        frame.BorderThickness = new Avalonia.Thickness(ClientInset);
        frame.BorderStyle = borderStyle == 0 ? Classic.Avalonia.Theme.ClassicBorderStyle.None
            : appearance == 0 ? Classic.Avalonia.Theme.ClassicBorderStyle.Thin : Classic.Avalonia.Theme.ClassicBorderStyle.Sunken;
        if (borderStyle != 0 && appearance == 0)
            frame[!Classic.Avalonia.Theme.ClassicBorderDecorator.BorderBrushProperty] =
                frame.GetResourceObservable(VbSystemColor.Windowframe.GetKey()).ToBinding();
        else
            frame.ClearValue(Classic.Avalonia.Theme.ClassicBorderDecorator.BorderBrushProperty);
    }
}
