using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Measured on vb6.exe SP6, native and p-code: oracle/in-box-controls-the-listview.md (#1085).
public class ListViewRuntimeTests
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 4500
           ClientWidth = 6000
           Begin MSComctlLib.ListView ListView1
              Height = 3000
              Width = 5000
              BorderStyle = 1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static async Task<string[]> Run(string code)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var printed = await ContainerRuntimeHarness.Run(ctx, env, "On Error Resume Next\n" + code + "\n");
        return printed.Select(v => Convert.ToString(v.Value, CultureInfo.InvariantCulture) ?? "").ToArray();
    }

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    [AvaloniaFact]
    public void Text_only_designed_ListView_can_be_saved_and_run_again()
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), Form, new NullSink())!;
        var output = new FormSerializer().Serialize(form, "Form1.frm");
        ContainerRuntimeHarness.Spawn(output.frmText).canvas.Children.Should().ContainSingle();
    }

    // #7644: a decimal comma was measured in a Label's Font only, so a ListView's still refuses in every locale (#7768).
    [AvaloniaTheory]
    [InlineData("en-GB")]
    [InlineData("de-DE")]
    public void A_saved_Font_size_with_a_comma_refuses(string culture)
    {
        using var locale = VbLocale.Use(new CultureInfo(culture, false));
        Action load = () => ContainerRuntimeHarness.Spawn(Form.Replace("BorderStyle = 1",
            "BorderStyle = 1\nBeginProperty Font\nName = \"Arial\"\nSize = 9,75\nEndProperty"));

        load.Should().Throw<NotImplementedException>().WithMessage("*ListView partial file Font*#1085*");
    }

    [AvaloniaFact]
    public void Unresolved_saved_ImageList_binding_refuses()
    {
        Action load = () => ContainerRuntimeHarness.Spawn(Form.Replace("Height = 3000", "Height = 3000\nIcons = \"ImageList1\""));
        load.Should().Throw<NotImplementedException>().WithMessage("*ListView saved ImageList reference*#1085*");
    }

    [AvaloniaFact]
    public async Task Items_have_Long_counts_indexes_and_Text_defaults()
    {
        (await Run("""
            Debug.Print ListView1.ListItems.Count, TypeName(ListView1.ListItems.Count)
            Dim a
            Set a = ListView1.ListItems.Add(, "a", "Alpha")
            Debug.Print a.Text, a.Key, a.Index, TypeName(a.Index), TypeName(a), TypeName(ListView1.ListItems)
            Dim s As String
            s = a
            Debug.Print s, a.Tag, IsEmpty(a.Icon), IsEmpty(a.SmallIcon)
            a.Text = 42
            Debug.Print a.Text, TypeName(a.Text)
            """)).Should().Equal("0", "Long", "Alpha", "a", "1", "Long", "IListItem", "IListItems",
                "Alpha", "", "True", "True", "42", "String");
    }

    [AvaloniaFact]
    public async Task Selection_keeps_the_measured_pointer_and_MultiSelect_traps()
    {
        (await Run("""
            Dim a, b
            Set a = ListView1.ListItems.Add(, , "a")
            Set b = ListView1.ListItems.Add(, , "b")
            Debug.Print a.Selected, b.Selected, ListView1.SelectedItem.Index
            b.Selected = True
            Debug.Print a.Selected, b.Selected
            b.Selected = False
            Debug.Print b.Selected, ListView1.SelectedItem.Index
            Set ListView1.SelectedItem = a
            Set ListView1.SelectedItem = Nothing
            Debug.Print a.Selected, ListView1.SelectedItem Is Nothing
            ListView1.MultiSelect = True
            b.Selected = True
            ListView1.MultiSelect = False
            Debug.Print a.Selected, b.Selected
            """)).Should().Equal("True", "False", "1", "False", "True", "False", "2", "True", "True", "True", "True");
    }

    // #4414, oracle PR #4413: Removing the SelectedItem, native and p-code (R1–R10).
    [AvaloniaTheory]
    [InlineData(1, "ListView1.ListItems(3).Selected = True", "ListView1.ListItems.Remove 3", "k4", "3", "False", "")]
    [InlineData(2, "Set ListView1.SelectedItem = ListView1.ListItems(3)", "ListView1.ListItems.Remove \"k3\"", "k4", "3", "False", "")]
    [InlineData(3, "ListView1.ListItems(5).Selected = True", "ListView1.ListItems.Remove 5", "k4", "4", "False", "")]
    [InlineData(4, "ListView1.ListItems(3).Selected = True\nListView1.ListItems(3).Selected = False", "ListView1.ListItems.Remove 3", "k4", "3", "False", "")]
    [InlineData(5, "ListView1.MultiSelect = True\nListView1.ListItems(1).Selected = True\nListView1.ListItems(3).Selected = True", "ListView1.ListItems.Remove 3", "k4", "3", "False", "k1")]
    [InlineData(6, "ListView1.ListItems(4).Selected = True", "ListView1.ListItems.Remove 2", "k4", "3", "True", "k4")]
    [InlineData(7, "ListView1.ListItems(3).Selected = True", "ListView1.ListItems.Clear", null, null, null, "")]
    [InlineData(8, "ListView1.ListItems(1).Selected = True", "ListView1.ListItems.Remove 1", "k2", "1", "False", "")]
    [InlineData(9, "ListView1.ListItems.Remove 5\nListView1.ListItems.Remove 4\nListView1.ListItems.Remove 3\nListView1.ListItems.Remove 2\nListView1.ListItems(1).Selected = True", "ListView1.ListItems.Remove 1", null, null, null, "")]
    [InlineData(10, "ListView1.ListItems(3).Selected = True", "ListView1.ListItems.Remove 3\nCall ListView1.ListItems.Add(, \"k9\")", "k4", "3", "False", "")]
    public async Task Removing_items_preserves_the_measured_SelectedItem(int row, string before, string remove,
        string? key, string? index, string? selected, string selectedKeys)
    {
        var output = await Run("""
            ListView1.View = 3
            Call ListView1.ListItems.Add(, "k1")
            Call ListView1.ListItems.Add(, "k2")
            Call ListView1.ListItems.Add(, "k3")
            Call ListView1.ListItems.Add(, "k4")
            Call ListView1.ListItems.Add(, "k5")
            """ + "\n" + before + "\n" + remove + "\n" + """
            If ListView1.SelectedItem Is Nothing Then
                Debug.Print "Nothing"
            Else
                Debug.Print ListView1.SelectedItem.Key, ListView1.SelectedItem.Index, ListView1.SelectedItem.Selected
            End If
            Dim i As Long, keys As String
            keys = ""
            For i = 1 To ListView1.ListItems.Count
                If ListView1.ListItems(i).Selected Then keys = keys & ListView1.ListItems(i).Key
            Next
            Debug.Print keys
            """);
        string[] expected = key == null ? ["Nothing", selectedKeys] : [key, index!, selected!, selectedKeys];
        output.Should().Equal(expected, $"measured row R{row}");
    }

    [AvaloniaFact]
    public async Task Checkbox_toggles_preserve_each_items_state()
    {
        (await Run("""
            Dim a, b
            Set a = ListView1.ListItems.Add
            Debug.Print a.Checked
            ListView1.Checkboxes = True
            Set b = ListView1.ListItems.Add
            Debug.Print a.Checked, b.Checked
            a.Checked = False
            ListView1.Checkboxes = False
            ListView1.Checkboxes = True
            Debug.Print a.Checked, b.Checked
            """)).Should().Equal("True", "True", "False", "False", "False");
    }

    [AvaloniaFact]
    public async Task Lookup_rounds_and_removal_invalidates_held_items()
    {
        (await Run("""
            Dim a, b, c
            Set a = ListView1.ListItems.Add(, "a", "a")
            Set b = ListView1.ListItems.Add(, "b", "b")
            Set c = ListView1.ListItems.Add(, "c", "c")
            Debug.Print ListView1.ListItems(1.5).Text, ListView1.ListItems(2.5).Text, ListView1.ListItems("b").Text
            ListView1.ListItems.Remove 1
            Debug.Print c.Index
            Err.Clear
            Debug.Print a.Text
            Debug.Print Err.Number, Err.Description
            ListView1.ListItems.Clear
            Debug.Print ListView1.ListItems.Count
            """)).Should().Equal("b", "b", "b", "2", "35605", "This item's control has been deleted", "0");
    }

    [AvaloniaFact]
    public async Task Named_arguments_insertion_key_changes_and_item_methods_work()
    {
        (await Run("""
            Dim a, b
            Set a = ListView1.ListItems.Add(Key:="a", Text:="Alpha")
            Set b = ListView1.ListItems.Add(Index:=1, Text:="Front")
            Debug.Print a.Index, b.Index, a.EnsureVisible
            a.Key = "new"
            a.Tag = "tag"
            a.Left = 5
            Debug.Print Err.Number, ListView1.ListItems.Item("new").Text, a.Tag
            ListView1.ListItems.Count = 5
            Debug.Print Err.Number
            """)).Should().Equal("2", "1", "True", "0", "Alpha", "tag", "383");
    }

    [AvaloniaTheory]
    [InlineData("Debug.Print ListView1.hWnd", "hWnd")]
    [InlineData("Dim a\nSet a = ListView1.ListItems.Add\nDebug.Print a.CreateDragImage", "CreateDragImage")]
    public async Task Pending_members_refuse_explicitly(string code, string member)
    {
        Func<Task> action = async () => await Run(code);
        await action.Should().ThrowAsync<NotImplementedException>().WithMessage("*" + member + "*#1085*");
    }

    [AvaloniaFact]
    public async Task A_Tag_with_its_own_list_raises_the_measured_text()
    {
        // Measured in #8913, for every item with a Tag.
        (await Run("""
            Dim a
            Set a = ListView1.ListItems.Add(, "a", "Alpha")
            Set a.Tag = ListView1
            Debug.Print Err.Number, Err.Description
            """)).Should().Equal("35700", "Circular object referencing is not allowed");
    }

    // #8913: the oracle's "Which values a ListView takes". Each row runs on a fresh item with the key "k", a second column's text "s1" and Tag "t".
    [AvaloniaTheory]
    [InlineData("a.SubItems(1) = 12.5", "a.SubItems(1)", "0", "12.5")]
    [InlineData("a.SubItems(1) = 100000", "a.SubItems(1)", "0", "100000")]
    [InlineData("a.SubItems(1) = 1.5!", "a.SubItems(1)", "0", "1.5")]
    [InlineData("a.SubItems(1) = CCur(1.25)", "a.SubItems(1)", "0", "1.25")]
    [InlineData("a.SubItems(1) = True", "a.SubItems(1)", "0", "True")]
    [InlineData("a.SubItems(1) = #12/24/2026#", "a.SubItems(1)", "0", "24/12/2026")]
    [InlineData("a.SubItems(1) = Empty", "a.SubItems(1)", "0", "")]
    [InlineData("a.SubItems(1) = Null", "a.SubItems(1)", "94", "s1")]
    [InlineData("a.SubItems(1) = Nothing", "a.SubItems(1)", "91", "s1")]
    [InlineData("a.SubItems(1) = CVErr(5)", "a.SubItems(1)", "13", "s1")]
    [InlineData("a.SubItems(1.5) = 7", "a.SubItems(2)", "0", "7")]
    [InlineData("a.SubItems(100000) = 7", "a.SubItems(1)", "6", "s1")]
    [InlineData("a.Text = 42#", "a.Text", "0", "42")]
    [InlineData("a.ToolTipText = 7", "a.ToolTipText", "0", "7")]
    [InlineData("a.Key = 7", "a.Key", "35603", "k")]
    [InlineData("a.Key = 1E+20", "a.Key", "0", "1E+20")]
    [InlineData("a.Key = True", "a.Key", "0", "True")]
    [InlineData("a.Tag = 7", "TypeName(a.Tag) & a.Tag", "0", "Integer7")]
    [InlineData("a.Tag = #12/24/2026#", "TypeName(a.Tag)", "0", "Date")]
    [InlineData("a.Tag = Null", "TypeName(a.Tag)", "0", "Null")]
    [InlineData("a.Tag = Empty", "TypeName(a.Tag) & a.Tag", "0", "String")]
    [InlineData("a.Checked = 1", "a.Checked", "0", "True")]
    [InlineData("a.Checked = \"True\"", "a.Checked", "0", "True")]
    [InlineData("a.Checked = \"text\"", "a.Checked", "13", "False")]
    [InlineData("a.Bold = 0.1", "a.Bold", "0", "True")]
    [InlineData("a.ForeColor = vbBlue", "a.ForeColor", "0", "16711680")]
    [InlineData("a.ForeColor = True", "a.ForeColor", "380", "-2147483630")]
    [InlineData("ListView1.BackColor = vbRed", "ListView1.BackColor", "0", "255")]
    [InlineData("ListView1.BackColor = -3", "ListView1.BackColor", "380", "-2147483633")]
    [InlineData("ListView1.TabStop = 0", "ListView1.TabStop", "0", "False")]
    [InlineData("ListView1.ColumnHeaders(2).Key = \"c\"", "ListView1.ColumnHeaders(\"c\").Index", "0", "2")]
    [InlineData("ListView1.ColumnHeaders(2).Key = \"5\"", "ListView1.ColumnHeaders(2).Key", "35603", "")]
    [InlineData("ListView1.ColumnHeaders(2).Tag = 5&", "TypeName(ListView1.ColumnHeaders(2).Tag)", "0", "Long")]
    [InlineData("ListView1.ColumnHeaders(2).Width = 491505", "ListView1.ColumnHeaders(2).Width", "380", "1440")]
    [InlineData("a.ListSubItems(1).Key = \"c\"", "a.ListSubItems(\"c\").Text", "0", "s1")]
    [InlineData("a.ListSubItems(1).Tag = 12.5", "a.ListSubItems(1).Tag", "0", "12.5")]
    [InlineData("a.ListSubItems(1).ToolTipText = 7", "a.ListSubItems(1).ToolTipText", "0", "7")]
    [InlineData("a.ListSubItems(1).ForeColor = vbBlue", "a.ListSubItems(1).ForeColor", "0", "16711680")]
    [InlineData("a.Text = \"a\" & Chr(0) & \"b\"", "a.Text", "0", "a")]
    [InlineData("a.Key = \"a\" & Chr(0) & \"b\"", "Len(a.Key)", "0", "3")]
    [InlineData("ListView1.GridLines = 5", "ListView1.GridLines", "0", "True")]
    [InlineData("ListView1.View = 1.5", "ListView1.View", "0", "2")]
    [InlineData("ListView1.View = \"2.5\"", "ListView1.View", "0", "2")]
    [InlineData("ListView1.View = 100000", "ListView1.View", "380", "3")]
    [InlineData("ListView1.SortKey = 100000", "ListView1.SortKey", "6", "0")]
    [InlineData("ListView1.ColumnHeaders(2).Text = 5", "ListView1.ColumnHeaders(2).Text", "0", "5")]
    public async Task A_property_takes_what_a_variable_of_its_type_takes(string statement, string read, string error, string value)
    {
        using var locale = VbLocale.Use(new CultureInfo("en-GB", false));
        (await Run($"""
            Dim a, i
            ListView1.View = 3
            ListView1.Checkboxes = True
            For i = 1 To 3: ListView1.ColumnHeaders.Add , , "h" & i: Next
            Set a = ListView1.ListItems.Add(, "k", "Alpha")
            a.SubItems(1) = "s1"
            a.Tag = "t"
            Err.Clear
            {statement}
            Debug.Print Err.Number
            Debug.Print {read}
            """)).Should().Equal(error, value);
    }

    [AvaloniaTheory]
    [InlineData("Set b = ListView1.ListItems.Add(, , 12.5)", "0", "12.5")]
    [InlineData("Set b = ListView1.ListItems.Add(, , True)", "0", "-1")]
    [InlineData("Set b = ListView1.ListItems.Add(, , False)", "0", "0")]
    [InlineData("Set b = ListView1.ListItems.Add(, , Null)", "13", "Alpha")]
    [InlineData("Set b = ListView1.ColumnHeaders.Add(, , Null)", "0", "")]
    [InlineData("Set b = ListView1.ColumnHeaders.Add(, , True)", "0", "-1")]
    [InlineData("Set b = a.ListSubItems.Add(, , True)", "0", "-1")]
    [InlineData("Set b = ListView1.ListItems.Add(, 7, \"x\")", "35603", "Alpha")]
    [InlineData("Set b = ListView1.ListItems.Add(, #12/24/2026#, \"x\")", "35603", "Alpha")]
    [InlineData("Set b = ListView1.ListItems.Add(, 1E+20, \"x\")", "0", "x")]
    [InlineData("Set b = ListView1.ListItems.Add(\"1\", , \"x\")", "0", "x")]
    [InlineData("Set b = ListView1.ListItems.Add(\"text\", , \"x\")", "13", "Alpha")]
    [InlineData("Set b = ListView1.ListItems.Add(Null, , \"x\")", "13", "Alpha")]
    [InlineData("Set b = ListView1.ListItems.Add(5, , \"x\")", "35600", "Alpha")]
    [InlineData("Set b = ListView1.ListItems(CDate(1))", "0", "Alpha")]
    [InlineData("Set b = ListView1.ListItems(\"1\")", "35601", "Alpha")]
    [InlineData("Set b = ListView1.ListItems(Null)", "35603", "Alpha")]
    [InlineData("Set b = ListView1.ListItems(Empty)", "35601", "Alpha")]
    [InlineData("Set b = ListView1.ListItems(True)", "35600", "Alpha")]
    public async Task An_argument_goes_to_the_control_as_it_is(string statement, string error, string text) =>
        (await Run($"""
            Dim a, b
            Set a = ListView1.ListItems.Add(, "k", "Alpha")
            Set b = a
            Err.Clear
            {statement}
            Debug.Print Err.Number
            Debug.Print b.Text
            """)).Should().Equal(error, text);

    [AvaloniaTheory]
    [InlineData("5", "35603")]
    [InlineData(" 5", "35603")]
    [InlineData("1.5", "35603")]
    [InlineData("-5", "35603")]
    [InlineData("&H5", "35603")]
    [InlineData("1e3", "35603")]
    [InlineData("007", "35603")]
    [InlineData("5a", "0")]
    [InlineData("12/1", "0")]
    [InlineData("True", "0")]
    [InlineData(" ", "0")]
    [InlineData("K", "0")]
    [InlineData("k", "35602")]
    public async Task A_key_is_no_number_and_capitals_differ(string key, string error)
    {
        using var locale = VbLocale.Use(new CultureInfo("en-GB", false));
        (await Run($"""
            ListView1.ListItems.Add , "k", "Alpha"
            Err.Clear
            ListView1.ListItems.Add , "{key}", "x"
            Debug.Print Err.Number
            """)).Should().Equal(error);
    }

    [AvaloniaTheory]
    [InlineData("a.ListSubItems.Add , , , , 7", "a.ListSubItems(2).ToolTipText", "7")]
    [InlineData("ListView1.FindItem \"Alpha\", 1E+20", "Err.Number", "13")]
    [InlineData("ListView1.FindItem \"Alpha\", 3", "Err.Number", "380")]
    public async Task An_optional_argument_is_converted_by_the_control(string statement, string read, string value) =>
        (await Run($"""
            Dim a
            ListView1.ColumnHeaders.Add
            ListView1.ColumnHeaders.Add
            Set a = ListView1.ListItems.Add(, "k", "Alpha")
            a.SubItems(1) = "s1"
            Err.Clear
            {statement}
            Debug.Print {read}
            """)).Should().Equal(value);

    [AvaloniaFact]
    public async Task An_item_without_a_colour_of_its_own_follows_its_list() =>
        (await Run("""
            Dim a, b
            ListView1.ColumnHeaders.Add
            ListView1.ColumnHeaders.Add
            Set a = ListView1.ListItems.Add
            a.SubItems(1) = "s"
            Set b = ListView1.ListItems.Add
            b.ForeColor = vbGreen
            b.SubItems(1) = "s"
            ListView1.ForeColor = vbRed
            Debug.Print a.ForeColor, a.ListSubItems(1).ForeColor, b.ForeColor, b.ListSubItems(1).ForeColor
            """)).Should().Equal("255", "255", "65280", "255");

    [AvaloniaFact]
    public async Task A_key_is_found_only_as_it_was_written() =>
        (await Run("""
            ListView1.ListItems.Add , "abc", "one"
            Err.Clear
            Debug.Print ListView1.ListItems("ABC").Text
            Debug.Print Err.Number
            """)).Should().Equal("35601");

    [AvaloniaTheory]
    [InlineData("Call ListView1.ListItems.Add(, \"a\")", "35602")]
    [InlineData("Call ListView1.ListItems.Add(, \"5\")", "35603")]
    [InlineData("Call ListView1.ListItems.Add(0)", "35600")]
    [InlineData("Call ListView1.ListItems.Add(99)", "35600")]
    [InlineData("Call ListView1.ListItems.Add(, , , 1)", "35613")]
    [InlineData("Call ListView1.ListItems.Add(, , , , 1)", "35613")]
    [InlineData("Debug.Print ListView1.ListItems(\"missing\").Text", "35601")]
    [InlineData("Debug.Print ListView1.ListItems(\"\").Text", "35603")]
    [InlineData("ListView1.ListItems.Remove 99", "35600")]
    [InlineData("ListView1.ListItems.Remove \"missing\"", "35601")]
    [InlineData("a.Index = 2", "383")]
    [InlineData("a.Width = 2", "383")]
    [InlineData("Set a.Tag = ListView1", "35700")]
    [InlineData("Set ListView1.ListItems = Nothing", "438")]
    public async Task Measured_errors_leave_the_collection_intact(string statement, string error)
    {
        // Measured on 2026-12-25 for these five; the others' texts aren't.
        var text = error switch
        {
            "35600" => "Index out of bounds",
            "35601" => "Element not found",
            "35602" => "Key is not unique in collection",
            "35603" => "Invalid key",
            "35613" => "ImageList must be initialized before it can be used",
            _ => null,
        };
        var description = text is not null ? "\nDebug.Print Err.Description" : "";
        string[] expected = text is not null ? [error, "1", "Alpha", text] : [error, "1", "Alpha"];
        (await Run("Dim a\nSet a = ListView1.ListItems.Add(, \"a\", \"Alpha\")\nErr.Clear\n"
            + statement + "\nDebug.Print Err.Number, ListView1.ListItems.Count, a.Text" + description))
            .Should().Equal(expected);
    }
}
