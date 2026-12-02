using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using HexIDE.Forms;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Tests.Localization;

namespace HexIDE.Tests.ViewModels;

// Expected runs are from #273's measured dialog output, not from a second serializer:
// docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md
// Continuations: docs/vb6-fidelity-oracle/line-continuations-and-statement-separators.md
public class ProcedureAttributesViewModelTests
{
    private const string Source = "Public Property Get Total() As Long\n    Total = 1\nEnd Property\n";

    [AvaloniaTheory]
    [InlineData("Description", "Running total.", "VB_Description = \"Running total.\"")]
    [InlineData("Description", "Name of the \"owner\".", "VB_Description = \"Name of the \"\"owner\"\".\"")]
    [InlineData("HelpContextId", "42", "VB_HelpID = 42")]
    [InlineData("HelpContextId", "42.00", "VB_HelpID = 42")]
    [InlineData("ProcedureId", "default", "VB_UserMemId = 0")]
    [InlineData("Hide", "true", "VB_MemberFlags = \"40\"")]
    [InlineData("UiDefault", "true", "VB_MemberFlags = \"200\"")]
    public void Each_field_writes_its_measured_line_and_clearing_removes_the_run(string field, string value, string expected)
    {
        var d = new Dialog(Source);
        d.SetField(field, value);
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, "Attribute Total." + expected + "\n"));
        d.Clear(field);
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaFact]
    public void Description_is_cut_to_254_characters()
    {
        var d = new Dialog(Source);
        d.Description = new string('x', 300);
        d.Apply();
        d.Text.Should().Contain("Attribute Total.VB_Description = \"" + new string('x', 254) + "\"\n");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_field_is_in_kind_order_and_clears_in_one_undoable_edit(bool variable)
    {
        var source = variable ? "Public Total As Long\n" : Source;
        var d = new Dialog(source);
        d.SetAll();
        d.Apply();
        var attributes = variable
            ? "Attribute Total.VB_VarMemberFlags = \"240\"\nAttribute Total.VB_VarUserMemId = 0\nAttribute Total.VB_VarHelpID = 42\nAttribute Total.VB_VarDescription = \"Total\"\n"
            : "Attribute Total.VB_Description = \"Total\"\nAttribute Total.VB_HelpID = 42\nAttribute Total.VB_UserMemId = 0\nAttribute Total.VB_MemberFlags = \"240\"\n";
        d.Text.Should().Be(InsertAfterFirstLine(source, attributes));
        d.Document.UndoStack.Undo();
        d.Text.Should().Be(source);
        d.Document.UndoStack.Redo();
        d.ClearAll();
        d.Apply();
        d.Text.Should().Be(source);
        d.Document.UndoStack.Undo();
        d.Text.Should().Be(InsertAfterFirstLine(source, attributes));
    }

    [AvaloniaFact]
    public void Two_declarators_are_grouped_in_declaration_order_and_switching_applies_first()
    {
        var d = new Dialog("Public A As Long, B As Long\n", caret: 20);
        d.SelectedName.Should().Be("A");
        d.Hide = true;
        d.HelpContextId = 5;
        d.SelectedName = "B";
        d.Description = "Second counter.";
        d.Apply();
        d.Text.Should().Be("Public A As Long, B As Long\nAttribute A.VB_VarMemberFlags = \"40\"\nAttribute A.VB_VarHelpID = 5\nAttribute B.VB_VarDescription = \"Second counter.\"\n");
        d.SelectedName = "A";
        d.ClearAll();
        d.Apply();
        d.Text.Should().Be("Public A As Long, B As Long\nAttribute B.VB_VarDescription = \"Second counter.\"\n");
    }

    [AvaloniaTheory]
    [InlineData("Public Function Average(ByVal First As Long, _\n                        ByVal Second As Long) As Double\nEnd Function\n", "Average", 1, false)]
    [InlineData("Public A As Long: Public B As Long\n", "B", 0, true)]
    [InlineData("Public Event Changed(ByVal Amount As Long)\n", "Changed", 0, false)]
    [InlineData("Public Sub Reset()\nEnd Sub\n", "Reset", 0, false)]
    [InlineData("Public Sub Reset() ' Keep this comment _\n    and its continuation\nEnd Sub\n", "Reset", 1, false)]
    [InlineData("Private Hidden As Long ' Keep\nPublic Count_\n", "Count_", 1, true)]
    public void Run_is_under_the_last_physical_declaration_line(string source, string name, int line, bool variable)
    {
        var d = new Dialog(source);
        d.SelectedName = name;
        d.Description = "Description";
        d.Apply();
        var lines = source.Split('\n').ToList();
        lines.Insert(line + 1, $"Attribute {name}.VB_{(variable ? "Var" : "")}Description = \"Description\"");
        d.Text.Should().Be(string.Join('\n', lines));
    }

    private const string LetGet = "Public Property Let Rate(ByVal Value As Double)\nEnd Property\n\nPublic Property Get Rate() As Double\nEnd Property\n";

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    // VB6's dialog puts Description and (Default) set together under the Get (TarDD, oracle :394-397), p14d's shape,
    // which lost the description in a compiled type library (:254). The first accessor, p14a's shape, keeps it (:252):
    // a chosen divergence (supervisor's ruling on #62).
    public void Fresh_property_run_goes_under_the_first_accessor_even_with_default(bool withDefault)
    {
        var d = new Dialog(LetGet, caret: LetGet.IndexOf("Get", StringComparison.Ordinal));
        d.Description = "Tariff";
        if (withDefault) d.ProcedureId = d.Default;
        d.Apply();
        d.Text.Should().Be(LetGet.Insert(LetGet.IndexOf('\n'), "\nAttribute Rate.VB_Description = \"Tariff\""
            + (withDefault ? "\nAttribute Rate.VB_UserMemId = 0" : "")));
    }

    [AvaloniaFact]
    public void Existing_run_under_Let_stays_there_when_edited_and_default_is_added()
    {
        var d = new Dialog(InsertAfterFirstLine(LetGet, "Attribute Rate.VB_Description = \"Old\"\n"));
        d.Description = "New";
        d.ProcedureId = d.Default;
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(LetGet, "Attribute Rate.VB_Description = \"New\"\nAttribute Rate.VB_UserMemId = 0\n"));
    }

    [AvaloniaTheory]
    [InlineData(false, "127c", "123c")]
    [InlineData(true, "127c", "123c")]
    [InlineData(false, "10000127c", "10000123c")]
    public void Clearing_hide_keeps_ProcData_and_every_other_flag_bit(bool variable, string before, string after)
    {
        var prefix = variable ? "VB_Var" : "VB_";
        var data = variable ? "VB_VarProcData" : "VB_ProcData.VB_Invoke_Property";
        var source = variable ? "Public Total As Long\n" : Source;
        var run = variable
            ? $"Attribute Total.{prefix}MemberFlags = \"{before}\"\nAttribute Total.{data} = \";Behavior\"\n"
            : $"Attribute Total.{data} = \";Behavior\"\nAttribute Total.{prefix}MemberFlags = \"{before}\"\n";
        var d = new Dialog(InsertAfterFirstLine(source, run));
        d.Hide = false;
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(source, run.Replace(before, after)));
    }

    [AvaloniaFact]
    public void Name_list_is_sorted_public_members_without_constants_or_duplicate_accessors()
    {
        var d = new Dialog("'Heading\nPublic Z As Long\nPrivate Hidden As Long\nPublic Const K = 1\nPublic Event Changed()\n" + LetGet);
        d.Members.Should().Equal("Changed", "Rate", "Z");
        d.SelectedName.Should().Be("Changed");
    }

    // User Interface Default availability, measured in VB6 6.00.9782 (#6160), is in the oracle page above.
    // A Declare is disabled, and a UserControl's variable and event enabled, as measured for #6166.
    [AvaloniaTheory]
    [InlineData("Public Function Total() As Long\nEnd Function\n", false)]
    [InlineData("PUBLIC FUNCTION Total() AS LONG\nEND FUNCTION\n", false)]
    [InlineData("Public Total As Long\n", true)]
    [InlineData(Source, true)]
    [InlineData("Public Sub Reset()\nEnd Sub\n", false)]
    [InlineData("Sub Main()\nEnd Sub\n", false)]
    [InlineData("Public Function _\n    Total() As Long\nEnd Function\n", false)]
    [InlineData("Public Event Changed()\n", true)]
    [InlineData(LetGet, true)]
    [InlineData("Public Declare Function GetTickCount Lib \"kernel32\" () As Long\n", false)]
    [InlineData("Public Declare Sub Sleep Lib \"kernel32\" (ByVal ms As Long)\n", false)]
    public void UI_default_is_disabled_for_a_sub_or_function_and_enabled_for_a_variable_property_or_event(string source, bool enabled)
    {
        new Dialog(source).CanEditUiDefault.Should().Be(enabled);
    }

    [AvaloniaFact]
    public void Applying_UI_default_to_a_sub_does_not_write_member_flags()
    {
        const string source = "Public Sub Reset()\nEnd Sub\n";
        var d = new Dialog(source);
        d.UiDefault = true;
        d.Apply();
        d.Text.Should().Be(source);
    }

    [AvaloniaFact]
    public void Existing_numeric_ID_is_shown_and_preserved_until_changed()
    {
        var d = new Dialog("Public A As Long\n" + InsertAfterFirstLine(Source, "Attribute Total.VB_UserMemId = -520\n"));
        var view = new ViewLocator().Build(d.Model)!;
        view.DataContext = d.Model;
        var names = view.FindControl<ComboBox>("MemberName")!;
        var ids = view.FindControl<ComboBox>("ProcedureIdBox")!;
        names.SetCurrentValue(ComboBox.SelectedItemProperty, "Total");
        d.ProcedureId.Should().Be("-520");
        ids.SelectedItem.Should().Be("-520");
        d.ProcedureIds.Should().Contain("-520");
        d.Description = "Appearance";
        d.Apply();
        d.Text.Should().Contain("Attribute Total.VB_UserMemId = -520\n");
        d.ProcedureId = d.None;
        d.Apply();
        d.Text.Should().NotContain("VB_UserMemId");
    }

    [AvaloniaTheory]
    [InlineData(0, "A")]
    [InlineData(27, "B")]
    public void Caret_selects_the_declaration_after_a_colon(int caret, string expected)
    {
        new Dialog("Public A As Long: Public B As Long\n", caret).SelectedName.Should().Be(expected);
    }

    [AvaloniaFact]
    public void Caret_in_a_second_accessor_selects_that_property_rather_than_the_first_name()
    {
        var source = "Public A As Long\n" + LetGet;
        new Dialog(source, source.IndexOf("Get Rate", StringComparison.Ordinal)).SelectedName.Should().Be("Rate");
    }

    [AvaloniaFact]
    public void A_continued_string_does_not_end_the_carets_procedure()
    {
        var source = "Public A As Long\nPublic Function Total() As Long\n    Debug.Print \"A _\nEnd Function\"\n    Total = 1\nEnd Function\n";
        new Dialog(source, source.IndexOf("Total =", StringComparison.Ordinal)).SelectedName.Should().Be("Total");
    }

    [AvaloniaFact]
    public void Fractional_help_ID_is_refused_without_guessing_a_conversion()
    {
        var d = new Dialog(Source);
        d.HelpContextId = 1.5m;
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.HelpFraction");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    // A Long holds a help context ID; what VB6's dialog does beyond one is #6077's to measure. -1 is in range:
    // VB6 writes VB_VarHelpID = -1 under every WithEvents (oracle, "WithEvents").
    [AvaloniaTheory]
    [InlineData("2147483648", false)]
    [InlineData("-2147483649", false)]
    [InlineData("2147483647", true)]
    [InlineData("-1", true)]
    public void A_help_ID_beyond_a_Long_is_refused(string value, bool written)
    {
        var d = new Dialog(Source);
        d.HelpContextId = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        d.CanApply.Should().Be(written);
        if (written) d.Refusal.Should().BeEmpty();
        else d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.HelpRange");
        d.Apply();
        d.Text.Should().Be(written ? InsertAfterFirstLine(Source, $"Attribute Total.VB_HelpID = {value}\n") : Source);
    }

    [AvaloniaFact]
    public void Protection_refuses_an_edit_that_is_not_a_member_run()
    {
        var d = new Dialog(Source);
        var run = InsertAfterFirstLine(Source, "Attribute Total.VB_Description = \"Old\"\n");
        d.Document.Text = run;
        var anchor = Source.IndexOf('\n');
        d.Write(run, [new TextChange(0, 0, "Stop\n")]).Should().BeFalse("an insertion that is not under a declaration");
        d.Write(run, [new TextChange(anchor, 5, "")]).Should().BeFalse("a run replaced with the wrong length");
        d.Text.Should().Be(run);
        d.Write(run, [new TextChange(anchor, run.IndexOf("\n", anchor + 1, StringComparison.Ordinal) - anchor, "")]).Should().BeTrue();
        d.Text.Should().Be(Source);
    }

    // A form's buffer carries its designer block and header, split off at the composed prefix, as the code
    // window composes it; the dialog and the protection must both read it with that prefix.
    [AvaloniaFact]
    public void A_form_buffer_with_a_composed_header_gets_its_run_under_the_member()
    {
        const string header = "VERSION 5.00\nBegin VB.Form Form1\n   Caption = \"Form1\"\nEnd\nAttribute VB_Name = \"Form1\"\nAttribute VB_GlobalNameSpace = False\nAttribute VB_Creatable = False\nAttribute VB_PredeclaredId = True\nAttribute VB_Exposed = False\n";
        const string body = "Option Explicit\n\nPublic Sub Reset()\nEnd Sub\n";
        var d = new Dialog(header + body, caret: header.Length + body.IndexOf("Reset", StringComparison.Ordinal), prefixLength: header.Length);
        d.SelectedName.Should().Be("Reset");
        d.Description = "Form member";
        d.Apply();
        d.Text.Should().Be(header + body.Replace("Public Sub Reset()\n", "Public Sub Reset()\nAttribute Reset.VB_Description = \"Form member\"\n"));
    }

    [AvaloniaFact]
    public void A_renamed_variables_preserved_metadata_uses_its_declared_name()
    {
        var d = new Dialog("Public Renamed As Long\nAttribute OldName.VB_VarProcData = \";Behavior\"\n");
        d.Description = "New description";
        d.Apply();
        d.Text.Should().Be("Public Renamed As Long\nAttribute Renamed.VB_VarProcData = \";Behavior\"\nAttribute Renamed.VB_VarDescription = \"New description\"\n");
    }

    [AvaloniaFact]
    public void Apply_keeps_dialog_open_Cancel_discards_pending_changes_and_OK_applies()
    {
        var d = new Dialog(Source);
        bool? closed = null;
        d.Model.CloseRequested += result => closed = result;
        d.Description = "Applied";
        d.Apply();
        closed.Should().BeNull();
        d.Description = "Cancelled";
        d.Invoke("Cancel");
        closed.Should().BeFalse();
        d.Text.Should().Contain("\"Applied\"").And.NotContain("Cancelled");
        d.Invoke("Ok");
        closed.Should().BeTrue();
        d.Text.Should().Contain("\"Cancelled\"");
    }

    [AvaloniaTheory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Unrelated_text_and_line_endings_are_preserved(string newline)
    {
        var source = "'Before\n" + Source + "'After\n";
        var d = new Dialog(source.ReplaceLineEndings(newline), caret: 20);
        d.Description = "Test";
        d.Apply();
        d.Text.Should().Be(source.Replace("Public Property Get Total() As Long\n", "Public Property Get Total() As Long\nAttribute Total.VB_Description = \"Test\"\n").ReplaceLineEndings(newline));
    }

    [AvaloniaTheory]
    [InlineData("First\nSecond")]
    [InlineData("Caf\u00e9")]
    [InlineData("\0")]
    public void Unmeasured_description_serialization_is_refused(string description)
    {
        var d = new Dialog(Source);
        d.Description = description;
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.Description");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaTheory]
    [InlineData("Total: Stop")]
    [InlineData("Total.VB_Description = \"ignored\": Stop: Rem ")]
    public void An_unrepresentable_qualifier_is_refused_before_it_can_insert_statements(string name)
    {
        var source = $"Public Sub [{name}]()\nEnd Sub\n";
        var d = new Dialog(source);
        d.Description = "Description";
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.Name");
        d.Apply();
        d.Text.Should().Be(source);
    }

    [AvaloniaTheory]
    [InlineData("-4")]
    [InlineData("0: Stop")]
    public void A_procedure_ID_outside_the_offered_choices_is_refused(string id)
    {
        var d = new Dialog(Source);
        d.ProcedureId = id;
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.ProcedureId");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaFact]
    public void A_refused_member_switch_keeps_the_Name_box_on_the_member_being_edited()
    {
        var d = new Dialog("Public A As Long\nPublic B As Long\n");
        var view = new ViewLocator().Build(d.Model)!;
        view.DataContext = d.Model;
        var names = view.FindControl<ComboBox>("MemberName")!;
        names.SelectedItem.Should().Be("A");
        d.Description = "First\nSecond";
        names.SetCurrentValue(ComboBox.SelectedItemProperty, "B");
        var context = System.Threading.ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        if (context is not null) System.Threading.ExecutionContext.Restore(context);
        d.SelectedName.Should().Be("A");
        names.SelectedItem.Should().Be("A");
        d.Text.Should().Be("Public A As Long\nPublic B As Long\n");
        d.Description = "Applied";
        names.SetCurrentValue(ComboBox.SelectedItemProperty, "B");
        d.SelectedName.Should().Be("B");
        d.Text.Should().Contain("Attribute A.VB_VarDescription = \"Applied\"\n");
    }

    [AvaloniaTheory]
    [InlineData("ProcedureId", "default")]
    [InlineData("HelpContextId", "42")]
    [InlineData("Hide", "true")]
    public void Unmeasured_fresh_Let_Get_attribute_only_placement_is_refused(string field, string value)
    {
        var d = new Dialog(LetGet);
        d.SetField(field, value);
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.FreshProperty");
        d.Apply();
        d.Text.Should().Be(LetGet);
    }

    [AvaloniaFact]
    public void Loaded_unmeasured_description_is_kept_when_editing_another_field()
    {
        var description = "Caf\u00e9 " + new string('x', 300);
        var d = new Dialog(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{description}\"\n"));
        d.Hide = true;
        d.Apply();
        d.Text.Should().Contain($"Attribute Total.VB_Description = \"{description}\"\n");
    }

    [AvaloniaTheory]
    [InlineData("\"unknown\"")]
    [InlineData("40")]
    public void Opaque_flags_are_kept_and_partial_flag_edits_are_refused(string flags)
    {
        var line = $"Attribute Total.VB_MemberFlags = {flags}\n";
        var d = new Dialog(InsertAfterFirstLine(Source, line));
        var view = new ViewLocator().Build(d.Model)!;
        view.DataContext = d.Model;
        view.FindControl<CheckBox>("HideMemberBox")!.IsEnabled.Should().BeFalse();
        d.Description = "Description";
        d.Apply();
        d.Text.Should().Contain(line);
        var before = d.Text;
        d.Hide = true;
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.Flags");
        d.Apply();
        d.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void Unreadable_flags_are_explained_before_any_edit()
    {
        var d = new Dialog(InsertAfterFirstLine(Source, "Attribute Total.VB_MemberFlags = \"unknown\"\n"));
        d.CanApply.Should().BeTrue();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.Flags");
    }

    [AvaloniaFact]
    public void An_accepted_edit_shows_no_refusal()
    {
        var d = new Dialog(Source);
        d.Description = "Running total.";
        d.Refusal.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Protection_refuses_a_read_only_or_stale_buffer(bool readOnly)
    {
        var d = new Dialog(Source);
        d.Description = "Refused";
        if (readOnly) d.ReadOnly = true;
        else d.Document.Insert(d.Document.TextLength, "'Changed\n");
        var before = d.Text;
        d.Apply();
        d.Text.Should().Be(before);
    }

    private static string InsertAfterFirstLine(string source, string run) => source.Insert(source.IndexOf('\n') + 1, run);

    // Reflection keeps these addition tests runnable on the pre-dialog base, so absence is an assertion
    // failure rather than a compiler error when checking their teeth.
    private sealed class Dialog
    {
        private readonly object vm;
        public readonly TextDocument Document;
        public IDialog Model => (IDialog)vm;
        public bool ReadOnly;
        public string Text => Document.Text;
        private readonly Func<string, IReadOnlyList<TextChange>, bool> write;
        public Dialog(string source, int caret = 0, int prefixLength = 0)
        {
            Document = new TextDocument(source);
            var localization = Substitute.For<ILocalizationService>();
            localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>());
            var protection = new CodeWindowReadOnlySections(Document, () => ReadOnly,
                () => ReadOnlyRegions.Of(Document.Text, prefixLength), () => [], null);
            var type = typeof(CodeEditorViewModel).Assembly.GetType("HexIDE.Forms.ViewModels.ProcedureAttributesViewModel");
            type.Should().NotBeNull("Tools > Procedure Attributes must provide the dialog");
            write = (expected, edits) =>
                (bool)typeof(CodeWindowReadOnlySections).GetMethod("WriteMemberAttributes", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(protection, [expected, prefixLength, edits])!;
            vm = Activator.CreateInstance(type!, [source, prefixLength, caret, write, localization])!;
        }
        public bool Write(string expected, IReadOnlyList<TextChange> edits) => write(expected, edits);
        private T Get<T>(string name) => (T)vm.GetType().GetProperty(name)!.GetValue(vm)!;
        private void Set(string name, object value) => vm.GetType().GetProperty(name)!.SetValue(vm, value);
        public void Invoke(string name) => vm.GetType().GetMethod(name)!.Invoke(vm, null);
        public void Apply() => Invoke("ApplyChanges");
        public string Description { get => Get<string>(nameof(Description)); set => Set(nameof(Description), value); }
        public decimal HelpContextId { get => Get<decimal>(nameof(HelpContextId)); set => Set(nameof(HelpContextId), value); }
        public string ProcedureId { get => Get<string>(nameof(ProcedureId)); set => Set(nameof(ProcedureId), value); }
        public string SelectedName { get => Get<string>(nameof(SelectedName)); set => Set(nameof(SelectedName), value); }
        public bool Hide { set => Set(nameof(Hide), value); }
        public bool UiDefault { set => Set(nameof(UiDefault), value); }
        public string None => Get<string>(nameof(None));
        public string Default => Get<string>(nameof(Default));
        public bool CanApply => Get<bool>(nameof(CanApply));
        public string Refusal => Get<string>(nameof(Refusal));
        public void ShowsRefusal(string key)
        {
            Refusal.Should().Be(key);
            InTreeLanguagePacks.Merged("en").Should().ContainKey(key);
        }
        public bool CanEditUiDefault => Get<bool>(nameof(CanEditUiDefault));
        public IReadOnlyList<string> Members => Get<IReadOnlyList<string>>(nameof(Members));
        public IReadOnlyList<string> ProcedureIds => Get<IReadOnlyList<string>>(nameof(ProcedureIds));
        public void SetAll() { Description = "Total"; HelpContextId = 42; ProcedureId = Default; Hide = true; UiDefault = true; }
        public void ClearAll() { Description = ""; HelpContextId = 0; ProcedureId = None; Hide = false; UiDefault = false; }
        public void SetField(string field, string value) => Set(field, field switch
        {
            "ProcedureId" => Default,
            "HelpContextId" => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture),
            "Hide" or "UiDefault" => true,
            _ => value
        });
        public void Clear(string field) => Set(field, field switch
        {
            "ProcedureId" => None, "HelpContextId" => 0m, "Hide" or "UiDefault" => false, _ => ""
        });
    }
}
