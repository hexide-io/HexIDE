using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>What Windows' own edit box, which is the text part of a VB6 combo box, makes of a font.</summary>
internal static partial class WindowsEditBox
{
    private const uint Popup = 0x80000000, SetFont = 0x30, GetMargins = 0xD4;
    private static readonly ConcurrentDictionary<(VBFont, int), (int, int)?> found = [];

    /// <summary>
    /// The room it leaves beside the text, left and right, by the font, its character set and the box's width. Asked of a box that's never shown.
    /// Null where there's none to ask.
    /// </summary>
    internal static (int Left, int Right)? Margins(VBFont font, int width) => !OperatingSystem.IsWindows() ? null
        : found.GetOrAdd((font, width), static wanted => Ask(wanted.Item1, wanted.Item2));

    private static (int, int)? Ask(VBFont font, int width)
    {
        // VB6's is an ANSI one, and in a Japanese, Chinese or Korean font the other kind answers differently (measured).
        var box = CreateWindowExA(0, "EDIT", null, Popup, 0, 0, width, 20, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (box == IntPtr.Zero)
            return null;
        try
        {
            SendMessageA(box, SetFont, LabelCaptionMetrics.HandleOnWindows(font), IntPtr.Zero);
            var both = SendMessageA(box, GetMargins, IntPtr.Zero, IntPtr.Zero).ToInt64();
            return ((int)(both & 0xFFFF), (int)(both >> 16 & 0xFFFF));
        }
        finally
        {
            DestroyWindow(box);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreateWindowExA(uint extended, [MarshalAs(UnmanagedType.LPStr)] string kind, [MarshalAs(UnmanagedType.LPStr)] string? text,
        uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [LibraryImport("user32.dll")]
    private static partial IntPtr SendMessageA(IntPtr window, uint message, IntPtr first, IntPtr second);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr window);
}
