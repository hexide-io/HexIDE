using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The Tag of the common controls' items, but for an ImageCombo's, which no form here can show and which has its own tests (#8913), measured on VB6 SP6 on 2026-12-25, native and p-code alike: "The Tag of a node, a button,
/// a panel and the like" in which-values-the-common-controls-take.md.
/// </summary>
public class InBoxTagTests
{
    private const string Form = """
        VERSION 5.00
        Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
        Begin VB.Form Form1
           ClientHeight = 6000
           ClientWidth = 9000
           Begin VB.TextBox Text1
              Height = 285
              Width = 1500
              Text = "boxed"
           End
           Begin MSComctlLib.TreeView Tv
              Height = 1200
              Width = 2000
           End
           Begin MSComctlLib.Toolbar Tb
              Height = 1200
              Width = 2000
           End
           Begin MSComctlLib.StatusBar Sb
              Height = 375
              Width = 2000
           End
           Begin MSComctlLib.TabStrip Ts
              Height = 1200
              Width = 2000
           End
           Begin MSComctlLib.ListView Lv
              Height = 1200
              Width = 2000
              View = 3
           End
           Begin MSComctlLib.ImageList Il
           End
           Begin MSComctlLib.ListView La
              Height = 1200
              Index = 0
              Width = 2000
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string Module = """
        Public Kept As ListItem

        Public Function Counted() As Counted
            Set Counted = New Counted
        End Function
        Private Function It(ByVal what As String, ByVal F As Form1) As Object
            Select Case what
                Case "Node": Set It = F.Tv.Nodes.Add(, , , "n")
                Case "Button": Set It = F.Tb.Buttons.Add(, , "b")
                Case "Panel": Set It = F.Sb.Panels.Add(, , "p")
                Case "Tab": Set It = F.Ts.Tabs.Add(, , "t")
                Case "ListItem": Set It = F.Lv.ListItems.Add(, , "i")
                Case "ColumnHeader": Set It = F.Lv.ColumnHeaders.Add(, , "h")
                Case "ListImage": Set It = F.Il.ListImages.Add(, , F.Icon)
                Case "ListSubItem"
                    F.Lv.ListItems.Clear: F.Lv.ColumnHeaders.Add: F.Lv.ColumnHeaders.Add
                    Set It = F.Lv.ListItems.Add(, , "i").ListSubItems.Add(, , "s")
            End Select
        End Function
        Private Function With_(ByVal h As Object) As Object
            Set h.Tag = New Counted
            Set With_ = h
        End Function
        Private Function Given(ByVal what As String, ByVal F As Form1) As Object
            Set Given = With_(It(what, F))
            Group(what, F).Remove Group(what, F).Count
        End Function
        Private Sub ByVal_(ByVal h As Object, ByVal what As String, ByVal F As Form1)
            Set h.Tag = New Counted
            Group(what, F).Remove Group(what, F).Count
            Debug.Print "ByVal " & h.Tag.Five
        End Sub
        Private Sub ByRef_(h As Object, ByVal what As String, ByVal F As Form1)
            Set h.Tag = New Counted
            Group(what, F).Remove Group(what, F).Count
            Debug.Print "ByRef " & h.Tag.Five
        End Sub
        Private Sub Leave(ByVal what As String, ByVal F As Form1)
            Dim h As Object
            Set h = It(what, F): Set h.Tag = New Counted
            Group(what, F).Remove Group(what, F).Count
            Debug.Print "the last line"
        End Sub
        Private Function Group(ByVal what As String, ByVal F As Form1) As Object
            Select Case what
                Case "Node": Set Group = F.Tv.Nodes
                Case "Button": Set Group = F.Tb.Buttons
                Case "Panel": Set Group = F.Sb.Panels
                Case "Tab": Set Group = F.Ts.Tabs
                Case "ListItem": Set Group = F.Lv.ListItems
                Case "ColumnHeader": Set Group = F.Lv.ColumnHeaders
                Case "ListSubItem": Set Group = F.Lv.ListItems(1).ListSubItems
                Case "ListImage": Set Group = F.Il.ListImages
            End Select
        End Function

        """;

    private const string Counted = """
        Public Function Five() As Integer
            Five = 5
        End Function
        Private Sub Class_Terminate()
            Debug.Print "ends"
        End Sub
        """;

    public static TheoryData<string> Items =>
        ["Node", "Button", "Panel", "Tab", "ListItem", "ColumnHeader", "ListSubItem", "ListImage"];

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static async Task<List<string>> Run(string main)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        project.AddForm(new FormDeserializer().Deserialize(project, Form.ReplaceLineEndings("\r\n"), new NullSink())!);
        foreach (var (name, kind, code) in new[]
                 {
                     ("Module1", ModuleKind.StandardModule, Module + "Sub Main()\nDim x As Object, F As Form1\nLoad Form1\nSet F = Form1\n" + main + "\nEnd Sub\n"),
                     ("Counted", ModuleKind.ClassModule, Counted),
                     ("Worded", ModuleKind.ClassModule, "Public Property Get Value() As String\nAttribute Value.VB_UserMemId = 0\nValue = \"worth\"\nEnd Property\n"),
                 })
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        var printed = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => printed.Add("fault: " + e.Message);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        try
        {
            await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out _,
                debugController: null, commandLine: null, waitForForms: false);
            return printed.Select(line => line.Trim()).ToList();
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_object_ends_with_a_new_Tag(string item) =>
        (await Run($"""
            Set x = It("{item}", F)
            Set x.Tag = New Counted
            Debug.Print TypeName(x.Tag)
            x.Tag = 5
            Debug.Print "then " & x.Tag
            Set x.Tag = New Counted
            Set x.Tag = Nothing
            Debug.Print "then " & (x.Tag Is Nothing)
            """)).Should().Equal("Counted", "ends", "then 5", "ends", "then True");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_object_ends_as_its_item_is_removed(string item) =>
        (await Run($"""
            Set It("{item}", F).Tag = New Counted
            Group("{item}", F).Remove Group("{item}", F).Count
            Debug.Print "removed"
            """)).Should().Equal("ends", "removed");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_object_ends_as_the_collection_is_cleared(string item) =>
        (await Run($"""
            Set It("{item}", F).Tag = New Counted
            Group("{item}", F).Clear
            Debug.Print "cleared"
            """)).Should().Equal("ends", "cleared");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_object_ends_as_the_form_unloads(string item) =>
        (await Run($"""
            Set It("{item}", F).Tag = New Counted
            Set F = Nothing
            Unload Form1
            Debug.Print "unloaded"
            """)).Should().Equal("ends", "unloaded");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task Another_reference_keeps_the_object(string item) =>
        (await Run($"""
            Dim kept As Object
            Set kept = New Counted
            Set x = It("{item}", F)
            Set x.Tag = kept
            x.Tag = "t"
            Debug.Print "still there"
            Set kept = Nothing
            Debug.Print "gone"
            """)).Should().Equal("still there", "ends", "gone");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task Let_takes_the_value_and_Set_the_object(string item) =>
        (await Run($"""
            On Error Resume Next
            Set x = It("{item}", F)
            Debug.Print TypeName(x.Tag) & "[" & x.Tag & "]"
            x.Tag = 5&: Debug.Print TypeName(x.Tag)
            x.Tag = Null: Debug.Print TypeName(x.Tag)
            x.Tag = Empty: Debug.Print TypeName(x.Tag)
            x.Tag = F.Text1: Debug.Print TypeName(x.Tag) & " " & x.Tag
            Set x.Tag = F.Text1: Debug.Print TypeName(x.Tag) & " " & (x.Tag Is F.Text1)
            Set x.Tag = F: Debug.Print TypeName(x.Tag) & " " & (x.Tag Is F)
            Set x.Tag = 5: Debug.Print Err.Number: Err.Clear
            Set x.Tag = x: Debug.Print Err.Number: Err.Clear
            Set x.Tag = Group("{item}", F): Debug.Print Err.Number & " " & (x.Tag Is F)
            """)).Should().Equal("String[]", "Long", "Null", "String", "String boxed", "TextBox True", "Form1 True", "424", "35700", "35700 True");

    [AvaloniaTheory]
    [InlineData("Set F.Tv.Nodes.Add(, , , \"n\").Tag = F.Tv", "35700")]
    [InlineData("Set F.Tv.Nodes.Add(, , , \"n\").Tag = F.Lv", "0")]
    [InlineData("Set F.Tb.Buttons.Add(, , \"b\").Tag = F.Tb", "35700")]
    [InlineData("Set F.Ts.Tabs(1).Tag = F.Ts", "35700")]
    [InlineData("F.Lv.ColumnHeaders.Add: Set F.Lv.ListItems.Add(, , \"i\").Tag = F.Lv.ColumnHeaders(1)", "35700")]
    [InlineData("Set F.Lv.ListItems.Add(, , \"i\").Tag = F.Lv.ColumnHeaders", "35700")]
    [InlineData("Set F.Lv.ListItems.Add(, , \"i\").Tag = F.Lv", "35700")]
    [InlineData("Set F.Lv.ColumnHeaders.Add(, , \"h\").Tag = F.Lv", "35700")]
    [InlineData("Set F.Lv.ListItems.Add(, , \"i\").Tag = F.Tv.Nodes", "0")]
    [InlineData("Set F.Tb.Buttons.Add(, , \"b\", 5).ButtonMenus.Add(, , \"m\").Tag = F.Text1", "424")]
    [InlineData("Set x = F.Tb.Buttons.Add(, , \"b\", 5).ButtonMenus.Add(, , \"m\"): Set x.Tag = F.Text1", "438")]
    public async Task An_items_own_control_cannot_go_into_its_Tag(string statement, string error) =>
        (await Run($"""
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            """)).Should().Equal(error);

    // The Tag is a Variant, so it's compared as text and calculated in a wider type, with the item in a variable of its class too.
    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task A_number_in_a_Tag_is_a_Variants(string item) =>
        (await Run($"""
            Dim h As MSComctlLib.{item}, n As Integer
            Set h = It("{item}", F): Set x = h: n = 5
            h.Tag = 5
            Debug.Print (h.Tag > "10") & " " & (h.Tag = "") & " " & (h.Tag = "5") & " " & h.Tag * 10000 & " " & (h.Tag + "1") & " " & TypeName(h.Tag)
            h.Tag = n
            Debug.Print (h.Tag > "10") & " " & (h.Tag = "") & " " & h.Tag * 10000 & " " & (h.Tag + 32767)
            Debug.Print (x.Tag > "10") & " " & (x.Tag = "") & " " & x.Tag * 10000
            h.Tag = "5"
            Debug.Print (h.Tag > 10) & " " & (h.Tag + 1) & " " & h.Tag + "1"
            Set h.Tag = New Counted
            Debug.Print h.Tag.Five * 7000
            Set h.Tag = Nothing
            """)).Should().Equal("True False True 50000 6 Integer", "True False 50000 32772", "True False 50000", "False 6 51", "35000", "ends");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_array_in_a_Tag_is_a_copy_and_holds_its_objects(string item) =>
        (await Run($"""
            Dim h As MSComctlLib.{item}, l(1) As Long, v As Variant
            Set h = It("{item}", F)
            l(0) = 1: h.Tag = l: l(0) = 99
            v = h.Tag: Debug.Print v(0): v(0) = 55
            v = h.Tag: Debug.Print v(0)
            h.Tag = Array(New Counted)
            v = h.Tag: Debug.Print "read": v = Empty
            Debug.Print "let go"
            h.Tag = 1
            Debug.Print "changed"
            """)).Should().Equal("1", "1", "read", "let go", "ends", "changed");

    // An item that's gone keeps its Tag for as long as the program holds the item.
    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task A_removed_item_keeps_its_Tag_while_its_held(string item) =>
        (await Run($"""
            Dim h As MSComctlLib.{item}
            Set h = It("{item}", F): h.Tag = 7
            Group("{item}", F).Clear
            Debug.Print h.Tag
            Set h = It("{item}", F): Set h.Tag = New Counted
            Group("{item}", F).Remove Group("{item}", F).Count
            Debug.Print "removed " & h.Tag.Five
            Set h = Nothing
            Debug.Print "let go"
            Set h = It("{item}", F): Set h.Tag = New Counted
            Set F = Nothing: Unload Form1
            Debug.Print "unloaded " & h.Tag.Five
            Set h = Nothing
            Debug.Print "let go"
            """)).Should().Equal("7", "removed 5", "ends", "let go", "unloaded 5", "ends", "let go");

    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task A_removed_items_Tag_can_be_changed_but_for_a_ColumnHeaders(string item) =>
        (await Run($"""
            On Error Resume Next
            Set x = It("{item}", F): x.Tag = 5
            Group("{item}", F).Remove Group("{item}", F).Count
            x.Tag = 6: Debug.Print Err.Number & " " & x.Tag: Err.Clear
            Set x.Tag = New Counted: Debug.Print Err.Number
            Set x = Nothing
            Debug.Print "let go"
            """)).Should().Equal(item == "ColumnHeader" ? ["35605 5", "ends", "35605", "let go"] : ["0 6", "0", "ends", "let go"]);

    // The item goes through everything that can hold it, and is removed on the way. The object in its Tag ends with the last of them, not before.
    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_item_handed_around_while_its_removed_keeps_its_Tag(string item) =>
        (await Run($"""
            Dim h As MSComctlLib.{item}, a(1) As MSComctlLib.{item}, v As Variant, c As Collection
            Set h = Given("{item}", F): Debug.Print "result " & h.Tag.Five: Set h = Nothing: Debug.Print "-"
            Debug.Print "straight " & Given("{item}", F).Tag.Five
            Debug.Print "-"
            ByVal_ It("{item}", F), "{item}", F: Debug.Print "-"
            Set h = It("{item}", F): ByVal_ h, "{item}", F: Debug.Print "after it " & h.Tag.Five: Set h = Nothing: Debug.Print "-"
            Set x = It("{item}", F): ByRef_ x, "{item}", F: Debug.Print "after it " & x.Tag.Five: Set x = Nothing: Debug.Print "-"
            Set c = New Collection: c.Add With_(It("{item}", F)), "k": Group("{item}", F).Remove Group("{item}", F).Count
            Debug.Print "collection " & c("k").Tag.Five: c.Remove "k": Debug.Print "-"
            Set a(1) = With_(It("{item}", F)): Group("{item}", F).Remove Group("{item}", F).Count
            Debug.Print "array " & a(1).Tag.Five: Erase a: Debug.Print "-"
            Set v = With_(It("{item}", F)): Group("{item}", F).Remove Group("{item}", F).Count
            v = Array(v, 1): Debug.Print "Variant " & v(0).Tag.Five: v = Empty: Debug.Print "-"
            """)).Should().Equal("result 5", "ends", "-", "straight 5", "ends", "-", "ByVal 5", "ends", "-", "ByVal 5", "after it 5", "ends", "-",
            "ByRef 5", "after it 5", "ends", "-", "collection 5", "ends", "-", "array 5", "ends", "-", "Variant 5", "ends", "-");

    // What modules hold at the program's end goes in reverse order of its making, wherever it's declared.
    [AvaloniaFact]
    public async Task An_object_in_the_Tag_of_an_item_that_a_module_holds_ends_with_the_program() =>
        (await Run("""
            Set Kept = It("ListItem", F): Set Kept.Tag = New Counted
            F.Lv.ListItems.Clear
            Set F = Nothing: Unload Form1
            Debug.Print "Main ends"
            """)).Should().Equal("Main ends", "ends");

    // The last to hold the item is a variable of the Sub.
    [AvaloniaTheory]
    [MemberData(nameof(Items))]
    public async Task An_object_ends_with_the_Sub_that_held_its_removed_item(string item) =>
        (await Run($"""
            Leave "{item}", F
            Debug.Print "after the Sub"
            """)).Should().Equal("the last line", "ends", "after the Sub");

    [AvaloniaFact]
    public async Task Each_statement_of_a_single_line_If_ends_what_it_let_go() =>
        (await Run("""
            Set x = It("Node", F): Set x.Tag = New Counted
            If Not x Is Nothing Then x.Tag = 5: Debug.Print "the same line"
            Set x.Tag = New Counted
            If Not x Is Nothing Then Set x.Tag = Nothing: Debug.Print "the same line"
            Debug.Print "the next"
            """)).Should().Equal("ends", "the same line", "ends", "the same line", "the next");

    [AvaloniaFact]
    public async Task With_holds_an_item_that_is_removed_inside_it() =>
        (await Run("""
            Set It("Node", F).Tag = New Counted
            With F.Tv.Nodes(1)
                F.Tv.Nodes.Remove 1
                Debug.Print "removed " & .Tag.Five
            End With
            Debug.Print "after End With"
            """)).Should().Equal("removed 5", "ends", "after End With");

    [AvaloniaFact]
    public async Task An_object_ends_as_an_element_of_a_control_array_is_unloaded() =>
        (await Run("""
            Load F.La(1)
            Set F.La(1).ListItems.Add(, , "i").Tag = New Counted
            Unload F.La(1)
            Debug.Print "unloaded"
            Load F.La(1)
            Set x = F.La(1).ListItems.Add(, , "i"): Set x.Tag = New Counted
            Unload F.La(1)
            Debug.Print "held " & x.Tag.Five
            Set x = Nothing
            Debug.Print "let go"
            """)).Should().Equal("ends", "unloaded", "held 5", "ends", "let go");

    // Written on the panel itself, with no variable between.
    [AvaloniaFact]
    public async Task A_panels_Tag_is_like_the_others() =>
        (await Run("""
            On Error Resume Next
            F.Sb.Panels(1).Tag = Empty: Debug.Print TypeName(F.Sb.Panels(1).Tag) & "[" & F.Sb.Panels(1).Tag & "]"
            F.Sb.Panels(1).Tag = F.Text1: Debug.Print TypeName(F.Sb.Panels(1).Tag) & " " & F.Sb.Panels(1).Tag
            Set F.Sb.Panels(1).Tag = F.Text1: Debug.Print TypeName(F.Sb.Panels(1).Tag)
            Set F.Sb.Panels(1).Tag = F.Sb.Panels: Debug.Print Err.Number & " " & TypeName(F.Sb.Panels(1).Tag): Err.Clear
            F.Sb.Panels(1).Tag = F.Sb: Debug.Print Err.Number: Err.Clear
            F.Sb.Panels(1).Tag = F: Debug.Print Err.Number
            """)).Should().Equal("String[]", "String boxed", "TextBox", "35700 TextBox", "438", "438");

    // Without Set, an object that has no value of its own: a Collection and a form are 450 in an expression.
    [AvaloniaTheory]
    [InlineData("F")]
    [InlineData("New Collection")]
    [InlineData("F.Tv")]
    [InlineData("F.Lv")]
    [InlineData("F.Tb")]
    [InlineData("F.Ts")]
    public async Task An_object_without_a_value_is_438_in_a_Tag_and_leaves_it(string value) =>
        (await Run($"""
            On Error Resume Next
            F.Tv.Nodes.Add , , , "n": F.Tv.Nodes(1).Tag = "t"
            F.Tv.Nodes(1).Tag = {value}
            Debug.Print Err.Number & " " & F.Tv.Nodes(1).Tag
            """)).Should().Equal("438 t");

    // A property that's only read while the program runs refuses a value it couldn't take for that first.
    [AvaloniaTheory]
    [InlineData("F.Tb.ShowTips")]
    [InlineData("F.Ts.ShowTips")]
    [InlineData("F.Ts.HotTracking")]
    public async Task A_read_only_Boolean_looks_at_the_value_first(string property) =>
        (await Run($"""
            On Error Resume Next
            {property} = True: Debug.Print Err.Number: Err.Clear
            {property} = Null: Debug.Print Err.Number: Err.Clear
            {property} = "text": Debug.Print Err.Number: Err.Clear
            {property} = Array(1, 2): Debug.Print Err.Number: Err.Clear
            """)).Should().Equal("383", "94", "13", "13");

    // The same three keys for a Panel, a Tab and a Button.
    [AvaloniaTheory]
    [InlineData("Null", "13", "94 [was]")]
    [InlineData("True", "35603", "0 [True]")]
    [InlineData("\"&H5\"", "35603", "35603 [was]")]
    [InlineData("5", "35603", "35603 [was]")]
    [InlineData("\"1e3\"", "35603", "35603 [was]")]
    [InlineData("Empty", "35603", "0 []")]
    [InlineData("x", "13", "91 [was]")]
    [InlineData("Array(1)", "13", "13 [was]")]
    [InlineData("\" \"", "0", "0 [ ]")]
    public async Task A_key_is_refused_like_VB6_does(string key, string adding, string setting)
    {
        foreach (var group in new[] { "F.Sb.Panels", "F.Ts.Tabs", "F.Tb.Buttons" })
            (await Run($"""
                On Error Resume Next
                {group}.Add , {key}, "a": Debug.Print Err.Number: Err.Clear
                {group}.Clear: {group}.Add , "was", "b": Err.Clear
                {group}(1).Key = {key}: Debug.Print Err.Number & " [" & {group}(1).Key & "]"
                """)).Should().Equal([adding, setting], group);
    }

    // Lengths that lie half-way between two hundredths of a millimetre, and very wide panels. "No rule fits" stood here till 2026-12-26.
    [AvaloniaTheory]
    [InlineData("36", "63")]
    [InlineData("180", "317")]
    [InlineData("324", "572")]
    [InlineData("684", "1206")]
    [InlineData("1260", "2222")]
    public async Task A_length_is_rounded_as_the_control_library_does(string twips, string hundredths) =>
        (await Run($"""
            F.Tv.Indentation = {twips}: F.Lv.ColumnHeaders.Add: F.Lv.ColumnHeaders(1).Width = {twips}
            F.Sb.Panels(1).MinWidth = 1: F.Sb.Panels(1).Width = {twips}
            Debug.Print CLng(F.Tv.Indentation * 2540# / 1440) & " " & CLng(F.Lv.ColumnHeaders(1).Width * 2540# / 1440) & " " & CLng(F.Sb.Panels(1).Width * 2540# / 1440)
            """)).Should().Equal($"{hundredths} {hundredths} {hundredths}");

    [AvaloniaTheory]
    [InlineData("12650790", "380")]
    [InlineData("12808925", "1.280893E+07")]
    [InlineData("25365266", "2.536527E+07")]
    [InlineData("25682332", "380")]
    [InlineData("151748365", "1.517484E+08")]
    [InlineData("153645219", "380")]
    public async Task A_very_wide_panel_is_taken_or_refused_as_VB6_does(string twips, string read) =>
        (await Run($"""
            On Error Resume Next
            F.Sb.Panels(1).Width = {twips}#
            Debug.Print IIf(Err.Number, Err.Number, F.Sb.Panels(1).Width)
            """)).Should().Equal(read);

    // VB6 never comes back from FindItem when an item before the one it looks for has a Tag without a text. Here that item is passed over.
    [AvaloniaTheory]
    [InlineData("Set i.Tag = Nothing", "x", 2)]
    [InlineData("Set i.Tag = New Counted", "x", 2)]
    [InlineData("Set i.Tag = New Worded", "worth", 1)]
    [InlineData("Set i.Tag = New Worded", "x", 2)]
    [InlineData("i.Tag = Null", "x", 2)]
    [InlineData("i.Tag = Array(1)", "x", 2)]
    [InlineData("i.Tag = CVErr(5)", "x", 2)]
    [InlineData("Set i.Tag = F.Text1", "boxed", 1)]
    [InlineData("i.Tag = 5", "5", 1)]
    [InlineData("i.Tag = 1.5", "1.5", 1)]
    [InlineData("i.Tag = True", "-1", 1)]
    [InlineData("i.Tag = True", "True", 0)]
    public async Task FindItem_compares_the_text_of_a_Tag(string put, string text, int found) =>
        (await Run($"""
            Dim i As ListItem
            Set i = F.Lv.ListItems.Add(, , "a"): {put}
            F.Lv.ListItems.Add(, , "b").Tag = "x"
            Set x = F.Lv.FindItem("{text}", 2)
            If x Is Nothing Then Debug.Print 0 Else Debug.Print x.Index
            Set i.Tag = Nothing: Set i = Nothing
            """)).Where(line => line != "ends").Should().Equal(found.ToString());
}
