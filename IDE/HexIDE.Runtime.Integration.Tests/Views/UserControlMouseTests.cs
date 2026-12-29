using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A UserControl's own mouse events (#7936). Every expected value is what VB6 SP6 logged for the same press, with real input on 2026-12-23, native and
/// p-code alike: docs/vb6-fidelity-oracle/a-usercontrols-own-mouse-events.md.
/// </summary>
public class UserControlMouseTests
{
    private const string Label = "Begin VB.Label Label1\nBackColor = &H0000FFFF&\nCaption = \"Label1\"\nHeight = 300\nLeft = 120\nTop = 120\nWidth = 900\nEnd\n";
    private const string TextBox = "Begin VB.TextBox Text1\nHeight = 300\nLeft = 1320\nTabIndex = 1\nTop = 120\nWidth = 900\nEnd\n";

    // Where the probe's form had each, with its settings and what's in it.
    private static readonly Dictionary<string, (int Left, int Top, string Settings)> Kinds = new()
    {
        ["Opaque"] = (120, 120, Label + TextBox),
        ["Transparent"] = (2760, 120, "BackStyle = 0\n" + Label),
        ["Disabled"] = (120, 1560, "Enabled = 0\n"),
        ["NoFocus"] = (2760, 1560, "CanGetFocus = 0\n"),
        ["Windowless"] = (5400, 1560, "Windowless = -1\n" + Label),
        ["Pixels"] = (120, 3000, "ScaleHeight = 80\nScaleMode = 3\nScaleWidth = 160\n"),
    };

    // The control, whether it's the first press on it since the focus was in Text2, the input in twips on the form, and what was raised but for the focus
    // events, whose order inside a UserControl is #8063.
    public static TheoryData<string, bool, string, string> Rows => new()
    {
        // Opaque
        { "Opaque", true, "move 1020,1020",
            "own MouseMove 0 900,900" },
        { "Opaque", true, "click 1020,1020 Left 1",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Opaque", false, "click 1020,1020 Right 1",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Opaque", false, "click 1020,1020 Middle 1",
            "own MouseDown 4 900,900; own MouseUp 4 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Opaque", false, "click 1020,1020 Left 2",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900" },
        { "Opaque", false, "click 1020,1020 Left 3",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900; own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Opaque", false, "click 1020,1020 Right 2",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 2 900,900" },
        { "Opaque", true, "click 420,320 Left 1",
            "Label1 MouseDown 1 180,75; Label1 MouseUp 1 180,75; Label1 Click; Label1 MouseMove 0 180,75" },
        { "Opaque", false, "drag 1020,1020 420,320",
            "own MouseDown 1 900,900; own MouseMove 1 300,195; own MouseUp 1 300,195; Label1 MouseMove 0 180,75" },
        { "Opaque", false, "drag 420,320 1020,1020",
            "Label1 MouseDown 1 180,75; Label1 MouseMove 1 780,780; Label1 MouseUp 1 780,780; own MouseMove 0 900,900" },
        { "Opaque", false, "click 135,135 Left 1",
            "own MouseDown 1 15,15; own MouseUp 1 15,15; own Click; raised Click; own MouseMove 0 15,15" },
        { "Opaque", false, "drag 1020,1020 1620,1170",
            "own MouseDown 1 900,900; own MouseMove 1 1500,1050; own MouseUp 1 1500,1050; own Click; raised Click; own MouseMove 0 1500,1050" },
        { "Opaque", false, "drag 1020,1020 8400,4900",
            "own MouseDown 1 900,900; own MouseMove 1 8280,4785; own MouseUp 1 8280,4785; form MouseMove 0 8400,4905" },
        { "Opaque", false, "drag 8400,4900 1020,1020",
            "form MouseDown 1 8400,4905; form MouseMove 1 1020,1020; form MouseUp 1 1020,1020; own MouseMove 0 900,900" },
        // Transparent
        { "Transparent", true, "move 3660,1020",
            "form MouseMove 0 3660,1020" },
        { "Transparent", true, "click 3660,1020 Left 1",
            "form MouseDown 1 3660,1020; form MouseUp 1 3660,1020; form Click; form MouseMove 0 3660,1020" },
        { "Transparent", false, "click 3660,1020 Right 1",
            "form MouseDown 2 3660,1020; form MouseUp 2 3660,1020; form Click; form MouseMove 0 3660,1020" },
        { "Transparent", false, "click 3660,1020 Middle 1",
            "form MouseDown 4 3660,1020; form MouseUp 4 3660,1020; form Click; form MouseMove 0 3660,1020" },
        { "Transparent", false, "click 3660,1020 Left 2",
            "form MouseDown 1 3660,1020; form MouseUp 1 3660,1020; form Click; form MouseMove 0 3660,1020; form DblClick; form MouseUp 1 3660,1020" },
        { "Transparent", false, "click 3660,1020 Left 3",
            "form MouseDown 1 3660,1020; form MouseUp 1 3660,1020; form Click; form MouseMove 0 3660,1020; form DblClick; form MouseUp 1 3660,1020; form MouseDown 1 3660,1020; form MouseUp 1 3660,1020; form Click; form MouseMove 0 3660,1020" },
        { "Transparent", false, "click 3660,1020 Right 2",
            "form MouseDown 2 3660,1020; form MouseUp 2 3660,1020; form Click; form MouseMove 0 3660,1020; form DblClick; form MouseUp 2 3660,1020" },
        { "Transparent", true, "click 3060,320 Left 1",
            "Label1 MouseDown 1 180,75; Label1 MouseUp 1 180,75; Label1 Click; Label1 MouseMove 0 180,75" },
        { "Transparent", false, "drag 3660,1020 3060,320",
            "form MouseDown 1 3660,1020; form MouseMove 1 3060,315; form MouseUp 1 3060,315; Label1 MouseMove 0 180,75" },
        { "Transparent", false, "drag 3060,320 3660,1020",
            "Label1 MouseDown 1 180,75; Label1 MouseMove 1 780,780; Label1 MouseUp 1 780,780; form MouseMove 0 3660,1020" },
        { "Transparent", false, "drag 3660,1020 4260,1170",
            "form MouseDown 1 3660,1020; form MouseMove 1 4260,1170; form MouseUp 1 4260,1170; form Click; form MouseMove 0 4260,1170" },
        { "Transparent", false, "drag 3660,1020 8400,4900",
            "form MouseDown 1 3660,1020; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        { "Transparent", false, "drag 8400,4900 3660,1020",
            "form MouseDown 1 8400,4905; form MouseMove 1 3660,1020; form MouseUp 1 3660,1020; form Click; form MouseMove 0 3660,1020" },
        // Disabled
        { "Disabled", true, "move 1020,2460",
            "form MouseMove 0 1020,2460" },
        { "Disabled", true, "click 1020,2460 Left 1",
            "form MouseDown 1 1020,2460; form MouseUp 1 1020,2460; form Click; form MouseMove 0 1020,2460" },
        { "Disabled", false, "click 1020,2460 Right 1",
            "form MouseDown 2 1020,2460; form MouseUp 2 1020,2460; form Click; form MouseMove 0 1020,2460" },
        { "Disabled", false, "click 1020,2460 Middle 1",
            "form MouseDown 4 1020,2460; form MouseUp 4 1020,2460; form Click; form MouseMove 0 1020,2460" },
        { "Disabled", false, "click 1020,2460 Left 2",
            "form MouseDown 1 1020,2460; form MouseUp 1 1020,2460; form Click; form MouseMove 0 1020,2460; form DblClick; form MouseUp 1 1020,2460" },
        { "Disabled", false, "click 1020,2460 Left 3",
            "form MouseDown 1 1020,2460; form MouseUp 1 1020,2460; form Click; form MouseMove 0 1020,2460; form DblClick; form MouseUp 1 1020,2460; form MouseDown 1 1020,2460; form MouseUp 1 1020,2460; form Click; form MouseMove 0 1020,2460" },
        { "Disabled", false, "click 1020,2460 Right 2",
            "form MouseDown 2 1020,2460; form MouseUp 2 1020,2460; form Click; form MouseMove 0 1020,2460; form DblClick; form MouseUp 2 1020,2460" },
        { "Disabled", false, "drag 1020,2460 1620,2610",
            "form MouseDown 1 1020,2460; form MouseMove 1 1620,2610; form MouseUp 1 1620,2610; form Click; form MouseMove 0 1620,2610" },
        { "Disabled", false, "drag 1020,2460 8400,4900",
            "form MouseDown 1 1020,2460; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        { "Disabled", false, "drag 8400,4900 1020,2460",
            "form MouseDown 1 8400,4905; form MouseMove 1 1020,2460; form MouseUp 1 1020,2460; form Click; form MouseMove 0 1020,2460" },
        // NoFocus
        { "NoFocus", true, "move 3660,2460",
            "own MouseMove 0 900,900" },
        { "NoFocus", true, "click 3660,2460 Left 1",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "NoFocus", false, "click 3660,2460 Right 1",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "NoFocus", false, "click 3660,2460 Middle 1",
            "own MouseDown 4 900,900; own MouseUp 4 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "NoFocus", false, "click 3660,2460 Left 2",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900" },
        { "NoFocus", false, "click 3660,2460 Left 3",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900; own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "NoFocus", false, "click 3660,2460 Right 2",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 2 900,900" },
        { "NoFocus", false, "drag 3660,2460 4260,2610",
            "own MouseDown 1 900,900; own MouseMove 1 1500,1050; own MouseUp 1 1500,1050; own Click; raised Click; own MouseMove 0 1500,1050" },
        { "NoFocus", false, "drag 3660,2460 8400,4900",
            "own MouseDown 1 900,900; own MouseMove 1 5640,3345; own MouseUp 1 5640,3345; form MouseMove 0 8400,4905" },
        { "NoFocus", false, "drag 8400,4900 3660,2460",
            "form MouseDown 1 8400,4905; form MouseMove 1 3660,2460; form MouseUp 1 3660,2460; own MouseMove 0 900,900" },
        // Windowless
        { "Windowless", true, "move 6300,2460",
            "own MouseMove 0 900,900" },
        { "Windowless", true, "click 6300,2460 Left 1",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Windowless", false, "click 6300,2460 Right 1",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Windowless", false, "click 6300,2460 Middle 1",
            "own MouseDown 4 900,900; own MouseUp 4 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Windowless", false, "click 6300,2460 Left 2",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900" },
        { "Windowless", false, "click 6300,2460 Left 3",
            "own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 1 900,900; own MouseDown 1 900,900; own MouseUp 1 900,900; own Click; raised Click; own MouseMove 0 900,900" },
        { "Windowless", false, "click 6300,2460 Right 2",
            "own MouseDown 2 900,900; own MouseUp 2 900,900; own Click; raised Click; own MouseMove 0 900,900; own DblClick; own MouseUp 2 900,900" },
        { "Windowless", true, "click 5700,1760 Left 1",
            "Label1 MouseDown 1 180,75; Label1 MouseUp 1 180,75; Label1 Click; Label1 MouseMove 0 180,75" },
        { "Windowless", false, "drag 6300,2460 5700,1760",
            "own MouseDown 1 900,900; own MouseMove 1 300,195; own MouseUp 1 300,195; Label1 MouseMove 0 180,75" },
        { "Windowless", false, "drag 5700,1760 6300,2460",
            "Label1 MouseDown 1 180,75; Label1 MouseMove 1 780,780; Label1 MouseUp 1 780,780; own MouseMove 0 900,900" },
        { "Windowless", false, "drag 6300,2460 6900,2610",
            "own MouseDown 1 900,900; own MouseMove 1 1500,1050; own MouseUp 1 1500,1050; own Click; raised Click; own MouseMove 0 1500,1050" },
        { "Windowless", false, "drag 6300,2460 8400,4900",
            "own MouseDown 1 900,900; own MouseMove 1 3000,3345; own MouseUp 1 3000,3345; form MouseMove 0 8400,4905" },
        { "Windowless", false, "drag 8400,4900 6300,2460",
            "form MouseDown 1 8400,4905; form MouseMove 1 6300,2460; form MouseUp 1 6300,2460; own MouseMove 0 900,900" },
        // Pixels
        { "Pixels", true, "move 1020,3900",
            "own MouseMove 0 60,60" },
        { "Pixels", true, "click 1020,3900 Left 1",
            "own MouseDown 1 60,60; own MouseUp 1 60,60; own Click; raised Click; own MouseMove 0 60,60" },
        { "Pixels", false, "click 1020,3900 Right 1",
            "own MouseDown 2 60,60; own MouseUp 2 60,60; own Click; raised Click; own MouseMove 0 60,60" },
        { "Pixels", false, "click 1020,3900 Middle 1",
            "own MouseDown 4 60,60; own MouseUp 4 60,60; own Click; raised Click; own MouseMove 0 60,60" },
        { "Pixels", false, "click 1020,3900 Left 2",
            "own MouseDown 1 60,60; own MouseUp 1 60,60; own Click; raised Click; own MouseMove 0 60,60; own DblClick; own MouseUp 1 60,60" },
        { "Pixels", false, "click 1020,3900 Left 3",
            "own MouseDown 1 60,60; own MouseUp 1 60,60; own Click; raised Click; own MouseMove 0 60,60; own DblClick; own MouseUp 1 60,60; own MouseDown 1 60,60; own MouseUp 1 60,60; own Click; raised Click; own MouseMove 0 60,60" },
        { "Pixels", false, "click 1020,3900 Right 2",
            "own MouseDown 2 60,60; own MouseUp 2 60,60; own Click; raised Click; own MouseMove 0 60,60; own DblClick; own MouseUp 2 60,60" },
        { "Pixels", false, "drag 1020,3900 1620,4050",
            "own MouseDown 1 60,60; own MouseMove 1 100,70; own MouseUp 1 100,70; own Click; raised Click; own MouseMove 0 100,70" },
        { "Pixels", false, "drag 1020,3900 8400,4900",
            "own MouseDown 1 60,60; own MouseMove 1 552,127; own MouseUp 1 552,127; form MouseMove 0 8400,4905" },
        { "Pixels", false, "drag 8400,4900 1020,3900",
            "form MouseDown 1 8400,4905; form MouseMove 1 1020,3900; form MouseUp 1 1020,3900; own MouseMove 0 60,60" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Rows))]
    public void A_UserControl_raises_its_own_mouse_events_where_VB6_does(string kind, bool first, string input, string expected)
    {
        var (left, top, settings) = Kinds[kind];
        using var run = new UserControlKeyTests.Run(BuildForm(left, top, settings), activate: true);
        run.Window.Width = 600;
        run.Window.Height = 400;
        Dispatcher.UIThread.RunJobs();
        // Far enough from the presses to come that it's no first half of a double click.
        if (!first)
            Drive(run, $"click {left + 1500},{top + 900} Left 1");
        Drive(run, input);

        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be(expected);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
    }

    // On another form, with more on it: what c1's handler does (1 moves it away, 2 makes it transparent and 3 hides it, in Click, and 4 to 6 hide, move and
    // turn it in MouseDown), the input, what was raised, and the form's ActiveControl after. VB6 has one more MouseMove for a control that moves, hides or
    // turns while it's pressed, and sometimes one more for the form: a later probe's came and went between two builds of one program. Those are left out. Where the focus goes from a hidden control is #7978's.
    public static TheoryData<int, string, string, string> MoreRows => new()
    {
        // drag from the control onto its Label
        { 0, "drag 420,2300 540,390", "own MouseDown 1 300,2175; own MouseMove 1 420,270; own MouseUp 1 420,270; in Label1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its Label
        { 0, "drag 5400,6600 540,4830", "form MouseDown 1 5400,6600; form MouseMove 1 540,4830; form MouseUp 1 540,4830; form Label1 MouseMove 0 300,150", "Text2" },
        // drag from the control onto its TextBox
        { 0, "drag 420,2300 1740,390", "own MouseDown 1 300,2175; own MouseMove 1 1620,270; own MouseUp 1 1620,270; in Text1 MouseMove 0 270,120", "o1" },
        // drag from the form onto its TextBox
        { 0, "drag 5400,6600 1740,4830", "form MouseDown 1 5400,6600; form MouseMove 1 1740,4830; form MouseUp 1 1740,4830; form Text1 MouseMove 0 270,120", "Text2" },
        // drag from the control onto its CheckBox
        { 0, "drag 420,2300 540,870", "own MouseDown 1 300,2175; own MouseMove 1 420,750; own MouseUp 1 420,750; in Check1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its CheckBox
        { 0, "drag 5400,6600 540,5310", "form MouseDown 1 5400,6600; form MouseMove 1 540,5310; form MouseUp 1 540,5310; form Check1 MouseMove 0 300,150", "Text2" },
        // drag from the control onto its OptionButton
        { 0, "drag 420,2300 1740,870", "own MouseDown 1 300,2175; own MouseMove 1 1620,750; own MouseUp 1 1620,750; in Option1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its OptionButton
        { 0, "drag 5400,6600 1740,5310", "form MouseDown 1 5400,6600; form MouseMove 1 1740,5310; form MouseUp 1 1740,5310; form Option1 MouseMove 0 300,150", "Text2" },
        // drag from the control onto its ListBox
        { 0, "drag 420,2300 540,1350", "own MouseDown 1 300,2175; own MouseMove 1 420,1230; own MouseUp 1 420,1230; in List1 MouseMove 0 270,120", "o1" },
        // drag from the form onto its ListBox
        { 0, "drag 5400,6600 540,5790", "form MouseDown 1 5400,6600; form MouseMove 1 540,5790; form MouseUp 1 540,5790; form List1 MouseMove 0 270,120", "Text2" },
        // drag from the control onto its HScrollBar
        { 0, "drag 420,2300 1740,1350", "own MouseDown 1 300,2175; own MouseMove 1 1620,1230; own MouseUp 1 1620,1230", "o1" },
        // drag from the form onto its HScrollBar
        { 0, "drag 5400,6600 1740,5790", "form MouseDown 1 5400,6600; form MouseMove 1 1740,5790; form MouseUp 1 1740,5790", "Text2" },
        // drag from the control onto its ComboBox
        { 0, "drag 420,2300 1740,1770", "own MouseDown 1 300,2175; own MouseMove 1 1620,1650; own MouseUp 1 1620,1650", "o1" },
        // drag from the form onto its ComboBox
        { 0, "drag 5400,6600 1740,6210", "form MouseDown 1 5400,6600; form MouseMove 1 1740,6210; form MouseUp 1 1740,6210", "Text2" },
        // drag from the control onto its CommandButton
        { 0, "drag 420,2300 2940,390", "own MouseDown 1 300,2175; own MouseMove 1 2820,270; own MouseUp 1 2820,270; in Command1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its CommandButton
        { 0, "drag 5400,6600 2940,4830", "form MouseDown 1 5400,6600; form MouseMove 1 2940,4830; form MouseUp 1 2940,4830; form Command1 MouseMove 0 300,150", "Text2" },
        // drag from the control onto its Frame
        { 0, "drag 420,2300 2940,870", "own MouseDown 1 300,2175; own MouseMove 1 2820,750; own MouseUp 1 2820,750; in Frame1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its Frame
        { 0, "drag 5400,6600 2940,5310", "form MouseDown 1 5400,6600; form MouseMove 1 2940,5310; form MouseUp 1 2940,5310; form Frame1 MouseMove 0 300,150", "Text2" },
        // drag from the control onto its PictureBox
        { 0, "drag 420,2300 2940,1350", "own MouseDown 1 300,2175; own MouseMove 1 2820,1230; own MouseUp 1 2820,1230; in Picture1 MouseMove 0 270,120", "o1" },
        // drag from the form onto its PictureBox
        { 0, "drag 5400,6600 2940,5790", "form MouseDown 1 5400,6600; form MouseMove 1 2940,5790; form MouseUp 1 2940,5790; form Picture1 MouseMove 0 270,120", "Text2" },
        // drag from the control onto its Image
        { 0, "drag 420,2300 2940,1770", "own MouseDown 1 300,2175; own MouseMove 1 2820,1650; own MouseUp 1 2820,1650; in Image1 MouseMove 0 300,150", "o1" },
        // drag from the form onto its Image
        { 0, "drag 5400,6600 2940,6210", "form MouseDown 1 5400,6600; form MouseMove 1 2940,6210; form MouseUp 1 2940,6210; form Image1 MouseMove 0 300,150", "Text2" },
        // transparent, move over its disabled Label
        { 0, "move 4260,390", "t own MouseMove 0 420,270", "Text2" },
        // transparent, click on its disabled Label
        { 0, "click 4260,390 Left 1", "t own MouseDown 1 420,270; t own MouseUp 1 420,270; t own Click; t own MouseMove 0 420,270", "t1" },
        // transparent, move over its Shape
        { 0, "move 5400,390", "t own MouseMove 0 1560,270", "Text2" },
        // transparent, click on its Shape
        { 0, "click 5400,390 Left 1", "t own MouseDown 1 1560,270; t own MouseUp 1 1560,270; t own Click; t own MouseMove 0 1560,270", "t1" },
        // transparent, move over the Shape it loaded
        { 0, "move 5400,960", "t own MouseMove 0 1560,840", "Text2" },
        // transparent, click on the Shape it loaded
        { 0, "click 5400,960 Left 1", "t own MouseDown 1 1560,840; t own MouseUp 1 1560,840; t own Click; t own MouseMove 0 1560,840", "t1" },
        // transparent, click inside its Shape without a fill (measured), and on the line of it (not measured)
        { 0, "click 6030,390 Left 1", "form MouseDown 1 6030,390; form MouseUp 1 6030,390; form Click; form MouseMove 0 6030,390", "Text2" },
        { 0, "click 5880,390 Left 1", "t own MouseDown 1 2040,270; t own MouseUp 1 2040,270; t own Click; t own MouseMove 0 2040,270", "t1" },
        // transparent, click in its filled circle, and in the corner beside it (not measured)
        { 0, "click 6030,975 Left 1", "t own MouseDown 1 2190,855; t own MouseUp 1 2190,855; t own Click; t own MouseMove 0 2190,855", "t1" },
        { 0, "click 5895,840 Left 1", "form MouseDown 1 5895,840; form MouseUp 1 5895,840; form Click; form MouseMove 0 5895,840", "Text2" },
        // transparent, move over nothing of it
        { 0, "move 4260,960", "form MouseMove 0 4260,960", "Text2" },
        // transparent, click on nothing of it
        { 0, "click 4260,960 Left 1", "form MouseDown 1 4260,960; form MouseUp 1 4260,960; form Click; form MouseMove 0 4260,960", "Text2" },
        // transparent, drag from its Shape onto its disabled Label
        { 0, "drag 5400,390 4260,390", "t own MouseDown 1 1560,270; t own MouseMove 1 420,270; t own MouseUp 1 420,270; t own Click; t own MouseMove 0 420,270", "t1" },
        // moves away in Click
        { 1, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 900,900; c own Click; form MouseMove 0 7260,1020", "c1" },
        // turns transparent in Click
        { 2, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 900,900; c own Click; form MouseMove 0 7260,1020", "c1" },
        // hides in Click
        { 3, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 900,900; c own Click; form MouseMove 0 7260,1020", "" },
        // hides in MouseDown
        { 4, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 900,900; form MouseMove 0 7260,1020", "" },
        // moves away in MouseDown
        { 5, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 -1740,-480; form MouseMove 0 7260,1020", "c1" },
        // turns transparent in MouseDown
        { 6, "click 7260,1020 Left 1", "c own MouseDown 1 900,900; c own MouseUp 1 900,900; form MouseMove 0 7260,1020", "c1" },
        // press d1, release where d2 covers it
        { 0, "drag 420,3000 1800,3300", "d1 own MouseDown 1 300,300; d1 own MouseMove 1 1680,600; d1 own MouseUp 1 1680,600; d2 own MouseMove 0 480,300", "d1" },
        // press d2, release on d1
        { 0, "drag 1800,3300 420,3000", "d2 own MouseDown 1 480,300; d2 own MouseMove 1 -900,0; d2 own MouseUp 1 -900,0; d1 own MouseMove 0 300,300", "d2" },
        // click where both are
        { 0, "click 1800,3300 Left 1", "d2 own MouseDown 1 480,300; d2 own MouseUp 1 480,300; d2 own Click; d2 own MouseMove 0 480,300", "d2" },
        // click in e1(0)
        { 0, "click 5100,3600 Left 1", "e0 own MouseDown 1 60,60; e0 own MouseUp 1 60,60; e0 own Click; e0 own MouseMove 0 60,60", "e1" },
        // click in the loaded e1(1)
        { 0, "click 7800,3600 Left 1", "e1 own MouseDown 1 60,60; e1 own MouseUp 1 60,60; e1 own Click; e1 own MouseMove 0 60,60", "e1" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(MoreRows))]
    public async Task The_release_goes_to_what_is_under_the_pointer_by_then(int mode, string input, string expected, string active)
    {
        using var run = new UserControlKeyTests.Run(BuildMore(), activate: true);
        run.Window.Width = 840;
        run.Window.Height = 480;
        await run.Code($"d1.Tagged = \"d1\"\nd2.Tagged = \"d2\"\ne1(0).Tagged = \"e0\"\nLoad e1(1)\ne1(1).Tagged = \"e1\"\ne1(1).Move 6900, 2700\ne1(1).Visible = True\nd2.ZOrder 0\nText2.SetFocus\nc1.Mode = {mode}");
        Dispatcher.UIThread.RunJobs();
        Drive(run, input);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be(expected);
        if (active != "")
            Focused(run).Should().Be(active);
    }

    // VB6 has it on both lists of files too, and not on a DriveListBox. Its X and Y there count from inside the list's edge, and HexIDE's from its corner still.
    [AvaloniaTheory]
    [InlineData("DirListBox", "Dir1", true)]
    [InlineData("FileListBox", "File1", true)]
    [InlineData("DriveListBox", "Drive1", false)]
    public void A_release_over_a_list_of_files_moves_it(string kind, string name, bool moves)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, $"VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 6000\nClientHeight = 4500\nBegin VB.{kind} {name}\nHeight = 930\nLeft = 120\nTop = 120\nWidth = 1000\nEnd\nEnd\n"
            + "Attribute VB_Name = \"Form1\"\n" + Mouse("Form", "form") + (moves ? $"Private Sub {name}_MouseMove(Button As Integer, Shift As Integer, X As Single, Y As Single)\nDebug.Print \"over it \" & Button\nEnd Sub\n" : ""),
            new UserControlKeyTests.Sink())!;
        project.AddForm(form);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Window.Width = 400;
        run.Window.Height = 300;
        Drive(run, "drag 3000,3000 420,270");

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be("form MouseDown 1 3000,3000; form MouseMove 1 420,270; form MouseUp 1 420,270" + (moves ? "; over it 0" : ""));
    }

    // The form's control that has the focus, or that holds the one that has it.
    internal static string? Focused(UserControlKeyTests.Run run)
    {
        string? name = null;
        for (var visual = run.Window.FocusManager!.GetFocusedElement() as Visual; visual is not null; visual = visual.GetVisualParent())
            if (visual is Control control && VBProps.GetName(control) is { } found)
                name = found;
        return name;
    }

    private static readonly (string Kind, string Name, int Left, int Top, int Height)[] Every =
    [
        ("Label", "Label1", 120, 120, 300), ("TextBox", "Text1", 1320, 120, 300), ("CheckBox", "Check1", 120, 600, 300), ("OptionButton", "Option1", 1320, 600, 300),
        ("ListBox", "List1", 120, 1080, 600), ("HScrollBar", "HScroll1", 1320, 1080, 255), ("ComboBox", "Combo1", 1320, 1500, 315), ("CommandButton", "Command1", 2520, 120, 300),
        ("Frame", "Frame1", 2520, 600, 300), ("PictureBox", "Picture1", 2520, 1080, 300), ("Image", "Image1", 2520, 1500, 300),
    ];

    private static string EveryKind(int left, int top) => string.Concat(Every.Select((c, i) =>
        $"Begin VB.{c.Kind} {c.Name}\n{(c.Kind == "Image" ? "BorderStyle = 1\n" : $"TabIndex = {i}\n")}Height = {c.Height}\nLeft = {c.Left + left}\nTop = {c.Top + top}\nWidth = 900\nEnd\n"));

    private static string EveryMouse(string shown) => string.Concat(Every.Where(c => c.Kind is not ("HScrollBar" or "ComboBox")).Select(c =>
        c.Kind is "CommandButton" or "CheckBox" ? Mouse(c.Name, shown + c.Name).Split($"Private Sub {c.Name}_DblClick")[0] : Mouse(c.Name, shown + c.Name)));

    private static FormDefinition BuildMore()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        void Add(string name, int width, int height, string contents, string code)
        {
            code = $"Attribute VB_Name = \"{name}\"\n{code}";
            var control = new FormDeserializer().Deserialize(project, $"VERSION 5.00\nBegin VB.UserControl {name}\nClientHeight = {height}\nClientWidth = {width}\n{contents}End\n{code}",
                new UserControlKeyTests.Sink(), extraComponents: registry)!;
            var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
            module.UpdateCode(code);
            module.UpdateFormPart(control);
            project.AddModule(module);
            registry[$"P.{name}"] = UserControlComponentClass.ForModule($"P.{name}", control, registry);
        }
        Add("UCo", 3600, 2400, EveryKind(0, 0), Mouse("UserControl", "own") + EveryMouse("in "));
        Add("UCt", 2400, 1200, "BackStyle = 0\nBegin VB.Label Label1\nEnabled = 0\nHeight = 300\nLeft = 120\nTop = 120\nWidth = 900\nEnd\n"
            + "Begin VB.Shape Sh\nFillStyle = 0\nHeight = 300\nIndex = 0\nLeft = 1320\nTop = 120\nWidth = 600\nEnd\n"
            + "Begin VB.Shape Hollow\nHeight = 300\nLeft = 2040\nTop = 120\nWidth = 300\nEnd\nBegin VB.Shape Round\nFillStyle = 0\nHeight = 300\nLeft = 2040\nShape = 3\nTop = 705\nWidth = 300\nEnd\n",
            Mouse("UserControl", "t own") + Mouse("Label1", "t Label1") + "Private Sub UserControl_Show()\nLoad Sh(1)\nSh(1).Move 1320, 700\nSh(1).Visible = True\nEnd Sub\n");
        Add("UCc", 2400, 1200, "", "Public Mode As Integer\n" + Mouse("UserControl", "c own",
                "If Mode = 1 Then Extender.Move 9000, 1500\nIf Mode = 2 Then UserControl.BackStyle = 0\nIf Mode = 3 Then Extender.Visible = False\n")
            .Replace("\"c own MouseDown \" & Button & \" \" & X & \",\" & Y\n", "\"c own MouseDown \" & Button & \" \" & X & \",\" & Y\n"
                + "If Mode = 4 Then Extender.Visible = False\nIf Mode = 5 Then Extender.Move 9000, 1500\nIf Mode = 6 Then UserControl.BackStyle = 0\n"));
        Add("UCd", 2400, 1200, "", "Public Tagged As String\n" + Mouse("UserControl", "@").Replace("\"@ ", "Tagged & \" own "));
        Add("UCe", 2400, 1200, "ScaleHeight = 80\nScaleMode = 0\nScaleWidth = 160\n", "Public Tagged As String\n" + Mouse("UserControl", "@").Replace("\"@ ", "Tagged & \" own "));
        string Placed(string kind, string name, int left, int top, int width, int height, int tab, string index = "") =>
            $"Begin P.{kind} {name}\nHeight = {height}\n{index}Left = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = {width}\nEnd\n";
        var form = new FormDeserializer().Deserialize(project, "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 12600\nClientHeight = 7200\n"
            + Placed("UCo", "o1", 120, 120, 3600, 2400, 20) + Placed("UCt", "t1", 3840, 120, 2400, 1200, 21) + Placed("UCc", "c1", 6360, 120, 2400, 1200, 22)
            + Placed("UCd", "d1", 120, 2700, 2400, 1200, 23) + Placed("UCd", "d2", 1320, 3000, 2400, 1200, 24) + Placed("UCe", "e1", 4200, 2700, 2400, 1200, 25, "Index = 0\n")
            + "Begin VB.TextBox Text2\nHeight = 300\nLeft = 10800\nTabIndex = 26\nTop = 6600\nWidth = 900\nEnd\n" + EveryKind(120, 4560)
            + "End\nAttribute VB_Name = \"Form1\"\n" + Mouse("Form", "form") + EveryMouse("form "), new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }

    /// <summary>"move x,y", "click x,y button times" or "drag x,y x,y", in twips on the form. Only what the input itself raises is left printed.</summary>
    internal static void Drive(UserControlKeyTests.Run run, string input)
    {
        var words = input.Split(' ');
        var at = At(words[1]);
        if (words[0] != "move")
            run.Window.MouseMove(at);
        Dispatcher.UIThread.RunJobs();
        run.Lib.Printed.Clear();
        if (words[0] == "move")
            run.Window.MouseMove(at);
        else if (words[0] == "click")
            for (var i = 0; i < int.Parse(words[3], CultureInfo.InvariantCulture); i++)
            {
                run.Window.MouseDown(at, Enum.Parse<MouseButton>(words[2]));
                Dispatcher.UIThread.RunJobs();
                run.Window.MouseUp(at, Enum.Parse<MouseButton>(words[2]));
                Dispatcher.UIThread.RunJobs();
            }
        else
        {
            run.Window.MouseDown(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            run.Window.MouseMove(At(words[2]), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            run.Window.MouseUp(At(words[2]), MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();
    }

    // The pixel a twip is in, as SetCursorPos took it.
    private static Point At(string twips)
    {
        var xy = twips.Split(',');
        return new Point(Math.Round(double.Parse(xy[0], CultureInfo.InvariantCulture) / 15), Math.Round(double.Parse(xy[1], CultureInfo.InvariantCulture) / 15));
    }

    private static FormDefinition BuildForm(int left, int top, string settings)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        var code = "Attribute VB_Name = \"Dial\"\nPublic Event Click()\n" + Mouse("UserControl", "own", "RaiseEvent Click\n")
            + (settings.Contains("Label1") ? Mouse("Label1", "Label1") : "")
            + (settings.Contains("Text1") ? Mouse("Text1", "Text1") : "");
        var control = new FormDeserializer().Deserialize(project,
            $"VERSION 5.00\nBegin VB.UserControl Dial\nClientHeight = 1200\nClientWidth = 2400\n{settings}End\n{code}",
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        var module = new ModuleDefinition(project, "Dial", ModuleKind.UserControl);
        module.UpdateCode(code);
        module.UpdateFormPart(control);
        project.AddModule(module);
        registry["P.Dial"] = UserControlComponentClass.ForModule("P.Dial", control, registry);
        var form = new FormDeserializer().Deserialize(project,
            "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 9000\nClientHeight = 6000\n"
            + "Begin VB.TextBox Text2\nHeight = 300\nLeft = 5400\nTabIndex = 0\nTop = 4800\nWidth = 900\nEnd\n"
            + $"Begin P.Dial d1\nHeight = 1200\nLeft = {left}\nTabIndex = 1\nTop = {top}\nWidth = 2400\nEnd\n"
            + "End\nAttribute VB_Name = \"Form1\"\n" + Mouse("Form", "form")
            + "Private Sub d1_Click()\nDebug.Print \"raised Click\"\nEnd Sub\n",
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }

    internal static string Mouse(string prefix, string shown, string click = "")
    {
        var code = new StringBuilder();
        foreach (var name in (string[])["MouseDown", "MouseUp", "MouseMove"])
            code.Append($"Private Sub {prefix}_{name}(Button As Integer, Shift As Integer, X As Single, Y As Single)\nDebug.Print \"{shown} {name} \" & Button & \" \" & X & \",\" & Y\nEnd Sub\n");
        return code.Append($"Private Sub {prefix}_Click()\nDebug.Print \"{shown} Click\"\n{click}End Sub\nPrivate Sub {prefix}_DblClick()\nDebug.Print \"{shown} DblClick\"\nEnd Sub\n").ToString();
    }
}
