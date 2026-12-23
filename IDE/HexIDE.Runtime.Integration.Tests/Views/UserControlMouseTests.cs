using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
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
