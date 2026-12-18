using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using HexIDE.Controls;

namespace HexIDE.IDE;

public interface IWindowManager : IProgramDialogWindows
{
    bool IsNativeDialogOpen { get; }
    Task<bool> ShowDialog(IDialog dialog);
    Task ShowWindow(IDialog window);
    Task ShowManagedWindow(MDIWindow window);

    /// <summary>
    /// Show a managed window, blocking what is behind it or not. A running program's other forms block nothing: each stays
    /// usable beside the startup form, whose window holds the IDE (#822). Completes when the window closes.
    /// </summary>
    Task ShowManagedWindow(MDIWindow window, bool blockBehind);
    /// <summary>
    /// Show a message box over <paramref name="owner"/> when given, else the visible, non-minimized IDE main window,
    /// falling back to the active window. A box asking about one
    /// window's content is shown over that window, which it then holds.
    /// </summary>
    Task<MessageBoxResult> MessageBox(string text, string? caption = null, MessageBoxButtons buttons = MessageBoxButtons.Ok, MessageBoxIcon icon = MessageBoxIcon.None, Window? owner = null, MessageBoxLayout layout = MessageBoxLayout.None);
    /// <summary>Show a message box holding every desktop window until it is answered.</summary>
    Task<MessageBoxResult> TaskModalMessageBox(string text, string? caption = null, MessageBoxButtons buttons = MessageBoxButtons.Ok, MessageBoxIcon icon = MessageBoxIcon.None, Window? owner = null);
    Task<string?> InputBox(string prompt, string? caption, string defaultText);
    Task<IReadOnlyList<string>?> OpenFilePickerAsync(FilePickerOpenOptions options);
    Task<string?> SaveFilePickerAsync(FilePickerSaveOptions options, string? directory = null);

    /// <summary>
    /// The folder a person picks, or null if they cancel. Its path is the platform's; nothing about it is checked here, so
    /// a caller that stores it checks it where it's used.
    /// </summary>
    Task<string?> OpenFolderPickerAsync(FolderPickerOpenOptions options);
    Task ShowAbout(AboutDialogOptions options);
    Task<bool> ShowPrintDialog();
    Task<int?> ShowColorDialog(int initial);
    Task<FontDialogResult?> ShowFontDialog(FontDialogResult? initial = null, bool isProgramDialog = false);
}