using HexIDE.Runtime.AvaloniaInterop;
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime;

public class StandaloneStandardLib : IBasicStandardLibrary
{
    private readonly Window _parent;

    /// <summary>The window of the program's active form. The program sets it.</summary>
    internal Func<Window?>? ActiveWindow { get; set; }

    // Whichever form, module or class shows a box, it's the active form's, and Windows gives that one the keyboard back as the box closes. With another owner no
    // window of the program was active then, and no key arrived until the next click (#9122).
    private Window Owner => ActiveWindow?.Invoke() is { IsVisible: true } active ? active : _parent;

    // Avalonia has one clipboard and one list of screens for the whole process, on every platform. A window only hands them out, and a closed one hands out none. This
    // window is the first form's, which has closed long before the program ends where that form is a splash or a login (#9253).
    private readonly IClipboard? clipboard;
    private readonly Screens? screens;

    public StandaloneStandardLib(Window parent, string fallbackTitle)
    {
        _parent = parent;
        clipboard = parent.Clipboard;
        screens = ((TopLevel)parent).Screens;
        OmittedTitleStandIn = fallbackTitle;
    }

    /// <summary>
    /// A null <paramref name="caption"/> means the VB6 caller omitted the Title argument, where VB6 shows
    /// the application name. An empty string means they passed one deliberately, and stays empty.
    /// </summary>
    /// <remarks>
    /// <c>App.Title</c> is substituted upstream now that the App object exists (#136), so a null reaching
    /// here means App.Title is empty or absent, including a run with no project behind it.
    /// The provider passes an empty last resort for that case, as App.Title then is (#5646).
    /// </remarks>
    private readonly string OmittedTitleStandIn;

    public Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        => MsgBox(text, caption, buttons, icon, MessageBoxLayout.None);

    public async Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxLayout layout)
    {
        var msgBox = new MessageBox { Text = text, Buttons = buttons, Icon = icon, Layout = layout };
        var window = BoxWindow(caption ?? OmittedTitleStandIn, msgBox, ProgramBox.Message);
        return await msgBox.ShowAndWait(window, Owner);
    }

    public async Task<string?> InputBox(string prompt, string? title, string defaultText)
    {
        string? result = null;
        var inputBox = new InputBox { Prompt = prompt, Text = defaultText };
        var window = BoxWindow(title ?? OmittedTitleStandIn, inputBox, ProgramBox.Input);
        inputBox.ApplyProgramChrome(window);
        inputBox.TextRequest += r => { result = r; window.Close(); };
        var owner = Owner;
        if (owner.IsVisible)
            await window.ShowDialog(owner);
        else
        {
            // Before the form is shown, as from Form_Load, which now runs first (#822). Avalonia refuses a dialog over a
            // hidden owner, so the box is a window of its own, as a MsgBox is then (MessageBox.ShowAndWait).
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var closed = new TaskCompletionSource();
            window.Closed += (_, _) => closed.TrySetResult();
            // Closed, unanswered, with its owner, as a MsgBox is: ending the run closes the form, even one never shown,
            // and a box left open would hand the ended run an answer (#1010 review).
            void OnOwnerClosed(object? sender, EventArgs e) => window.Close();
            owner.Closed += OnOwnerClosed;
            window.Show();
            await closed.Task;
            owner.Closed -= OnOwnerClosed;
        }
        return result;
    }

    // In the IDE, a window the IDE makes and records as the program's (#5616); in a made EXE, one of the runtime's own.
    private static Window BoxWindow(string title, Control box, ProgramBox kind) =>
        HostDialogs.BoxWindows?.MakeWindow(title, box, kind) as Window ?? new Window
        {
            Title = title,
            Content = box,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

    // The Immediate window shows the text, not the typed values (#1380).
    public void DebugPrint(Vb6Value value) { }

    public void DebugWrite(string text) => VBDebugConsole.Write(text);

    public int DebugColumn => VBDebugConsole.Column;

    public ITextClipboard Clipboard => new AvaloniaTextClipboard(() => clipboard);
    public IVbSettingsStore Settings => VbSettingsStores.ForThisUser();

    private AvaloniaInterop.AvaloniaDisplay? display;
    public IVbDisplay Display => display ??= new AvaloniaInterop.AvaloniaDisplay(() => screens);

    /// <summary>A CommonDialog's Open or Save As (#1084), as the platform's own picker over the program's window.</summary>
    public async Task<VbFileDialogAnswer?> ShowFileDialog(VbFileDialogRequest request)
    {
        if (HostDialogs.File is { } application)
            return await application(request);
        var provider = TopLevel.GetTopLevel(Owner)?.StorageProvider
                       ?? throw new NotImplementedException("A CommonDialog needs a window to show its dialog over (#4148)");
        var start = await VbFileDialogOptions.StartFolder(provider, request);
        if (request.Save)
        {
            var saved = await provider.SaveFilePickerWithResultAsync(VbFileDialogOptions.Save(request, start));
            return saved.File?.TryGetLocalPath() is { } savedPath
                ? new VbFileDialogAnswer(savedPath, VbFileDialogOptions.IndexOf(request, saved.SelectedFileType))
                : null;
        }
        var opened = await provider.OpenFilePickerAsync(VbFileDialogOptions.Open(request, start));
        if (opened.Count == 0 || opened[0].TryGetLocalPath() is not { } firstPath)
            return null;
        var paths = new List<string> { firstPath };
        foreach (var file in opened.Skip(1))
            paths.Add(file.TryGetLocalPath()
                      ?? throw new NotImplementedException("A CommonDialog non-local file selection is not implemented (#4148)"));
        return new VbFileDialogAnswer(paths[0], null, paths.Skip(1).ToArray());
    }

    public async Task<bool> ShowPrintDialog() =>
        HostDialogs.Print is { } application
            ? await application()
            : throw new NotImplementedException("A CommonDialog's print dialog is not implemented outside the IDE (#4148)");

    public async Task<int?> ShowColorDialog(int initial) =>
        HostDialogs.Color is { } application
            ? await application(initial)
            : throw new NotImplementedException("A CommonDialog's color dialog is not implemented outside the IDE (#4148)");

    /// <summary>A CommonDialog's ShowFont (#1084): the application's font dialog, where it has one.</summary>
    public async Task<VbFontChoice?> ShowFontDialog(VbFontChoice initial) =>
        HostDialogs.Font is { } application
            ? await application(initial)
            : throw new NotImplementedException("A CommonDialog's font dialog is not implemented outside the IDE (#4148)");
}
