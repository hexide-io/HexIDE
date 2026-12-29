using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// The lists and the combo boxes (#8908). VB6 SP6's pixels are in the oracle's page on their edge, rows and heights.
public partial class CaptionAndFrameLookTests
{
    private static readonly string[] SunkenCorner = ["sssss", "sdddd", "sd...", "sd...", "sd..."];
    private static readonly string[] SunkenEnd = ["...l.", "...l.", "...l.", "llll.", "....."];

    // A flat combo box is as sunken as any other, and a FileListBox has a line round its edge.
    [AvaloniaTheory]
    [InlineData("ListBox", "", "sunken")]
    [InlineData("ListBox", "Appearance = 0", "flat")]
    [InlineData("DirListBox", "", "sunken")]
    [InlineData("DirListBox", "Appearance = 0", "flat")]
    [InlineData("FileListBox", "Enabled = 0", "outlined")]
    [InlineData("FileListBox", "Appearance = 0", "flat")]
    [InlineData("ComboBox", "Style = 0: Text = \"\"", "sunken")]
    [InlineData("ComboBox", "Appearance = 0: Style = 0: Text = \"\"", "sunken")]
    [InlineData("ComboBox", "Appearance = 0: Style = 2", "sunken")]
    [InlineData("DriveListBox", "", "sunken")]
    [InlineData("DriveListBox", "Appearance = 0", "sunken")]
    public void A_list_has_an_edge(string kind, string properties, string edge) => Show(kind, 97, kind is "ComboBox" or "DriveListBox" ? 21 : 82, properties, look =>
    {
        // In its corners, away from the rows. A combo box's button is in the other one.
        var control = look.Window.GetVisualDescendants().OfType<Control>().First(c => c is VBListBox or VBComboBox);
        look.Map(0, 0, 5, 5)[..3].Select(row => row[..3]).Should().Equal(edge switch
        {
            "flat" => ["fff", "f..", "f.."], "outlined" => ["fff", "fss", "fsd"], _ => ["sss", "sdd", "sd."],
        });
        var (right, bottom) = ((int)control.Bounds.Width, (int)control.Bounds.Height);
        look.Map(right - 3, bottom - 3, 3, 3).Should().Equal(edge switch
        {
            "flat" => ["..f", "..f", "fff"], "outlined" => ["l.f", "..f", "fff"], _ => [kind is "ComboBox" or "DriveListBox" ? "dl." : ".l.", "ll.", "..."],
        });
    });

    [AvaloniaTheory]
    [InlineData("Appearance = 0", "fff", "f..")]
    [InlineData("Appearance = 1", "sss", "sdd")]
    public void A_PictureBox_has_one_too(string properties, string first, string second) =>
        Show("PictureBox", 97, 82, properties + ": BackColor = &H00FFFFFF&", look => look.Map(0, 0, 3, 2).Should().Equal(first, second));

    private const string FiveItems = "Dim i: For i = 1 To 5: c.AddItem \"Item \" & i: Next: c.ListIndex = 1";

    [AvaloniaFact]
    public void A_ListBoxs_rows_reach_the_edge() => Show("ListBox", 97, 82, "", look =>
    {
        look.Map(0, 0, 5, 3).Should().Equal(SunkenCorner[..3]);
        look.Map(92, 77, 5, 5).Should().Equal(SunkenEnd);
        // The second is chosen: 13 rows of pixels in the highlight's colour, from the edge to the edge.
        look.Map(0, 14, 5, 3).Should().Equal("sd...", "sdmmm", "sdmmm");
        look.Map(92, 26, 5, 3).Should().Equal("mmml.", "mmml.", "...l.");
        var up = Raised(look);
        Starts(look).Should().Equal((4, 13 - up), (4, 26 - up), (4, 39 - up), (4, 52 - up), (4, 65 - up));
    }, FiveItems);

    [AvaloniaTheory]
    [InlineData("Columns = 1", 2, 13, 13)]
    [InlineData("Appearance = 0", 3, 12, 13)]
    [InlineData("Style = 1", 18, 13, 15)]
    public void Where_a_rows_text_begins(string properties, int left, int baseline, int height) =>
        Show("ListBox", 97, 82, properties, look =>
        {
            var line = baseline - Raised(look);
            Starts(look).Take(3).Should().Equal((left, line), (left, line + height), (left, line + 2 * height));
        }, FiveItems);

    // How many pixels higher the letters stand than in VB6, for the longer tails of a font that stands in for VB6's. On Windows none has them.
    private static int Raised(Look look)
    {
        var text = look.Window.GetVisualDescendants().OfType<ListBoxItem>().First().GetVisualDescendants().OfType<TextBlock>().Single();
        var room = text.GetVisualAncestors().OfType<ListRowPanel>().First().Bounds.Height;
        var line = CaptionLine.Top((TemplatedControl)look.Window.GetVisualDescendants().OfType<VBListBox>().First(), text);
        var up = (int)System.Math.Max(0, System.Math.Ceiling(CaptionLine.Tails(text, line) - room - 0.5));
        if (System.OperatingSystem.IsWindows())
            up.Should().Be(0);
        return up;
    }

    // The left end of each row's text, and the line its letters stand on.
    private static (int Left, int Baseline)[] Starts(Look look)
    {
        var list = look.Window.GetVisualDescendants().OfType<Control>().First(c => c is VBListBox or VBComboBox);
        return [.. list.GetVisualDescendants().OfType<ListBoxItem>().Select(row => row.GetVisualDescendants().OfType<TextBlock>().Single())
            .Select(text => text.TranslatePoint(new Point(0, text.TextLayout.Baseline), list)!.Value)
            .Select(at => ((int)System.Math.Round(at.X), (int)System.Math.Round(at.Y))).OrderBy(at => at.Item2)];
    }

    // White in every list, and grey while it's disabled. The bar begins behind it.
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("BackColor = &H0000FFFF&")]
    [InlineData("Enabled = 0")]
    public void A_check_box_is_drawn_as_in_VB6(string properties) => Show("ListBox", 97, 82, "Style = 1: " + properties, look =>
    {
        string[] rows =
        [
            "sssssssssss",
            "s.........s",
            "s.......#.s",
            "s......##.s",
            "s.#...###.s",
            "s.##.###..s",
            "s.#####...s",
            "s..###....s",
            "s...#.....s",
            "s.........s",
            "sssssssssss",
        ];
        if (properties.StartsWith("Enabled"))
            rows = [.. rows.Select(row => row.Replace('.', ' ').Replace('#', 's'))];
        look.Map(4, 19, 11, 11).Should().Equal(rows);
        look.Map(15, 17, 3, 1)[0].Should().Be(properties.StartsWith("Back") ? "??m" : "..m");
        look.Map(4, 4, 11, 11)[4].Should().Be(properties.StartsWith("Enabled") ? "s         s" : "s.........s", "the first one isn't chosen");
    }, "c.AddItem \"\": c.AddItem \"\": c.AddItem \"\": c.Selected(1) = True: c.ListIndex = 1");

    // The rows keep their colours, and the letters are grey. A folder's name isn't (measured with a Path in Windows).
    [AvaloniaFact]
    public void A_disabled_list_has_grey_letters_and_keeps_its_bar() => Show("ListBox", 97, 82, "BackColor = &H00FFFFFF&: ForeColor = &H000000FF&: Enabled = 0", look =>
    {
        var letters = look.Find<VBListBox>().GetVisualDescendants().OfType<TextBlock>().Select(text => ((ISolidColorBrush)text.Foreground!).Color.ToUInt32() & 0xFFFFFF);
        letters.Should().HaveCount(5).And.OnlyContain(colour => colour == 0x6D6D6D);
        look.Map(80, 20, 3, 1)[0].Should().Be("mmm");
        look.Map(80, 5, 3, 1)[0].Should().Be("...");
    }, FiveItems);

    private static readonly string[] ComboButton =
    [
        "ssssssssssssssssssss.",
        "dddddddddddddddddddl.",
        "..lllllllllllllllldl.",
        "..l..............sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.   #######   sdl.",
        "..l.    #####    sdl.",
        "..l.     ###     sdl.",
        "..l.      #      sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..l.             sdl.",
        "..lsssssssssssssssdl.",
        "..dddddddddddddddddl.",
        "llllllllllllllllllll.",
        ".....................",
    ];

    [AvaloniaTheory]
    [InlineData("Style = 0: Text = \"\"")]
    [InlineData("Style = 2")]
    public void A_combo_boxs_button_is_a_scroll_bars(string properties) => Show("ComboBox", 121, 21, properties, look => look.Map(100, 0, 21, 21).Should().Equal(ComboButton));

    [AvaloniaFact]
    public void Disabled_its_arrow_is_grey() => Show("ComboBox", 121, 21, "Style = 2: Enabled = 0", look =>
        look.Map(102, 9, 19, 5).Should().Equal(
            "l.   sssssss   sdl.",
            "l.    sssss..  sdl.",
            "l.     sss..   sdl.",
            "l.      s..    sdl.",
            "l.       .     sdl."));

    [AvaloniaFact]
    public void Held_down_its_button_is_flat() => Show("ComboBox", 121, 21, "Style = 0: Text = \"\"", look =>
    {
        look.Window.MouseDown(new Point(8 + 110, 8 + 10), MouseButton.Left);
        look = look.Picture();
        look.Map(100, 1, 21, 3).Should().Equal("dddddddddddddddddddl.", "..sssssssssssssssssl.", "..s               sl.");
        look.Map(100, 10, 21, 4).Should().Equal(
            "..s     #######   sl.",
            "..s      #####    sl.",
            "..s       ###     sl.",
            "..s        #      sl.");
        look.Window.MouseUp(new Point(8 + 110, 8 + 10), MouseButton.Left);
        look = look.Picture();
        look.Find<VBComboBox>().IsDropDownOpen.Should().BeTrue();
        look.Map(100, 0, 21, 21).Should().Equal(ComboButton, "the list is still open");
    }, "c.AddItem \"a\"");

    // Black between the dots, and only here: in a list the bar's own colour is between them.
    [AvaloniaFact]
    public void A_Dropdown_List_with_the_focus_marks_its_field() => Show("ComboBox", 121, 21, "Style = 2", look =>
    {
        look.Map(0, 2, 8, 3).Should().Equal("sd......", "sd......", "sd......");
        look.Find<VBComboBox>().Focus();
        look = look.Picture();
        look.Map(0, 0, 8, 6).Should().Equal("ssssssss", "sddddddd", "sd......", "sd.o#o#o", "sd.#mmmm", "sd.ommmm");
        look.Map(96, 14, 6, 6).Should().Equal("mmmmo.", "mmmm#.", "mmmmo.", "#o#o#.", "......", "llllll");
        look.Find<VBComboBox>().IsDropDownOpen = true;
        look = look.Picture();
        look.Map(3, 10, 5, 1)[0].Should().Be(".....", "the list has it now");
    }, "c.AddItem \"\": c.ListIndex = 0");

    // The font alone says how high one is, whatever the form's file has. What it has is what Height reads, until the font is set.
    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 8.25, 21)]
    [InlineData("MS Sans Serif", 9.75, 24)]
    [InlineData("MS Sans Serif", 12, 28)]
    [InlineData("MS Sans Serif", 13.5, 32)]
    [InlineData("Arial", 8.25, 22)]
    [InlineData("Arial", 9.75, 24)]
    [InlineData("Tahoma", 8.25, 21)]
    [InlineData("Courier New", 9.75, 24)]
    [InlineData("Times New Roman", 12, 27)]
    public void A_drop_down_is_as_high_as_its_font_needs(string font, double size, int height)
    {
        var points = size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // Set to another one and back again: 28 pixels for 12 points, and 21 for 8.25.
        var (other, twips) = height == 21 ? ("12", 420) : ("8.25", 315);
        var load = $"Me.Caption = c.Height: c.FontName = \"MS Sans Serif\": c.FontSize = {other}: Me.Caption = Me.Caption & \" \" & c.Height: "
            + $"c.FontName = \"{font}\": c.FontSize = {points}";
        foreach (var style in new[] { 0, 2 })
            Show("ComboBox", 121, 60, $"Style = {style}", look =>
            {
                look.Find<VBComboBox>().Bounds.Height.Should().Be(height);
                look.Window.Title.Should().Be($"900 {twips}");
            }, load, $"""
                BeginProperty Font 
                    Name = "{font}"
                    Size = {points}
                    Charset = 0
                    Weight = 400
                    Underline = 0
                    Italic = 0
                    Strikethrough = 0
                EndProperty
                """);
    }

    // VB6's designer wrote 420 for each of these three when its font was set to 12 points.
    [AvaloniaTheory]
    [InlineData("ComboBox", VBComboStyle.DropdownCombo, 28)]
    [InlineData("ComboBox", VBComboStyle.DropdownList, 28)]
    [InlineData("DriveListBox", VBComboStyle.DropdownCombo, 28)]
    [InlineData("ComboBox", VBComboStyle.SimpleCombo, 21)]
    public void In_the_designer_its_height_follows_its_font(string kind, VBComboStyle style, int height)
    {
        var type = kind == "ComboBox" ? (ComponentBaseClass)ComboBoxComponentClass.Instance : DriveListBoxComponentClass.Instance;
        var instance = new ComponentInstance(type, "c");
        if (kind == "ComboBox")
            instance.SetProperty(VBProperties.ComboStyleProperty, style);
        instance.SetProperty(VBProperties.HeightProperty, 21);
        instance.SetProperty(VBProperties.FontProperty, new VBFont("MS Sans Serif", 12));
        var changes = type.ApplyDesignerConsequences(instance, VBProperties.FontProperty);
        instance.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(height);
        changes.Should().HaveCount(height == 21 ? 0 : 1);
        type.ApplyDesignerConsequences(instance, VBProperties.FontProperty).Should().BeEmpty("it fits now");
        type.ApplyDesignerConsequences(instance, VBProperties.EnabledProperty).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(0, 3, 14)]
    [InlineData(2, 4, 15)]
    public void Where_a_combo_boxs_text_begins(int style, int left, int baseline) => Show("ComboBox", 121, 21, $"Style = {style}", look =>
    {
        var combo = look.Find<VBComboBox>();
        var at = style == 2
            ? combo.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.TranslatePoint(new Point(0, text.TextLayout.Baseline), combo)!.Value).Single()
            : combo.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Select(text => text.TranslatePoint(new Point(0, text.TextLayout.Baseline), combo)!.Value).Single();
        at.X.Should().BeApproximately(left, 0.01);
        at.Y.Should().BeApproximately(baseline, 0.51);
    }, FiveItems);

    private static string[] Marked(Look look)
    {
        look.Picture();
        return [.. look.Find<VBListBox>().GetVisualDescendants().OfType<ListRowPanel>().Where(row => row.IsMarked && row.IsEffectivelyVisible).Select(row => row.Text.Text!)];
    }

    // The row of ListIndex has the dotted line while the list has the focus, also one that's made after that.
    [AvaloniaTheory]
    [InlineData("", 40, "End", "40")]
    [InlineData("", 40, "PageDown PageDown", null)]
    [InlineData("MultiSelect = 1", 40, "Down Down Down Down Down Down Down Down Down", null)]
    [InlineData("MultiSelect = 2", 40, "End", "40")]
    public void The_dotted_line_goes_along_to_a_row_that_was_not_shown(string properties, int items, string keys, string? row) => Show("ListBox", 97, 69, properties, look =>
    {
        var list = look.Find<VBListBox>();
        list.Focus();
        foreach (var key in keys.Split(' '))
            look.Window.KeyPressQwerty(Enum.Parse<Avalonia.Input.PhysicalKey>(key == "Down" ? "ArrowDown" : key), Avalonia.Input.RawInputModifiers.None);
        Marked(look).Should().Equal(row ?? list.Items[list.ListIndex]!.ToString()!);
        list.ListIndex.Should().BeGreaterThan(4);
    }, $"Dim i: For i = 1 To {items}: c.AddItem i: Next: c.ListIndex = 0");

    [AvaloniaFact]
    public void Without_a_ListIndex_no_row_has_a_dotted_line_and_with_one_a_new_row_has() => Show("ListBox", 97, 69, "", look =>
    {
        var list = look.Find<VBListBox>();
        list.Focus();
        Marked(look).Should().BeEmpty();
        list.Items.Add("new");
        Marked(look).Should().BeEmpty();
        for (var i = 0; i < 20; i++) list.Items.Add($"more {i}");
        look.Window.MouseWheel(new Point(40, 40), new Vector(0, -3));
        Marked(look).Should().BeEmpty();
        list.Items.Clear();
        list.Items.Add("only");
        list.SetListIndexFromCode(0);
        Marked(look).Should().Equal("only");
    }, "c.AddItem \"first\"");

    private static (string Row, double Start)[] Starts(Look look, Control list)
    {
        look.Picture();
        return [.. list.GetVisualDescendants().OfType<ListRowPanel>().Where(row => row.IsEffectivelyVisible).Select(row => (row.Text.Text!, row.Text.Bounds.X))];
    }

    // The folder and the drive beside a text grow with the font.
    [AvaloniaFact]
    public void With_another_font_at_run_time_a_drives_name_begins_beside_its_picture()
    {
        var folder = System.IO.Path.GetTempPath();
        double[] Of(bool atOnce)
        {
            var list = new VBDriveListBox(new VbFiles { ReadFileSystemDrives = () => [new('C', folder), new('D', folder)] }) { Width = 120 };
            AttachedProperties.SetFont(list, new VBFont("MS Sans Serif", atOnce ? 12 : 8.25));
            var window = new Window { Width = 300, Height = 300, Content = new Canvas { Children = { list } } };
            window.Show();
            try
            {
                void Open(bool open)
                {
                    list.IsDropDownOpen = open;
                    Dispatcher.UIThread.RunJobs();
                }
                Open(true);
                if (!atOnce)
                {
                    Open(false);
                    AttachedProperties.SetFont(list, new VBFont("MS Sans Serif", 12));
                    Open(true);
                }
                return [.. list.GetVisualDescendants().OfType<Popup>().Single().Child!.GetVisualDescendants().OfType<ListRowPanel>().Select(row => row.Text.Bounds.X)];
            }
            finally { window.Close(); }
        }
        Of(false).Should().Equal(Of(true)).And.HaveCount(2).And.OnlyContain(x => x > 25);
    }

    [AvaloniaFact]
    public void With_another_font_at_run_time_a_folders_name_begins_beside_its_picture()
    {
        (string Row, double Start)[] Of(bool atOnce)
        {
            (string Row, double Start)[] starts = [];
            Show("DirListBox", 150, 100, "", look =>
            {
                var list = look.Find<VBListBox>();
                Starts(look, list).Should().NotBeEmpty();
                if (!atOnce)
                    AttachedProperties.SetFont(list, new VBFont("MS Sans Serif", 12));
                starts = Starts(look, list);
            }, $"c.Path = \"{System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetTempPath())}\"\n" + (atOnce ? "c.FontSize = 12" : ""));
            return starts;
        }
        var expected = Of(true).ToDictionary(row => row.Row, row => row.Start);
        var both = Of(false).Where(row => expected.ContainsKey(row.Row)).ToArray();
        both.Should().NotBeEmpty().And.OnlyContain(row => row.Start == expected[row.Row] && row.Start > 25);
    }

    [AvaloniaTheory]
    [InlineData(1, 8)]
    [InlineData(1.25, 8)]
    [InlineData(1.5, 8)]
    [InlineData(1.75, 8)]
    [InlineData(1.5, 12)]
    public void An_open_list_has_room_for_eight_whole_rows_at_any_scaling(double scaling, int items) => Show("ComboBox", 90, 21, "Style = 2", look =>
    {
        look.Window.SetRenderScaling(scaling);
        look.Picture();
        var combo = look.Find<VBComboBox>();
        combo.IsDropDownOpen = true;
        look.Picture();
        var scroll = combo.GetVisualDescendants().OfType<Popup>().Single().Child!.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroll.Viewport.Height.Should().BeInRange(104 - 0.01, 104 + 1);
        (scroll.Extent.Height > scroll.Viewport.Height + 0.01).Should().Be(items > 8);
        scroll.Offset.Y.Should().BeApproximately(items > 8 ? 13 * (items - 8) : 0, 0.7, "the last page shows");
    }, $"Dim i: For i = 1 To {items}: c.AddItem i: Next: c.ListIndex = c.ListCount - 1");

    // Less than half of one of the screen's pixels isn't seen.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2)]
    public void The_tails_of_the_letters_stay_in_the_row_at_any_scaling(double scaling) => Show("ListBox", 97, 69, "", look =>
    {
        look.Window.SetRenderScaling(scaling);
        look.Picture();
        var rows = look.Find<VBListBox>().GetVisualDescendants().OfType<ListRowPanel>().ToArray();
        rows.Should().HaveCountGreaterThan(3).And.OnlyContain(row => (CaptionLine.Tails(row.Text, row.Text.Bounds.Y, scaling) - row.Bounds.Height) * scaling < 0.51);
    }, "Dim i: For i = 1 To 9: c.AddItem \"gpy\" & i: Next");

    // Its own Enabled counts and not its container's (measured, #7788).
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(2)]
    public void In_a_disabled_Frame_a_combo_box_looks_as_before(int style) => Show("Frame", 150, 60, "BorderStyle = 0", look =>
    {
        look.Picture();
        var combo = look.Find<VBComboBox>();
        if (style == 2) combo.SelectedIndex = 0;
        var before = look.Picture().Map(0, 0, 150, 40);
        look.Find<VBFrame>().IsEnabled = false;
        look.Picture().Map(0, 0, 150, 40).Should().Equal(before);
        combo.IsEnabled = false;
        look.Picture().Map(0, 0, 150, 40).Should().NotEqual(before);
    }, style == 2 ? "b.AddItem \"HHHH\"" : "", $"Begin VB.ComboBox b\nHeight = 315\nLeft = 0\nStyle = {style}\nTabIndex = 3\n{(style == 0 ? "Text = \"HHHH\"\n" : "")}Top = 0\nWidth = 1500\nEnd");

    // Eight rows at most, with the chosen one first, under the box and as wide as it is.
    [AvaloniaTheory]
    [InlineData(12, 2, 8, 0)]
    [InlineData(12, 10, 8, 6)]
    [InlineData(3, 1, 3, 1)]
    public void An_open_list_shows_eight_rows_from_the_chosen_one(int items, int chosen, int shown, int marked) => Show("ComboBox", 90, 21, "Style = 2", look =>
    {
        var combo = look.Find<VBComboBox>();
        combo.IsDropDownOpen = true;
        look = look.Picture();
        var box = (Border)combo.GetVisualDescendants().OfType<Popup>().Single().Child!;
        box.TranslatePoint(default, combo).Should().Be(new Point(0, 21));
        box.Bounds.Size.Should().Be(new Size(90, 2 + 13 * shown));
        look.Map(0, 21, 3, 1)[0].Should().Be("fff");
        look.Map(1, 22 + 13 * marked, 6, 2).Should().Equal("omomom", "mmmmmm");
        look.Map(1, 22 + 13 * marked + 12, 6, 1).Should().Equal("omomom");
        look.Map(0, 21 + 13 * shown + 1, 3, 1)[0].Should().Be("fff");

        // The bar goes with the mouse, and nothing is chosen by that.
        look.Window.MouseMove(box.TranslatePoint(new Point(30, 1 + 13 * 2 + 5), look.Window)!.Value);
        look = look.Picture();
        look.Map(1, 23 + 13 * 2, 2, 1)[0].Should().Be("mm");
        look.Map(1, 23 + 13 * marked, 2, 1)[0].Should().Be(marked == 2 ? "mm" : "..");
        combo.SelectedIndex.Should().Be(chosen);
    }, $"Dim i: For i = 1 To {items}: c.AddItem \"\": Next: c.ListIndex = {chosen}");

    [AvaloniaFact]
    public void A_Simple_Combo_has_an_edge_round_both_and_shows_the_chosen_one_first() => Show("ComboBox", 97, 77, "Style = 1: Text = \"\"", look =>
    {
        look.Map(0, 0, 5, 3).Should().Equal(SunkenCorner[..3]);
        look.Map(92, 16, 5, 5).Should().Equal(SunkenEnd);
        look.Map(0, 21, 5, 3).Should().Equal("sssss", "sdddd", "sdmmm");
        look.Map(0, 35, 5, 2).Should().Equal("sdmmm", "sd...");
        look.Map(92, 72, 5, 5)[3..].Should().Equal("llll.", ".....");
    }, "Dim i: For i = 1 To 9: c.AddItem \"\": Next: c.ListIndex = 2");
}
