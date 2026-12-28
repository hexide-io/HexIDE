using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using HexIDE.Forms.ViewModels;
using Serilog;
using Path = Avalonia.Controls.Shapes.Path;

namespace HexIDE.Forms.Views;

/// <summary>
/// The lightbulb after the end of the caret's line, while a language server has a quick fix for it. It asks once the caret has
/// rested, and only then: the caret moving on or the text changing drops the question. It never applies anything, and what goes
/// wrong with a server only means that there is no bulb.
/// </summary>
/// <remarks>
/// After the line's end, since nothing is there: a click in the margins sets a breakpoint or a bookmark, and a bulb over the text
/// would cover code. A line that fills the window has none where neither the row above nor the one below has room, and then there is
/// still the key.
/// </remarks>
internal sealed class QuickFixBulb : IDisposable
{
    /// <summary>Long enough that stepping through lines with an arrow key asks nothing.</summary>
    internal static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(400);

    private const double Gap = 6;

    private readonly TextEditor editor;
    private readonly Canvas layer;
    private readonly Control headers;
    private readonly CodeEditorViewModel vm;
    private readonly ISettingsService settings;
    private readonly DispatcherTimer resting = new() { Interval = Rest };
    private CancellationTokenSource? asking;
    private bool again;

    // The line the bulb is for, or null while there is none.
    private int? line;

    internal Button Button { get; }

    /// <param name="layer">A canvas over the text, for the bulb alone.</param>
    /// <param name="headers">What lies over the top of the text, such as the procedure's own line once it has scrolled away.</param>
    /// <param name="open">Opens the list, as the key does.</param>
    public QuickFixBulb(TextEditor editor, Canvas layer, Control headers, CodeEditorViewModel vm, Action open)
    {
        this.editor = editor;
        this.layer = layer;
        this.headers = headers;
        this.vm = vm;
        settings = vm.Settings;

        var icon = new Path { Stretch = Stretch.Uniform };
        icon.Bind(Path.DataProperty, icon.GetResourceObservable("Geo.Lightbulb"));
        icon.Bind(Shape.FillProperty, icon.GetResourceObservable("IconBulb"));
        Button = new Button
        {
            Content = icon, IsVisible = false, Focusable = false, Cursor = new Cursor(StandardCursorType.Hand),
            Background = Brushes.Transparent, BorderThickness = default, Padding = default, MinWidth = 0, MinHeight = 0,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(Button, "QuickFixBulb");
        Button.Click += (_, _) =>
        {
            editor.TextArea.Focus();   // the bulb stays when the keyboard goes elsewhere, and the list is for whoever is in the code
            open();
        };
        layer.Children.Add(Button);

        resting.Tick += OnRested;
        editor.TextChanged += OnTextChanged;
        editor.TextArea.Caret.PositionChanged += OnCaretMoved;
        editor.TextArea.GotFocus += OnGotFocus;
        settings.PropertyChanged += OnSettingChanged;
        vm.PropertyChanged += OnWindowChanged;
        vm.LanguageServerStateChanged += LookAgain;
        var view = editor.TextArea.TextView;
        view.VisualLinesChanged += OnViewChanged;
        view.ScrollOffsetChanged += OnViewChanged;
        view.LayoutUpdated += OnViewChanged;
        Restart(hide: false);
    }

    /// <summary>
    /// The line may have a fix now, or none any more. A server published for this document, which it usually does after the last
    /// keystroke, with the caret already at rest. Or one has started or stopped, or the window has become read-only.
    /// </summary>
    internal void LookAgain()
    {
        // A question that is under way goes on: a server can publish because it was asked, and it would never get to answer.
        // Where nobody is typing nothing is asked, so what can be told without a server has to do.
        if (asking is null) Restart(hide: !MayAsk && !vm.MayHaveQuickFix(editor.CaretOffset));
        else again = true;
    }

    private void OnTextChanged(object? sender, EventArgs e) => Restart(hide: true);
    private void OnCaretMoved(object? sender, EventArgs e) => Restart(hide: line != editor.TextArea.Caret.Line);
    private void OnGotFocus(object? sender, RoutedEventArgs e) => Restart(hide: false);
    private void OnViewChanged(object? sender, EventArgs e) => Place();
    private void OnRested(object? sender, EventArgs e) => AskAsync().ListenErrors();

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodeEditorViewModel.IsReadOnly)) LookAgain();
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ISettingsService.ShowQuickFixBulb)) Restart(hide: !settings.ShowQuickFixBulb);
    }

    // Asked only for the window somebody is typing in: a diagnostic can come for each one that is open.
    private bool MayAsk => settings.ShowQuickFixBulb && editor.TextArea.IsKeyboardFocusWithin;

    private void Restart(bool hide)
    {
        asking?.Cancel();
        asking = null;
        again = false;
        resting.Stop();
        if (hide) ShowFor(null);
        if (MayAsk) resting.Start();
    }

    /// <summary>What happens when the caret has rested.</summary>
    internal async Task AskAsync()
    {
        resting.Stop();
        asking?.Cancel();
        asking = null;
        again = false;
        if (!MayAsk) return;
        using var mine = new CancellationTokenSource();
        asking = mine;
        var asked = editor.TextArea.Caret.Line;
        var found = false;
        try
        {
            found = await vm.HasQuickFixAsync(editor.CaretOffset, mine.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Debug("[quick fix] {ErrorMessage}", ex.Message);
        }
        if (!ReferenceEquals(asking, mine)) return;
        asking = null;
        ShowFor(found ? asked : null);
        if (again) LookAgain();
    }

    private void ShowFor(int? number)
    {
        if (number is not null && line is null)
        {
            var name = vm.QuickFixesCaption;
            AutomationProperties.SetName(Button, name);
            ToolTip.SetTip(Button, ApplicationCommands.QuickFixCommand.Gestures is [var gesture, ..]
                ? $"{name} ({Avalonia.Controls.Converters.PlatformKeyGestureConverter.ToPlatformString(gesture)})" : name);
        }
        line = number;
        Place();
    }

    private void Place()
    {
        var view = editor.TextArea.TextView;
        if (line is not { } number || !view.VisualLinesValid || view.GetVisualLine(number) is not { } visual
            || FreePlaceFor(view, visual) is not { } place)
        {
            Button.IsVisible = false;
            return;
        }

        var origin = view.TranslatePoint(default, layer) ?? default;
        layer.Clip = new RectangleGeometry(new Rect(origin, view.Bounds.Size));
        Button.Width = Button.Height = place.Width;
        Canvas.SetLeft(Button, origin.X + place.X);
        Canvas.SetTop(Button, origin.Y + place.Y);
        Button.IsVisible = true;
    }

    // Behind the line's end, or where the window has no room for it there, at the window's edge in the row above or below.
    private Rect? FreePlaceFor(TextView view, VisualLine visual)
    {
        var rows = view.VisualLines.SelectMany(each => each.TextLines.Select(row => (Line: each, Text: row))).ToList();
        var own = rows.FindIndex(row => ReferenceEquals(row.Text, visual.TextLines[^1]));
        foreach (var at in new[] { own, own - 1, own + 1 })
        {
            if (at < 0 || at >= rows.Count) continue;
            var (each, text) = rows[at];
            // Of the text alone: a code lens above it makes the line higher.
            var top = each.GetTextLineVisualYPosition(text, VisualYPosition.TextTop) - view.VerticalOffset;
            var bottom = each.GetTextLineVisualYPosition(text, VisualYPosition.TextBottom) - view.VerticalOffset;
            var size = Math.Clamp(bottom - top, 12, 24);
            var end = text.WidthIncludingTrailingWhitespace - view.HorizontalOffset + Gap;
            var edge = view.Bounds.Width - size;
            if (end > edge) continue;
            var place = new Rect(at == own ? Math.Max(0, end) : edge, (top + bottom - size) / 2, size, size);
            if (at == own || place.Y >= headers.Bounds.Height && place.Bottom <= view.Bounds.Height) return place;
        }
        return null;
    }

    public void Dispose()
    {
        asking?.Cancel();
        resting.Stop();
        resting.Tick -= OnRested;
        editor.TextChanged -= OnTextChanged;
        editor.TextArea.Caret.PositionChanged -= OnCaretMoved;
        editor.TextArea.GotFocus -= OnGotFocus;
        settings.PropertyChanged -= OnSettingChanged;
        vm.PropertyChanged -= OnWindowChanged;
        vm.LanguageServerStateChanged -= LookAgain;
        var view = editor.TextArea.TextView;
        view.VisualLinesChanged -= OnViewChanged;
        view.ScrollOffsetChanged -= OnViewChanged;
        view.LayoutUpdated -= OnViewChanged;
        layer.Children.Remove(Button);
    }
}
