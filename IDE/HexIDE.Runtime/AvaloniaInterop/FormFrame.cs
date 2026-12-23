using System;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// The frame VB6 draws round a form's client area, which the form's Width and Height include at run time (#1072), and
/// the size a program last assigned them.
/// </summary>
/// <remarks>
/// <para>
/// Measured on vb6.exe, built EXEs on the themed Windows 10 desktop at 96 dpi, native and p-code agreeing (the oracle's "A
/// form's Width and Height: the frame round its client area"). In twips:
/// <list type="bullet">
/// <item>the border, across and down: 240 for Sizable and Sizable ToolWindow, 90 for the fixed styles, and none for None;</item>
/// <item>a caption bar, 345 more down, unless ControlBox is False and the Caption is empty. Then Fixed Single and Fixed
/// ToolWindow have a border of 30;</item>
/// <item>a smallest size, which an assignment of less gives instead (#7967). With a caption bar it's 585 high, and wide enough for
/// the bar's boxes inside the border. Without one it's the border itself;</item>
/// <item>a one-row menu bar, 300 more down, and 285 for each further row (#4978). A borderless form with a menu has Fixed Single's border and caption bar.</item>
/// </list>
/// </para>
/// <para>
/// These are the themed desktop's values, which is what a user's desktop draws. Session 0's unthemed frame is smaller: 120
/// across a Sizable form, 375 down a Fixed Single one, and a menu bar of 285. A classic-theme profile would supply those
/// here. The frame is VB6's, not the window's: the window has vb6.exe's own styles (<see cref="FormChrome"/>, #1575), but
/// the frame Windows draws for them depends on its version, theme and dpi, and a frame that changed across Show, or
/// between hosts, would give a program different numbers from one run to the next.
/// </para>
/// </remarks>
internal static class FormFrame
{
    private sealed class State
    {
        public (double Across, double Down) Frame = Of(borderStyle: 2, captionBar: true, menu: false);
        public (double Across, double Down) Smallest;

        // The value a program last assigned Width and Height, and the client size in pixels it gave the window: VB6 reads
        // back what was assigned while the window keeps that size (measured: 4000 reads 4000 on a window of 267 pixels).
        public (double Twips, double Client)? Width;
        public (double Twips, double Client)? Height;

        public double? WindowWidth;
        public double? WindowHeight;
    }

    private static readonly ConditionalWeakTable<Window, State> states = new();

    private const double CaptionBar = 345;
    private const double MenuBar = 300;

    /// <summary>The frame for these properties, across and down, in twips.</summary>
    public static (double Across, double Down) Of(int borderStyle, bool captionBar, bool menu)
    {
        if (borderStyle == 0)
        {
            if (!menu)
                return (0, 0);
            (borderStyle, captionBar) = (1, true);
        }
        var border = borderStyle switch
        {
            2 or 5 => 240,
            1 or 4 when !captionBar => 30,
            _ => 90,
        };
        return (border, border + (captionBar ? CaptionBar : 0) + (menu ? MenuBar : 0));
    }

    /// <summary>The smallest Width and Height a form with this window takes, in twips.</summary>
    /// <remarks>
    /// Measured for all six styles with every mix of ControlBox, MinButton and MaxButton, hidden and shown. The caption's text makes
    /// no difference. A Fixed Dialog and the tool windows have no minimize or maximize box, whatever those two say.
    /// </remarks>
    internal static (double Across, double Down) Smallest(FormChrome chrome, bool menu)
    {
        var (across, down) = Of(chrome.BorderStyle, chrome.CaptionBar, menu);
        if (!chrome.CaptionBar)
            return (across, down);
        var bar = chrome.BorderStyle switch
        {
            4 or 5 => chrome.ControlBox ? 390 : 60,
            _ when !chrome.ControlBox => 480,
            1 or 2 when chrome.MinButton || chrome.MaxButton => 1800,
            _ => 810,
        };
        return (across + bar, 585);
    }

    /// <summary>Give <paramref name="window"/> the frame its form's file describes.</summary>
    public static void Set(Window window, FormChrome chrome, bool menu)
    {
        var state = states.GetOrCreateValue(window);
        state.Frame = Of(chrome.BorderStyle, chrome.CaptionBar, menu);
        state.Smallest = Smallest(chrome, menu);
        state.WindowWidth = window.Width;
        state.WindowHeight = window.Height;
        // A user's drag and a DPI change give the window a size of their own. Unspecified is not one: Win32 reports it for
        // the window's first show too, at the size HexIDE gave it, truncated (seen live at 150%, #4995). A maximize or
        // restore also reports it, and the one-pixel test in WindowSize takes the platform's size for those.
        window.Resized += (_, e) =>
        {
            if (e.Reason is WindowResizeReason.User or WindowResizeReason.DpiChange)
                (state.WindowWidth, state.WindowHeight) = (null, null);
        };
    }

    public static double RememberWindowSize(Window window, bool vertical, double pixels)
    {
        var state = states.GetOrCreateValue(window);
        if (vertical)
            state.WindowHeight = pixels;
        else
            state.WindowWidth = pixels;
        return pixels;
    }

    // Win32 truncates DIPs to physical pixels; retain our assignment only inside that rounding margin (#4995).
    public static double WindowSize(Window window, bool vertical) =>
        WindowSize(window, vertical, vertical ? window.Height : window.Width);

    internal static double WindowSize(Window window, bool vertical, double actual)
    {
        if (states.TryGetValue(window, out var state)
            && (vertical ? state.WindowHeight : state.WindowWidth) is { } recorded
            && Math.Abs(actual - recorded) * window.RenderScaling < 1)
            return recorded;
        return actual;
    }

    internal static void ChangeMenu(Window window, bool visible)
    {
        var state = states.GetOrCreateValue(window);
        state.Frame = (state.Frame.Across, state.Frame.Down + (visible ? MenuBar : -MenuBar));
        if (state.Height is { } assigned)
            state.Height = (assigned.Twips, assigned.Client + (visible ? -MenuBar : MenuBar) / VBScaleModeExtensions.PixelToTwips);
    }

    // The counted bar belongs to VB's frame, though it occupies the window here (#4978).
    internal static void ChangeMenuHeight(Window window, double pixels)
    {
        var state = states.GetOrCreateValue(window);
        state.Frame = (state.Frame.Across, state.Frame.Down + pixels * VBScaleModeExtensions.PixelToTwips);
        if (state.Height is { } assigned)
            state.Height = (assigned.Twips, assigned.Client - pixels);
    }

    /// <summary>The form's Width or Height, in twips: what was assigned, or the client area and the frame.</summary>
    public static double Read(Window window, bool vertical)
    {
        var state = states.GetOrCreateValue(window);
        var client = FormRoot.View(window)?.Context.MdiLayout is not null
            ? Math.Floor(ControlPositions.WindowPixels(window, vertical) + 1e-9)
            : ControlPositions.ClientPixels(window, vertical);
        if ((vertical ? state.Height : state.Width) is { } assigned && assigned.Client == client)
            return assigned.Twips;
        return client * VBScaleModeExtensions.PixelToTwips + (vertical ? state.Frame.Down : state.Frame.Across);
    }

    /// <summary>
    /// The client size, in pixels, that an assigned Width or Height of <paramref name="twips"/> leaves: the window is a whole
    /// number of pixels, and the frame comes off it. Remembered, so the value reads back as assigned.
    /// </summary>
    public static double ClientFor(Window window, bool vertical, double twips)
    {
        var state = states.GetOrCreateValue(window);
        // Limited here, before Resize is raised, as VB6 limits it: left to the window system, the event ran twice, first with
        // a ScaleWidth of 0. An MDI form's smallest size wasn't measured.
        if (FormRoot.View(window)?.Context.MdiLayout is null)
            twips = Math.Max(twips, vertical ? state.Smallest.Down : state.Smallest.Across);
        var frame = (vertical ? state.Frame.Down : state.Frame.Across) / VBScaleModeExtensions.PixelToTwips;
        var client = Math.Max(0, Math.Round(twips / VBScaleModeExtensions.PixelToTwips) - frame);
        FormRoot.View(window)?.Context.MdiLayout?.RefuseRightBoxChange(window, vertical ? "Height" : "Width");
        if (vertical)
            state.Height = (twips, client);
        else
            state.Width = (twips, client);
        return client;
    }
}
