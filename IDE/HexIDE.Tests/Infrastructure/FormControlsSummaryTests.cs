using HexIDE.Runtime.Serialization;
using System.Text.Json;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Infrastructure;

public class FormControlsSummaryTests : IClassFixture<Vb6FormatFixture>
{
    [AvaloniaTheory]
    [InlineData("add")]
    [InlineData("lookup")]
    [InlineData("delete")]
    [InlineData("submenu")]
    [InlineData("reorder")]
    [InlineData("undrawn")]
    public async Task Summary_reads_the_live_menu_editor_state(string check)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var root = new ComponentInstance(FormComponentClass.Instance, "Form1");
        var file = new ComponentInstance(MenuComponentClass.Instance, "mnuFile");
        var form = new FormDefinition(project, [root, file], "");
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        var windows = Substitute.For<IWindowManager>();
        using var designer = new HexIDE.VisualDesigner.FormEditViewModel(
            null!, Substitute.For<IEventBus>(), null!, null!, windows, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form);
        dock.OpenDocuments.Returns([designer]);
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            var editor = (HexIDE.VisualDesigner.MenuEditorViewModel)call[0];
            if (check == "delete")
            {
                editor.SelectedMenu = editor.FlatMenu[0];
                editor.Delete();
            }
            else
            {
                var help = editor.SelectedMenu!;
                help.Caption = "Help";
                help.Name = "mnuHelp";
                if (check == "submenu")
                {
                    editor.SelectedMenu = editor.FlatMenu[0];
                    editor.Insert();
                    editor.SelectedMenu!.Caption = "Open";
                    editor.SelectedMenu.Name = "mnuOpen";
                    editor.MoveRight();
                }
                if (check == "reorder")
                {
                    editor.SelectedMenu = help;
                    editor.MoveUp();
                }
            }
            return Task.FromResult(true);
        });
        await designer.EditMenu();
        if (check == "undrawn")
        {
            var drawn = new ComponentInstance(CommandButtonComponentClass.Instance, "Command1");
            var undrawn = new ComponentInstance(CommandButtonComponentClass.Instance, "Command2");
            designer.AllComponents.Add(new HexIDE.VisualDesigner.ComponentInstanceViewModel(designer, drawn));
            designer.AllComponents.Add(new HexIDE.VisualDesigner.ComponentInstanceViewModel(designer, undrawn));
            designer.Components.Add(designer.AllComponents.Single(c => c.Instance == drawn));
        }
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var result = await new HexIdeTools(context).GetFormControlsAsync("Form1",
            controlName: check == "lookup" ? "mnuHelp" : null);
        result.Error.Should().BeNull();
        if (check == "lookup")
        {
            result.Controls.Should().ContainSingle().Which.Name.Should().Be("mnuHelp");
            result.Properties.Should().Contain(p => p.Name == "Caption" && p.Value == "Help");
        }
        else if (check == "undrawn")
        {
            var buttons = result.Controls.Where(c => c.Name.StartsWith("Command")).ToArray();
            buttons.Select(c => c.Name).Should().Equal("Command1", "Command2");
            buttons.Select(c => c.ZOrder).Should().Equal(0, 1);
            buttons[1].Note.Should().Contain("designer does not draw");
        }
        else
        {
            var expected = check switch
            {
                "delete" => Array.Empty<string>(),
                "submenu" => ["mnuFile", "mnuOpen", "mnuHelp"],
                "reorder" => ["mnuHelp", "mnuFile"],
                _ => ["mnuFile", "mnuHelp"]
            };
            result.Controls.Where(c => c.Type == "VB.Menu").Select(c => c.Name).Should().Equal(expected);
        }
        foreach (var menu in result.Controls.Where(c => c.Type == "VB.Menu"))
            JsonSerializer.SerializeToElement(menu, ReplyJson.Options).TryGetProperty("zOrder", out _).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(false, "carried")]
    [InlineData(false, "carriedindexed")]
    [InlineData(false, "array")]
    [InlineData(false, "indexedarray")]
    [InlineData(false, "missingindex")]
    [InlineData(false, "missingcontrol")]
    [InlineData(false, "readonly")]
    [InlineData(false, "order")]
    [InlineData(false, "membership")]
    [InlineData(true, "membership")]
    [InlineData(false, "switch")]
    [InlineData(true, "switch")]
    [InlineData(false, "range")]
    [InlineData(true, "range")]
    public async Task SSTab_pages_are_addressable_without_pixels(bool open, string check)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        project.WorkingDirectory = Path.GetTempPath();
        var source = check is "indexedarray" or "missingindex" or "missingcontrol" ? SSTabArrayForm : """
            VERSION 5.00
            Begin VB.Form Form1
               Begin TabDlg.SSTab SSTab1
                  Width = 4995
                  Height = 3195
                  _ExtentX = 8811
                  _ExtentY = 5636
                  Tab = 1
                  Tab(0).Control(0) = "Command1"
                  Tab(0).ControlCount = 1
                  Tab(1).Control(0) = "Text1"
                  Tab(1).ControlCount = 1
                  Begin VB.CommandButton Command1
                     Left = -74670
                     Width = 1515
                     Height = 495
                  End
                  Begin VB.TextBox Text1
                     Left = 480
                     Width = 1215
                     Height = 390
                  End
               End
            End
            Attribute VB_Name = "Form1"
            """;
        source = check switch
        {
            "missingindex" => source.Replace("\"Text1(1)\"", "\"Text1(5)\"", StringComparison.Ordinal),
            "missingcontrol" => source.Replace("\"Text1(1)\"", "\"Nothing1\"", StringComparison.Ordinal),
            _ => source,
        };
        var form = new FormDeserializer().Deserialize(project, source, Substitute.For<IDeserializeErrorSink>())!;
        form.AbsolutePath = Path.Combine(project.WorkingDirectory, "hexide-2694-" + Guid.NewGuid() + ".frm");
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        var events = new EventBus();
        using var designer = open ? new HexIDE.VisualDesigner.FormEditViewModel(
            null!, events, null!, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form) : null;
        dock.OpenDocuments.Returns(designer is null ? [] : [designer]);
        var writer = Substitute.For<IProjectService>();
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<HexIDE.Projects.SaveRewriteReport>()).Returns(true);
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), writer, events, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var tools = new HexIdeTools(context);
        if (check is "carried" or "carriedindexed" or "array" or "readonly")
        {
            var tab = form.Components.Single(c => c.BaseClass is HexIDE.Runtime.Components.InBox.SSTabComponentClass);
            var saved = tab.GetPropertyOrDefault(HexIDE.Runtime.Components.InBox.SSTabSavedState.Property)!.CopyProperties();
            saved["Tab(1).Control(0)"] = check switch
            {
                "array" => "Text1",
                "carriedindexed" => "ImageCombo1(1)",
                _ => "ImageCombo1",
            };
            tab.SetProperty(HexIDE.Runtime.Components.InBox.SSTabSavedState.Property,
                new HexIDE.Runtime.Components.InBox.SSTabSavedState(saved));
            if (check == "array")
                form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Text1")
                    .UnknownRawProperties.Add(new("Index", ["Index = 0"]));
            else
                tab.AddPreservedChildSubtree(1, 0, check == "carriedindexed"
                    ? "Begin MSComctlLib.ImageCombo ImageCombo1\n   Index = 1\nEnd"
                    : "Begin MSComctlLib.ImageCombo ImageCombo1\nEnd");
            if (check == "readonly")
                form.MarkUnfaithfulToSave(UnfaithfulSaveCause.SSTabPageMetadata, "Test page reference");
            var before = form.Components.Select(c => c.GetPropertyOrDefault(VBProperties.LeftProperty)).ToArray();
            var reply = await tools.SetControlPropertyAsync("Form1", "SSTab1", "Tab", "0");
            reply.Success.Should().BeFalse();
            // An unsaveable form gets the same page refusal: the save verdict governs writing, not this tool's other properties.
            reply.Error.Should().Contain("page 1").And.Contain(check == "array"
                ? "An SSTab tab list naming a control array without an index is not measured (#6402)" : "ImageCombo1")
                .And.Contain("Nothing was changed");
            tab.GetPropertyOrDefault(HexIDE.Runtime.Components.InBox.SSTabSavedState.Property)!.Number("Tab", 0).Should().Be(1);
            form.Components.Select(c => c.GetPropertyOrDefault(VBProperties.LeftProperty)).Should().Equal(before);
            await writer.DidNotReceive().SaveForm(form, false, interactive: false, rewrites: Arg.Any<HexIDE.Projects.SaveRewriteReport>());
            if (check == "readonly")
            {
                // Other properties on an unsaveable form are still set in the IDE, as on main and as the Properties window does.
                var caption = await tools.SetControlPropertyAsync("Form1", "Command1", "Caption", "Go");
                caption.Error.Should().NotBe(HexIDE.Forms.ViewModels.CodeEditorViewModel.ReadOnlyWriteRefusal);
            }
        }
        else if (check is "indexedarray" or "missingindex" or "missingcontrol")
        {
            var reply = await tools.GetFormControlsAsync("Form1");
            reply.Error.Should().BeNull();
            var elements = reply.Controls.Where(c => c.Name == "Text1").OrderBy(c => c.Index).ToArray();
            elements.Select(c => c.Tab).Should().Equal(0, check == "indexedarray" ? 1 : (int?)null, null);

            var switched = await tools.SetControlPropertyAsync("Form1", "SSTab1", "Tab", "1");
            switched.Success.Should().BeTrue(switched.Error);
            var after = await tools.GetFormControlsAsync("Form1");
            after.Controls.Where(c => c.Name == "Text1").OrderBy(c => c.Index).Select(c => c.Left * 15)
                .Should().Equal(-74880, check == "indexedarray" ? 120 : -74880, -74880);
        }
        else if (check == "order")
        {
            var reply = await tools.GetFormControlsAsync("Form1", controlName: "SSTab1");
            reply.Properties!.Select(p => p.Name).Should().BeInAscendingOrder(Comparer<string>.Default);
        }
        else if (check == "membership")
        {
            foreach (var name in new string?[] { null, "Command1", "Text1", "SSTab1" })
            {
                var reply = await tools.GetFormControlsAsync("Form1", controlName: name);
                foreach (var row in reply.Controls)
                {
                    var json = JsonSerializer.SerializeToElement(row, ReplyJson.Options);
                    if (row.Container == "SSTab1")
                        json.GetProperty("tab").GetInt32().Should().Be(row.Name == "Command1" ? 0 : 1);
                    else
                        json.TryGetProperty("tab", out _).Should().BeFalse();
                }
            }
            var rows = (await tools.GetFormControlsAsync("Form1")).Controls.Where(c => c.Container == "SSTab1").ToArray();
            rows.Select(c => c.ZOrder).Should().Equal(0, 1);
        }
        else if (check == "range")
        {
            foreach (var value in new[] { "-1", "3" })
            {
                var reply = await tools.SetControlPropertyAsync("Form1", "SSTab1", "Tab", value);
                reply.Success.Should().BeFalse();
                reply.Error.Should().Contain("0 to 2");
            }
        }
        else
        {
            var before = await tools.GetFormControlsAsync("Form1", controlName: "SSTab1");
            before.Properties.Should().Contain(p => p.Name == "Tab" && p.Value == "1" && p.Settable);
            var reply = await tools.SetControlPropertyAsync("Form1", "SSTab1", "Tab", "0");
            reply.Success.Should().BeTrue(reply.Error);
            reply.Note.Should().Contain("Tab is now 0");
            var after = await tools.GetFormControlsAsync("Form1", controlName: "SSTab1");
            after.Properties.Should().Contain(p => p.Name == "Tab" && p.Value == "0" && p.Settable);
            var tab = form.Components.Single(c => c.BaseClass is HexIDE.Runtime.Components.InBox.SSTabComponentClass);
            ((HexIDE.Runtime.BuiltinControls.VBSSTab)HexIDE.Runtime.Components.InBox.SSTabComponentClass.Instance.InstantiateForDesigner(tab)).Tab.Should().Be(0);
            designer?.CanUndo.Should().BeFalse();
            form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command1")
                .GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(22);
            form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Text1")
                .GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(-4968);
        }
    }

    // Form A and its unresolved variants, forms C and D: https://github.com/hexide-io/HexIDE/pull/6445
    private const string SSTabArrayForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin TabDlg.SSTab SSTab1
              Width = 4995
              Height = 3195
              _ExtentX = 8811
              _ExtentY = 5636
              Tabs = 2
              Tab(0).ControlEnabled = -1
              Tab(0).Control(0) = "Text1(0)"
              Tab(0).ControlCount = 1
              Tab(1).ControlEnabled = 0
              Tab(1).Control(0) = "Text1(1)"
              Tab(1).ControlCount = 1
              Begin VB.TextBox Text1
                 Index = 0
                 Left = 120
                 Top = 600
              End
              Begin VB.TextBox Text1
                 Index = 1
                 Left = -74880
                 Top = 900
              End
              Begin VB.TextBox Text1
                 Index = 2
                 Left = -74880
                 Top = 1200
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Z_order_follows_live_reordering_within_each_container(bool nested)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var source = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.CommandButton Command1
                  Left = 300
                  Top = 300
                  Width = 1200
                  Height = 600
               End
               Begin VB.CommandButton Command2
                  Left = 300
                  Top = 300
                  Width = 1200
                  Height = 600
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var form = new FormDeserializer().Deserialize(project, source, Substitute.For<IDeserializeErrorSink>())!;
        if (nested)
        {
            var frame = new ComponentInstance(FrameComponentClass.Instance, "Frame1");
            foreach (var child in form.Components.Where(c => c.BaseClass is CommandButtonComponentClass))
                child.SetContainer(frame);
            form.UpdateComponents(form.Components.Append(frame).ToList());
        }
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns([]);
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var tools = new HexIdeTools(context);
        async Task Check(string[] names)
        {
            var reply = await tools.GetFormControlsAsync("Form1");
            reply.Error.Should().BeNull();
            var rows = reply.Controls.Where(c => c.Name.StartsWith("Command")).ToArray();
            rows.Select(c => c.Name).Should().Equal(names);
            rows.Select(c => c.Container).Should().OnlyContain(c => c == (nested ? "Frame1" : null));
            rows.Select(c => JsonSerializer.SerializeToElement(c, ReplyJson.Options).GetProperty("zOrder").GetInt32())
                .Should().Equal(0, 1);
            var one = await tools.GetFormControlsAsync("Form1", controlName: names[1]);
            JsonSerializer.SerializeToElement(one.Controls.Single(), ReplyJson.Options).GetProperty("zOrder").GetInt32()
                .Should().Be(1);
        }
        var closed = await tools.GetFormControlsAsync("Form1");
        using var designer = new HexIDE.VisualDesigner.FormEditViewModel(
            null!, Substitute.For<IEventBus>(), null!, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form);
        dock.OpenDocuments.Returns([designer]);
        var first = designer.AllComponents.Single(c => c.Name == "Command1");
        designer.SendToBack(first);
        designer.BringToFront(first);
        await Check(["Command2", "Command1"]);
        var opened = await tools.GetFormControlsAsync("Form1");
        opened.Controls.Should().Equal(closed.Controls);
        designer.SendToBack(first);
        await Check(["Command1", "Command2"]);
    }

    [AvaloniaTheory]
    [InlineData(null, false, false)]
    [InlineData(null, false, true)]
    [InlineData("imagecombo1", false, false)]
    [InlineData("imagecombo1", false, true)]
    [InlineData(null, true, false)]
    [InlineData(null, true, true)]
    [InlineData("imagecombo1", true, false)]
    [InlineData("imagecombo1", true, true)]
    public async Task Carried_controls_are_listed_and_found_by_name(string? name, bool nested, bool open)
    {
        var root = new ComponentInstance(FormComponentClass.Instance, "Form1");
        var frame = new ComponentInstance(FrameComponentClass.Instance, "Frame1");
        var parent = nested ? frame : root;
        parent.AddPreservedChildSubtree(nested ? 0 : 1, 0, """
            Begin MSComctlLib.ImageCombo ImageCombo1
               Left = 300
               Top = 450
               Width = 1200
               Height = 600
            End
            """);
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var menu = new ComponentInstance(MenuComponentClass.Instance, "Menu1");
        var form = new FormDefinition(project, [root, menu, frame], "");
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        var designer = open ? new HexIDE.VisualDesigner.FormEditViewModel(
            null!, Substitute.For<IEventBus>(), null!, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form) : null;
        dock.OpenDocuments.Returns(designer is null ? [] : [designer]);
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);

        var tools = new HexIdeTools(context);
        var missing = await tools.GetFormControlsAsync("Form1", controlName: "Absent");
        missing.Error.Should().Contain("ImageCombo1");
        var result = await tools.GetFormControlsAsync("Form1", controlName: name);
        result.Error.Should().BeNull();
        var row = result.Controls.Should().ContainSingle(c => c.Name == "ImageCombo1").Subject;
        row.Type.Should().Be("MSComctlLib.ImageCombo");
        (row.Left, row.Top, row.Width, row.Height).Should().Be((20d, 30d, 80d, 40d));
        row.Container.Should().Be(nested ? "Frame1" : null);
        var json = JsonSerializer.SerializeToElement(row, ReplyJson.Options);
        json.GetProperty("carried").GetBoolean().Should().BeTrue();
        json.GetProperty("zOrder").GetInt32().Should().Be(nested ? 0 : 1);
        json.GetProperty("note").GetString().Should().Contain("cannot be moved, sized or set");
        if (open && !nested)
        {
            designer!.BringToFront(designer.AllComponents.Single(c => c.Name == "Frame1"));
            var moved = await tools.GetFormControlsAsync("Form1");
            moved.Controls.Where(c => c.Name is not ("Form1" or "Menu1")).Select(c => c.Name).Should().Equal("ImageCombo1", "Frame1");
            moved.Controls.Where(c => c.Name is not ("Form1" or "Menu1"))
                .Select(c => JsonSerializer.SerializeToElement(c, ReplyJson.Options).GetProperty("zOrder").GetInt32())
                .Should().Equal(0, 1);
        }
        if (name is not null)
        {
            result.Controls.Should().HaveCount(1);
            result.Properties.Should().BeNull();
            result.Note.Should().Contain("cannot be moved, sized or set");
        }
    }

    [AvaloniaTheory]
    [InlineData("Line", true)]
    [InlineData("Line", false)]
    [InlineData("Shape", true)]
    [InlineData("Shape", false)]
    [InlineData("CommandButton", true)]
    [InlineData("CommandButton", false)]
    public async Task Summary_reports_only_properties_the_class_has(string type, bool value)
    {
        ComponentBaseClass componentClass = type switch
        {
            "Line" => LineComponentClass.Instance,
            "Shape" => ShapeComponentClass.Instance,
            _ => CommandButtonComponentClass.Instance
        };
        var control = new ComponentInstance(componentClass, "Control1");
        control.SetProperty(VBProperties.VisibleProperty, value);
        if (type == "CommandButton")
            control.SetProperty(VBProperties.EnabledProperty, value);
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var form = new FormDefinition(project,
            [new ComponentInstance(FormComponentClass.Instance, "Form1"), control], "");
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns([]);
        // Only these services are used by this read-only tool; the context also subscribes to diagnostics.
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var tools = new HexIdeTools(context);

        foreach (var name in new string?[] { null, "Control1" })
        {
            var result = await tools.GetFormControlsAsync("Form1", controlName: name);
            result.Error.Should().BeNull();
            var summary = result.Controls.Single(c => c.Name == "Control1");
            summary.Visible.Should().Be(value);
            ((bool?)summary.Enabled).Should().Be(type == "CommandButton" ? value : (bool?)null);
            var json = JsonSerializer.SerializeToElement(summary, ReplyJson.Options);
            json.GetProperty("visible").GetBoolean().Should().Be(value);
            if (type == "CommandButton")
                json.GetProperty("enabled").GetBoolean().Should().Be(value);
            else
                // The SDK omits nulls, as it already does for absent Caption/Text.
                json.TryGetProperty("enabled", out _).Should().BeFalse();
        }
    }

    [AvaloniaTheory]
    [InlineData("closed")]
    [InlineData("open")]
    [InlineData("undrawn")]
    public async Task Line_summary_explains_its_zero_bounds(string state)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var line = new ComponentInstance(LineComponentClass.Instance, "Line1");
        line.SetProperty(VBProperties.X1Property, 600d);
        line.SetProperty(VBProperties.Y1Property, 600d);
        line.SetProperty(VBProperties.X2Property, 2400d);
        line.SetProperty(VBProperties.Y2Property, 1200d);
        var form = new FormDefinition(project,
            [new ComponentInstance(FormComponentClass.Instance, "Form1"), line], "");
        project.AddForm(form);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var dock = Substitute.For<IDocumentDockService>();
        using var designer = state == "closed" ? null : new HexIDE.VisualDesigner.FormEditViewModel(
            null!, Substitute.For<IEventBus>(), null!, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<HexIDE.Localization.ILocalizationService>()).Initialize(form);
        if (state == "undrawn")
            designer!.Components.Remove(designer.AllComponents.Single(c => c.Instance == line));
        dock.OpenDocuments.Returns(designer is null ? [] : [designer]);
        using var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        var tools = new HexIdeTools(context);

        var list = await tools.GetFormControlsAsync("Form1");
        var detail = await tools.GetFormControlsAsync("Form1", controlName: "Line1");

        list.Error.Should().BeNull();
        detail.Error.Should().BeNull();
        var summary = list.Controls.Single(c => c.Name == "Line1");
        detail.Controls.Should().ContainSingle().Which.Should().Be(summary);
        var json = JsonSerializer.SerializeToElement(summary, ReplyJson.Options);
        foreach (var bound in new[] { "left", "top", "width", "height" })
            json.GetProperty(bound).GetDouble().Should().Be(0);
        json.TryGetProperty("note", out var noteElement).Should().BeTrue();
        var note = noteElement.GetString();
        note.Should().Contain("A Line has no Left, Top, Width or Height, so these read 0.")
            .And.Contain("X1, Y1, X2 and Y2").And.Contain("controlName");
        if (state == "undrawn")
            note.Should().Contain("The designer does not draw this component.");
        detail.Properties.Should().Contain(p => p.Name == "X1" && p.Value == "600" && p.Settable)
            .And.Contain(p => p.Name == "Y1" && p.Value == "600" && p.Settable)
            .And.Contain(p => p.Name == "X2" && p.Value == "2400" && p.Settable)
            .And.Contain(p => p.Name == "Y2" && p.Value == "1200" && p.Settable);
    }
}
