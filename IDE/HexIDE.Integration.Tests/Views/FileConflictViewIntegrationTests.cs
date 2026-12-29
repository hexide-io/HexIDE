using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;

namespace HexIDE.Integration.Tests.Views;

public class FileConflictViewIntegrationTests
{
    [AvaloniaFact]
    public void View_WithConflictedFiles_RendersWithoutErrors()
    {
        var vm = new FileConflictViewModel();
        vm.Add("Form1");
        vm.Add("Module1");

        var view = new FileConflictView { DataContext = vm };
        view.Measure(new Size(800, 600));
        view.Arrange(new Rect(0, 0, 800, 600));

        view.Should().BeAssignableTo<UserControl>();
        view.IsMeasureValid.Should().BeTrue();
        view.IsArrangeValid.Should().BeTrue();
        vm.Files.Should().HaveCount(2);
    }

    // Escape did nothing in the file watcher's question, which had no Cancel (#8635).
    [AvaloniaFact]
    public void Escape_is_its_Cancel_button()
    {
        var question = new FileConflictViewModel();
        question.Add("Form1");
        var answers = new List<bool>();
        question.CloseRequested += answers.Add;
        var view = new FileConflictView { DataContext = question };
        var window = new Window { Content = view, Width = 500, Height = 350 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            view.GetVisualDescendants().OfType<Button>().Count(button => button.IsVisible && button.IsCancel).Should().Be(1);

            UiAutomationDriver.PressKey(window, "Escape", null).Success.Should().BeTrue();
            Dispatcher.UIThread.RunJobs();

            answers.Should().Equal([false]);
            question.ReloadChosen.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // A save that stopped half-way names what it has written (#8945). However many those are, the window keeps its size, and the list
    // and the buttons stay in it.
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(80)]
    public void What_is_already_saved_is_shown_below_the_files(int saved)
    {
        var text = saved == 0 ? null : "Already saved: " + string.Join(", ", Enumerable.Range(1, saved).Select(i => $"Module{i}.bas"));
        var question = new FileConflictViewModel { AlreadySaved = text };
        question.Add("Form1.frm");
        var view = new FileConflictView { DataContext = question };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();

            // By its place: without a language loaded the question itself has no text either.
            var line = view.GetVisualDescendants().OfType<TextBlock>().Single(block => DockPanel.GetDock(block) == Avalonia.Controls.Dock.Bottom);
            var list = view.GetVisualDescendants().OfType<ListBox>().Single();

            view.Bounds.Height.Should().Be(270);
            list.Bounds.Height.Should().BeGreaterThan(40);
            line.IsVisible.Should().Be(text is not null);
            line.Text.Should().Be(text);
            if (text is not null)
            {
                line.Bounds.Top.Should().BeGreaterThanOrEqualTo(list.Bounds.Bottom);
                line.Bounds.Bottom.Should().BeLessThanOrEqualTo(((Control)line.Parent!).Bounds.Height);
                ToolTip.GetTip(line).Should().Be(text);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void View_WithNoFiles_RendersWithoutErrors()
    {
        var vm = new FileConflictViewModel();
        var view = new FileConflictView { DataContext = vm };

        view.Measure(new Size(800, 600));
        view.Arrange(new Rect(0, 0, 800, 600));

        view.IsMeasureValid.Should().BeTrue();
        vm.Files.Should().BeEmpty();
    }
}
