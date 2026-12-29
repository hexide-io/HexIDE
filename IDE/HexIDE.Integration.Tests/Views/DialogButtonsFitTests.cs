using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using HexIDE.Forms.Views;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Guards #8476: a dialog's button shows all of its text in every shipped language. Two questions about unsaved work gave
/// their buttons a column sized for English, and "Keep my changes" lost the word "keep" in most languages.
/// </summary>
/// <remarks>
/// The dialogs have no view model here, so what a view model shows or hides isn't seen, nor a caption it supplies. The
/// layout is what's under test, in a window that takes its size from its content, as the dialogs' own does.
/// </remarks>
public sealed class DialogButtonsFitTests : IDisposable
{
    private readonly LocalizationService localization = new();

    public void Dispose() => localization.Apply("en");

    /// <summary>The views shown in a dialog. The others in this namespace are tabs, whose width is the window's.</summary>
    public static TheoryData<Type> Dialogs => new(typeof(FileConflictView).Assembly.GetTypes()
        .Where(type => type.Namespace == typeof(FileConflictView).Namespace && typeof(UserControl).IsAssignableFrom(type)
            && !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) is not null
            && !type.Name.EndsWith("DocumentView") && type.Name is not (nameof(CodeEditorView) or nameof(RelatedDocumentEditorView)))
        .OrderBy(type => type.Name, StringComparer.Ordinal));

    [AvaloniaTheory]
    [MemberData(nameof(Dialogs))]
    public void Every_button_shows_its_whole_text_in_every_shipped_language(Type dialog)
    {
        var cut = new List<string>();
        foreach (var language in LanguageManifest.Packs)
        {
            localization.Apply(language.Id);
            var view = (UserControl)Activator.CreateInstance(dialog)!;
            var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight, FlowDirection = localization.FlowDirection };
            window.SetRenderScaling(1.5);
            window.Show();
            try
            {
                window.UpdateLayout();
                foreach (var button in view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string))
                {
                    var text = button.GetVisualDescendants().OfType<TextBlock>().First();
                    var needed = NaturalWidth(text);
                    // Its text can be narrower than it needs, or the button can reach past the window's edge.
                    var left = button.TranslatePoint(default, window)!.Value.X;
                    var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
                    if (text.Bounds.Width < needed - 0.5 || Math.Min(left, right) < -0.5 || Math.Max(left, right) > window.ClientSize.Width + 0.5)
                        cut.Add($"{language.Id}: '{button.Content}' needs {needed:0.#} and has {text.Bounds.Width:0.#}");
                }
            }
            finally
            {
                window.Close();
            }
        }

        string.Join(Environment.NewLine, cut).Should().BeEmpty("a cut button can lose the word that says what it does");
    }

    // The width of the text as it's drawn: an access key's underscore isn't.
    private static double NaturalWidth(TextBlock text)
    {
        var shown = text.Text ?? "";
        if (text is AccessText && shown.IndexOf('_') is >= 0 and var mark)
            shown = shown.Remove(mark, 1);
        return new TextLayout(shown, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight), text.FontSize, null)
            .WidthIncludingTrailingWhitespace;
    }
}
