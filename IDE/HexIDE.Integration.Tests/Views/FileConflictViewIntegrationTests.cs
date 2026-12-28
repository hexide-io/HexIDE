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
