using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Controls;

// Components and References wrote the selected row in white, on the theme's pale selection (#8928).
public sealed class SelectedRowContrastTests : WindowTestFixture
{
    public static TheoryData<string, string> EveryLook()
    {
        var data = new TheoryData<string, string>();
        foreach (var pack in new[] { "Classic", "Classic 2000", "Dark", "Abyss", "HighContrastLight", "HighContrastDark" })
        foreach (var dialog in new[] { "Components", "References" })
            data.Add(pack, dialog);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryLook))]
    public void The_selected_row_can_be_read(string pack, string dialog)
    {
        var service = new ThemeService();
        var view = Dialog(dialog);
        var window = new Window { Width = 480, Height = 420, Content = view };
        try
        {
            service.Apply(pack);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = view.GetVisualDescendants().OfType<ListBox>().First();
            var index = list.Items.Count - 1; // References' first rows can't be changed, so their names are greyed
            list.SelectedIndex = index;
            list.ScrollIntoView(index);
            Dispatcher.UIThread.RunJobs();
            var row = (ListBoxItem)list.ContainerFromIndex(index)!;
            var name = row.GetVisualDescendants().OfType<CheckBox>().Single();
            name.IsEffectivelyEnabled.Should().BeTrue();

            var atLeast = pack.StartsWith("HighContrast", StringComparison.Ordinal) ? 7 : 4.5;
            Contrast(name, row).Should().BeGreaterThanOrEqualTo(atLeast, "it's selected");
            row.Focus().Should().BeTrue();
            Dispatcher.UIThread.RunJobs();
            Contrast(name, row).Should().BeGreaterThanOrEqualTo(atLeast, "it's selected and has the focus");
        }
        finally
        {
            window.Close();
            service.Apply("Classic");
        }
    }

    private static Control Dialog(string name)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        if (name == "Components")
            return new ComponentsView { DataContext = new ComponentsViewModel(project, InBoxRegistry.Create()) };
        var libraries = Substitute.For<IReferenceLibraryService>();
        libraries.GetAvailableReferences().Returns([new AvailableReference("library", "1.0", "Library", null)]);
        return new ReferencesView { DataContext = new ReferencesViewModel(project, libraries, Substitute.For<IWindowManager>()) };
    }

    // A selection may let what's under it show through, so the colours are laid over each other down to the first opaque one.
    private static double Contrast(CheckBox name, ListBoxItem row)
    {
        var under = Colors.Transparent;
        foreach (var part in row.GetVisualAncestors().Prepend(row.GetVisualDescendants().OfType<ContentPresenter>().First()))
        {
            var brush = part switch
            {
                ContentPresenter presenter => presenter.Background,
                Border border => border.Background,
                Panel panel => panel.Background,
                TemplatedControl control => control.Background,
                _ => null,
            };
            if (brush is not ISolidColorBrush { Color: var below })
                continue;
            under = Over(under, below);
            if (under.A == 255)
                break;
        }
        return SyntaxHighlightingTheme.ContrastRatio(((ISolidColorBrush)name.Foreground!).Color, under);
    }

    private static Color Over(Color top, Color below)
    {
        double a = top.A / 255.0, b = below.A / 255.0 * (1 - a), all = a + b;
        byte Mix(byte t, byte u) => all == 0 ? (byte)0 : (byte)Math.Round((t * a + u * b) / all);
        return Color.FromArgb((byte)Math.Round(all * 255), Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));
    }
}
