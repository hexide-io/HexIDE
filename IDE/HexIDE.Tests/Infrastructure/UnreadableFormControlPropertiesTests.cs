using System.Text.Json;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Infrastructure;

public class UnreadableFormControlPropertiesTests : IDisposable
{
    // The #6731 fixture declares two bytes of text and holds one. The readable record holds one ASCII byte.
    private const string UnreadableRecord = "02000000E9";
    private const string ReadableRecord = "0100000041";
    private const string Citation = "$\"Form1.frx\":0000";
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-6798-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [AvaloniaTheory]
    [InlineData("Label1(2)", "Caption", Citation)]
    [InlineData("Command1", "ToolTipText", "(binaire)")]
    public async Task Detail_marks_unreadable_properties_in_place(string controlName, string property, string value)
    {
        var form = Load(UnreadableRecord);
        using var context = Context(form);
        var tools = new HexIdeTools(context);
        using var originalContext = Context(Load(UnreadableRecord, WithoutUnreadableNames()));
        var original = await new HexIdeTools(originalContext).GetFormControlsAsync("Form1", controlName: controlName);

        var reply = await tools.GetFormControlsAsync("Form1", controlName: controlName);

        reply.Error.Should().BeNull();
        reply.Properties.Should().Equal(original.Properties!.Select(row => row.Name == property
            ? new PropertyRow(property, value, false, UnreadableNote)
            : row));
    }

    [AvaloniaFact]
    public async Task Summary_names_each_unreadable_property()
    {
        var form = Load(UnreadableRecord);
        using var context = Context(form);

        var reply = await new HexIdeTools(context).GetFormControlsAsync("Form1");

        reply.Error.Should().BeNull();
        reply.Properties.Should().BeNull();
        reply.Note.Should().Contain($"{Distribution.DisplayName} couldn't read these properties from the form's companion file")
            .And.Contain("Label1(2).Caption").And.Contain("Command1.ToolTipText").And.Contain("controlName");
        reply.Controls.Single(c => c.Name == "Label1").Caption.Should().BeNullOrEmpty();
    }

    [AvaloniaFact]
    public async Task Summary_of_a_readable_form_keeps_the_same_reply()
    {
        var form = Load(ReadableRecord);
        using var context = Context(form);
        using var originalContext = Context(Load(ReadableRecord, WithoutUnreadableNames()));

        var reply = await new HexIdeTools(context).GetFormControlsAsync("Form1");
        var original = await new HexIdeTools(originalContext).GetFormControlsAsync("Form1");

        JsonSerializer.Serialize(reply, ReplyJson.Options).Should().Be(JsonSerializer.Serialize(original, ReplyJson.Options));
        reply.Note.Should().BeNull();
        reply.Controls.Single(c => c.Name == "Label1").Caption.Should().Be("A");
    }

    [AvaloniaTheory]
    [InlineData("Label1(2)", "Caption")]
    [InlineData("Command1", "ToolTipText")]
    public async Task Setting_an_unreadable_property_refuses_before_changing_or_saving(string controlName, string property)
    {
        var form = Load(UnreadableRecord);
        using var context = Context(form);
        using var designer = new FormEditViewModel(null!, context.EventBus, context.ProjectService, null!, null!,
            Substitute.For<ISettingsService>(), context.Localization).Initialize(form);
        context.DocumentDockService.OpenDocuments.Returns([designer]);
        var tools = new HexIdeTools(context);
        var control = form.Components.Single(c => PropertyText.AddressedName(c) == controlName);
        var propClass = control.BaseClass.PropertiesByName[property];
        // Every control's every row, so an edit to anything, not only this property, fails the test (#6798 review).
        var before = Snapshot(form);

        var reply = await tools.SetControlPropertyAsync("Form1", controlName.ToLowerInvariant(), property.ToLowerInvariant(), "replacement");

        reply.Success.Should().BeFalse();
        reply.Error.Should().Be($"Cannot set '{controlName}.{property}'. {UnreadableNote} Nothing was changed.");
        control.TryGetBoxedProperty(propClass, out _).Should().BeFalse();
        Snapshot(form).Should().Equal(before);
        designer.UndoStack.CanUndo.Should().BeFalse();
        await context.ProjectService.DidNotReceive().SaveForm(form, false, interactive: false,
            rewrites: Arg.Any<HexIDE.Projects.SaveRewriteReport>());

        var ordinary = await tools.SetControlPropertyAsync("Form1", controlName, "Tag", "ordinary");
        ordinary.Success.Should().BeTrue(ordinary.Error);
        control.GetPropertyOrDefault(VBProperties.TagProperty).Should().Be("ordinary");
    }

    [AvaloniaFact]
    public async Task A_form_format_without_the_interface_keeps_previous_listings_and_edits()
    {
        var form = Load(UnreadableRecord, WithoutUnreadableNames());
        using var context = Context(form);
        var tools = new HexIdeTools(context);

        (await tools.GetFormControlsAsync("Form1")).Note.Should().BeNull();
        var label = await tools.GetFormControlsAsync("Form1", controlName: "Label1(2)");
        var caption = label.Properties!.Single(row => row.Name == "Caption");
        caption.Value.Should().Be(Citation);
        caption.Settable.Should().BeFalse();
        caption.Note.Should().Contain("shows the default");
        var button = await tools.GetFormControlsAsync("Form1", controlName: "Command1");
        button.Properties.Should().Contain(new PropertyRow("ToolTipText", "", true));

        var edit = await tools.SetControlPropertyAsync("Form1", "Command1", "ToolTipText", "replacement");
        edit.Success.Should().BeTrue(edit.Error);
        form.Components.Single(c => PropertyText.AddressedName(c) == "Command1")
            .GetPropertyOrDefault(VBProperties.ToolTipTextProperty).Should().Be("replacement");
    }

    // An MDI form's designer isn't implemented, so the Properties window lists none of its properties; a Caption the reader
    // couldn't read still has a row, and setting it gets the same cause (#6798 review). Without the companion file, and with
    // a record it can't decode.
    [AvaloniaTheory]
    [InlineData(null, "(binaire)")]
    [InlineData(UnreadableRecord, "$\"MDIForm1.frx\":0000")]
    public async Task An_MDI_form_s_unreadable_caption_has_a_row_and_its_own_refusal(string? record, string value)
    {
        const string source = """
            VERSION 5.00
            Begin VB.MDIForm MDIForm1
               Caption = $"MDIForm1.frx":0000
               ClientHeight = 3300
               ClientWidth = 4000
            End
            Attribute VB_Name = "MDIForm1"
            """;
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format, WorkingDirectory = directory };
        var form = format.ReadForm(project, source.ReplaceLineEndings("\r\n"), record is null ? null : Convert.FromHexString(record),
            Substitute.For<IDeserializeErrorSink>())!;
        form.AbsolutePath = Path.Combine(directory, "MDIForm1.frm");
        project.AddForm(form);
        using var context = Context(form);
        var tools = new HexIdeTools(context);
        const string note = "couldn't read this property from the form's companion file, and the Properties window doesn't list it, "
            + "so it can't be set here.";

        var summary = await tools.GetFormControlsAsync("MDIForm1");
        var detail = await tools.GetFormControlsAsync("MDIForm1", controlName: "MDIForm1");
        var reply = await tools.SetControlPropertyAsync("MDIForm1", "MDIForm1", "caption", "Ledger");

        summary.Note.Should().Contain("MDIForm1.Caption").And.Contain("Pass controlName");
        var caption = detail.Properties!.Should().ContainSingle(row => row.Name == "Caption").Which;
        caption.Value.Should().Be(value);
        caption.Settable.Should().BeFalse();
        caption.Note.Should().EndWith(note);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Be($"Cannot set 'MDIForm1.Caption'. {Distribution.DisplayName} {note} Nothing was changed.");
        await context.ProjectService.DidNotReceive().SaveForm(form, false, interactive: false,
            rewrites: Arg.Any<HexIDE.Projects.SaveRewriteReport>());
    }

    private static (string Control, PropertyRow Row)[] Snapshot(FormDefinition form) =>
        [.. form.Components.SelectMany(c => PropertyText.Rows(c).Select(row => (PropertyText.AddressedName(c), row)))];

    private static string UnreadableNote => $"{Distribution.DisplayName} couldn't read this property from the form's companion file, "
        + "so the Properties window shows (binaire) and it can't be set here.";

    private static IFormFileFormat WithoutUnreadableNames()
    {
        var format = Substitute.For<IFormFileFormat>();
        format.CompanionPath(Arg.Any<string>()).Returns((string?)null);
        return format;
    }

    private FormDefinition Load(string record, IFormFileFormat? formFormat = null)
    {
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 3300
               ClientWidth = 4000
               Begin VB.Label Label1
                  Index = 2
                  Caption = $"Form1.frx":0000
                  BackColor = &H80000019&
               End
               Begin VB.CommandButton Command1
                  ToolTipText = $"Form1.frx":0000
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            Format = format,
            FormFormat = formFormat,
            WorkingDirectory = directory,
        };
        var form = format.ReadForm(project, source.ReplaceLineEndings("\r\n"), Convert.FromHexString(record),
            Substitute.For<IDeserializeErrorSink>())!;
        form.AbsolutePath = Path.Combine(directory, "Form1.frm");
        project.AddForm(form);
        return form;
    }

    private static IdeContext Context(FormDefinition form)
    {
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([form.Owner]);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns([]);
        var writer = Substitute.For<IProjectService>();
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<HexIDE.Projects.SaveRewriteReport>()).Returns(true);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Tool.Properties.Binary").Returns("(binaire)");
        return new IdeContext(projects, dock, Substitute.For<ILspClient>(), null!, Substitute.For<IProjectRunnerService>(),
            writer, new EventBus(), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, localization, null!);
    }
}
