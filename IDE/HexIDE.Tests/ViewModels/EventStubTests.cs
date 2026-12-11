using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// The procedure the code window adds when the developer asks for an event: a double-click on the form or a control,
/// or an event picked in the Procedure box (hexide-io/HexIDE#1532).
/// </summary>
/// <remarks>
/// Measured in VB6's IDE: a double-click on a form with no code writes <c>Private Sub Form_Load()</c>, a blank line
/// and <c>End Sub</c>, CRLF, straight after the <c>Attribute</c> lines. On a form with code it goes at the end, one
/// blank line below it, and the caret is on the blank line inside (docs/vb6-fidelity-oracle/what-vb6s-add-form-saves.md, "What VB6's Add Form
/// saves"). Since a new form no longer starts with a <c>Form_Load</c>, this is how every new form gets one.
/// </remarks>
public class EventStubTests : IDisposable, IClassFixture<Vb6FormatFixture>
{
    private readonly List<CodeEditorViewModel> made = [];
    private Action<CreateOrNavigateToSubEvent>? navigate;

    public void Dispose()
    {
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private static readonly ProjectDefinition Project = new(VBProjectType.EXE, "Project1");

    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private const string Attributes =
        "Attribute VB_Name = \"Form1\"\r\n" +
        "Attribute VB_GlobalNameSpace = False\r\n" +
        "Attribute VB_Creatable = False\r\n" +
        "Attribute VB_PredeclaredId = True\r\n" +
        "Attribute VB_Exposed = False\r\n";

    private const string FormWithCode =
        "VERSION 5.00\r\n" +
        "Begin VB.Form Form1 \r\n" +
        "   Caption         =   \"Form1\"\r\n" +
        "   Begin VB.CommandButton Command1 \r\n" +
        "      Caption         =   \"Command1\"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        Attributes +
        "Option Explicit\r\n" +
        "\r\n" +
        "Private Sub Zeta()\r\n" +
        "    Debug.Print 1\r\n" +
        "End Sub\r\n";

    private CodeEditorViewModel Open(FormDefinition form, ILspClient? lspClient = null) =>
        CreateEditor(lspClient).Initialize(form);

    private CodeEditorViewModel CreateEditor(ILspClient? lspClient = null)
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe(Arg.Do<Action<CreateOrNavigateToSubEvent>>(a => navigate = a)).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), eventBus, lspClient ?? Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(), Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<ILocalizationService>());
        made.Add(vm);
        return vm;
    }

    /// <summary>Where the blank line inside the procedure just added starts.</summary>
    private static int BlankLineIn(CodeEditorViewModel vm, string declaration) =>
        vm.Document.Text.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length;

    [AvaloniaFact]
    public void A_double_click_on_a_new_form_adds_Form_Load_as_VB6_writes_it()
    {
        var form = FormDefinition.NewForm(Project, FormComponentClass.Instance, "Form1");
        var vm = Open(form);

        navigate!(new CreateOrNavigateToSubEvent(form, "Form_Load", "Form", "Load"));

        vm.Document.Text.Should().EndWith(Attributes + "Private Sub Form_Load()\r\n\r\nEnd Sub\r\n",
            "VB6 writes it Private, in CRLF, straight after the Attribute lines");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, "Private Sub Form_Load()\r\n"));
    }

    [AvaloniaFact]
    public void A_double_click_on_a_form_with_code_adds_Form_Load_at_the_end_one_blank_line_below_it()
    {
        var form = new FormDeserializer().Deserialize(Project, FormWithCode, NullSink.Instance)!;
        var vm = Open(form);

        navigate!(new CreateOrNavigateToSubEvent(form, "Form_Load", "Form", "Load"));

        vm.Document.Text.Should().EndWith(
            "Private Sub Zeta()\r\n    Debug.Print 1\r\nEnd Sub\r\n\r\nPrivate Sub Form_Load()\r\n\r\nEnd Sub\r\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, "Private Sub Form_Load()\r\n"));
    }

    [AvaloniaFact]
    public void An_event_picked_in_the_Procedure_box_is_added_as_a_double_click_adds_it()
    {
        var form = new FormDeserializer().Deserialize(Project, FormWithCode, NullSink.Instance)!;
        var vm = Open(form);

        vm.SelectedObject = "Command1";
        vm.SelectedProcedure = "Click";

        vm.Document.Text.Should().EndWith(
            "End Sub\r\n\r\nPrivate Sub Command1_Click()\r\n\r\nEnd Sub\r\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, "Private Sub Command1_Click()\r\n"));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_double_click_skips_a_caption_naming_the_handler(bool handlerExists)
    {
        var source = FormWithCode.Replace("\"Command1\"", "\"sUb Command1_Click\"");
        if (handlerExists) source += "\r\nPrivate Sub Command1_Click()\r\n\r\nEnd Sub\r\n";
        var form = new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
        var vm = Open(form);
        var before = vm.Document.Text;

        navigate!(new CreateOrNavigateToSubEvent(form, "Command1_Click", "Command1", "Click"));

        vm.CaretOffset.Should().Be(BlankLineIn(vm, "Private Sub Command1_Click()\r\n"));
        if (handlerExists) vm.Document.Text.Should().Be(before);
        else vm.Document.Text.Should().EndWith("Private Sub Command1_Click()\r\n\r\nEnd Sub\r\n");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Procedure_box_skips_a_caption_naming_the_handler(bool handlerExists)
    {
        var source = FormWithCode.Replace("\"Command1\"", "\"sUb Command1_Click\"");
        if (handlerExists) source += "\r\nPrivate Sub Command1_Click()\r\n\r\nEnd Sub\r\n";
        var form = new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
        var vm = Open(form);
        var before = vm.Document.Text;

        vm.SelectedObject = "Command1";
        vm.SelectedProcedure = "Click";

        var declaration = vm.Document.Text.IndexOf("Private Sub Command1_Click()", StringComparison.Ordinal);
        declaration.Should().BeGreaterThan(0);
        vm.CaretOffset.Should().Be(handlerExists
            ? vm.Document.GetLineByOffset(declaration).EndOffset
            : BlankLineIn(vm, "Private Sub Command1_Click()\r\n"));
        if (handlerExists) vm.Document.Text.Should().Be(before);
        else vm.Document.Text.Should().EndWith("Private Sub Command1_Click()\r\n\r\nEnd Sub\r\n");
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Event_navigation_skips_a_member_attribute_naming_the_handler(bool dropdown, bool handlerExists)
    {
        var source = FormWithCode.Replace("Private Sub Zeta()\r\n",
            "Private Sub Zeta()\r\nAttribute Zeta.VB_Description = \"Undoes what Sub Command1_Click did\"\r\n");
        if (handlerExists) source += "\r\nPrivate Sub Command1_Click()\r\n\r\nEnd Sub\r\n";
        var form = new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
        var vm = Open(form);
        var before = vm.Document.Text;

        if (dropdown)
        {
            vm.SelectedObject = "Command1";
            vm.SelectedProcedure = "Click";
        }
        else navigate!(new CreateOrNavigateToSubEvent(form, "Command1_Click", "Command1", "Click"));

        var declaration = vm.Document.Text.IndexOf("Private Sub Command1_Click()", StringComparison.Ordinal);
        declaration.Should().BeGreaterThan(0);
        vm.CaretOffset.Should().Be(dropdown && handlerExists
            ? vm.Document.GetLineByOffset(declaration).EndOffset
            : BlankLineIn(vm, "Private Sub Command1_Click()\r\n"));
        vm.IsReadOnlyRegion(vm.CaretOffset, 0).Should().BeFalse();
        if (handlerExists) vm.Document.Text.Should().Be(before);
        else vm.Document.Text.Should().EndWith("Private Sub Command1_Click()\r\n\r\nEnd Sub\r\n");
    }

    [AvaloniaFact]
    public void A_double_click_navigates_past_the_handlers_member_attributes()
    {
        var source = FormWithCode + "\r\nPrivate Sub Command1_Click()\r\n"
            + "Attribute Command1_Click.VB_Description = \"Clicks\"\r\n"
            + "    Debug.Print 2\r\nEnd Sub\r\n";
        var form = new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
        var vm = Open(form);

        navigate!(new CreateOrNavigateToSubEvent(form, "Command1_Click", "Command1", "Click"));

        vm.CaretOffset.Should().Be(vm.Document.Text.IndexOf("    Debug.Print 2", StringComparison.Ordinal));
        vm.IsReadOnlyRegion(vm.CaretOffset, 0).Should().BeFalse();
    }

    // VB6 SP6 IDE measurements recorded in hexide-io/HexIDE#4205 (oracle PR #4358).
    [AvaloniaTheory]
    [InlineData(false, "Click", "Index As Integer")]
    [InlineData(false, "MouseDown", "Index As Integer, Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData(true, "Click", "Index As Integer")]
    public void An_array_elements_stub_puts_Index_first(bool doubleClick, string eventName, string arguments)
    {
        var source = FormWithCode.Replace("      Caption", "      Index = 0\r\n      Caption");
        var form = new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
        var vm = Open(form);
        if (doubleClick) navigate!(new CreateOrNavigateToSubEvent(form, "Command1_Click", "Command1", "Click"));
        else
        {
            vm.SelectedObject = "Command1";
            vm.SelectedProcedure = eventName;
        }
        vm.Document.Text.ReplaceLineEndings("\n").Should().Contain(
            $"Private Sub Command1_{eventName}({arguments})\n\nEnd Sub");
    }

    private static FormDefinition FormWithArray(string secondName = "Command1")
    {
        var source = FormWithCode.Replace("      Caption", "      Index = 0\r\n      Caption")
            .Replace("   End\r\nEnd\r\n", "   End\r\n"
                + $"   Begin VB.CommandButton {secondName} \r\n      Index = 1\r\n   End\r\nEnd\r\n");
        return new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;
    }

    // The Object box lists an array once (hexide-io/HexIDE#4557).
    [AvaloniaTheory]
    [InlineData("Command1")]
    [InlineData("cOMMAND1")]
    public void The_Object_box_lists_an_array_once_preserving_the_first_names_spelling(string secondName)
    {
        var vm = Open(FormWithArray(secondName));

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Form");
    }

    [AvaloniaFact]
    public void Choosing_an_array_event_lists_its_events_and_writes_one_indexed_stub()
    {
        var vm = Open(FormWithArray());
        vm.SelectedObject = "Command1";
        vm.ProcedureNames.Should().Contain("Click");

        vm.SelectedProcedure = "Click";
        vm.SelectedObject = "Form";
        vm.SelectedObject = "Command1";
        vm.SelectedProcedure = "Click";

        vm.Document.Text.ReplaceLineEndings("\n").Should()
            .Contain("Private Sub Command1_Click(Index As Integer)\n\nEnd Sub");
        vm.Document.Text.Split("Private Sub Command1_Click(").Should().HaveCount(2);
    }

    [AvaloniaFact]
    public void The_Object_box_lists_every_non_array_control_in_alphabetical_order()
    {
        var source = FormWithCode.Replace("   End\r\nEnd\r\n", "   End\r\n"
            + "   Begin VB.TextBox Text1 \r\n   End\r\n"
            + "   Begin VB.CommandButton Command2 \r\n   End\r\nEnd\r\n");
        var vm = Open(new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!);

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Command2", "Form", "Text1");
    }

    // VB6 SP6 IDE measurements: docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md
    // ("The Object box's order", #6321).
    [AvaloniaFact]
    public void The_Object_box_sorts_Form_among_its_controls()
    {
        var vm = Open(ObjectBoxForm(TextBox
            + "   Begin VB.Frame Frame1\r\n   End\r\n"
            + "   Begin VB.CommandButton Command1\r\n   End\r\n"));

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Form", "Frame1", "Text1");
    }

    [AvaloniaFact]
    public void The_Object_box_sorts_mixed_case_digits_and_underscores()
    {
        var controls = string.Concat(new[] { "Text9", "B2", "A_1", "Text10", "a1", "AB" }
            .Select(name => $"   Begin VB.TextBox {name}\r\n   End\r\n"));
        var vm = Open(ObjectBoxForm(controls));

        vm.ObjectNames.Should().Equal("(General)", "A_1", "a1", "AB", "B2", "Form", "Text10", "Text9");
    }

    [AvaloniaFact]
    public void The_Object_box_sorts_a_UserControls_component_names()
    {
        var vm = Open(ObjectBoxUserControl("   Begin VB.TextBox Text9\r\n   End\r\n"
            + "   Begin VB.TextBox B2\r\n   End\r\n"));

        vm.ObjectNames.Should().Equal("(General)", "B2", "Text9", "UserControl");
    }

    // VB6 SP6 IDE membership and order: the-object-box-after-a-control-is-added-or-deleted.md (#6406).
    [AvaloniaFact]
    public void The_open_Object_box_lists_a_new_control_and_keeps_its_choice()
    {
        var form = ObjectBoxForm(TextBox + "   Begin VB.CommandButton Command1\r\n   End\r\n",
            "\r\nPrivate Sub Command1_Click()\r\nEnd Sub\r\n");
        var vm = Open(form);
        vm.SelectedObject = "Command1";
        var before = vm.Document.Text;
        var caret = vm.CaretOffset = vm.Document.TextLength;

        form.UpdateComponents([form.Components[0], new ComponentInstance(TextBoxComponentClass.Instance, "Text2"),
            .. form.Components.Skip(1)]);

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Form", "Text1", "Text2");
        vm.SelectedObject.Should().Be("Command1");
        vm.SelectedProcedure.Should().Be("Click");
        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
    }

    [AvaloniaFact]
    public void The_open_Object_box_drops_a_deleted_control_and_falls_back_to_General()
    {
        var form = ObjectBoxForm(TextBox + "   Begin VB.CommandButton Command1\r\n   End\r\n",
            "\r\nPrivate Sub Text1_Change()\r\nEnd Sub\r\n");
        var vm = Open(form);
        vm.SelectedObject = "Text1";
        var before = vm.Document.Text;
        var caret = vm.CaretOffset = vm.Document.TextLength;

        form.UpdateComponents([form.Components[0], form.Components[2]]);

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Form");
        vm.SelectedObject.Should().Be("(General)");
        vm.ProcedureNames.Should().Equal("(Declarations)");
        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
    }

    [AvaloniaFact]
    public void The_open_Object_box_lists_a_renamed_control_under_its_new_name()
    {
        var form = ObjectBoxForm(TextBox);
        var vm = Open(form);
        var before = vm.Document.Text;
        var caret = vm.CaretOffset = vm.Document.TextLength;

        form.Components[1].SetProperty(VBProperties.NameProperty, "RenamedText");
        form.UpdateComponents([.. form.Components]);

        vm.ObjectNames.Should().Equal("(General)", "Form", "RenamedText");
        vm.SelectedObject.Should().Be("(General)");
        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
    }

    [AvaloniaFact]
    public void The_open_Object_box_lists_controls_added_to_a_UserControls_designer_half()
    {
        var module = ModuleDefinition.NewDesigner(Project, "UserControl1", ModuleKind.UserControl,
            UserControlRootClass.Instance);
        var form = module.FormPart!;
        var vm = CreateEditor().Initialize(module);
        vm.SelectedObject = "UserControl";
        var before = vm.Document.Text;
        var caret = vm.CaretOffset = vm.Document.TextLength;

        form.UpdateComponents([form.Components[0], new ComponentInstance(TextBoxComponentClass.Instance, "Text1"),
            new ComponentInstance(ShapeComponentClass.Instance, "Shape1")]);

        // A UserControl's box leaves out the Shape and sorts its root among the controls (#6261).
        vm.ObjectNames.Should().Equal("(General)", "Text1", "UserControl");
        vm.SelectedObject.Should().Be("UserControl");
        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
    }

    private static FormDefinition ObjectBoxForm(string controls, string procedures = "") =>
        new FormDeserializer().Deserialize(Project,
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + controls + "End\r\n" + Attributes +
            "Option Explicit\r\n" + procedures, NullSink.Instance)!;

    private static FormDefinition ObjectBoxUserControl(string controls) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.Control, "Project1"),
            "VERSION 5.00\r\nBegin VB.UserControl UserControl1\r\n" + controls +
            "End\r\nAttribute VB_Name = \"UserControl1\"\r\n", NullSink.Instance)!;

    private const string TextBox = "   Begin VB.TextBox Text1\r\n   End\r\n";
    private const string TextBoxArrayElement = "   Begin VB.TextBox Text1\r\n      Index = 0\r\n   End\r\n";
    private const string Line = "   Begin VB.Line Line1\r\n   End\r\n";
    private const string Shape = "   Begin VB.Shape Shape1\r\n   End\r\n";

    // VB6 SP6's Object box omitted Line1 and Shape1 in hexide-io/HexIDE#6283 (oracle PR #6278).
    [AvaloniaTheory]
    [InlineData(Line)]
    [InlineData(Shape)]
    public void The_Object_box_omits_a_forms_Line_or_Shape(string control)
    {
        var vm = Open(ObjectBoxForm(control));

        vm.ObjectNames.Should().Equal("(General)", "Form");
    }

    [AvaloniaFact]
    public void The_Object_box_omits_only_a_forms_Line_and_Shape()
    {
        var vm = Open(ObjectBoxForm(TextBox + Line + Shape + "   Begin VB.CommandButton Command1\r\n   End\r\n"));

        vm.ObjectNames.Should().Equal("(General)", "Command1", "Form", "Text1");
    }

    [AvaloniaFact]
    public void The_Object_box_omits_a_forms_Line_control_array()
    {
        var vm = Open(ObjectBoxForm("   Begin VB.Line Line1\r\n      Index = 0\r\n   End\r\n" +
            "   Begin VB.Line Line1\r\n      Index = 1\r\n   End\r\n"));

        vm.ObjectNames.Should().Equal("(General)", "Form");
    }

    [AvaloniaFact]
    public void The_Object_box_omits_a_forms_Line_and_Shape_inside_containers()
    {
        var vm = Open(ObjectBoxForm(
            "   Begin VB.Frame Frame1\r\n      Begin VB.Line Line1\r\n      End\r\n   End\r\n" +
            "   Begin VB.PictureBox Picture1\r\n      Begin VB.Shape Shape1\r\n      End\r\n   End\r\n"));

        vm.ObjectNames.Should().Equal("(General)", "Form", "Frame1", "Picture1");
    }
    private const string Menu = "   Begin VB.Menu mnuFile\r\n   End\r\n";

    // VB6 SP6 IDE measurements in hexide-io/HexIDE#6261 (oracle PR #6278).
    [AvaloniaTheory]
    [InlineData("   Begin VB.Frame Frame1\r\n   End\r\n", "Frame1", "DragDrop", "Source As Control, X As Single, Y As Single")]
    [InlineData("", "Form", "Load", "")]
    [InlineData(TextBoxArrayElement, "Text1", "Change", "Index As Integer")]
    public void Choosing_an_object_without_a_handler_writes_its_default_event(
        string controls, string objectName, string eventName, string arguments)
    {
        var vm = Open(ObjectBoxForm(controls));
        var before = vm.Document.Text.ReplaceLineEndings("\n");
        var focus = 0;
        vm.FocusWindowRequest += () => focus++;

        vm.SelectedObject = objectName;

        var declaration = $"Private Sub {objectName}_{eventName}({arguments})";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"\n{declaration}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be(eventName);
        focus.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Choosing_an_object_keeps_its_default_event_when_symbols_only_list_controls()
    {
        var lsp = Substitute.For<ILspClient>();
        var vm = Open(ObjectBoxForm("   Begin VB.Frame Frame1\r\n   End\r\n"), lsp);
        var range = new HexIDE.Lsp.Messages.Range(new Position(2, 0), new Position(2, 20));
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Frame1", SymbolKind.Property, range, range)]);
        await vm.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        vm.SelectedObject = "Frame1";

        const string declaration = "Private Sub Frame1_DragDrop(Source As Control, X As Single, Y As Single)";
        vm.Document.Text.ReplaceLineEndings("\n").Should().EndWith(declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedObject.Should().Be("Frame1");
        vm.SelectedProcedure.Should().Be("DragDrop");
    }

    // VB6 SP6 saved the same form bytes in all four cases (hexide-io/HexIDE#6261, oracle PR #6278).
    [AvaloniaTheory]
    [InlineData("KeyPress", "KeyPress")]
    [InlineData("Change", "Change")]
    [InlineData("KeyUp,KeyDown", "KeyDown")]
    [InlineData("KeyUp,Change,KeyDown", "Change")]
    public void Choosing_an_object_with_handlers_goes_to_the_first_by_name(string eventsInFileOrder, string eventName)
    {
        var procedures = string.Concat(eventsInFileOrder.Split(',').Select(name =>
        {
            var arguments = name switch
            {
                "KeyPress" => "KeyAscii As Integer",
                "Change" => "",
                _ => "KeyCode As Integer, Shift As Integer"
            };
            return $"\r\nPrivate Sub Text1_{name}({arguments})\r\n    ' Existing handler\r\nEnd Sub\r\n";
        }));
        var vm = Open(ObjectBoxForm(TextBox, procedures));
        var before = vm.Document.Text;
        var focus = 0;
        vm.FocusWindowRequest += () => focus++;

        vm.SelectedObject = "Text1";

        vm.Document.Text.Should().Be(before);
        var declaration = before.IndexOf($"Private Sub Text1_{eventName}(", StringComparison.Ordinal);
        vm.CaretOffset.Should().Be(vm.Document.GetLineByOffset(declaration).EndOffset);
        vm.SelectedProcedure.Should().Be(eventName);
        focus.Should().Be(1);
    }

    // File1's Object box choice was measured in the oracle's "The VB library's FileListBox class" (PR #6253).
    [AvaloniaFact]
    public void Choosing_File1_when_Click_is_already_selected_writes_File1_Click()
    {
        var vm = Open(ObjectBoxForm(TextBox + "   Begin VB.FileListBox File1\r\n   End\r\n",
            "\r\nPrivate Sub Text1_Click()\r\n    ' Existing handler\r\nEnd Sub\r\n"));
        var before = vm.Document.Text.ReplaceLineEndings("\n");
        vm.SelectedObject = "Text1";
        vm.SelectedProcedure = "Click";
        var focus = 0;
        vm.FocusWindowRequest += () => focus++;

        vm.SelectedObject = "File1";

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(
            before.Insert(before.IndexOf("Private Sub Text1_Click()", StringComparison.Ordinal),
                "Private Sub File1_Click()\n\nEnd Sub\n\n"));
        vm.CaretOffset.Should().Be(BlankLineIn(vm, "Private Sub File1_Click()\r\n"));
        vm.SelectedProcedure.Should().Be("Click");
        focus.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData("Shape", "Shape1")]
    [InlineData("Line", "Line1")]
    public void Choosing_an_object_with_no_declared_events_leaves_the_code_and_caret_alone(string kind, string name)
    {
        var vm = Open(ObjectBoxForm($"   Begin VB.{kind} {name}\r\n   End\r\n"));
        vm.ObjectNames.Should().NotContain(name);
        var before = vm.Document.Text;
        var caret = vm.CaretOffset;

        vm.SelectedObject = name;

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
        vm.SelectedProcedure.Should().BeNull();
    }

    // VB6 SP6 IDE measurements in hexide-io/HexIDE#6284 (oracle PRs #6278 and #6319).
    [AvaloniaFact]
    public void Choosing_a_menu_in_the_Object_box_writes_its_Click_stub()
    {
        var vm = Open(ObjectBoxForm(Menu));
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        vm.SelectedObject = "mnuFile";

        const string declaration = "Private Sub mnuFile_Click()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"\n{declaration}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be("Click");
    }

    [AvaloniaFact]
    public void A_menus_Procedure_box_lists_only_Click()
    {
        var vm = Open(ObjectBoxForm(Menu));

        vm.SelectedObject = "mnuFile";

        vm.ProcedureNames.Should().Equal("Click");
    }

    [AvaloniaFact]
    public void Choosing_Click_in_a_menu_array_elements_Procedure_box_writes_an_indexed_stub()
    {
        var vm = Open(ObjectBoxForm("   Begin VB.Menu mnuItem\r\n      Index = 0\r\n   End\r\n"));
        var before = vm.Document.Text;
        vm.SelectedObject = "mnuItem";
        vm.ProcedureNames.Should().Contain("Click");

        // Undo the Object box's automatic stub so the Procedure box has to write its own.
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
        vm.SelectedProcedure = null;

        vm.SelectedProcedure = "Click";

        vm.Document.Text.ReplaceLineEndings("\n").Should().EndWith(
            "Private Sub mnuItem_Click(Index As Integer)\n\nEnd Sub\n");
    }

    [AvaloniaFact]
    public async Task The_Object_and_Procedure_boxes_follow_the_caret_into_a_menu_Click_handler()
    {
        var lsp = Substitute.For<ILspClient>();
        var vm = Open(ObjectBoxForm(Menu,
            "\r\nPrivate Sub mnuFile_Click()\r\n    ' Existing handler\r\nEnd Sub\r\n"), lsp);
        var before = vm.Document.Text;
        var start = vm.Document.GetLineByOffset(before.IndexOf("Private Sub mnuFile_Click()", StringComparison.Ordinal)).LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(start, 0), new Position(start + 2, 7));
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("mnuFile_Click", SymbolKind.Method, range, range)]);
        await vm.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var body = before.IndexOf("    ' Existing handler", StringComparison.Ordinal);
        vm.CaretOffset = body;

        vm.SelectedObject.Should().Be("mnuFile");
        vm.SelectedProcedure.Should().Be("Click");
        vm.CaretOffset.Should().Be(body);
        vm.Document.Text.Should().Be(before);
    }

    // VB6 SP6 IDE measurements in docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md (#6261).
    [AvaloniaFact]
    public void Choosing_an_array_element_that_has_a_handler_opens_it()
    {
        var controls = TextBox + "   Begin VB.CommandButton Command1\r\n      Index = 0\r\n   End\r\n" +
            "   Begin VB.CommandButton Command1\r\n      Index = 1\r\n   End\r\n";
        const string declaration = "Private Sub Command1_Click(Index As Integer)";
        var vm = Open(ObjectBoxForm(controls, $"\r\n{declaration}\r\n    ' Existing handler\r\nEnd Sub\r\n"));
        var before = vm.Document.Text;

        vm.SelectedObject = "Command1";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(before.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length);
        vm.SelectedProcedure.Should().Be("Click");
    }

    [AvaloniaTheory]
    [InlineData("UserControl", "Initialize")]
    [InlineData("Text1", "Change")]
    public void Choosing_an_object_in_a_UserControls_code_window_writes_its_default_event(
        string objectName, string eventName)
    {
        var vm = Open(ObjectBoxUserControl(TextBox + Line + Shape));
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        vm.SelectedObject = objectName;

        var declaration = $"Private Sub {objectName}_{eventName}()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"{declaration}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be(eventName);
    }

    [AvaloniaFact]
    public void The_Object_box_omits_a_UserControls_Shape()
    {
        var vm = Open(ObjectBoxUserControl(Shape));

        vm.ObjectNames.Should().Equal("(General)", "UserControl");
    }

    [AvaloniaFact]
    public void The_Object_box_lists_Text1_and_UserControl_when_Line_and_Shape_are_present()
    {
        var vm = Open(ObjectBoxUserControl(TextBox + Line + Shape));

        vm.ObjectNames.Should().Equal("(General)", "Text1", "UserControl");
    }

    [AvaloniaFact]
    public async Task The_Object_box_following_the_caret_does_not_navigate_or_write_Text1_Change()
    {
        var lsp = Substitute.For<ILspClient>();
        var vm = Open(ObjectBoxForm(TextBox,
            "\r\nPrivate Sub Text1_KeyPress(KeyAscii As Integer)\r\n    ' Existing handler\r\nEnd Sub\r\n"), lsp);
        var before = vm.Document.Text;
        var start = vm.Document.GetLineByOffset(before.IndexOf("Private Sub Text1_KeyPress(", StringComparison.Ordinal)).LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(start, 0), new Position(start + 2, 7));
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Text1_KeyPress", SymbolKind.Method, range, range)]);
        await vm.RefreshSymbolsAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var focus = 0;
        vm.FocusWindowRequest += () => focus++;

        var body = before.IndexOf("    ' Existing handler", StringComparison.Ordinal);
        vm.CaretOffset = body;

        vm.SelectedObject.Should().Be("Text1");
        vm.SelectedProcedure.Should().Be("KeyPress");
        vm.CaretOffset.Should().Be(body);

        var declarations = before.IndexOf("Option Explicit", StringComparison.Ordinal);
        vm.CaretOffset = declarations;

        vm.SelectedObject.Should().Be("(General)");
        vm.SelectedProcedure.Should().Be("(Declarations)");
        vm.CaretOffset.Should().Be(declarations);
        vm.Document.Text.Should().Be(before);
        focus.Should().Be(0);
    }

    [AvaloniaFact]
    public void An_elements_Index_is_retained_when_its_frm_is_opened_from_disk()
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"element-{Guid.NewGuid():N}.frm");
        try
        {
            File.WriteAllText(path, FormWithCode.Replace("      Caption", "      Index = 0\r\n      Caption"));
            var form = new FormDeserializer().Deserialize(Project, File.ReadAllText(path), NullSink.Instance)!;
            var vm = Open(form);
            vm.SelectedObject = "Command1";
            vm.SelectedProcedure = "Click";
            vm.Document.Text.ReplaceLineEndings("\n").Should().Contain("Private Sub Command1_Click(Index As Integer)\n");
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public void A_double_click_carries_a_control_name_containing_an_underscore()
    {
        var form = new FormDeserializer().Deserialize(Project,
            FormWithCode.Replace("Command1", "Command_one").Replace("      Caption", "      Index = 0\r\n      Caption"), NullSink.Instance)!;
        var vm = Open(form);
        navigate!(new CreateOrNavigateToSubEvent(form, "Command_one_Click", "Command_one", "Click"));
        vm.Document.Text.ReplaceLineEndings("\n").Should().Contain("Private Sub Command_one_Click(Index As Integer)\n");
    }

    // VB6 SP6 IDE measurements in https://github.com/hexide-io/HexIDE/issues/6297 (oracle PR #6319).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_event_request_skips_a_procedure_with_a_longer_name(bool doubleClick)
    {
        var form = ObjectBoxForm(TextBox, "\r\nPrivate Sub Text1_ChangeColour()\r\n    ' Existing procedure\r\nEnd Sub\r\n");
        var vm = Open(form);
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        if (doubleClick) navigate!(new CreateOrNavigateToSubEvent(form, "Text1_Change", "Text1", "Change"));
        else vm.SelectedObject = "Text1";

        const string declaration = "Private Sub Text1_Change()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + "\n" + declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        if (!doubleClick) vm.SelectedProcedure.Should().Be("Change");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_event_request_skips_a_comment_naming_the_handler(bool doubleClick)
    {
        var form = ObjectBoxForm(TextBox, "\r\n' Sub Text1_Change is gone\r\n");
        var vm = Open(form);
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        if (doubleClick) navigate!(new CreateOrNavigateToSubEvent(form, "Text1_Change", "Text1", "Change"));
        else vm.SelectedObject = "Text1";

        const string declaration = "Private Sub Text1_Change()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().StartWith(before).And.EndWith(declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        if (!doubleClick) vm.SelectedProcedure.Should().Be("Change");
    }

    [AvaloniaFact]
    public void The_Procedure_box_skips_a_procedure_with_a_longer_name()
    {
        const string click = "Private Sub Text1_Click()";
        var vm = Open(ObjectBoxForm(TextBox, "\r\n" + click + "\r\n    ' Existing handler\r\nEnd Sub\r\n" +
            "\r\nPrivate Sub Text1_KeyDownHandler()\r\n    ' Existing procedure\r\nEnd Sub\r\n"));
        var before = vm.Document.Text;

        vm.SelectedObject = "Text1";

        vm.SelectedProcedure.Should().Be("Click");
        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(before.IndexOf(click, StringComparison.Ordinal) + click.Length);

        vm.SelectedProcedure = "KeyDown";

        const string declaration = "Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)";
        vm.Document.Text.ReplaceLineEndings("\n").Should()
            .Be(before.ReplaceLineEndings("\n") + "\n" + declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be("KeyDown");
    }

    [AvaloniaTheory]
    [InlineData("Private Sub Text1_Change()", "Change")]
    [InlineData("Public Sub Text1_Change()", "Change")]
    [InlineData("Sub Text1_Change()", "Change")]
    [InlineData("Private Static Sub Text1_Change()", "Change")]
    [InlineData("Private Sub Text1_Change ()", "Change")]
    [InlineData("Private Sub Text1_KeyDown(KeyCode As Integer, _\r\n    Shift As Integer)", "KeyDown")]
    public void The_Object_box_navigates_to_an_exact_handler_declaration(string declaration, string eventName)
    {
        var vm = Open(ObjectBoxForm(TextBox, "\r\n" + declaration + "\r\n    ' Existing handler\r\nEnd Sub\r\n"));
        var before = vm.Document.Text;
        var line = vm.Document.GetLineByOffset(before.IndexOf(declaration, StringComparison.Ordinal));

        vm.SelectedObject = "Text1";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(line.EndOffset);
        vm.SelectedProcedure.Should().Be(eventName);
    }

    // A UserControl's root offers its own events, with the arguments VB6's stubs declare (measured on VB6 SP6, #1632). It
    // offered a form's five. The name before the event is #937's: the code window lists the root under its own name.
    [AvaloniaFact]
    public void A_UserControl_s_Procedure_box_offers_its_own_events_with_VB6_s_arguments()
    {
        var control = new FormDeserializer().Deserialize(Project,
            "VERSION 5.00\r\nBegin VB.UserControl UserControl1 \r\n   ClientHeight    =   3600\r\n   ClientLeft      =   0\r\n"
          + "   ClientTop       =   0\r\n   ClientWidth     =   4800\r\nEnd\r\nAttribute VB_Name = \"UserControl1\"\r\n", NullSink.Instance)!;
        var vm = Open(control);

        vm.SelectedObject = "UserControl1";

        vm.ProcedureNames.Should().HaveCount(35).And.Contain(["Initialize", "InitProperties", "ReadProperties", "WriteProperties"]);
        vm.ProcedureNames.Should().NotContain("Load", "a UserControl has no Load");
        vm.SelectedProcedure = "ReadProperties";
        vm.Document.Text.Should().Contain("_ReadProperties(PropBag As PropertyBag)\r\n\r\nEnd Sub\r\n");
    }

    private static FormDefinition ObjectBoxMDIForm(string procedures = "") =>
        new FormDeserializer().Deserialize(Project,
            "VERSION 5.00\r\nBegin VB.MDIForm MDIForm1\r\nEnd\r\n" +
            Attributes.Replace("Form1", "MDIForm1") + "Option Explicit\r\n" + procedures, NullSink.Instance)!;

    // VB6 SP6 IDE measurements in docs/vb6-fidelity-oracle/an-mdiforms-events-and-the-procedures-they-write.md (#6261).
    [AvaloniaFact]
    public void Choosing_MDIForm_in_the_Object_box_writes_its_Load_stub()
    {
        var vm = Open(ObjectBoxMDIForm());
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        vm.SelectedObject = "MDIForm";

        const string declaration = "Private Sub MDIForm_Load()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"\n{declaration}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be("Load");
    }

    [AvaloniaFact]
    public void Choosing_MDIForm_with_handlers_opens_the_first_by_name()
    {
        const string declaration = "Private Sub MDIForm_Click()";
        var vm = Open(ObjectBoxMDIForm("\r\nPrivate Sub MDIForm_Resize()\r\nEnd Sub\r\n" +
            $"\r\n{declaration}\r\n    ' Existing handler\r\nEnd Sub\r\n"));
        var before = vm.Document.Text;

        vm.SelectedObject = "MDIForm";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(before.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length);
        vm.SelectedProcedure.Should().Be("Click");
    }

    [AvaloniaFact]
    public void The_MDIForms_Procedure_box_lists_all_25_events_in_VB6_order()
    {
        var vm = Open(ObjectBoxMDIForm());

        vm.SelectedObject = "MDIForm";

        vm.ProcedureNames.Should().Equal(
            "Activate", "Click", "DblClick", "Deactivate", "DragDrop", "DragOver", "Initialize", "LinkClose",
            "LinkError", "LinkExecute", "LinkOpen", "Load", "MouseDown", "MouseMove", "MouseUp", "OLECompleteDrag",
            "OLEDragDrop", "OLEDragOver", "OLEGiveFeedback", "OLESetData", "OLEStartDrag", "QueryUnload", "Resize",
            "Terminate", "Unload");
    }

    [AvaloniaTheory]
    [InlineData("OLEDragOver", "Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer")]
    [InlineData("LinkExecute", "CmdStr As String, Cancel As Integer")]
    [InlineData("QueryUnload", "Cancel As Integer, UnloadMode As Integer")]
    public void Choosing_an_MDIForm_event_writes_its_measured_declaration(string eventName, string arguments)
    {
        var vm = Open(ObjectBoxMDIForm());
        vm.SelectedObject = "MDIForm";

        vm.SelectedProcedure = eventName;

        var declaration = $"Private Sub MDIForm_{eventName}({arguments})";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Contain(declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
    }

    private static FormDefinition ObjectBoxPropertyPage(string procedures = "") =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.Control, "Project1"),
            "VERSION 5.00\r\nBegin VB.PropertyPage PropertyPage1\r\n" + TextBox + Line + Shape +
            "End\r\nAttribute VB_Name = \"PropertyPage1\"\r\nOption Explicit\r\n" + procedures, NullSink.Instance)!;

    // VB6 SP6 IDE measurements in docs/vb6-fidelity-oracle/a-propertypages-code-window-object-box.md (#6261).
    [AvaloniaFact]
    public void A_PropertyPages_Object_box_omits_Line_and_Shape()
    {
        var vm = Open(ObjectBoxPropertyPage());

        vm.ObjectNames.Should().Equal("(General)", "PropertyPage", "Text1");
    }

    [AvaloniaTheory]
    [InlineData("PropertyPage", "SelectionChanged")]
    [InlineData("Text1", "Change")]
    public void Choosing_an_object_in_a_PropertyPages_code_window_writes_its_default_event(string objectName, string eventName)
    {
        var vm = Open(ObjectBoxPropertyPage());
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        vm.SelectedObject = objectName;

        var declaration = $"Private Sub {objectName}_{eventName}()";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"\n{declaration}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(BlankLineIn(vm, declaration + "\r\n"));
        vm.SelectedProcedure.Should().Be(eventName);
    }

    [AvaloniaFact]
    public void Choosing_PropertyPage_with_handlers_opens_the_first_by_name()
    {
        const string declaration = "Private Sub PropertyPage_Click()";
        var vm = Open(ObjectBoxPropertyPage("\r\nPrivate Sub PropertyPage_Paint()\r\n    ' Existing handler\r\nEnd Sub\r\n" +
            $"\r\n{declaration}\r\n    ' Existing handler\r\nEnd Sub\r\n"));
        var before = vm.Document.Text;

        vm.SelectedObject = "PropertyPage";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(before.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length);
        vm.SelectedProcedure.Should().Be("Click");
    }
}
