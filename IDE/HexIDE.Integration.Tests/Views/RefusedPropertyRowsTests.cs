using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

public class RefusedPropertyRowsTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new System.InvalidOperationException(message);
    }

    // Width and refusal examples recorded in https://github.com/hexide-io/HexIDE/issues/4180.
    [AvaloniaTheory]
    [InlineData("Width", "abc", 1215d, 81d, "Str.Tool.Properties.InvalidValue", MessageBoxIcon.Error)]
    // #589 refuses a negative size; the row must come back in twips as well (#4180).
    [InlineData("Width", "-10", 1215d, 81d, "Str.Tool.Properties.InvalidValue", MessageBoxIcon.Error)]
    [InlineData("TabIndex", "abc", 0, 0, "Str.Tool.Properties.InvalidValue", MessageBoxIcon.Error)]
    // #5762, measured in https://github.com/hexide-io/HexIDE/pull/6133.
    [InlineData("Left", "2147483648", 150d, 10d, "Str.Tool.Properties.Overflow", MessageBoxIcon.Warning)]
    [InlineData("Left", "1e15", 150d, 10d, "Str.Tool.Properties.Overflow", MessageBoxIcon.Warning)]
    [InlineData("Left", "1E+39", 150d, 10d, "Str.Tool.Properties.InvalidValue", MessageBoxIcon.Error)]
    public void Enter_refusal_restores_the_rows_own_units(string property, string input, object shown, object stored,
        string message, MessageBoxIcon icon) =>
        Enter_value(property, input, shown, shown, stored, message, icon);

    // #5762, measured in https://github.com/hexide-io/HexIDE/pull/6133.
    [AvaloniaTheory]
    [InlineData("Width", "300000", 1215d, 245745d, "2.45745e5")]
    [InlineData("Left", "-300000", 150d, -245760d, "-2.45760e5")]
    [InlineData("Left", "2147483520", 150d, 245745d, "2.45745e5")]
    public void Enter_clamps_the_value_and_shows_what_will_be_saved(
        string property, string input, double before, double after, string shown) =>
        Enter_value(property, input, before, shown, after / 15);

    // #6141, saved spellings and clamped row text measured in https://github.com/hexide-io/HexIDE/pull/6133.
    [AvaloniaFact]
    public void A_position_below_the_exponent_threshold_shows_decimal() =>
        Enter_value("Left", null, 99990d, 99990d, 99990 / 15d, initialLeft: "99990");

    [AvaloniaTheory]
    [InlineData("1.00005e5")]
    [InlineData("100005")]
    public void Enter_sets_the_position_and_shows_exponent_text(string input) =>
        Enter_value("Left", input, 150d, "1.00005e5", 100005 / 15d);

    [AvaloniaFact]
    public void Enter_on_unchanged_exponent_text_preserves_the_position() =>
        Enter_value("Left", null, "2.45745e5", "2.45745e5", 245745 / 15d, initialLeft: "2.45745e5");

    // #6140, measured on VB6 SP6 in the oracle's "A form's own Left, Top, Width and Height typed out of range".
    [AvaloniaTheory]
    [InlineData("Left", "300000", "2.45745e5")]
    [InlineData("Top", "-300000", "-2.45760e5")]
    [InlineData("Left", "1000", 1000d)]
    [InlineData("Top", "1000", 1000d)]
    public void Enter_shows_the_forms_outer_position_and_sets_manual_startup(string property, string input, object shown)
    {
        var form = FormDefinition.NewForm(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        Enter_value(form, "Form1", property, input, 0d, shown, null);
    }

    // #6140, measured on VB6 SP6 in the oracle's "A form's own Left, Top, Width and Height typed out of range"
    // and "A form's Width and Height typed out of range on a second screen size".
    [AvaloniaTheory]
    [InlineData(1920, 1200, "Width", "6000", 6000, 5760)]
    [InlineData(1920, 1200, "Width", "300000", 28800, 28560)]
    [InlineData(1920, 1200, "Width", "2147483520", 28800, 28560)]
    [InlineData(1920, 1200, "Width", "2147483648", 4800, 4560)]
    [InlineData(1920, 1200, "Height", "4000", 4000, 3420)]
    [InlineData(1920, 1200, "Height", "300000", 18000, 17415)]
    [InlineData(1920, 1200, "Height", "2147483520", 18000, 17415)]
    [InlineData(1920, 1200, "Height", "2147483648", 3600, 3015)]
    [InlineData(1280, 1024, "Width", "6000", 6000, 5760)]
    [InlineData(1280, 1024, "Width", "300000", 19200, 18960)]
    [InlineData(1280, 1024, "Height", "4000", 4000, 3420)]
    [InlineData(1280, 1024, "Height", "300000", 15360, 14775)]
    public void Enter_shows_the_forms_outer_size_bounded_by_the_screen(
        int width, int height, string property, string input, double shown, int client)
    {
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 4560
               ClientHeight = 3015
               ClientLeft = 120
               ClientTop = 465
               StartUpPosition = 3
            End
            Attribute VB_Name = "Form1"
            """;
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;
        var before = property == "Width" ? 4800d : 3600d;
        var overflow = input == "2147483648";
        Enter_value(form, "Form1", property, input, before, shown, null,
            overflow ? "Str.Tool.Properties.Overflow" : null, MessageBoxIcon.Warning,
            new PixelSize(width, height), saved => saved.Should().MatchRegex($@"(?m)^ +Client{property} += +{client}\r?$")
                .And.MatchRegex($@"(?m)^ +Scale{property} += +{client}\r?$")
                .And.MatchRegex(@"(?m)^ +StartUpPosition += +3\b"));
    }

    private static void Enter_value(string property, string? input, object before, object shown, object stored,
        string? message = null, MessageBoxIcon icon = MessageBoxIcon.Error, string initialLeft = "150")
    {
        string source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.CommandButton Command1
                  Left = {initialLeft}
                  Width = 1215
                  Height = 495
                  TabIndex = 0
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;
        Enter_value(form, "Command1", property, input, before, shown, stored, message, icon);
    }

    private static void Enter_value(FormDefinition form, string componentName, string property, string? input, object before,
        object shown, object? stored, string? message = null, MessageBoxIcon icon = MessageBoxIcon.Error,
        PixelSize? primaryScreenSize = null, System.Action<string>? assertSaved = null)
    {
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var messages = Substitute.For<IWindowManager>();
        using var designer = new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            null!, messages, Substitute.For<ISettingsService>(), loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, Substitute.For<IEventBus>(), messages, loc)
        {
            PrimaryScreen = () => primaryScreenSize is { } size ? (size, 1) : null,
        };
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Name == componentName);
        grid.FilterText = property;
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.Name == property);
        var initialValue = row.Value;
        var view = new PropertiesToolView { DataContext = grid };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        try
        {
            window.Show();
            view.FindControl<TabItem>("AlphabeticPropertiesTab")!.IsSelected = true;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var box = view.GetVisualDescendants().OfType<PropertyBox>()
                .Single(b => b.IsEffectivelyVisible && b.PropertyClass == row.PropertyClass);
            // PropertyBox.axaml is compiled internal to the IDE. Reproduce its generic editor,
            // as PropertyRowCommitTests does, keeping the real row binding and Enter handler.
            box.GenericTemplate = new FuncDataTemplate<object?>((_, _) =>
            {
                var text = new TextBox();
                text.Bind(TextBox.TextProperty, new Binding(nameof(PropertyBox.Object))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(PropertyBox) },
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                });
                return text;
            });
            box.Template = new FuncControlTemplate<PropertyBox>((_, scope) =>
                new Panel { Name = "PART_Panel" }.RegisterInNameScope(scope));
            window.UpdateLayout();
            var editor = box.GetVisualDescendants().OfType<TextBox>().Single();
            var initialText = editor.Text;
            editor.Focus().Should().BeTrue();
            if (input is not null)
            {
                editor.SelectAll();
                window.KeyTextInput(input);
                editor.Text.Should().Be(input);
            }
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            if (stored is not null)
                designer.SelectedComponent.Instance.GetBoxedPropertyOrDefault(row.PropertyClass).Should().Be(stored);
            initialValue.Should().Be(before);
            initialText.Should().Be(before.ToString());
            row.Value.Should().Be(shown);
            editor.Text.Should().Be(shown.ToString());
            if (message is not null)
                messages.Received(1).MessageBox(message, icon: icon);
            else
                messages.ReceivedCalls().Should().NotContain(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox));

            if (assertSaved is not null)
                assertSaved(new FormSerializer().Serialize(form, "Form1.frm").frmText);
            else if (message is null)
            {
                var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
                if (componentName == form.Name)
                {
                    var root = form.Components[0];
                    root.GetPropertyOrDefault(VBProperties.StartUpPositionProperty).Should().Be(VBStartupPosition.StartUpManual);
                    saved.Should().NotContain("StartUpPosition");

                    designer.UndoStack.Undo();
                    row.Value.Should().Be(before);
                    root.GetPropertyOrDefault(VBProperties.StartUpPositionProperty).Should().Be(VBStartupPosition.StartUpWindowsDefault);
                }
                else
                {
                    saved.Should().MatchRegex($@"(?m)^ +{property} += +{Regex.Escape(shown.ToString()!)}\r?$");
                }
            }
        }
        finally { window.Close(); }
    }
}
