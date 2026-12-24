using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HexIDE.Runtime.Debugging;

/// <summary>
/// Whether Ctrl+Break is held down now, asked of the keyboard and not of the message queue (#8263).
/// </summary>
/// <remarks>
/// A program's loop with no <c>DoEvents</c> in it runs on the IDE's own thread, so the key's message waits behind the loop and
/// never reaches the IDE. The key's state can still be read.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static partial class BreakKey
{
    // What Windows calls Ctrl+Break. Break alone is VK_PAUSE.
    private const int Cancel = 0x03;

    private static bool withoutStandIns;

    /// <summary>True only while one of this process's windows is in front: the key is another program's otherwise.</summary>
    internal static bool IsDown()
    {
        // Once a window has left a click or a key unanswered for five seconds, Windows covers it with a stand-in of its own,
        // marked "(Not Responding)". While that has the focus no program can read the keyboard (measured, Windows Server 2025),
        // so a loop that had been clicked on could no longer be stopped. The IDE does without them from the first time a program
        // runs in it, and Windows has no way to ask for them back.
        if (!withoutStandIns)
        {
            withoutStandIns = true;
            DisableProcessWindowsGhosting();
        }
        return GetAsyncKeyState(Cancel) < 0 && GetForegroundWindow() is not 0 and var front
            && GetWindowThreadProcessId(front, out var owner) != 0 && owner == (uint)Environment.ProcessId;
    }

    [LibraryImport("user32.dll")]
    private static partial void DisableProcessWindowsGhosting();

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}
