using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Serilog;

namespace HexIDE.Utils;

/// <summary>Puts text on the clipboard for a view's own Copy button.</summary>
/// <remarks>
/// Another program can hold the clipboard, and Windows' refusal then arrives about a second later. Those buttons call this from
/// <c>async void</c> handlers, where a failure would end the IDE, so this logs it and says it in the status bar instead (#8566).
/// </remarks>
internal static class ClipboardCopy
{
    private static readonly TimeSpan Dwell = TimeSpan.FromSeconds(6);

    internal static Task CopyAsync(Control from, string text) =>
        CopyAsync(TopLevel.GetTopLevel(from)?.Clipboard, text, () => Static.RootViewModel?.StatusBar.SetTemporaryMessage(
            from.TryFindResource("Str.StatusBar.NotCopied", out var message) ? message as string ?? "" : "", Dwell));

    /// <summary>Copies, or logs the failure and calls <paramref name="sayNotCopied"/>. The task never faults.</summary>
    internal static async Task CopyAsync(IClipboard? clipboard, string text, Action sayNotCopied)
    {
        if (clipboard is null) return;
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "The text couldn't be put on the clipboard");
            sayNotCopied();
        }
    }
}
