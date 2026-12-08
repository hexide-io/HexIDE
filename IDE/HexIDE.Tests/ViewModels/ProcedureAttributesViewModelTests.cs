using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using HexIDE.Forms;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Localization;

namespace HexIDE.Tests.ViewModels;

// Expected runs are from #273's measured dialog output, not from a second serializer:
// docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md
// Continuations: docs/vb6-fidelity-oracle/line-continuations-and-statement-separators.md
// The measurements for description escapes, help IDs and property placement are in https://github.com/hexide-io/HexIDE/pull/6195.
public class ProcedureAttributesViewModelTests
{
    private const string Source = "Public Property Get Total() As Long\n    Total = 1\nEnd Property\n";

    [AvaloniaTheory]
    [InlineData("Description", "Running total.", "VB_Description = \"Running total.\"")]
    [InlineData("Description", "Name of the \"owner\".", "VB_Description = \"Name of the \"\"owner\"\".\"")]
    [InlineData("Description", @"C:\new", "VB_Description = \"C:\\\\new\"")]
    [InlineData("Description", "ab\r\ncd", "VB_Description = \"ab\\r\\ncd\"")]
    [InlineData("Description", "ab\tcd", "VB_Description = \"ab\tcd\"")]
    [InlineData("Description", "Caf\u00e9", "VB_Description = \"Caf\u00e9\"")]
    [InlineData("HelpContextId", "42", "VB_HelpID = 42")]
    [InlineData("HelpContextId", "42.00", "VB_HelpID = 42")]
    [InlineData("HelpContextId", "2147483647", "VB_HelpID = 2147483647")]
    [InlineData("HelpContextId", "2147483648", "VB_HelpID = -2147483648")]
    [InlineData("HelpContextId", "3000000000", "VB_HelpID = -1294967296")]
    [InlineData("HelpContextId", "4294967295", "VB_HelpID = -1")]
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
    [InlineData("\r\nbcd", @"\r\n")]
    [InlineData(@"\\\\", @"\\\\")]
    public void Description_is_cut_before_escaping(string suffix, string escaped)
    {
        var prefix = new string('a', 252);
        var d = new Dialog(Source);
        d.Description = prefix + suffix;
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{prefix}{escaped}\"\n"));
    }

    [AvaloniaTheory]
    [InlineData(@"ab\r\ncd", "ab\r\ncd")]
    [InlineData(@"a\\b", @"a\b")]
    [InlineData(@"C:\\new """"quoted""""", "C:\\new \"quoted\"")]
    public void Loaded_description_decodes_once_and_is_escaped_again_only_when_edited(string stored, string shown)
    {
        var source = InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{stored}\"\n");
        var d = new Dialog(source);
        d.Description.Should().Be(shown);
        d.Apply();
        d.Document.UndoStack.CanUndo.Should().BeFalse();
        d.Text.Should().Be(source);
        d.Description += "z";
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{stored}z\"\n"));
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

    // The saved flags on a class's Get-and-Let properties were measured in #6274, on a
    // UserControl's members in #6305, and in a class, form and standard module in #6309.
    private const string ClassHeader = "VERSION 1.0 CLASS\nBEGIN\n  MultiUse = -1\nEND\nAttribute VB_Name = \"Class1\"\n";
    private const string FormHeader = "VERSION 5.00\nBegin VB.Form Form1\nEnd\nAttribute VB_Name = \"Form1\"\n";
    private const string UserControlHeader = "VERSION 5.00\nBegin VB.UserControl UserControl1\nEnd\nAttribute VB_Name = \"UserControl1\"\n";
    private const string ModuleHeader = "Attribute VB_Name = \"Module1\"\n";
    private const string VariableSource = "Public Total As Long\n";
    private const string PropertySource = Source + "Public Property Let Total(ByVal Value As Long)\nEnd Property\n";

    [AvaloniaTheory]
    [InlineData(ClassHeader, PropertySource, "4", "DataBound")]
    [InlineData(ClassHeader, PropertySource, "24", "DataBound", "DataField")]
    [InlineData(ClassHeader, PropertySource, "14", "DataBound", "DataBindings")]
    [InlineData(ClassHeader, PropertySource, "c", "DataBound", "CallCanPropertyChange")]
    [InlineData(ClassHeader, PropertySource, "1004", "DataBound", "UpdateImmediately")]
    [InlineData(ClassHeader, PropertySource, "400", "DontShow")]
    [InlineData(UserControlHeader, VariableSource, "103c", "DataBound", "DataField", "DataBindings", "CallCanPropertyChange", "UpdateImmediately")]
    [InlineData(UserControlHeader, VariableSource, "400", "DontShow")]
    [InlineData(UserControlHeader, PropertySource, "101c", "DataBound", "DataBindings", "CallCanPropertyChange", "UpdateImmediately")]
    [InlineData(ClassHeader, VariableSource, "14", "DataBound", "DataBindings")]
    [InlineData(FormHeader, VariableSource, "14", "DataBound", "DataBindings")]
    [InlineData(FormHeader, Source, "14", "DataBound", "DataBindings")]
    [InlineData(ModuleHeader, VariableSource, "14", "DataBound", "DataBindings")]
    [InlineData(ModuleHeader, Source, "14", "DataBound", "DataBindings")]
    public void Data_binding_and_property_browser_options_write_the_measured_flags(
        string header, string source, string flags, params string[] boxes)
    {
        var d = new Dialog(header + source, caret: header.Length, prefixLength: header.Length);
        foreach (var box in boxes)
            d.Set(box, true);
        d.Apply();
        var attribute = source == VariableSource ? "VB_VarMemberFlags" : "VB_MemberFlags";
        d.Text.ReplaceLineEndings("\n").Should().Be(header + InsertAfterFirstLine(source, $"Attribute Total.{attribute} = \"{flags}\"\n"));
        foreach (var box in boxes)
            d.Get<bool>(box).Should().BeTrue();
    }

    [AvaloniaFact]
    public void Unticking_data_bound_clears_and_disables_all_four_options_and_removes_the_flags_line()
    {
        var d = new Dialog(InsertAfterFirstLine(PropertySource, "Attribute Total.VB_MemberFlags = \"103c\"\n"));
        d.Get<bool>("CanEditBindingOptions").Should().BeTrue();
        string[] options = ["DataField", "DataBindings", "CallCanPropertyChange", "UpdateImmediately"];
        foreach (var option in options)
            d.Get<bool>(option).Should().BeTrue();
        d.Set("DataBound", false);
        d.Get<bool>("CanEditBindingOptions").Should().BeFalse();
        foreach (var option in options)
            d.Get<bool>(option).Should().BeFalse();
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(PropertySource);
    }

    [AvaloniaTheory]
    [InlineData(VariableSource, "VB_VarMemberFlags")]
    [InlineData(PropertySource, "VB_MemberFlags")]
    public void Hide_disables_dont_show_without_clearing_it(string source, string attribute)
    {
        var d = new Dialog(UserControlHeader + source, caret: UserControlHeader.Length, prefixLength: UserControlHeader.Length);
        d.Hide = true;
        d.Get<bool>("CanEditDontShow").Should().BeFalse();
        d.Get<bool>("DontShow").Should().BeFalse();
        d.Get<bool>("CanEditDataBound").Should().BeTrue();
        d.Hide = false;
        d.Get<bool>("CanEditDontShow").Should().BeTrue();
        d.Set("DontShow", true);
        d.Hide = true;
        d.Get<bool>("CanEditDontShow").Should().BeFalse();
        d.Get<bool>("DontShow").Should().BeTrue();
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(UserControlHeader +
            InsertAfterFirstLine(source, $"Attribute Total.{attribute} = \"440\"\n"));
    }

    // VB6 SP6's tick, prompt and saved flags were measured in oracle PRs #6274 (OK) and #6346 (Cancel).
    private static readonly (string Source, string Moved, string BoundOnly)[] DataFieldMoves =
    [
        (
            "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\n" + PropertySource,
            "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"4\"\n"
                + "Public Property Get Total() As Long\nAttribute Total.VB_MemberFlags = \"24\"\n    Total = 1\nEnd Property\n"
                + "Public Property Let Total(ByVal Value As Long)\nEnd Property\n",
            "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\n"
                + "Public Property Get Total() As Long\nAttribute Total.VB_MemberFlags = \"4\"\n    Total = 1\nEnd Property\n"
                + "Public Property Let Total(ByVal Value As Long)\nEnd Property\n"
        ),
        (
            "Public Property Get Owner() As Long\nAttribute Owner.VB_MemberFlags = \"24\"\nEnd Property\n" + PropertySource,
            "Public Property Get Owner() As Long\nAttribute Owner.VB_MemberFlags = \"4\"\nEnd Property\n"
                + "Public Property Get Total() As Long\nAttribute Total.VB_MemberFlags = \"24\"\n    Total = 1\nEnd Property\n"
                + "Public Property Let Total(ByVal Value As Long)\nEnd Property\n",
            "Public Property Get Owner() As Long\nAttribute Owner.VB_MemberFlags = \"24\"\nEnd Property\n"
                + "Public Property Get Total() As Long\nAttribute Total.VB_MemberFlags = \"4\"\n    Total = 1\nEnd Property\n"
                + "Public Property Let Total(ByVal Value As Long)\nEnd Property\n"
        ),
        (
            "Public Total As Long, Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\n",
            "Public Total As Long, Owner As Long\nAttribute Total.VB_VarMemberFlags = \"24\"\nAttribute Owner.VB_VarMemberFlags = \"4\"\n",
            "Public Total As Long, Owner As Long\nAttribute Total.VB_VarMemberFlags = \"4\"\nAttribute Owner.VB_VarMemberFlags = \"24\"\n"
        )
    ];

    public static TheoryData<string, string> MovedDataFieldCases => new(DataFieldMoves.Select(row => (row.Source, row.Moved)));
    public static TheoryData<string, string> BoundOnlyCases => new(DataFieldMoves.Select(row => (row.Source, row.BoundOnly)));

    [AvaloniaTheory]
    [MemberData(nameof(MovedDataFieldCases))]
    public void Confirming_at_the_DataField_tick_moves_it_in_one_write(string source, string moved)
    {
        const string question = "Only one property per module can bind to DataField.  Property 'Owner' already binds to it.  Selecting this attribute will void the previous setting.";
        var questions = new List<string>();
        var d = TickDataField(source, true, questions);
        questions.Should().Equal(question);
        d.Get<bool>("DataField").Should().BeTrue();
        d.WriteCount.Should().Be(0);

        d.Apply();

        questions.Should().Equal(question);
        d.Text.ReplaceLineEndings("\n").Should().Be(moved);
        d.WriteCount.Should().Be(1);
        d.Document.UndoStack.Undo();
        d.Text.ReplaceLineEndings("\n").Should().Be(source);
    }

    [AvaloniaTheory]
    [MemberData(nameof(BoundOnlyCases))]
    public void Cancelling_the_DataField_tick_leaves_only_DataBound_to_apply(string source, string boundOnly)
    {
        var questions = new List<string>();
        var d = TickDataField(source, false, questions);
        d.Get<bool>("DataField").Should().BeFalse();
        d.Get<bool>("DataBound").Should().BeTrue();
        questions.Should().ContainSingle();

        d.Apply();

        questions.Should().ContainSingle();
        d.Text.ReplaceLineEndings("\n").Should().Be(boundOnly);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaTheory]
    [MemberData(nameof(MovedDataFieldCases))]
    public void Switching_members_writes_the_confirmed_DataField_move(string source, string moved)
    {
        var d = TickDataField(source, true, []);

        d.SelectedName = "Owner";

        d.SelectedName.Should().Be("Owner");
        d.Get<bool>("DataField").Should().BeFalse();
        d.Text.ReplaceLineEndings("\n").Should().Be(moved);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaTheory]
    [MemberData(nameof(BoundOnlyCases))]
    public void Unticking_DataField_discards_the_confirmed_move(string source, string boundOnly)
    {
        var questions = new List<string>();
        var d = TickDataField(source, true, questions);
        questions.Should().ContainSingle();
        d.Set("DataField", false);

        d.Apply();

        questions.Should().ContainSingle();
        d.Text.ReplaceLineEndings("\n").Should().Be(boundOnly);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData("Public IdOwner As Long\nAttribute IdOwner.VB_VarUserMemId = -518\n"
        + "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\nPublic Total As Long\n",
        "Public IdOwner As Long\nPublic Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"4\"\n"
        + "Public Total As Long\nAttribute Total.VB_VarMemberFlags = \"24\"\nAttribute Total.VB_VarUserMemId = -518\n")]
    [InlineData("Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\n"
        + "Attribute Owner.VB_VarUserMemId = -518\nPublic Total As Long\n",
        "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"4\"\n"
        + "Public Total As Long\nAttribute Total.VB_VarMemberFlags = \"24\"\nAttribute Total.VB_VarUserMemId = -518\n")]
    public void Confirmed_DataField_and_Procedure_ID_moves_share_one_write(string source, string expected)
    {
        var questions = new List<string>();
        var d = TickDataField(source, true, questions);
        d.ProcedureId = "Caption";
        questions.Should().ContainSingle();

        d.Apply();

        questions.Should().HaveCount(2);
        questions[1].Should().StartWith("This Procedure ID is already assigned");
        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
        d.Document.UndoStack.Undo();
        d.Text.ReplaceLineEndings("\n").Should().Be(source);
    }

    // Apply the existing flag serialization rule when the holder loses its last bit, and preserve unrelated bits and lines.
    [AvaloniaTheory]
    [InlineData("Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"20\"\n"
        + "Attribute Owner.VB_VarDescription = \"Keep this.\"\nPublic Total As Long\n",
        "Public Owner As Long\nAttribute Owner.VB_VarDescription = \"Keep this.\"\n"
        + "Public Total As Long\nAttribute Total.VB_VarMemberFlags = \"24\"\n")]
    [InlineData("Public Owner As Long\n  Attribute Owner.VB_VarMemberFlags  =  \"827c\"\nPublic Total As Long\n",
        "Public Owner As Long\n  Attribute Owner.VB_VarMemberFlags  =  \"825c\"\n"
        + "Public Total As Long\nAttribute Total.VB_VarMemberFlags = \"24\"\n")]
    public void Moving_DataField_clears_only_its_bit_on_the_holder(string source, string expected)
    {
        var d = TickDataField(source, true, []);

        d.Apply();

        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
    }

    private static Dialog TickDataField(string source, bool confirm, List<string> questions)
    {
        var d = new Dialog(source, caret: source.IndexOf("Total", StringComparison.Ordinal), confirm: message =>
        {
            questions.Add(message);
            return Task.FromResult(confirm);
        });
        d.SelectedName.Should().Be("Total");
        d.Set("DataBound", true);
        d.Set("DataField", true);
        return d;
    }

    [AvaloniaFact]
    public void A_loaded_DataField_assignment_stays_editable_when_another_member_holds_it()
    {
        const string owner = "Public Owner As Long\nAttribute Owner.VB_VarMemberFlags = \"24\"\n";
        var source = owner + InsertAfterFirstLine(PropertySource, "Attribute Total.VB_MemberFlags = \"24\"\n");
        var d = new Dialog(source, caret: owner.Length);
        d.SelectedName.Should().Be("Total");
        d.Get<bool>("DataField").Should().BeTrue();
        d.Set("UpdateImmediately", true);
        d.Refusal.Should().BeEmpty();
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(source.Replace("Total.VB_MemberFlags = \"24\"", "Total.VB_MemberFlags = \"1024\""));
    }

    [AvaloniaTheory]
    [InlineData("Public Sub S()\nEnd Sub\n", false)]
    [InlineData("Public Function F() As Long\nEnd Function\n", false)]
    [InlineData("Public Declare Function GetTickCount Lib \"kernel32\" () As Long\n", false)]
    [InlineData("Public Event E()\n", false)]
    [InlineData(VariableSource, true)]
    [InlineData(PropertySource, true)]
    public void Dont_show_and_data_binding_are_enabled_only_for_properties_and_variables(string source, bool enabled)
    {
        var d = new Dialog(source);
        d.Get<bool>("CanEditDontShow").Should().Be(enabled);
        d.Get<bool>("CanEditDataBound").Should().Be(enabled);
        d.Get<bool>("CanEditBindingOptions").Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("20", "DataField", "660")]
    [InlineData("10", "DataBindings", "650")]
    [InlineData("8", "CallCanPropertyChange", "648")]
    [InlineData("1000", "UpdateImmediately", "1640")]
    public void An_option_without_data_bound_is_loaded_but_binding_edits_are_refused(
        string flags, string option, string after)
    {
        var source = InsertAfterFirstLine(PropertySource, $"Attribute Total.VB_MemberFlags = \"{flags}\"\n");
        var d = new Dialog(source);
        d.Get<bool>(option).Should().BeTrue();
        d.Get<bool>("DataBound").Should().BeFalse();
        d.Get<bool>("CanEditBindingOptions").Should().BeFalse();
        d.Set("DataBound", true);
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.DataBindingFlags");
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(source);
        d.Set("DataBound", false);
        d.Get<bool>(option).Should().BeTrue();
        d.Set(option, false);
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.DataBindingFlags");
        d.Set(option, true);
        d.Set("DontShow", true);
        d.Hide = true;
        d.UiDefault = true;
        d.CanApply.Should().BeTrue();
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(InsertAfterFirstLine(PropertySource,
            $"Attribute Total.VB_MemberFlags = \"{after}\"\n"));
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
        var d = new Dialog("Public A As Long\n" + InsertAfterFirstLine(Source, "Attribute Total.VB_UserMemId = -600\n"));
        var view = new ViewLocator().Build(d.Model)!;
        view.DataContext = d.Model;
        var names = view.FindControl<ComboBox>("MemberName")!;
        var ids = view.FindControl<ComboBox>("ProcedureIdBox")!;
        names.SetCurrentValue(ComboBox.SelectedItemProperty, "Total");
        d.ProcedureId.Should().Be("-600");
        ids.Text.Should().Be("-600");
        d.ProcedureIds.Should().NotContain("-600");
        d.Description = "Appearance";
        d.Apply();
        d.Text.Should().Contain("Attribute Total.VB_UserMemId = -600\n");
        d.ProcedureId = d.None;
        d.Apply();
        d.Text.Should().NotContain("VB_UserMemId");
    }

    // VB6 6.00.9782 dialog measurements: https://github.com/hexide-io/HexIDE/pull/6274
    // Typed and loaded values: https://github.com/hexide-io/HexIDE/pull/6285
    private static readonly (string Name, int? Id)[] MeasuredProcedureIds =
    [
        ("(None)", null), ("(Default)", 0), ("Appearance", -520), ("AutoSize", -500),
        ("BackColor", -501), ("BackStyle", -502), ("BorderColor", -503), ("BorderStyle", -504),
        ("BorderWidth", -505), ("Caption", -518), ("DrawMode", -507), ("DrawStyle", -508),
        ("DrawWidth", -509), ("Enabled", -514), ("FillColor", -510), ("FillStyle", -511),
        ("Font", -512), ("ForeColor", -513), ("hWnd", -515), ("TabStop", -516), ("Text", -517),
        ("RightToLeft", -611)
    ];

    public static TheoryData<string, int?> ProcedureIdCases =>
        new(MeasuredProcedureIds.Select(entry => (entry.Name, entry.Id)));

    [AvaloniaFact]
    public void Procedure_ID_choices_follow_the_measured_order()
    {
        var d = new Dialog(Source);
        d.ProcedureIds.Should().Equal(MeasuredProcedureIds.Select(entry => DisplayId(d, entry.Name)));
    }

    [AvaloniaTheory]
    [MemberData(nameof(ProcedureIdCases))]
    public void Listed_Procedure_ID_writes_its_measured_value(string name, int? id)
    {
        var previous = id is null ? "Attribute Total.VB_UserMemId = 0\n" : "";
        var d = new Dialog(InsertAfterFirstLine(Source, previous));
        d.ProcedureId = DisplayId(d, name);
        d.Apply();
        d.Text.Should().Be(id is null ? Source
            : InsertAfterFirstLine(Source, FormattableString.Invariant($"Attribute Total.VB_UserMemId = {id}\n")));
    }

    private static string DisplayId(Dialog d, string name) => name switch
    {
        "(None)" => d.None,
        "(Default)" => d.Default,
        _ => name
    };

    [AvaloniaTheory]
    [InlineData("Caption", "-518")]
    [InlineData("BackColor", "-501")]
    public void A_variable_uses_the_same_Procedure_ID_choices(string name, string expected)
    {
        var d = new Dialog("Public V As Long\n");
        d.ProcedureId = name;
        d.Apply();
        d.Text.Should().Be($"Public V As Long\nAttribute V.VB_VarUserMemId = {expected}\n");
    }

    [AvaloniaTheory]
    [InlineData("-520", "Appearance")]
    [InlineData("-600", "-600")]
    public void A_stored_Procedure_ID_shows_the_entry_or_the_number(string id, string shown)
    {
        var source = InsertAfterFirstLine(Source, $"Attribute Total.VB_UserMemId = {id}\n");
        var d = new Dialog(source);
        d.ProcedureId.Should().Be(shown);
        d.Description = "Total";
        d.Apply();
        d.Text.Should().Contain($"Attribute Total.VB_UserMemId = {id}\n");
    }

    [AvaloniaTheory]
    [InlineData("-600", "-600", "-600")]
    [InlineData("-2147483648", "-2147483648", "-2147483648")]
    [InlineData("Caption", "-518", "Caption")]
    [InlineData("caption", "-518", "Caption")]
    [InlineData("0", "0", "(Default)")]
    public void Typed_Procedure_ID_writes_a_decimal_and_loads_as_the_matching_entry(string input, string id, string shown)
    {
        var d = new Dialog(Source);
        d.ProcedureId = input;
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_UserMemId = {id}\n"));
        d.ProcedureId.Should().Be(DisplayId(d, shown));
    }

    [AvaloniaTheory]
    [InlineData("5")]
    [InlineData("abc")]
    public void A_positive_ID_or_unknown_name_shows_the_measured_refusal(string input)
    {
        var d = new Dialog(Source);
        d.ProcedureId = input;
        d.CanApply.Should().BeFalse();
        d.Refusal.Should().Be("Procedure ID must be a negative number or zero.");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    private const string DefaultMoveSource = "Public Property Get D01() As Long\nAttribute D01.VB_UserMemId = 0\nEnd Property\n"
        + "Public Property Get B01() As Long\nEnd Property\n";
    private const string DefaultMoveResult = "Public Property Get D01() As Long\nEnd Property\n"
        + "Public Property Get B01() As Long\nAttribute B01.VB_UserMemId = 0\nEnd Property\n";
    private const string CaptionMoveSource = "Public V01 As String\n"
        + "Public Property Get A09() As String\nAttribute A09.VB_UserMemId = -518\nEnd Property\n";

    // Saved-file measurements in oracle PRs #6274 (Caption) and #6344 (Default and typed ID).
    [AvaloniaTheory]
    [InlineData("(Default)", "B01", DefaultMoveSource, DefaultMoveResult)]
    [InlineData("0", "B01", DefaultMoveSource, DefaultMoveResult)]
    [InlineData("Caption", "V01", CaptionMoveSource,
        "Public V01 As String\nAttribute V01.VB_VarUserMemId = -518\nPublic Property Get A09() As String\nEnd Property\n")]
    [InlineData("-600", "B02",
        "Public Property Get T01() As Long\nAttribute T01.VB_UserMemId = -600\nEnd Property\nPublic Property Get B02() As Long\nEnd Property\n",
        "Public Property Get T01() As Long\nEnd Property\nPublic Property Get B02() As Long\nAttribute B02.VB_UserMemId = -600\nEnd Property\n")]
    public async Task Confirming_moves_the_Procedure_ID_in_one_write(string input, string member, string source, string expected)
    {
        var d = new Dialog(source, confirm: _ => Task.FromResult(true)) { SelectedName = member };
        d.SelectedName.Should().Be(member);
        d.ProcedureId = DisplayId(d, input);

        await d.InvokeAsync("ApplyChanges");

        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
        d.Invoke("Cancel");
        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.Document.UndoStack.Undo();
        d.Text.ReplaceLineEndings("\n").Should().Be(source);
    }

    // Cancel and retry were measured in oracle PR #6344. The holder-naming text is also in #6274.
    [AvaloniaFact]
    public async Task Cancelling_the_move_keeps_fields_and_OK_asks_again()
    {
        const string question = "This Procedure ID is already assigned to member 'D01'.  Assigning it to this member will void the previous setting.";
        var questions = new List<string>();
        var d = new Dialog(DefaultMoveSource, confirm: message =>
        {
            questions.Add(message);
            return Task.FromResult(false);
        }) { SelectedName = "B01" };
        d.ProcedureId = d.Default;
        d.Description = "Pending";
        var closes = new List<bool>();
        d.Model.CloseRequested += closes.Add;

        await d.InvokeAsync("ApplyChanges");
        questions.Should().Equal(question);
        d.SelectedName.Should().Be("B01");
        d.ProcedureId.Should().Be(d.Default);
        d.Description.Should().Be("Pending");

        await d.InvokeAsync("Ok");
        questions.Should().Equal(question, question);
        d.WriteCount.Should().Be(0);
        d.Text.ReplaceLineEndings("\n").Should().Be(DefaultMoveSource);
        d.SelectedName.Should().Be("B01");
        d.ProcedureId.Should().Be(d.Default);
        d.Description.Should().Be("Pending");
        closes.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Moving_a_Procedure_ID_removes_it_from_the_accessor_that_holds_it()
    {
        const string expected = "Public Property Let Rate(ByVal Value As Double)\nEnd Property\n\n"
            + "Public Property Get Rate() As Double\nEnd Property\n"
            + "Public Property Get Total() As Long\nAttribute Total.VB_UserMemId = -518\n    Total = 1\nEnd Property\n";
        var source = InsertAfterFirstLine(LetGet, "Attribute Rate.VB_UserMemId = -518\n") + Source;
        var d = new Dialog(source, confirm: _ => Task.FromResult(true)) { SelectedName = "Total", ProcedureId = "Caption" };

        await d.InvokeAsync("ApplyChanges");

        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Moving_a_Procedure_ID_preserves_the_holders_other_attribute_lines()
    {
        const string source = "Public Holder As Long\nAttribute Holder.VB_VarUserMemId = -518\n"
            + "  Attribute Holder.VB_VarDescription  =  \"Keep this.\"\nPublic Total As Long\n";
        const string expected = "Public Holder As Long\n  Attribute Holder.VB_VarDescription  =  \"Keep this.\"\n"
            + "Public Total As Long\nAttribute Total.VB_VarUserMemId = -518\n";
        var d = new Dialog(source, confirm: _ => Task.FromResult(true)) { SelectedName = "Total", ProcedureId = "Caption" };

        await d.InvokeAsync("ApplyChanges");

        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Variables_sharing_an_attribute_run_can_move_an_ID_within_it()
    {
        const string source = "Public Total As Long, Holder As Long\nAttribute Holder.VB_VarDescription = \"Keep this.\"\n"
            + "Attribute Holder.VB_VarUserMemId = -518\nAttribute Holder.VB_VarHelpID = 42\n";
        const string expected = "Public Total As Long, Holder As Long\nAttribute Total.VB_VarUserMemId = -518\n"
            + "Attribute Holder.VB_VarDescription = \"Keep this.\"\nAttribute Holder.VB_VarHelpID = 42\n";
        var d = new Dialog(source, confirm: _ => Task.FromResult(true)) { SelectedName = "Total", ProcedureId = "Caption" };

        await d.InvokeAsync("ApplyChanges");

        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
        d.WriteCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task An_unchanged_Procedure_ID_shared_with_another_member_needs_no_confirmation()
    {
        const string source = "Public A As Long\nAttribute A.VB_VarUserMemId = -518\n"
            + "Public B As Long\nAttribute B.VB_VarUserMemId = -518\n";
        const string expected = "Public A As Long\nAttribute A.VB_VarUserMemId = -518\nAttribute A.VB_VarDescription = \"Edited\"\n"
            + "Public B As Long\nAttribute B.VB_VarUserMemId = -518\n";
        var questionCount = 0;
        var d = new Dialog(source, confirm: _ =>
        {
            questionCount++;
            return Task.FromResult(false);
        }) { Description = "Edited" };

        await d.InvokeAsync("ApplyChanges");

        questionCount.Should().Be(0);
        d.Text.ReplaceLineEndings("\n").Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("StandardColor", "(None)", "StandardColor")]
    [InlineData("StandardDataFormat", "(None)", "StandardDataFormat")]
    [InlineData("StandardFont", "(None)", "StandardFont")]
    [InlineData("StandardPicture", "(None)", "StandardPicture")]
    [InlineData("ZPage", "(None)", "ZPage")]
    [InlineData("(None)", "Appearance", ";Appearance")]
    [InlineData("(None)", "Behavior", ";Behavior")]
    [InlineData("(None)", "Data", ";Data")]
    [InlineData("(None)", "DDE", ";DDE")]
    [InlineData("(None)", "Font", ";Font")]
    [InlineData("(None)", "List", ";List")]
    [InlineData("(None)", "Misc", ";Misc")]
    [InlineData("(None)", "Position", ";Position")]
    [InlineData("(None)", "Scale", ";Scale")]
    [InlineData("(None)", "Text", ";Text")]
    [InlineData("(None)", "Custom", ";Custom")]
    [InlineData("StandardColor", "Appearance", "StandardColor;Appearance")]
    public void A_page_or_category_writes_its_measured_value_and_clears(string page, string category, string expected)
    {
        var d = new Dialog(Source, propertyPages: ["ZPage"]);
        d.PropertyPage = page == "(None)" ? d.None : page;
        d.PropertyCategory = category == "(None)" ? d.None : category;
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source,
            $"Attribute Total.VB_ProcData.VB_Invoke_Property = \"{expected}\"\n"));
        d.PropertyPage = d.None;
        d.PropertyCategory = d.None;
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaFact]
    public void The_page_list_sorts_project_pages_among_the_standard_pages_ignoring_case()
    {
        var d = new Dialog(Source, propertyPages: ["wPage", "XPage", "ZPage", "PropertyPage1", "Vpage"]);
        d.PropertyPages.Should().Equal(d.None, "PropertyPage1", "StandardColor", "StandardDataFormat",
            "StandardFont", "StandardPicture", "Vpage", "wPage", "XPage", "ZPage");
        d.PropertyCategories.Should().Equal(d.None, "Appearance", "Behavior", "Data", "DDE", "Font",
            "List", "Misc", "Position", "Scale", "Text");
    }

    [AvaloniaFact]
    public void A_variable_category_writes_VarProcData_in_variable_order()
    {
        const string source = "Public V As Long\nAttribute V.VB_VarUserMemId = -518\nAttribute V.VB_VarHelpID = 42\n";
        var d = new Dialog(source) { PropertyCategory = "Behavior" };
        d.Apply();
        d.Text.Should().Be("Public V As Long\nAttribute V.VB_VarUserMemId = -518\n"
            + "Attribute V.VB_VarProcData = \";Behavior\"\nAttribute V.VB_VarHelpID = 42\n");
    }

    [AvaloniaTheory]
    [InlineData("StandardColor;Appearance", "StandardColor", "Appearance")]
    [InlineData("StandardColor", "StandardColor", "(None)")]
    [InlineData(";Custom", "(None)", "Custom")]
    [InlineData("a;b;c", "(None)", "b;c")]
    [InlineData("NoSuchPage;Behavior", "(None)", "Behavior")]
    public void Loaded_page_and_category_split_on_the_first_semicolon(string stored, string page, string category)
    {
        var d = new Dialog(InsertAfterFirstLine(Source, $"Attribute Total.VB_ProcData.VB_Invoke_Property = \"{stored}\"\n"));
        d.PropertyPage.Should().Be(page == "(None)" ? d.None : page);
        d.PropertyCategory.Should().Be(category == "(None)" ? d.None : category);
    }

    [AvaloniaFact]
    public void A_loaded_variable_category_is_shown()
    {
        var d = new Dialog("Public V As Long\nAttribute V.VB_VarProcData = \";Behavior\"\n");
        d.PropertyCategory.Should().Be("Behavior");
    }

    [AvaloniaFact]
    public void Editing_a_category_drops_an_unknown_page_but_unrelated_edits_keep_it()
    {
        var d = new Dialog(InsertAfterFirstLine(Source,
            "Attribute Total.VB_ProcData.VB_Invoke_Property = \"NoSuchPage;Behavior\"\n"));
        d.Description = "Total";
        d.Apply();
        d.Text.Should().Contain("Attribute Total.VB_ProcData.VB_Invoke_Property = \"NoSuchPage;Behavior\"\n");
        d.PropertyCategory = "Data";
        d.Apply();
        d.Text.Should().Contain("Attribute Total.VB_ProcData.VB_Invoke_Property = \";Data\"\n")
            .And.NotContain("NoSuchPage");
    }

    [AvaloniaTheory]
    [InlineData("a;b")]
    [InlineData("a\"b")]
    [InlineData("a\nb")]
    public void An_unmeasured_category_is_refused(string category)
    {
        var d = new Dialog(Source) { PropertyCategory = category };
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.PropertyCategory");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaFact]
    public void An_opaque_loaded_category_blocks_page_and_category_edits_only()
    {
        const string line = "Attribute Total.VB_ProcData.VB_Invoke_Property = \"a;b;c\"\n";
        var d = new Dialog(InsertAfterFirstLine(Source, line)) { PropertyPage = "StandardColor" };
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.PropertyData");
        d.PropertyPage = d.None;
        d.PropertyCategory = "Appearance";
        d.CanApply.Should().BeFalse();
        d.PropertyCategory = "b;c";
        d.Description = "Total";
        d.Apply();
        d.Text.Should().Contain("VB_Description = \"Total\"").And.Contain(line);
    }

    private const string VariablePageSource = "Public V As Long\n";
    private const string VariableColorPage = "Public V As Long\nAttribute V.VB_VarProcData = \"StandardColor\"\n";
    private const string VariableFontPageAndCategory = "Public V As Long\nAttribute V.VB_VarProcData = \"StandardFont;Appearance\"\n";

    // #6344 measured the saved UserControl. #6346 measured the class, form and standard module.
    [AvaloniaTheory]
    [InlineData(ClassHeader, "StandardColor", "(None)", VariableColorPage)]
    [InlineData(ClassHeader, "StandardFont", "Appearance", VariableFontPageAndCategory)]
    [InlineData(FormHeader, "StandardColor", "(None)", VariableColorPage)]
    [InlineData(FormHeader, "StandardFont", "Appearance", VariableFontPageAndCategory)]
    [InlineData(ModuleHeader, "StandardColor", "(None)", VariableColorPage)]
    [InlineData(ModuleHeader, "StandardFont", "Appearance", VariableFontPageAndCategory)]
    [InlineData(UserControlHeader, "StandardColor", "(None)", VariableColorPage)]
    [InlineData(UserControlHeader, "StandardFont", "Appearance", VariableFontPageAndCategory)]
    [InlineData(UserControlHeader, "ZPage", "(None)", "Public V As Long\nAttribute V.VB_VarProcData = \"ZPage\"\n")]
    public void A_page_on_a_variable_writes_the_measured_VarProcData(string header, string page, string category, string expected)
    {
        var d = new Dialog(header + VariablePageSource, caret: header.Length, prefixLength: header.Length,
            propertyPages: header == UserControlHeader ? ["ZPage"] : []);
        d.PropertyPage = page;
        d.PropertyCategory = category == "(None)" ? d.None : category;
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(header + expected);
    }

    [AvaloniaFact]
    public void A_loaded_variable_page_and_category_are_shown()
    {
        var d = new Dialog("Public V As Long\nAttribute V.VB_VarProcData = \"StandardColor;Appearance\"\n");
        d.PropertyPage.Should().Be("StandardColor");
        d.PropertyCategory.Should().Be("Appearance");
    }

    [AvaloniaFact]
    public void Clearing_a_variable_page_with_no_category_removes_the_line()
    {
        var d = new Dialog(VariableColorPage);
        d.PropertyPage = d.None;
        d.Apply();
        d.Text.ReplaceLineEndings("\n").Should().Be(VariablePageSource);
    }

    [AvaloniaTheory]
    [InlineData("Public Sub S()\nEnd Sub\n", false)]
    [InlineData("Public Function F() As Long\nEnd Function\n", false)]
    [InlineData("Public Declare Function GetTickCount Lib \"kernel32\" () As Long\n", false)]
    [InlineData("Public Event E()\n", false)]
    [InlineData("Public V As Long\n", true)]
    [InlineData(Source, true)]
    public void Page_and_category_are_enabled_only_for_properties_and_variables(string source, bool enabled)
    {
        var d = new Dialog(source);
        d.CanEditPropertyData.Should().Be(enabled);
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

    [AvaloniaTheory]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("4294967296")]
    public void Help_ID_outside_the_unsigned_whole_number_range_is_refused(string value)
    {
        var d = new Dialog(Source);
        d.SetField("HelpContextId", value);
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.HelpContextId");
        d.Apply();
        d.Text.Should().Be(Source);
    }

    [AvaloniaFact]
    public void Loaded_signed_help_ID_is_shown_unsigned_and_keeps_its_line_when_unchanged()
    {
        const string helpLine = "Attribute Total.VB_HelpID = -1294967296\n";
        var d = new Dialog(InsertAfterFirstLine(Source, helpLine));
        d.HelpContextId.Should().Be(3000000000m);
        d.Description = "Total";
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, "Attribute Total.VB_Description = \"Total\"\n" + helpLine));
    }

    [AvaloniaFact]
    public void A_written_variable_help_ID_round_trips_as_the_value_entered()
    {
        const string source = "Public Total As Long\n";
        var d = new Dialog(source) { HelpContextId = 3000000000m };
        d.Apply();
        d.Text.Should().Be(source + "Attribute Total.VB_VarHelpID = -1294967296\n");
        d.HelpContextId.Should().Be(3000000000m);
    }

    // VB6 writes VB_VarHelpID = -1 under every WithEvents (oracle, "WithEvents").
    [AvaloniaFact]
    public void WithEvents_keeps_its_help_ID_line_when_another_field_changes()
    {
        const string source = "Public WithEvents Total As Class2\nAttribute Total.VB_VarHelpID = -1\n";
        var d = new Dialog(source);
        d.Description = "Total";
        d.Apply();
        d.Text.Should().Be(source + "Attribute Total.VB_VarDescription = \"Total\"\n");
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
    [InlineData(1252, "\0", "DescriptionControl")]
    [InlineData(1252, "\u0085", "DescriptionControl")]
    [InlineData(936, "\u001f", "DescriptionControl")]
    [InlineData(936, "\u4e2d", "DescriptionDoubleByte")]
    public void Unmeasured_description_serialization_is_refused(int codePage, string value, string reason)
    {
        var d = new Dialog(Source, encoding: new Vb6TextEncoding(codePage));
        d.Description = reason == "DescriptionDoubleByte" ? new string('a', 127) + value : value;
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused." + reason);
        d.Apply();
        d.Text.Should().Be(Source);
    }

    // VB6 6.00.9782 reads these literals and rewrites them after typing z (oracle PRs #6505 and #6507).
    [AvaloniaTheory]
    [InlineData(1252, @"a\tb", "atb", "atbz")]
    [InlineData(1252, @"c\qd", "cqd", "cqdz")]
    [InlineData(1252, """e\""f""", "e\"f", "e\"\"fz")]
    [InlineData(1252, @"g\Rh", "gRh", "gRhz")]
    [InlineData(1252, @"i\", "i", "iz")]
    [InlineData(1252, @"j\0k", "j0k", "j0kz")]
    [InlineData(932, @"a\tb", "atb", "atbz")]
    [InlineData(932, @"c\qd", "cqd", "cqdz")]
    [InlineData(932, """e\""f""", "e\"f", "e\"\"fz")]
    [InlineData(932, @"g\Rh", "gRh", "gRhz")]
    [InlineData(932, @"i\", "i", "iz")]
    [InlineData(932, @"j\0k", "j0k", "j0kz")]
    public void A_measured_description_escape_is_decoded_and_written_without_its_backslash(
        int codePage, string stored, string shown, string written)
    {
        var source = InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{stored}\"\n");
        var d = new Dialog(source, encoding: new Vb6TextEncoding(codePage));
        d.Description.Should().Be(shown);
        d.Description = shown + "z";
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{written}\"\n"));
    }

    // The pasted controls were written raw on 1252 and 932 (oracle PR #6507).
    [AvaloniaTheory]
    [InlineData(1252)]
    [InlineData(932)]
    public void Measured_description_control_characters_are_written_raw(int codePage)
    {
        var controls = Enumerable.Range(1, 31).Select(value => (char)value)
            .Where(c => c is not ('\t' or '\n' or '\r')).Append('\u007f');
        var value = "a" + string.Concat(controls) + "b";
        var d = new Dialog(Source, encoding: new Vb6TextEncoding(codePage)) { Description = value };
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{value}\"\n"));
    }

    [AvaloniaFact]
    public void Code_page_1252_description_is_cut_at_254_characters()
    {
        var value = new string('\u00e9', 300);
        var d = new Dialog(Source, encoding: new Vb6TextEncoding(1252)) { Description = value };
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{value[..254]}\"\n"));
    }

    // The 932 byte budget and split character were measured in oracle PRs #6505 and #6507.
    [AvaloniaTheory]
    [InlineData(120, false, false, 120, false)]
    [InlineData(300, false, false, 127, false)]
    [InlineData(299, true, false, 126, true)]
    [InlineData(200, true, true, 126, true)]
    public void Code_page_932_description_is_cut_at_254_bytes(
        int length, bool asciiPrefix, bool splitKanji, int kept, bool replaced)
    {
        var sequence = ProcedureDescriptionOracle.CodePage932Characters;
        var prefix = asciiPrefix ? "x" : "";
        var value = splitKanji ? prefix + sequence[..126] + "\u4e00" + sequence[126..length] : prefix + sequence[..length];
        var expected = prefix + sequence[..kept] + (replaced ? "\u30fb" : "");
        var d = new Dialog(Source, encoding: new Vb6TextEncoding(932)) { Description = value };
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, $"Attribute Total.VB_Description = \"{expected}\"\n"));
    }

    // A backslash VB6 never writes unescaped: before a character it doesn't escape, or last in the string (#6196).
    [AvaloniaTheory]
    [InlineData(@"a\tb")]
    [InlineData(@"a\")]
    public void A_loaded_unknown_description_escape_blocks_description_edits_only(string stored)
    {
        var descriptionLine = $"Attribute Total.VB_Description = \"{stored}\"\n";
        var source = InsertAfterFirstLine(Source, descriptionLine);
        var d = new Dialog(source, encoding: new Vb6TextEncoding(936));
        d.Description.Should().Be(stored, "an escape that wasn't measured is shown as it is stored");
        d.Description = "Changed";
        d.CanApply.Should().BeFalse();
        d.ShowsRefusal("Str.Dialog.ProcedureAttributes.Refused.DescriptionEscape");
        d.Apply();
        d.Text.Should().Be(source);
        d.Description = stored;
        d.HelpContextId = 42;
        d.CanApply.Should().BeTrue();
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(Source, descriptionLine + "Attribute Total.VB_HelpID = 42\n"));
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
    [InlineData("-2147483649")]
    [InlineData(" -600")]
    [InlineData("-600 ")]
    [InlineData("+0")]
    [InlineData("-600.0")]
    [InlineData("0: Stop")]
    public void An_unmeasured_Procedure_ID_format_or_range_is_refused(string id)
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
        var d = new Dialog("Public A As Long\nPublic B As Long\n", encoding: new Vb6TextEncoding(936));
        var view = new ViewLocator().Build(d.Model)!;
        view.DataContext = d.Model;
        var names = view.FindControl<ComboBox>("MemberName")!;
        names.SelectedItem.Should().Be("A");
        d.Description = new string('a', 127) + "\u00e9";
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
    [InlineData("Let", "ProcedureId", "default", "VB_UserMemId = 0")]
    [InlineData("Let", "Hide", "true", "VB_MemberFlags = \"40\"")]
    [InlineData("Let", "UiDefault", "true", "VB_MemberFlags = \"200\"")]
    [InlineData("Let", "HelpContextId", "42", "VB_HelpID = 42")]
    [InlineData("Set", "ProcedureId", "default", "VB_UserMemId = 0")]
    [InlineData("Set", "Hide", "true", "VB_MemberFlags = \"40\"")]
    [InlineData("Set", "UiDefault", "true", "VB_MemberFlags = \"200\"")]
    [InlineData("Set", "HelpContextId", "42", "VB_HelpID = 42")]
    public void Attribute_only_edit_to_a_fresh_property_goes_under_its_first_accessor(string accessor,
        string field, string value, string expected)
    {
        var source = accessor == "Let" ? LetGet
            : "Public Property Set Rate(ByVal Value As Class2)\nEnd Property\n\nPublic Property Get Rate() As Class2\nEnd Property\n";
        var d = new Dialog(source);
        d.SetField(field, value);
        d.Apply();
        d.Text.Should().Be(InsertAfterFirstLine(source, "Attribute Rate." + expected + "\n"));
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
        public int WriteCount { get; private set; }
        public Dialog(string source, int caret = 0, int prefixLength = 0, string[]? propertyPages = null,
            Func<string, Task<bool>>? confirm = null, Vb6TextEncoding? encoding = null)
        {
            Document = new TextDocument(source);
            var localization = Substitute.For<ILocalizationService>();
            localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>() switch
            {
                "Str.Dialog.ProcedureAttributes.Refused.ProcedureIdNegativeOrZero" or
                "Str.Dialog.ProcedureAttributes.ProcedureIdAssigned" or
                "Str.Dialog.ProcedureAttributes.DataFieldAssigned" => InTreeLanguagePacks.Merged("en")[c.Arg<string>()],
                var key => key
            });
            var protection = new CodeWindowReadOnlySections(Document, () => ReadOnly,
                () => ReadOnlyRegions.Of(Document.Text, prefixLength), () => [], null);
            var type = typeof(CodeEditorViewModel).Assembly.GetType("HexIDE.Forms.ViewModels.ProcedureAttributesViewModel");
            type.Should().NotBeNull("Tools > Procedure Attributes must provide the dialog");
            write = (expected, edits) =>
            {
                WriteCount++;
                return (bool)typeof(CodeWindowReadOnlySections).GetMethod("WriteMemberAttributes", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(protection, [expected, prefixLength, edits])!;
            };
            var arguments = new object?[] { source, prefixLength, caret, write, localization };
            var parameterCount = type!.GetConstructors().Single().GetParameters().Length;
            if (parameterCount >= 6)
                arguments = [.. arguments, propertyPages ?? []];
            if (parameterCount >= 7)
                arguments = [.. arguments, confirm ?? (_ => Task.FromResult(false))];
            if (parameterCount >= 8)
                arguments = [.. arguments, encoding];
            vm = Activator.CreateInstance(type, arguments)!;
        }
        public bool Write(string expected, IReadOnlyList<TextChange> edits) => write(expected, edits);
        private PropertyInfo Property(string name)
        {
            var property = vm.GetType().GetProperty(name);
            property.Should().NotBeNull($"{name} is a Procedure Attributes field");
            return property!;
        }
        public T Get<T>(string name) => (T)Property(name).GetValue(vm)!;
        public void Set(string name, object value) => Property(name).SetValue(vm, value);
        public Task InvokeAsync(string name) => vm.GetType().GetMethod(name)!.Invoke(vm, null) as Task ?? Task.CompletedTask;
        public void Invoke(string name) => InvokeAsync(name).IsCompletedSuccessfully.Should().BeTrue();
        public void Apply() => Invoke("ApplyChanges");
        public string Description { get => Get<string>(nameof(Description)); set => Set(nameof(Description), value); }
        public decimal HelpContextId { get => Get<decimal>(nameof(HelpContextId)); set => Set(nameof(HelpContextId), value); }
        public string ProcedureId { get => Get<string>(nameof(ProcedureId)); set => Set(nameof(ProcedureId), value); }
        public string PropertyPage { get => Get<string>(nameof(PropertyPage)); set => Set(nameof(PropertyPage), value); }
        public string PropertyCategory { get => Get<string>(nameof(PropertyCategory)); set => Set(nameof(PropertyCategory), value); }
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
        public IReadOnlyList<string> PropertyPages => Get<IReadOnlyList<string>>(nameof(PropertyPages));
        public IReadOnlyList<string> PropertyCategories => Get<IReadOnlyList<string>>(nameof(PropertyCategories));
        public bool CanEditPropertyData => Get<bool>(nameof(CanEditPropertyData));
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
