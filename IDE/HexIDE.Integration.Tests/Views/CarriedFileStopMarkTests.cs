using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A file the project carries, in another language, shows where a debug adapter's session stopped (#8331). Its window came to the
/// front with nothing on the line.
/// </summary>
public class CarriedFileStopMarkTests
{
    [AvaloniaFact]
    public async Task The_line_a_session_stops_at_is_marked_in_the_file_and_nowhere_else()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        // With no caption, a Properties tab shows its view model, which is drawn as another whole Properties window inside it.
        composition.LocalizationService.Apply("en");
        var directory = Directory.CreateTempSubdirectory("hexide-8331-").FullName;
        var project = new ProjectDefinition(VBProjectType.EXE, "Target");
        RelatedDocumentDefinition Carry(string name)
        {
            var path = Path.Combine(directory, name);
            File.WriteAllLines(path, Enumerable.Range(1, 25).Select(line => $"line {line}"));
            var carried = new RelatedDocumentDefinition(project, name, path);
            project.AddRelatedDocument(carried);
            return carried;
        }
        // The adapter stops in Callee.bas, whatever language it's in.
        RelatedDocumentDefinition stopped = Carry("Callee.bas"), other = Carry("Other.txt");
        composition.ProjectManager.AddProject(project);
        var view = new MainView { DataContext = composition.Root };
        view.DataTemplates.Add(new ViewLocator());
        var host = new Window { Content = view, Width = 1200, Height = 800 };
        var configuration = Path.Combine(directory, "launch.json");
        await File.WriteAllTextAsync(configuration, JsonSerializer.Serialize(new
        {
            executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""), RuntimeEnvironment.GetRuntimeDirectory()),
            arguments = new[] { typeof(Dap.TestAdapter.Program).Assembly.Location, "cursor" }, adapterId = "fixture", launch = new { }
        }), TestContext.Current.CancellationToken);
        var external = composition.ExternalDebugger;
        string? failure = null;
        external.Failed += message => failure = message;

        async Task Until(Func<bool> predicate, string what)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!predicate())
            {
                DateTime.UtcNow.Should().BeBefore(deadline, "{0} (failure: {1}, location: {2})", what, failure, external.CurrentLocation);
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
        async Task<TextEditor> Opened(RelatedDocumentDefinition carried)
        {
            composition.EditorService.EditRelatedDocument(carried);
            RelatedDocumentEditorView? Shown() => view.GetVisualDescendants().OfType<RelatedDocumentEditorView>()
                .SingleOrDefault(shown => shown.DataContext is RelatedDocumentEditorViewModel model && model.RelatedDocument == carried);
            await Until(() => Shown() is not null, "the editor should show");
            return Shown()!.FindControl<TextEditor>("TextEditor")!;
        }
        static int? Bar(TextEditor editor) => editor.TextArea.TextView.BackgroundRenderers.OfType<CurrentLineRenderer>().Single().Line;

        var run = external.StartUnaskedAsync(configuration);
        try
        {
            host.Show();
            await Until(() => external.CanEvaluate && external.CurrentLocation is not null, "the adapter should stop");
            var first = external.CurrentLocation!.Value.Line;

            var editor = await Opened(stopped);
            Bar(editor).Should().Be(first);

            await external.CommandAsync("continue");
            await Until(() => external.CurrentLocation is { Line: 19 }, "the adapter should stop again");
            Bar(editor).Should().Be(19);
            await Until(() => editor.TextArea.TextView.VisualLinesValid
                && editor.TextArea.TextView.VisualLines.Any(line => line.FirstDocumentLine.LineNumber == 19), "the line should be in view");

            Bar(await Opened(other)).Should().BeNull("the program isn't in this file");
            editor = await Opened(stopped);
            Bar(editor).Should().Be(19, "a tab that's shown again still marks it");

            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            Bar(editor).Should().BeNull("the session is over");
        }
        finally
        {
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            composition.ProjectManager.UnloadProject(project);
            host.Close();
            view.DataContext = null;
            Directory.Delete(directory, true);
        }
    }
}
