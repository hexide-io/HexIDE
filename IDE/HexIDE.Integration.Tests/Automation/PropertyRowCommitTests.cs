using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Commands;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// A Properties window row commits its text on Enter, and <c>set_value</c> commits it and says what came of it
/// (#625). The row's text box commits on focus loss; neither Enter nor <c>set_value</c> caused one, so a person
/// pressing Enter saw nothing change, and <c>set_value</c> answered success for a property it never set.
/// </summary>
public class PropertyRowCommitTests
{
    private sealed class RowVm : INotifyPropertyChanged
    {
        private object? value = "Form1";

        /// <summary>
        /// Takes any value, then refuses one containing "bad" by putting the old one back from a posted callback.
        /// That is the Properties window's row: it stores what the binding wrote, and its refusal reverts it later,
        /// because a change raised during the binding's write would not reach the box.
        /// </summary>
        public object? Value
        {
            get => value;
            set
            {
                var old = this.value;
                this.value = value;
                Raise();
                if (value is string s && s.Contains("bad"))
                    Dispatcher.UIThread.Post(() => { this.value = old; Raise(); });
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }

    private static (Window Window, TextBox Editor, RowVm Row) Row()
    {
        var row = new RowVm();
        // The theme's own template, rebuilt here: PropertyBox.axaml is compiled internal to HexIDE, so a test
        // assembly cannot load it. A panel named PART_Panel, and a text box bound to the box's Object with
        // UpdateSourceTrigger=LostFocus, as that file declares.
        var box = new PropertyBox
        {
            Template = new FuncControlTemplate<PropertyBox>((_, scope) => new Panel { Name = "PART_Panel" }.RegisterInNameScope(scope)),
            GenericTemplate = new FuncDataTemplate<object?>((_, _) =>
            {
                var editor = new TextBox();
                editor.Bind(TextBox.TextProperty, new Binding(nameof(PropertyBox.Object))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(PropertyBox) },
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                });
                return editor;
            }),
            PropertyClass = VBProperties.CaptionProperty,
            DataContext = row,
        };
        box.Bind(PropertyBox.ObjectProperty, new Binding(nameof(RowVm.Value)) { Mode = BindingMode.TwoWay });
        var window = new Window { Content = box, Width = 300, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var editor = box.GetVisualDescendants().OfType<TextBox>().Single();
        return (window, editor, row);
    }

    [AvaloniaFact]
    public void Typing_alone_commits_nothing()
    {
        var (window, editor, row) = Row();
        try
        {
            editor.Text = "Hello";
            row.Value.Should().Be("Form1", "the row commits on focus loss or Enter, not per keystroke");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Enter_commits_the_row()
    {
        var (window, editor, row) = Row();
        try
        {
            editor.Text = "Hello";
            UiAutomationDriver.PressKey(editor, "Enter", null).Success.Should().BeTrue();
            row.Value.Should().Be("Hello");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// What becomes of a change from outside to a form that was edited in the designer and saved, so it can undo with nothing
    /// unsaved, while <paramref name="windows"/> are open (#8548).
    /// </summary>
    internal static ReloadDecision SavedFormDecision(IReadOnlyList<Window> windows)
    {
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        var projects = Substitute.For<IProjectService>();
        projects.HasUnsavedChanges(form).Returns(false);
        using var designer = new FormEditViewModel(null!, Substitute.For<IEventBus>(), projects, null!, null!, null!,
            Substitute.For<ILocalizationService>()).Initialize(form);
        designer.UndoStack.Push(new LockControlsCommand(false, true));
        return new DirtyDetector(new FileBaselineStore(), projects, () => FileWatcherService.EditUnderWay(windows))
            .Classify(new WatchedFileTarget("Form1.frm", form, null, null, designer));
    }

    // Neither the property nor the undo list has this text yet, so only the undo list being there can keep the question.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Typed_text_is_an_edit_under_way_until_its_committed(bool enter)
    {
        var (window, editor, row) = Row();
        try
        {
            editor.Focus();
            SavedFormDecision([window]).Should().Be(ReloadDecision.CleanReload, "the row only has the keyboard");

            window.KeyTextInput("Hello");
            row.Value.Should().Be("Form1");
            SavedFormDecision([window]).Should().Be(ReloadDecision.Conflict, "a reload would drop the text without a question");

            if (enter)
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            else
                TopLevel.GetTopLevel(editor)!.FocusManager!.Focus(null);
            row.Value.Should().NotBe("Form1");
            SavedFormDecision([window]).Should().Be(ReloadDecision.CleanReload, "the property has the text now, and a real one would show it");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Set_value_commits_and_says_so()
    {
        var (window, editor, row) = Row();
        try
        {
            var outcome = UiAutomationDriver.Interact(editor, "set_value", "Hello");

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Committed.Should().BeTrue("the interact tool decides whether to read the value back on this (#634)");
            outcome.Detail.Should().EndWith(", and committed it");
            row.Value.Should().Be("Hello");
            Dispatcher.UIThread.RunJobs();
            UiAutomationDriver.RefusedCommit(editor, "Hello").Should().BeNull("the value held");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Set_value_on_a_refused_value_says_what_the_row_shows_instead()
    {
        var (window, editor, row) = Row();
        try
        {
            var outcome = UiAutomationDriver.Interact(editor, "set_value", "a bad caption");
            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Committed.Should().BeTrue();

            // What the interact tool does next: let the source's posted reaction run, then read the box back.
            Dispatcher.UIThread.RunJobs();

            var refused = UiAutomationDriver.RefusedCommit(editor, "a bad caption");
            refused.Should().StartWith(", but after committing it shows 'Form1'");
            UiAutomationDriver.WithRefusal(outcome, refused!).Detail.Should()
                .Contain("to 'a bad caption', but after committing it shows 'Form1'")
                .And.NotContain("and committed it", "the claim is replaced, not contradicted");
            row.Value.Should().Be("Form1");
            editor.Text.Should().Be("Form1");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Set_value_on_an_unbound_box_commits_nothing_and_is_not_flagged()
    {
        var box = new TextBox();
        var window = new Window { Content = box };
        window.Show();
        try
        {
            var outcome = UiAutomationDriver.Interact(box, "set_value", "Hello");

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Committed.Should().BeFalse("there is no source to refuse it");
            outcome.Detail.Should().NotContain("committed");
        }
        finally { window.Close(); }
    }

    [Fact]
    public void The_committed_flag_is_not_part_of_the_reply()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new InteractOutcome(true, "peer", "d", null, Committed: true));

        json.Should().NotContainEquivalentOf("committed", "the detail says it in words; the flag is for the tool");
    }
}
