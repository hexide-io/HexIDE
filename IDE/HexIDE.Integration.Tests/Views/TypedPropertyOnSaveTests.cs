using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A value typed into a Properties row and not yet entered is part of the form for a save, a close, an exit and a run (#8501).
/// The row used to hand it over only on Enter or when it lost the focus, which none of those takes away: Ctrl+S wrote the form
/// without it, and closing the window lost it without a question.
/// </summary>
/// <remarks>The Properties window, the designer and the files are real. Only the dialogs are answered here.</remarks>
public sealed class TypedPropertyOnSaveTests : IDisposable
{
    private const string Invalid = "Str.Tool.Properties.InvalidValue";
    private const string Source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n"
        + "   ClientHeight    =   3015\r\n   ClientLeft      =   120\r\n   ClientTop       =   465\r\n   ClientWidth     =   4560\r\n"
        + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\n   StartUpPosition =   3  'Windows Default\r\n   Begin VB.CommandButton Command1 \r\n"
        + "      BackColor       =   &H000000FF&\r\n      Caption         =   \"One\"\r\n      Height          =   495\r\n      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n      Top             =   240\r\n      Width           =   1215\r\n   End\r\nEnd\r\n"
        + "Attribute VB_Name = \"Form1\"\r\nAttribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = False\r\n"
        + "Attribute VB_PredeclaredId = True\r\nAttribute VB_Exposed = False\r\nOption Explicit\r\n";

    private readonly CultureInfo cultureBefore = CultureInfo.CurrentCulture;
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-typed-property-").FullName;
    private readonly EventBus bus = new();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private FormEditViewModel? designer;
    private PropertiesToolViewModel? grid;
    private PropertiesToolView? view;
    private Window? window;
    private string[] askedAbout = [];

    public TypedPropertyOnSaveTests()
    {
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var question = call.Arg<SaveChangesViewModel>();
            askedAbout = [.. question.ChangedFiles.Select(file => file.Name)];
            question.Yes();
            return true;
        });
        manager = new ProjectManager(Substitute.For<IEditorService>(), bus);
        service = new ProjectService(() => throw new InvalidOperationException(), windows, bus, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(),
            new FileBaselineStore(), localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = cultureBefore;
        window?.Close();
        designer?.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    private string FormPath => Path.Join(directory, "Form1.frm");
    private string Written => File.ReadAllText(FormPath);
    private FormDefinition Form => manager.LoadedProjects.Single().Forms.Single();
    private ComponentInstance Button => Form.Components[1];

    private async Task Open(bool designerFirst = false)
    {
        File.WriteAllText(FormPath, Source, Encoding.Latin1);
        File.WriteAllText(Path.Join(directory, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\n");
        File.WriteAllText(Path.Join(directory, "P.vbp"),
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
        await service.OpenProject(Path.Join(directory, "P.vbp"));
        // The bus calls the newest subscriber first, so this decides whether the designer or the row answers a save first.
        if (designerFirst)
        {
            ShowDesigner();
            ShowGrid();
        }
        else
        {
            ShowGrid();
            ShowDesigner();
        }
        dock.ActiveDocument.Returns(designer);
        dock.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(dock,
            new System.ComponentModel.PropertyChangedEventArgs(nameof(IDocumentDockService.ActiveDocument)));
        Dispatcher.UIThread.RunJobs();
        window!.UpdateLayout();
    }

    private void ShowGrid()
    {
        grid = new PropertiesToolViewModel(dock, bus, windows, localization);
        view = new PropertiesToolView { DataContext = grid };
        window = new Window { Content = view, Width = 400, Height = 900 };
        // The rows' own templates, which only the application's resources hold.
        var app = new App();
        app.LoadMarkup();
        var resources = app.Resources;
        app.Resources = new ResourceDictionary();
        window.Resources.MergedDictionaries.Add(resources);
        window.Show();
    }

    private void ShowDesigner()
    {
        designer = new FormEditViewModel(null!, bus, service, Substitute.For<IEditorService>(), windows,
            Substitute.For<ISettingsService>(), localization).Initialize(Form);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Instance == Button);
    }

    private TextBox Editor(string property)
    {
        view!.FindControl<TabItem>("AlphabeticPropertiesTab")!.IsSelected = true;
        grid!.SelectedProperty = grid.Properties.Single(row => row.Name == property);
        window!.UpdateLayout();
        var list = view!.FindControl<ListBox>("AlphabeticProperties")!;
        list.ScrollIntoView(list.SelectedIndex);
        window.UpdateLayout();
        return list.ContainerFromIndex(list.SelectedIndex)!.GetVisualDescendants().OfType<TextBox>().Single();
    }

    /// <summary>Types over a row's value and leaves the focus there, with no Enter.</summary>
    private TextBox Type(string property, string text)
    {
        var editor = Editor(property);
        editor.Focus().Should().BeTrue();
        editor.SelectAll();
        window!.KeyTextInput(text);
        editor.Text.Should().Be(text);
        editor.IsFocused.Should().BeTrue();
        return editor;
    }

    private async Task<bool> Leave(string route)
    {
        var closed = false;
        switch (route)
        {
            case "save form": await service.SaveForm(Form, saveAs: false); break;
            case "save project": await service.SaveAllProjects(saveAs: false); break;
            case "close": await service.UnloadAllProjects(); break;
            case "exit":
                await MainWindowClose.ConfirmThenCloseAsync(Substitute.For<IProjectRunnerService>(), service, () => false,
                    () => Task.CompletedTask, forceCloseWithoutPrompt: false, () => closed = true);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(route));
        }
        return closed;
    }

    private string[] Boxes() => windows.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
        .Select(call => (string)call.GetArguments()[0]!).ToArray();

    [AvaloniaTheory]
    [InlineData("save form", false)]
    [InlineData("save form", true)]
    [InlineData("save project", false)]
    [InlineData("save project", true)]
    [InlineData("close", false)]
    [InlineData("close", true)]
    [InlineData("exit", false)]
    [InlineData("exit", true)]
    public async Task A_value_still_being_typed_is_kept(string route, bool designerFirst)
    {
        await Open(designerFirst);
        Type("Caption", "Zwei");

        var closed = await Leave(route);

        Written.Should().Contain("Caption         =   \"Zwei\"").And.NotContain("\"One\"");
        closed.Should().Be(route == "exit");
        if (route is "close" or "exit")
            askedAbout.Should().Equal("Form1");
        Boxes().Should().BeEmpty();
    }

    // Such a form is read-only, and its rows still take what's typed. It never counted as changed, so this went without a question (#9238).
    [AvaloniaTheory]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task A_value_typed_for_a_form_that_couldnt_be_written_as_it_was_read_is_asked_about(string route)
    {
        await Open();
        Form.MarkCouldNotBeWritten("the gauge is broken");
        service.HasUnsavedChanges(Form).Should().BeFalse();
        Type("Caption", "Zwei");

        // The answer is to save it, and it can't be, so nothing closes.
        var leave = () => Leave(route);
        if (route == "close") await leave.Should().ThrowAsync<OperationCanceledException>();
        else (await leave()).Should().BeFalse();

        askedAbout.Should().Equal("Form1");
        designer!.IsModified.Should().BeTrue();
        Written.Should().Be(Source);
    }

    [AvaloniaFact]
    public async Task Typing_goes_on_after_a_save_and_the_value_can_be_undone()
    {
        await Open();
        var editor = Type("Caption", "Zw");

        await service.SaveForm(Form, saveAs: false);
        Dispatcher.UIThread.RunJobs();
        designer!.IsModified.Should().BeFalse("what was typed is what was saved");
        window!.KeyTextInput("ei");

        editor.Text.Should().Be("Zwei", "the caret stays behind what was typed");
        await service.SaveForm(Form, saveAs: false);
        Written.Should().Contain("\"Zwei\"");
        designer.UndoStack.Undo();
        designer.UndoStack.Undo();
        Button.GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("One");
    }

    // Crash recovery looks every few seconds, while somebody is still typing.
    [AvaloniaFact]
    public async Task The_crash_recovery_copy_leaves_a_half_typed_value_alone()
    {
        await Open();
        var editor = Type("Caption", "Zw");

        service.CaptureUnsavedWork();
        Dispatcher.UIThread.RunJobs();

        Button.GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("One");
        designer!.IsModified.Should().BeFalse();
        editor.Text.Should().Be("Zw");
        editor.IsFocused.Should().BeTrue();
    }

    // Giving a form's Left or Top the value it holds still has an effect: it sets the form's StartUpPosition.
    [AvaloniaTheory]
    [InlineData("Left", "en-US")]
    [InlineData("Top", "de-DE")]
    public async Task A_forms_position_nobody_typed_in_leaves_its_start_up_position_alone(string property, string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        await Open();
        designer!.SelectedComponent = designer.AllComponents.Single(c => c.Name == "Form1");
        Dispatcher.UIThread.RunJobs();
        Editor(property).Focus().Should().BeTrue();

        await service.UnloadAllProjects();

        askedAbout.Should().BeEmpty();
        Written.Should().Be(Source);
    }

    /// <summary>Every row a button has that can be typed in, focused and left as it is. German writes a comma for the point.</summary>
    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task A_row_nobody_typed_in_changes_nothing(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        await Open();
        var typeable = 0;
        foreach (var row in grid!.Properties.ToArray())
        {
            grid.SelectedProperty = row;
            window!.UpdateLayout();
            var list = view!.FindControl<ListBox>("AlphabeticProperties")!;
            list.ScrollIntoView(list.SelectedIndex);
            window.UpdateLayout();
            if (list.ContainerFromIndex(list.SelectedIndex)?.GetVisualDescendants().OfType<TextBox>()
                    .FirstOrDefault(t => t is { IsReadOnly: false, IsEffectivelyEnabled: true, IsEffectivelyVisible: true }) is not { } editor)
                continue;
            editor.Focus();
            typeable++;
            var (shown, value) = (editor.Text, (row as PropertyViewModel)?.Value);

            bus.Publish(new ApplyAllUnsavedChangesEvent());
            Dispatcher.UIThread.RunJobs();

            editor.Text.Should().Be(shown, "{0} was only looked at", row.Name);
            if (value is not null)
                ((PropertyViewModel)row).Value.Should().Be(value, "{0} was only looked at", row.Name);
            designer!.UndoStack.CanUndo.Should().BeFalse("{0} was only looked at", row.Name);
            service.HasUnsavedChanges(Form).Should().BeFalse("{0} was only looked at", row.Name);
        }

        typeable.Should().BeGreaterThan(8);
        Boxes().Should().BeEmpty();
        await service.UnloadAllProjects();
        askedAbout.Should().BeEmpty();
        Written.Should().Be(Source);
    }

    [AvaloniaTheory]
    [InlineData("Height", "600", "Height          =   600")]
    [InlineData("BackColor", "&H0000FF00&", "BackColor       =   &H0000FF00&")]
    public async Task A_number_and_a_colour_are_kept_as_well(string property, string typed, string line)
    {
        await Open();
        Type(property, typed);

        await service.SaveForm(Form, saveAs: false);

        Written.Should().Contain(line);
    }

    [AvaloniaTheory]
    [InlineData("save form")]
    [InlineData("save project")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task A_refused_value_is_said_once_and_the_old_one_stays(string route)
    {
        await Open();
        var editor = Type("Height", "abc");

        await Leave(route);

        Boxes().Should().Equal(Invalid);
        askedAbout.Should().BeEmpty("nothing changed");
        Written.Should().Be(Source);
        if (!route.StartsWith("save"))
            return;
        Dispatcher.UIThread.RunJobs();
        editor.Text.Should().Be("495", "as after Enter");
        await Leave(route);
        Boxes().Should().Equal(Invalid);
    }

    /// <summary>
    /// What becomes of a change from outside to the form's file, with the windows as they are (#8548). Null where it waits for
    /// an edit that can be half done (#8579).
    /// </summary>
    private ReloadDecision? OutsideChange() => FileWatcherService.EditUnderWay([window!]) ? null
        : new DirtyDetector(new FileBaselineStore(), service).Classify(new WatchedFileTarget(FormPath, Form, null, null, designer));

    // The row hands its text over on Ctrl+S and keeps the keyboard, so the form is saved, and only what is typed after that
    // could be lost to a reload.
    [AvaloniaFact]
    public async Task An_outside_change_is_taken_after_a_save_from_a_row_and_waits_once_typing_goes_on()
    {
        await Open();
        var editor = Type("Caption", "Zw");
        OutsideChange().Should().BeNull("what was typed would be lost, whether or not anything can be undone");

        await service.SaveForm(Form, saveAs: false);
        Dispatcher.UIThread.RunJobs();
        editor.IsFocused.Should().BeTrue();
        designer!.CanUndo.Should().BeTrue();
        OutsideChange().Should().Be(ReloadDecision.CleanReload, "the save took what was typed");

        window!.KeyTextInput("ei");
        OutsideChange().Should().BeNull("neither the form nor the undo list has it yet");
    }

    // An Undo puts the old value into the row while it has the keyboard. Nobody typed that.
    [AvaloniaFact]
    public async Task An_outside_change_is_taken_after_enter_undo_and_a_save()
    {
        await Open();
        Type("Caption", "Zwei");
        window!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Type("Caption", "Drei");
        window!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        var editor = Editor("Caption");
        editor.IsFocused.Should().BeTrue();
        designer!.UndoStack.Undo();
        Dispatcher.UIThread.RunJobs();
        editor.Text.Should().Be("Zwei");
        OutsideChange().Should().Be(ReloadDecision.Conflict, "the form isn't saved");

        await service.SaveForm(Form, saveAs: false);

        designer.CanUndo.Should().BeTrue();
        OutsideChange().Should().Be(ReloadDecision.CleanReload);
    }

    /// <summary>
    /// A colour's box, and a list's in its flyout, hold text where the property holds a value of its own type. A window keeps
    /// its focus when another program comes to the front, so a box that only has the keyboard must not hold a change up.
    /// </summary>
    /// <remarks>No property HexIDE ships is a list, so the row is built here, from the template a list's row would have.</remarks>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_outside_change_waits_for_a_colours_or_a_lists_box_only_once_something_is_typed(bool list)
    {
        await Open();
        Type("Caption", "Zwei");
        await service.SaveForm(Form, saveAs: false);
        designer!.CanUndo.Should().BeTrue();
        OutsideChange().Should().Be(ReloadDecision.CleanReload, "everything is saved");

        FlyoutBase? flyout = null;
        if (list)
        {
            var row = new PropertyBox
            {
                PropertyClass = new PropertyClass<List<string>?>("Lines", "", PropertyCategory.Misc),
                Object = new List<string> { "One" },
            };
            window!.Content = row;
            window.UpdateLayout();
            OutsideChange().Should().Be(ReloadDecision.CleanReload);
            var button = row.GetVisualDescendants().OfType<Button>().Single();
            flyout = button.Flyout!;
            flyout.ShowAt(button);
            Dispatcher.UIThread.RunJobs();
            ((TextBox)((Flyout)flyout).Content!).Focus().Should().BeTrue();
            OutsideChange().Should().Be(ReloadDecision.CleanReload, "it only has the keyboard");
            window.KeyTextInput("Two");
            ((List<string>)row.Object!).Should().Equal(["One"], "the row takes it when the flyout closes");
        }
        else
        {
            var editor = Editor("BackColor");
            editor.Focus().Should().BeTrue();
            OutsideChange().Should().Be(ReloadDecision.CleanReload, "it only has the keyboard");
            Type("BackColor", editor.Text!.ToLowerInvariant());
            OutsideChange().Should().Be(ReloadDecision.CleanReload, "that's the colour it has");
            Type("BackColor", "&H0000FF00&");
        }

        OutsideChange().Should().BeNull();
        if (list)
        {
            flyout!.Hide();
            return;
        }
        window!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        OutsideChange().Should().Be(ReloadDecision.Conflict, "the form has it now, and isn't saved");
    }

    [AvaloniaFact]
    public async Task A_modules_name_still_being_typed_is_kept()
    {
        await Open();
        var module = manager.LoadedProjects.Single().Modules.Single();
        bus.Publish(new ModulePropertiesSelectedEvent(module));
        window!.UpdateLayout();
        Type(grid!.Properties.Single().Name, "modText");

        await service.SaveAllProjects(saveAs: false);

        File.ReadAllText(Path.Join(directory, "Module1.bas")).Should().StartWith("Attribute VB_Name = \"modText\"\r\n");
        File.ReadAllText(Path.Join(directory, "P.vbp")).Should().Contain("Module=modText; Module1.bas");
    }
}
