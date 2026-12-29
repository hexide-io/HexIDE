using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The members VB6 gives every control on a form, asked of every control HexIDE has (#9011). Each answer is VB6's own to this very program, SP6, native and p-code alike
/// (2026-12-26): the-members-every-control-has.md. A control added later has to be asked in VB6 first, and
/// <see cref="Every_control_that_HexIDE_has_is_asked"/> fails until its answers are here.
/// </summary>
public class MembersOfEveryControlTests
{
    private const string Place = "c.Left & \",\" & c.Top & \",\" & c.Width & \",\" & c.Height";

    // What the program does, what it reads after that, and what it prints: the error's number, the value's type and the value. "@" is the control's name, "-" is Empty,
    // and "*" stands for the controls that no other answer names.
    private static readonly (string Do, string Read, string Answers)[] Rows =
    [
        ("", "c.Name", "0 String @: *"),
        ("", "c.Index", "343 -: *"),
        ("c.Name = \"x\"", "c.Name", "382 String @: *"),
        ("c.Index = 1", "0", "382 Integer 0: *"),
        ("c.Tag = \"t\"", "c.Tag", "0 String t: *"),
        ("c.Tag = 5", "c.Tag", "0 String 5: *"),
        ("c.Tag = True", "c.Tag", "0 String -1: *"),
        ("c.Tag = Null", "c.Tag", "13 String -1: *"),
        ("c.Left = 1005", "c.Left", "0 Single 1005: *; 382 -: ImageList CommonDialog Winsock Inet MSComm Timer; 438 -: Line"),
        ("c.Left = 10.5", "c.Left", "0 Single 10: *; 382 -: ImageList CommonDialog Winsock Inet MSComm Timer; 438 -: Line"),
        ("c.Left = Null", "c.Left", "13 Single 10: *; 13 -: ImageList CommonDialog Winsock Inet MSComm Timer; 438 -: Line"),
        ("c.Left = 1E+20", "c.Left", "6 Single 10: *; 382 -: ImageList CommonDialog Winsock Inet MSComm Timer; 438 -: Line"),
        ("c.Top = 1007", "c.Top", "0 Single 1007: *; 382 -: ImageList CommonDialog Winsock Inet MSComm Timer; 438 -: Line"),
        ("c.Width = 1950", "c.Width", "0 Single 1950: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer"),
        ("c.Width = -5", "c.Width", "380 Single 1950: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer"),
        ("c.Height = 930", "c.Height", "0 Single 930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 0 Single 390: Toolbar; 383 Single 315: ComboBox DriveListBox; 0 Single 765: DirListBox; 0 Single 870: FileListBox; 0 Single 840: ListBox"),
        ("c.Height = -5", "c.Height", "380 Single 930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 380 Single 390: Toolbar; 383 Single 315: ComboBox DriveListBox; 380 Single 765: DirListBox; 380 Single 870: FileListBox; 380 Single 840: ListBox"),
        ("c.Visible = True", "c.Visible", "0 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Timer; 0 Boolean True: Image Label Line Shape"),
        ("c.Visible = False", "c.Visible", "0 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.Visible = Null", "c.Visible", "13 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.Enabled = False", "c.Enabled", "0 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape"),
        ("c.Enabled = \"x\"", "c.Enabled", "13 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape"),
        ("c.Enabled = True", "c.Enabled", "0 Boolean True: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape"),
        ("c.TabIndex = 0", "c.TabIndex", "0 Integer 0: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Image Line Shape Timer"),
        ("c.TabIndex = -1", "c.TabIndex", "380 Integer 0: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Image Line Shape Timer"),
        ("c.TabStop = False", "c.TabStop", "0 Boolean False: *; 438 -: ImageList ProgressBar StatusBar Toolbar CommonDialog Winsock Inet MSComm FlatScrollBar Frame Image Label Line Shape Timer"),
        ("c.TabStop = Null", "c.TabStop", "13 Boolean False: *; 438 -: ImageList ProgressBar StatusBar Toolbar CommonDialog Winsock Inet MSComm FlatScrollBar Frame Image Label Line Shape Timer"),
        ("c.TabStop = True", "c.TabStop", "0 Boolean True: *; 438 -: ImageList ProgressBar StatusBar Toolbar CommonDialog Winsock Inet MSComm FlatScrollBar Frame Image Label Line Shape Timer"),
        ("c.ToolTipText = \"tip\"", "c.ToolTipText", "0 String tip: *; 438 -: ImageList CommonDialog Winsock Inet MSComm HScrollBar Line Shape Timer VScrollBar"),
        ("c.ToolTipText = True", "c.ToolTipText", "0 String -1: *; 438 -: ImageList CommonDialog Winsock Inet MSComm HScrollBar Line Shape Timer VScrollBar"),
        ("c.ToolTipText = 5", "c.ToolTipText", "0 String 5: *; 438 -: ImageList CommonDialog Winsock Inet MSComm HScrollBar Line Shape Timer VScrollBar"),
        ("c.WhatsThisHelpID = 6", "c.WhatsThisHelpID", "0 Long 6: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("c.WhatsThisHelpID = 1E+10", "c.WhatsThisHelpID", "6 Long 6: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("c.HelpContextID = 5", "c.HelpContextID", "0 Long 5: *; 438 -: ImageList ProgressBar StatusBar CommonDialog Winsock Inet MSComm FlatScrollBar Image Label Line Shape Timer"),
        ("c.HelpContextID = \"7\"", "c.HelpContextID", "0 Long 7: *; 438 -: ImageList ProgressBar StatusBar CommonDialog Winsock Inet MSComm FlatScrollBar Image Label Line Shape Timer"),
        ("c.HelpContextID = 2.5", "c.HelpContextID", "0 Long 2: *; 438 -: ImageList ProgressBar StatusBar CommonDialog Winsock Inet MSComm FlatScrollBar Image Label Line Shape Timer"),
        ("c.HelpContextID = Null", "c.HelpContextID", "13 Long 2: *; 438 -: ImageList ProgressBar StatusBar CommonDialog Winsock Inet MSComm FlatScrollBar Image Label Line Shape Timer"),
        ("c.DragMode = 0", "c.DragMode", "0 Integer 0: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("c.DragMode = 2", "c.DragMode", "380 Integer 0: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("c.DragMode = 40000", "c.DragMode", "6 Integer 0: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("", "(c.DragIcon Is Nothing)", "0 Boolean False: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Shape Timer"),
        ("c.Drag 0", "0", "0 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.Drag 3", "0", "5 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.CausesValidation = False", "c.CausesValidation", "0 Boolean False: *; 438 -: ImageList ProgressBar StatusBar Toolbar CommonDialog Winsock Inet MSComm FlatScrollBar Frame Image Label Line Shape Timer"),
        ("", "c.Container.Name", "0 String Form1: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("", "(c.Container Is Form1)", "0 Boolean True: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("", "c.Parent.Name", "0 String Form1: *"),
        ("", "(c.Parent Is Form1)", "0 Boolean True: *"),
        ("c.Move 150", Place, "0 String 150,1007,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 0 String 150,1005,1950,390: Toolbar; 0 String 150,1007,1950,315: ComboBox DriveListBox; 0 String 150,1007,1950,765: DirListBox; 0 String 150,1007,1950,870: FileListBox; 0 String 150,1007,1950,840: ListBox"),
        ("c.Move 165, 180", Place, "0 String 165,180,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 0 String 165,180,1950,390: Toolbar; 0 String 165,180,1950,315: ComboBox DriveListBox; 0 String 165,180,1950,765: DirListBox; 0 String 165,180,1950,870: FileListBox; 0 String 165,180,1950,840: ListBox"),
        ("c.Move 195, 210, 1950, 930", Place, "0 String 195,210,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 0 String 195,210,1950,390: Toolbar; 383 String 165,180,1950,315: ComboBox DriveListBox; 0 String 195,210,1950,765: DirListBox; 0 String 195,210,1950,870: FileListBox; 0 String 195,210,1950,840: ListBox"),
        ("c.Move 1, , 5", Place, "448 String 195,210,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 448 String 195,210,1950,390: Toolbar; 448 String 165,180,1950,315: ComboBox DriveListBox; 448 String 195,210,1950,765: DirListBox; 448 String 195,210,1950,870: FileListBox; 448 String 195,210,1950,840: ListBox"),
        ("c.Move 1, 2, -5", Place, "5 String 195,210,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 5 String 195,210,1950,390: Toolbar; 5 String 165,180,1950,315: ComboBox DriveListBox; 5 String 195,210,1950,765: DirListBox; 5 String 195,210,1950,870: FileListBox; 5 String 195,210,1950,840: ListBox"),
        ("c.Move \"abc\"", Place, "13 String 195,210,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 13 String 195,210,1950,390: Toolbar; 13 String 165,180,1950,315: ComboBox DriveListBox; 13 String 195,210,1950,765: DirListBox; 13 String 195,210,1950,870: FileListBox; 13 String 195,210,1950,840: ListBox"),
        ("c.Move", Place, "450 String 195,210,1950,930: *; 438 -: ImageList CommonDialog Winsock Inet MSComm Line Timer; 450 String 195,210,1950,390: Toolbar; 450 String 165,180,1950,315: ComboBox DriveListBox; 450 String 195,210,1950,765: DirListBox; 450 String 195,210,1950,870: FileListBox; 450 String 195,210,1950,840: ListBox"),
        ("c.ZOrder", "0", "0 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.ZOrder 1", "0", "0 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.ZOrder 2", "0", "5 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm Timer"),
        ("c.Refresh", "0", "0 Integer 0: *; 438 Integer 0: ImageList CommonDialog Winsock Inet MSComm SSTab UpDown Animation Timer"),
        ("c.SetFocus", "0", "5 Integer 0: *; 438 Integer 0: ImageList ProgressBar StatusBar Toolbar CommonDialog Winsock Inet MSComm FlatScrollBar Frame Image Label Line Shape Timer"),
    ];

    private static readonly string[] Names =
        ["ListView", "TreeView", "ImageList", "ProgressBar", "Slider", "StatusBar", "Toolbar", "TabStrip", "ImageCombo", "MSFlexGrid", "RichTextBox", "CommonDialog", "Winsock", "Inet", "MSComm", "SSTab", "DTPicker", "MonthView", "UpDown", "Animation", "FlatScrollBar", "MaskEdBox", "CheckBox", "ComboBox", "CommandButton", "DirListBox", "DriveListBox", "FileListBox", "Frame", "HScrollBar", "Image", "Label", "Line", "ListBox", "OptionButton", "PictureBox", "Shape", "TextBox", "Timer", "VScrollBar"];

    // Not VB6's yet, each for a reason of its own: a list is as high as its rows and a Toolbar as its buttons, and a Timer checks its Left before the value.
    private static bool IsKnownToDiffer(string name, int row) => name switch
    {
        "Toolbar" or "DirListBox" or "FileListBox" or "ListBox" or "DriveListBox" => Rows[row].Do.StartsWith("c.Height") || Rows[row].Read == Place,
        "Timer" => Rows[row].Do == "c.Left = Null",
        _ => false,
    };

    private static string Answer(string name, int row)
    {
        string? every = null;
        foreach (var answer in Rows[row].Answers.Split("; "))
        {
            var colon = answer.LastIndexOf(": ", StringComparison.Ordinal);
            var names = answer[(colon + 2)..];
            if (names == "*") every = answer[..colon];
            else if (names.Split(' ').Contains(name)) return answer[..colon];
        }
        return every!;
    }

    // Each type that a form can name: VB6's own, and every control of every library that HexIDE knows.
    private static IEnumerable<string> Types => ControlLibraries.All.SelectMany(library => library.Controls.Keys.Select(library.TypeName)).Concat(FormDeserializer.TypeNames);

    [Fact]
    public void Every_control_that_HexIDE_has_is_asked() =>
        Types.Select(type => type[(type.IndexOf('.') + 1)..])
            // The forms' own types, and two that aren't asked: a menu has few of these members, and an OLE container hides behind OleMembers.
            .Except(["Form", "MDIForm", "UserControl", "PropertyPage", "Menu", "OLE"]).Distinct(StringComparer.OrdinalIgnoreCase)
            .Except(Names, StringComparer.OrdinalIgnoreCase).Should().BeEmpty("each control needs VB6's answers in this test");

    // An ImageCombo's form doesn't open yet (#1092).
    public static TheoryData<string> Controls => new(Names.Where(n => n != "ImageCombo"));

    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task Late_bound_each_member_answers_as_in_VB6(string name)
    {
        var asked = Enumerable.Range(0, Rows.Length).Where(row => !IsKnownToDiffer(name, row)).ToList();
        (await Run(name, "    Dim c As Control\n    Set c = Form1.x" + name + "\n" + Ask(asked, "c."))).Should().Equal(asked.Select(row => $"{Rows[row].Do} {row} {Answer(name, row).Replace("@", "x" + name)}"));
    }

    /// <summary>With the control's own name, as in <c>Grid1.Left = 5</c>: what VB6 compiles. Null is 94 then, and True is "True" (measured on all).</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task Early_bound_each_member_answers_as_in_VB6(string name)
    {
        var asked = Enumerable.Range(0, Rows.Length).Where(row => !IsKnownToDiffer(name, row) && Answer(name, row)[..3] is not ("438" or "382" or "343")
            && Rows[row].Do != "c.Move" && !(name is "ComboBox" or "DriveListBox" && Rows[row].Do.StartsWith("c.Height"))).ToList();
        (await Run(name, Ask(asked, "Form1.x" + name + "."))).Should().Equal(asked.Select(row =>
        {
            var answer = Answer(name, row).Replace("@", "x" + name);
            if (Rows[row].Do.EndsWith("= Null")) answer = "94" + answer[2..];
            return $"{Rows[row].Do} {row} " + (Rows[row].Do.StartsWith("c.Tag") || Rows[row].Do.StartsWith("c.ToolTipText") ? answer.Replace("-1", "True") : answer);
        }));
    }

    // A saved member, its line, what VB6 reads from it, and the row above that says who has it.
    private static readonly (string Member, string Value, string Reads, string Row)[] Saved =
    [
        ("Tag", "\"tg\"", "tg", "c.Tag = 5"), ("ToolTipText", "\"tip\"", "tip", "c.ToolTipText = 5"), ("Visible", "0   'False", "False", "c.Visible = False"),
        ("WhatsThisHelpID", "8", "8", "c.WhatsThisHelpID = 6"), ("DragMode", "1  'Automatic", "1", "c.DragMode = 0"), ("CausesValidation", "0   'False", "False", "c.CausesValidation = False"),
        ("HelpContextID", "7", "7", "c.HelpContextID = 5"), ("TabStop", "0   'False", "False", "c.TabStop = False"),
    ];

    /// <summary>What the form's file says is what the program reads, and what HexIDE writes back.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task What_a_form_saved_is_read_and_is_written_back(string name)
    {
        var has = Saved.Where(member => !Answer(name, Array.FindIndex(Rows, row => row.Do == member.Row)).StartsWith("438")).ToList();
        string[] lines = [.. has.Select(member => $"      {member.Member,-16}=   {member.Value}")];
        // A member that VB6 doesn't give this control isn't there to be read either.
        (await Run(name, $"    Dim c As Control\n    Set c = Form1.x{name}\n" + string.Concat(Saved.Select(member => $"    Debug.Print \"{member.Member} \" & c.{member.Member}\n    If Err Then Debug.Print \"{member.Member} \" & Err: Err.Clear\n")), lines))
            .Should().Equal(Saved.Select(member => $"{member.Member} {(has.Contains(member) ? member.Reads : "438")}"));

        if (name == "TabStrip")
            return;   // Its form can't be written with one of them yet, and is opened read-only (#1089).
        string[] Written(params string[] saved)
        {
            var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), FormWith(name, saved), new NullSink())!;
            form.CanSaveFaithfully.Should().BeTrue();
            return new FormSerializer().Serialize(form, "Form1.frm").frmText.Split("\r\n");
        }
        // Each line comes back as it was, among the others by name, and changes no other.
        var written = Written(lines);
        written.Where(line => !lines.Contains(line)).Should().Equal(Written());
        var shared = written.SkipWhile(line => !line.StartsWith("   Begin ")).Skip(1).TakeWhile(line => line != "   End" && !line.StartsWith("      _Extent")).ToList();
        shared.Should().Contain(lines).And.BeEquivalentTo(shared.OrderBy(line => line.Trim().Split(' ', '=')[0], StringComparer.OrdinalIgnoreCase), order => order.WithStrictOrdering());
    }

    /// <summary>A new element has what the first one has now, not what the form saved (measured on an MSFlexGrid and a TextBox).</summary>
    [AvaloniaTheory]
    [InlineData("MSFlexGrid")]
    [InlineData("TextBox")]
    [InlineData("RichTextBox")]
    public async Task A_loaded_element_has_what_code_gave_the_first(string name)
    {
        string[] members = ["HelpContextID", "WhatsThisHelpID", "ToolTipText", "Tag", "TabStop", "CausesValidation", "Enabled", "Visible", .. name == "MSFlexGrid" ? ["MousePointer"] : Array.Empty<string>()];
        (await Run(name, $"""
                With Form1.x{name}(0)
                    .HelpContextID = 7: .WhatsThisHelpID = 8: .ToolTipText = "t": .Tag = "g": .TabStop = False: .CausesValidation = False: .Enabled = False{(name == "MSFlexGrid" ? ": .MousePointer = 11" : "")}
                End With
                Load Form1.x{name}(1)
                With Form1.x{name}(1)
                    Debug.Print {string.Join(" & \",\" & ", members.Select(m => "." + m))}
                End With
            """, "      Index           =   0")).Should().Equal("7,8,t,g,False,False,False,False" + (name == "MSFlexGrid" ? ",11" : ""));
    }

    /// <summary>Each can be in a control array, and be loaded into it, but for nine that HexIDE refuses by name there (#1081, #164).</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task Each_can_be_in_an_array(string name)
    {
        var run = () => Run(name, $"    Load Form1.x{name}(1)\n    Debug.Print Form1.x{name}.Count & Form1.x{name}(0).Index & Form1.x{name}(1).Index & TypeName(Form1.x{name}(1))\n", "      Index           =   0");
        if (name is "DirListBox" or "DriveListBox" or "FileListBox" or "DTPicker" or "MonthView" or "UpDown" or "Animation" or "FlatScrollBar" or "Toolbar")
            await run.Should().ThrowAsync<NotImplementedException>();
        else
            (await run()).Should().Equal($"201{name}");
    }

    /// <summary>A tip that couldn't be read from the form's file doesn't stop the Load of another element. It's as unreadable there.</summary>
    [AvaloniaTheory]
    [InlineData("Slider")]
    [InlineData("StatusBar")]
    public async Task A_loaded_element_has_the_unreadable_tip_too(string name)
    {
        string[] saved = ["      Index           =   0", "      ToolTipText     =   $\"Form1.frx\":0000"];
        (await Run(name, $"    Load Form1.x{name}(1)\n    Debug.Print Form1.x{name}(1).Width > 0\n", saved)).Should().Equal("True");
        var read = () => Run(name, $"    Load Form1.x{name}(1)\n    Debug.Print Form1.x{name}(1).ToolTipText\n", saved);
        await read.Should().ThrowAsync<NotImplementedException>().WithMessage("*ToolTipText*");
    }

    /// <summary>What a form with a grid does most (#9011), in a twip form and in a pixel one. The numbers are VB6's.</summary>
    [AvaloniaFact]
    public async Task A_grid_fits_itself_to_its_form() =>
        (await Run("MSFlexGrid", """
                With Form1.xMSFlexGrid
                    .Move 0, 0, Form1.ScaleWidth, Form1.ScaleHeight - 600
                    Debug.Print .Left & "," & .Top & "," & .Width & "," & .Height
                    .ColWidth(1) = .Width - .ColWidth(0) - 300
                    Debug.Print .ColWidth(1) & "," & .RowHeight(0)
                    Form1.ScaleMode = 3
                    Debug.Print .Width & "," & .Height & "," & .ColWidth(1) & "," & .RowHeight(0)
                    .Move 10, 11.5, 60, 40
                    Debug.Print .Left & "," & .Top & "," & .Width & "," & .Height
                    Form1.ScaleMode = 1
                    Debug.Print .Left & "," & .Top & "," & .Width & "," & .Height
                    .Width = 0: .Height = 0
                    Debug.Print .Width & "," & .Height
                End With
            """)).Should().Equal("0,0,9000,5400", "7740,240", "600,360,7740,240", "10,11.46667,60,40", "150,172,900,600", "30,30");

    /// <summary>Tab goes to each control that can have the focus, and passes by one whose TabStop is False, saved so or set (measured on a MonthView, #8161).</summary>
    [AvaloniaTheory]
    [InlineData("MSFlexGrid")]
    [InlineData("MonthView")]
    [InlineData("TreeView")]
    [InlineData("TabStrip")]
    [InlineData("ListView")]
    [InlineData("Slider")]
    [InlineData("RichTextBox")]
    [InlineData("SSTab")]
    [InlineData("UpDown")]
    [InlineData("Animation")]
    [InlineData("MaskEdBox")]
    public void Tab_passes_by_a_control_whose_TabStop_is_False(string name)
    {
        string Box(string box, int index, int top) => $"   Begin VB.TextBox {box}\r\n      Height = 300\r\n      TabIndex = {index}\r\n      Top = {top}\r\n      Width = 900\r\n   End\r\n";
        foreach (var (saved, set, passes) in new[] { ("", "", false), ("      TabStop         =   0   'False", "", true), ("", "False", true), ("      TabStop         =   0   'False", "True", false) })
        {
            var form = FormWith(name, saved.Length == 0 ? [] : [saved]).Replace("TabIndex        =   0", "TabIndex        =   1");
            form = form.Replace($"   Begin {Types.First(t => t.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))}", Box("Text1", 0, 2000) + Box("Text2", 2, 2600) + $"   Begin {Types.First(t => t.EndsWith("." + name, StringComparison.OrdinalIgnoreCase))}");
            using var run = OptionTabStopTests.Start(form + (set.Length == 0 ? "" : $"Private Sub Form_Load()\r\n    x{name}.TabStop = {set}\r\nEnd Sub\r\n"));
            run.Errors.Should().BeEmpty();
            run.Window.GetLogicalDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == "Text1").Focus();
            run.Press(PhysicalKey.Tab);
            var focused = (Control?)run.Window.FocusManager?.GetFocusedElement();
            while (focused is not null && string.IsNullOrEmpty(VBProps.GetName(focused)))
                focused = focused.Parent as Control;
            VBProps.GetName(focused!).Should().Be(passes ? "Text2" : "x" + name, $"saved '{saved.Trim()}', set '{set}'");
            run.Window.GetLogicalDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == "Text2").Focus();
            run.Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            Focused(run).Should().Be(passes ? "Text1" : "x" + name, $"back, saved '{saved.Trim()}', set '{set}'");
        }
    }

    private static string Focused(OptionTabStopTests.Run run)
    {
        var focused = (Control?)run.Window.FocusManager?.GetFocusedElement();
        while (focused is not null && string.IsNullOrEmpty(VBProps.GetName(focused)))
            focused = focused.Parent as Control;
        return focused is null ? "" : VBProps.GetName(focused) ?? "";
    }

    /// <summary>What's on an SSTab is reached whether the SSTab itself is or not, and what's on another of its tabs isn't (measured).</summary>
    [AvaloniaTheory]
    [InlineData(true, "Text1 SSTab1 Inside Text2 Text1", "Text2 Inside SSTab1 Text1 Text2")]
    [InlineData(false, "Text1 Inside Text2 Text1", "Text2 Inside Text1 Text2")]
    public void Tab_goes_through_an_SSTab(bool tabStop, string there, string back)
    {
        static string Box(string box, int index, int left, int top) => $"Begin VB.TextBox {box}\nHeight = 300\nLeft = {left}\nTabIndex = {index}\nTop = {top}\nWidth = 900\nEnd";
        using var run = OptionTabStopTests.Start($$"""
            VERSION 5.00
            Object = "{BDC217C8-ED16-11CD-956C-0000C04E4C0A}#1.1#0"; "TABCTL32.OCX"
            Begin VB.Form Form1
               ClientHeight = 3000
               ClientWidth = 6000
               {{Box("Text2", 4, 120, 2000)}}
               {{Box("Text1", 0, 120, 120)}}
               Begin TabDlg.SSTab SSTab1
                  Height = 1500
                  Left = 1500
                  TabIndex = 1
                  TabStop = {{(tabStop ? -1 : 0)}}
                  Top = 120
                  Width = 3000
                  _ExtentX = 5292
                  _ExtentY = 2646
                  _Version = 393216
                  TabHeight = 520
                  TabCaption(0) = "Tab 0"
                  Tab(0).ControlEnabled = -1
                  Tab(0).Control(0) = "Inside"
                  Tab(0).ControlCount = 1
                  TabCaption(1) = "Tab 1"
                  Tab(1).ControlEnabled = 0
                  Tab(1).Control(0) = "Other"
                  Tab(1).ControlCount = 1
                  TabCaption(2) = "Tab 2"
                  Tab(2).ControlEnabled = 0
                  Tab(2).ControlCount = 0
                  {{Box("Inside", 2, 120, 600)}}
                  {{Box("Other", 3, -74880, 1000)}}
               End
            End
            Attribute VB_Name = "Form1"

            """.ReplaceLineEndings("\r\n"));
        run.Errors.Should().BeEmpty();
        foreach (var (way, keys) in new[] { (there, RawInputModifiers.None), (back, RawInputModifiers.Shift) })
        {
            var names = way.Split(' ');
            run.Window.GetLogicalDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == names[0]).Focus();
            var went = new List<string> { Focused(run) };
            while (went.Count < names.Length)
            {
                run.Press(PhysicalKey.Tab, keys);
                went.Add(Focused(run));
            }
            string.Join(' ', went).Should().Be(way);
        }
    }

    /// <summary>
    /// A control that Controls.Remove took is 735 for each of these members (measured on an MSFlexGrid and a TextBox). HexIDE can't add one from a
    /// library yet (#1556), so this one is marked by hand.
    /// </summary>
    [AvaloniaFact]
    public async Task A_removed_control_has_none_of_them()
    {
        string[] asked = ["x = c.Left", "c.Left = 5", "x = c.Name", "x = c.Tag", "c.Tag = \"a\"", "x = c.Visible", "x = c.Enabled", "c.Enabled = False", "x = c.ToolTipText", "x = c.TabStop",
            "c.TabStop = False", "x = c.HelpContextID", "x = c.Container.Name", "x = c.Parent.Name", "c.Move 1", "c.ZOrder", "c.SetFocus", "c.Drag 0"];
        var (_, canvas, context, environment) = ContainerRuntimeHarness.Spawn(FormWith("MSFlexGrid", []));
        VBProps.SetRemoved(canvas.Children.Single(child => VBProps.GetName(child) == "xMSFlexGrid"), true);
        (await ContainerRuntimeHarness.Run(context, environment, "Dim c As Object, x As Variant\nSet c = xMSFlexGrid\nOn Error Resume Next\n"
            + string.Concat(asked.Select(line => $"{line}\nDebug.Print Err.Number: Err.Clear\n")))).Select(value => value.Value).Should().Equal(asked.Select(_ => (object)735L));
    }

    /// <summary>
    /// A hidden container hides what's in it, and a disabled one disables it, as a program reads it, and its own value comes back with the container's.
    /// Measured on all thirty-seven, in a Frame, a PictureBox and a Frame in a Frame; on twelve in an SSTab and in a Toolbar.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public void In_a_container_it_reads_as_the_container_lets_it(string name)
    {
        if (name is "Toolbar" or "MonthView")
            return;   // HexIDE can't put one into a container yet (#1088, #1095).
        string[] steps = ["", "h.Visible = False", "c.Visible = False", "c.Visible = True", "h.Visible = True", "h.Enabled = False", "c.Enabled = False", "h.Enabled = True", "c.Enabled = True"];
        var expected = (name switch
        {
            "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" => string.Join("|", Enumerable.Repeat("438 438", 9)),
            "Timer" => "438 True|438 True|438 True|438 True|438 True|438 True|438 False|438 False|438 True",
            // These have no window.
            "Line" or "Shape" => "True 438|True 438|False 438|True 438|True 438|True 438|True 438|True 438|True 438",
            "Image" or "Label" => "True True|True True|False True|True True|True True|True False|True False|True False|True True",
            _ => "True True|False True|False True|False True|True True|True False|True False|True False|True True",
        }).Split('|');
        foreach (var container in new[] { "VB.Frame", "VB.PictureBox", "TabDlg.SSTab" })
        {
            var form = FormWith(name, []);
            var begin = form.IndexOf("   Begin ", StringComparison.Ordinal);
            var end = form.IndexOf("\r\n   End\r\n", begin, StringComparison.Ordinal) + "\r\n   End\r\n".Length;
            var held = string.Concat(form[begin..end].Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(line => $"   {line}\r\n"));
            var page = container != "TabDlg.SSTab" ? ""
                : $"      _ExtentX        =   10583\r\n      _ExtentY        =   7056\r\n      _Version        =   393216\r\n      Tabs            =   1\r\n      TabCaption(0)   =   \"One\"\r\n      Tab(0).ControlEnabled=   -1  'True\r\n"
                    + $"      Tab(0).Control(0)=   \"x{name}\"\r\n      Tab(0).ControlCount=   1\r\n";
            using var run = OptionTabStopTests.Start($"{form[..begin]}   Begin {container} Holder\r\n      Height          =   4000\r\n      Left            =   120\r\n      TabIndex        =   9\r\n      Top             =   120\r\n      Width           =   6000\r\n{page}{held}   End\r\n{form[end..]}"
                + $"Private Function V(ByVal c As Object) As String\r\nOn Error Resume Next\r\nDim a As String, b As String\r\na = CStr(c.Visible): If Err Then a = CStr(Err.Number): Err.Clear\r\nb = CStr(c.Enabled): If Err Then b = CStr(Err.Number): Err.Clear\r\nV = a & \" \" & b\r\nEnd Function\r\n"
                + $"Public Sub Steps()\r\nDim c As Object, h As Object\r\nSet c = x{name}: Set h = Holder\r\nOn Error Resume Next\r\n{string.Concat(steps.Select(step => $"{step}\r\nErr.Clear\r\nDebug.Print V(c)\r\n"))}End Sub\r\n");
            run.Call("Steps");
            run.Errors.Should().BeEmpty();
            run.Printed.Should().Equal(expected, container);
        }
    }

    /// <summary>In a PictureBox with a pixel scale its place is in pixels, and Move takes them.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task In_a_pixel_PictureBox_its_place_is_in_pixels(string name)
    {
        if (name is "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" or "Timer" or "Line" or "ComboBox" or "DriveListBox" or "Toolbar" or "MonthView")
            return;   // No place, no height to set, or not in a container yet (#1088, #1095).
        var form = FormWith(name, []);
        var begin = form.IndexOf("   Begin ", StringComparison.Ordinal);
        var end = form.IndexOf("\r\n   End\r\n", begin, StringComparison.Ordinal) + "\r\n   End\r\n".Length;
        var (_, _, context, environment) = ContainerRuntimeHarness.Spawn($"{form[..begin]}   Begin VB.PictureBox Holder\r\n      Height          =   4000\r\n      Left            =   120\r\n      ScaleHeight     =   3940\r\n      ScaleWidth      =   5940\r\n      TabIndex        =   9\r\n"
            + $"      Top             =   120\r\n      Width           =   6000\r\n{string.Concat(form[begin..end].Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(line => $"   {line}\r\n"))}   End\r\n{form[end..]}");
        // An SSTab is as wide as its tabs, and a list as high as its lines.
        var height = name is "DirListBox" or "FileListBox" or "ListBox" ? "" : $" & \",\" & x{name}.Height";
        var width = name == "SSTab" ? "" : $" & \",\" & x{name}.Width";
        (await ContainerRuntimeHarness.Run(context, environment, $"Holder.ScaleMode = 3\nDebug.Print x{name}.Left & \",\" & x{name}.Top\nx{name}.Move 20, 30, 60, 40\nDebug.Print x{name}.Left & \",\" & x{name}.Top{width}{height}"))
            .Select(value => value.Value).Should().Equal("8,8", "20,30" + (width.Length > 0 ? ",60" : "") + (height.Length > 0 ? ",40" : ""));
    }

    /// <summary>
    /// A DragIcon takes a picture with Set and without, and Nothing (measured on each). One that the form saved is in its .frx, where HexIDE doesn't read it:
    /// the form opens, and a program that asks for it is told so.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task A_DragIcon_is_set_read_and_not_made_up(string name)
    {
        var lacks = name is "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" or "Line" or "Shape" or "Timer";
        var icon = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hexide-{Guid.NewGuid():N}.ico");
        System.IO.File.WriteAllBytes(icon, Icon);
        try
        {
            var print = "Debug.Print Err.Number & \" \" & c.DragIcon.Type\nIf Err Then Debug.Print CStr(Err.Number)\nErr.Clear\n";
            (await Run(name, $"    Dim c As Control, p As StdPicture\n    Set c = Form1.x{name}\n    Set p = LoadPicture(\"{icon}\")\n    {print}"
                + (lacks ? "" : $"c.DragIcon = p\n{print}Set c.DragIcon = Nothing\n{print}Set c.DragIcon = p\n{print}"))).Should().Equal(lacks ? ["438"] : ["0 0", "0 3", "0 0", "0 3"]);
        }
        finally
        {
            System.IO.File.Delete(icon);
        }
        if (lacks)
            return;
        string line = "      DragIcon        =   \"Form1.frx\":0000", code = $"Debug.Print x{name}.DragIcon.Type";
        var form = FormWith(name, [line]);
        // The harness puts an empty list in the place of these three.
        Func<Task> read = name is "DirListBox" or "DriveListBox" or "FileListBox" ? () => Run(name, $"    Debug.Print Form1.x{name}.DragIcon.Type\n", line) : () =>
        {
            var (_, _, context, environment) = ContainerRuntimeHarness.Spawn(form, FrxDeserializer.Read([.. BitConverter.GetBytes(Icon.Length + 8), .. "lt\0\0"u8, .. BitConverter.GetBytes(Icon.Length), .. Icon], form));
            return ContainerRuntimeHarness.Run(context, environment, code);
        };
        await read.Should().ThrowAsync<NotImplementedException>().WithMessage("*DragIcon*");
    }

    /// <summary>VB6 keeps a long ToolTipText in the .frx. Either the program reads it, or it's told that HexIDE can't.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public async Task A_long_ToolTipText_is_read_or_refused_by_name(string name)
    {
        if (Answer(name, Array.FindIndex(Rows, row => row.Do == "c.ToolTipText = 5")).StartsWith("438", StringComparison.Ordinal))
            return;
        var form = FormWith(name, ["      ToolTipText     =   $\"Form1.frx\":0000"]);
        var text = new string('t', 200);
        var (_, _, context, environment) = ContainerRuntimeHarness.Spawn(form, FrxDeserializer.Read([200, 0, 0, 0, .. System.Text.Encoding.ASCII.GetBytes(text)], form));
        var read = () => ContainerRuntimeHarness.Run(context, environment, $"Debug.Print x{name}.ToolTipText");
        try
        {
            (await read()).Select(value => value.Value).Should().Equal(text);
        }
        catch (NotImplementedException refused)
        {
            refused.Message.Should().Contain($"x{name}").And.Contain("ToolTipText");
        }
    }

    // Measured: through an object, and by the control's own name.
    [AvaloniaTheory]
    [InlineData("MSFlexGrid")]
    [InlineData("TextBox")]
    [InlineData("ListView")]
    public async Task Container_and_Parent_want_a_Set(string name)
    {
        var form = FormWith(name, []).Replace("\r\nEnd\r\n", "\r\n   Begin VB.PictureBox Pic\r\n      Height          =   900\r\n      Top             =   2000\r\n      Width           =   900\r\n   End\r\nEnd\r\n");
        var (_, _, context, environment) = ContainerRuntimeHarness.Spawn(form);
        var asked = name == "TextBox" ? 4 : 5;   // A Parent of VB6's own controls is refused by name (#7123).
        (await ContainerRuntimeHarness.Run(context, environment, "Dim c As Object\nSet c = x" + name + "\nOn Error Resume Next\n" + string.Concat(
            new[] { "c.Container = Pic", $"x{name}.Container = Pic", "c.TabIndex = Null", $"x{name}.TabIndex = Null", "c.Parent = Pic" }.Take(asked).Select(line => $"{line}\nDebug.Print Err.Number: Err.Clear\n"))))
            .Select(value => value.Value).Should().Equal(new object[] { 5L, 438L, 13L, 94L, 13L }.Take(asked));
    }

    private static byte[] Icon => SavePictureTests.Fixture("x.ico");

    private static string Ask(List<int> rows, string on) => string.Concat(rows.Select(row =>
    {
        var (what, read, _) = Rows[row];
        string On(string code) => Regex.Replace(code, @"\bc\.", on);
        return "    r = Empty: e = 0: Err.Clear\n" + (what.Length == 0 ? "" : $"    {On(what)}\n    e = Err.Number: Err.Clear\n")
            + $"    r = {On(read)}\n    If e = 0 Then e = Err.Number\n    Debug.Print \"{what.Replace("\"", "\"\"")} {row} \" & e & \" \" & T(r)\n";
    }));

    // As VB6 writes a form with one control: the library's line, then the control's own lines by name.
    internal static string FormWith(string name, IReadOnlyList<string> saved)
    {
        var type = Types.First(t => t.EndsWith("." + name, StringComparison.OrdinalIgnoreCase));
        var library = ControlLibraries.ForTypeName(type);
        string Line(string property, string value) => $"      {property,-16}=   {value}";
        IEnumerable<string> lines = name is "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" or "Timer" ? [Line("Left", "120"), Line("Top", "120")]
            : name == "Line" ? [Line("X1", "120"), Line("X2", "1320"), Line("Y1", "120"), Line("Y2", "420")]
            : [Line("Height", name is "ComboBox" or "DriveListBox" ? "315" : "615"), Line("Left", "120"), Line("Top", "120"), Line("Width", "2055")];
        if (name is not ("ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" or "Timer" or "Line" or "Image" or "Shape"))
            lines = lines.Append(Line("TabIndex", "0"));
        // VB6 leaves a StatusBar without this line where the file has it. HexIDE puts one at the bottom.
        if (name == "StatusBar")
            lines = lines.Append(Line("Align", "0  'None"));
        lines = lines.Concat(saved).OrderBy(line => line.Trim().Split(' ', '=')[0], StringComparer.OrdinalIgnoreCase);
        if (library is not null)
            lines = lines.Concat([Line("_ExtentX", name is "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" ? "1005" : "3625"), Line("_ExtentY", name is "ImageList" or "CommonDialog" or "Winsock" or "Inet" or "MSComm" ? "1005" : "1085"),
                Line("_Version", library.PersistedVersion.ToString())]);
        return string.Join("\r\n",
        [
            "VERSION 5.00", .. library is null ? Array.Empty<string>() : [library.FormLine],
            "Begin VB.Form Form1 ", "   Caption         =   \"Form1\"", "   ClientHeight    =   6000", "   ClientLeft      =   60", "   ClientTop       =   345", "   ClientWidth     =   9000",
            "   LinkTopic       =   \"Form1\"", "   ScaleHeight     =   6000", "   ScaleWidth      =   9000", "   StartUpPosition =   3  'Windows Default",
            $"   Begin {type} x{name} ", .. lines, "   End", "End",
            "Attribute VB_Name = \"Form1\"", "Attribute VB_GlobalNameSpace = False", "Attribute VB_Creatable = False", "Attribute VB_PredeclaredId = True", "Attribute VB_Exposed = False", "",
        ]);
    }

    internal static async Task<List<string>> Run(string name, string questions, params IReadOnlyList<string> saved)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        project.AddForm(new FormDeserializer().Deserialize(project, FormWith(name, saved), new NullSink())!);
        // These two show a folder, and a program that was never saved has none.
        if (name is "DirListBox" or "FileListBox")
            questions = $"    Form1.x{name}.Path = \"{System.IO.Path.GetTempPath()}\"\n" + questions;
        var module = new ModuleDefinition(project, "M", ModuleKind.StandardModule);
        module.UpdateCode($$"""
            Private Function T(r As Variant) As String
                If IsEmpty(r) Then T = "-" Else T = TypeName(r) & " " & r
            End Function
            Sub Main()
                Dim r As Variant, e As Long
                Load Form1
                On Error Resume Next
            {{questions}}
                Unload Form1
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        var printed = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => printed.Add("fault: " + e.Message);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        try
        {
            await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out var _, debugController: null, commandLine: null, waitForForms: false);
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }
}
