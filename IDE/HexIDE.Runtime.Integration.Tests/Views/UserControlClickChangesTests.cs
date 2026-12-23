using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A click on a UserControl that changes what's under the pointer, in its Click or its MouseUp, and clicks on what a transparent one holds (#7936). Each row
/// is what VB6 SP6 raised for a real click on 2026-12-23, native and p-code alike: what the form runs first, the point in twips, the events, and the form's
/// ActiveControl after, but for a control that hides, whose focus is #7978's (docs/vb6-fidelity-oracle/a-usercontrols-own-mouse-events.md). VB6 sent the last
/// MouseMove twice in two rows.
/// </summary>
public class UserControlClickChangesTests
{
    public static TheoryData<string, string, string, string, string> Rows => new()
    {
        { "windowless, no HitTest, click on its Label", "", "420,390", "form MouseDown 1 420,390; form MouseUp 1 420,390; form Click; form MouseMove 0 420,390", "Text2" },
        { "windowless, no HitTest, click on its filled Shape", "", "1740,390", "form MouseDown 1 1740,390; form MouseUp 1 1740,390; form Click; form MouseMove 0 1740,390", "Text2" },
        { "windowless, no HitTest, click on its open Shape", "", "1740,810", "form MouseDown 1 1740,810; form MouseUp 1 1740,810; form Click; form MouseMove 0 1740,810", "Text2" },
        { "windowless, no HitTest, click on its Image", "", "540,810", "form MouseDown 1 540,810; form MouseUp 1 540,810; form Click; form MouseMove 0 540,810", "Text2" },
        { "windowless, no HitTest, click on nothing of it", "", "2220,1110", "form MouseDown 1 2220,1110; form MouseUp 1 2220,1110; form Click; form MouseMove 0 2220,1110", "Text2" },
        { "windowless, HitTest says 3, click on its Label", "", "5580,390", "c Label1 MouseDown 1 180,150; c Label1 MouseUp 1 180,150; c Label1 Click; c Label1 MouseMove 0 180,150", "c1" },
        { "windowless, HitTest says 3, click on its filled Shape", "", "6900,390", "c own MouseDown 1 1620,270; c own MouseUp 1 1620,270; c own Click; c own MouseMove 0 1620,270", "c1" },
        { "windowless, HitTest says 3, click on its open Shape", "", "6900,810", "c own MouseDown 1 1620,690; c own MouseUp 1 1620,690; c own Click; c own MouseMove 0 1620,690", "c1" },
        { "windowless, HitTest says 3, click on its Image", "", "5700,810", "c Image1 MouseDown 1 300,150; c Image1 MouseUp 1 300,150; c Image1 Click; c Image1 MouseMove 0 300,150", "c1" },
        { "windowless, HitTest says 3, click on nothing of it", "", "7380,1110", "c own MouseDown 1 2100,990; c own MouseUp 1 2100,990; c own Click; c own MouseMove 0 2100,990", "c1" },
        { "with a window, click on its Label", "", "8160,390", "t Label1 MouseDown 1 180,150; t Label1 MouseUp 1 180,150; t Label1 Click; t Label1 MouseMove 0 180,150", "t1" },
        { "with a window, click on its filled Shape", "", "9480,390", "t own MouseDown 1 1620,270; t own MouseUp 1 1620,270; t own Click; t own MouseMove 0 1620,270", "t1" },
        { "with a window, click on its open Shape", "", "9480,810", "form MouseDown 1 9480,810; form MouseUp 1 9480,810; form Click; form MouseMove 0 9480,810", "Text2" },
        { "with a window, click on its Image", "", "8280,810", "t Image1 MouseDown 1 300,150; t Image1 MouseUp 1 300,150; t Image1 Click; t Image1 MouseMove 0 300,150", "t1" },
        { "with a window, click on nothing of it", "", "9960,1110", "form MouseDown 1 9960,1110; form MouseUp 1 9960,1110; form Click; form MouseMove 0 9960,1110", "Text2" },
        { "over nothing, moves away in Click", "m1.Mode = 1", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "m1" },
        { "over nothing, hides in Click", "m1.Mode = 2", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "" },
        { "over nothing, turns transparent in Click", "m1.Mode = 3", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "m1" },
        { "over nothing, moves its Label under the pointer in Click", "m1.Mode = 4", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m1" },
        { "over nothing, shows its Label under the pointer in Click", "m1.Under\nm1.Mode = 5", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m1" },
        { "over nothing, moves away in MouseUp", "m1.Mode = 11", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "m1" },
        { "over nothing, hides in MouseUp", "m1.Mode = 12", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "" },
        { "over nothing, turns transparent in MouseUp", "m1.Mode = 13", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form MouseMove 0 1020,2700", "m1" },
        { "over nothing, moves its Label under the pointer in MouseUp", "m1.Mode = 14", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m1" },
        { "over nothing, shows its Label under the pointer in MouseUp", "m1.Under\nm1.Mode = 15", "1020,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m1" },
        { "over a Label, moves away in Click", "m2.Mode = 1", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "m2" },
        { "over a Label, hides in Click", "m2.Mode = 2", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "" },
        { "over a Label, turns transparent in Click", "m2.Mode = 3", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "m2" },
        { "over a Label, moves its Label under the pointer in Click", "m2.Mode = 4", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m2" },
        { "over a Label, shows its Label under the pointer in Click", "m2.Under\nm2.Mode = 5", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m2" },
        { "over a Label, moves away in MouseUp", "m2.Mode = 11", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "m2" },
        { "over a Label, hides in MouseUp", "m2.Mode = 12", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "" },
        { "over a Label, turns transparent in MouseUp", "m2.Mode = 13", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; form Label9 MouseMove 0 780,300", "m2" },
        { "over a Label, moves its Label under the pointer in MouseUp", "m2.Mode = 14", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m2" },
        { "over a Label, shows its Label under the pointer in MouseUp", "m2.Under\nm2.Mode = 15", "3600,2700", "m own MouseDown 1 900,900; m own MouseUp 1 900,900; m own Click; m Label1 MouseMove 0 300,150", "m2" },
        { "an element that is unloaded in its Click", "", "8800,2700", "e own MouseDown 1 945,900; e own MouseUp 1 945,900; e own Click; form e1 Click 1; unloaded, error 0; form MouseMove 0 8805,2700", "" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Rows))]
    public async Task A_click_raises_what_VB6_raised(string name, string before, string at, string expected, string active)
    {
        using var run = new UserControlKeyTests.Run(Build(), activate: true);
        run.Window.Width = 840;
        run.Window.Height = 480;
        await run.Code("Load e1(1)\ne1(1).Move 7860, 1800\ne1(1).Visible = True\nm2.ZOrder 0\nText2.SetFocus" + (before == "" ? "" : "\n" + before));
        Dispatcher.UIThread.RunJobs();
        UserControlMouseTests.Drive(run, $"click {at} Left 1");

        run.Faults.Should().BeEmpty(name);
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be(expected);
        if (active != "")
            UserControlMouseTests.Focused(run).Should().Be(active);
    }

    private const string Inner = "Begin VB.Shape Sh1\nFillStyle = 0\nHeight = 300\nLeft = 1320\nTop = 120\nWidth = 600\nEnd\nBegin VB.Shape Sh2\nHeight = 300\nLeft = 1320\nTop = 540\nWidth = 600\nEnd\n"
        + "Begin VB.Label Label1\nCaption = \"abc\"\nHeight = 300\nLeft = 120\nTabIndex = 0\nTop = 120\nWidth = 600\nEnd\nBegin VB.Image Image1\nBorderStyle = 1\nHeight = 300\nLeft = 120\nTop = 540\nWidth = 600\nEnd\n";

    private static string Act(int first) => $"If Mode = {first} Then Extender.Move 9000, 5200\nIf Mode = {first + 1} Then Extender.Visible = False\nIf Mode = {first + 2} Then UserControl.BackStyle = 0\n"
        + $"If Mode = {first + 3} Then Label1.Move 600, 750\nIf Mode = {first + 4} Then Label1.Visible = True\n";

    private static FormDefinition Build()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        void Add(string name, string contents, string code)
        {
            code = $"Attribute VB_Name = \"{name}\"\n{code}";
            var control = new FormDeserializer().Deserialize(project, $"VERSION 5.00\nBegin VB.UserControl {name}\nClientHeight = 1200\nClientWidth = 2400\n{contents}End\n{code}",
                new UserControlKeyTests.Sink(), extraComponents: registry)!;
            var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
            module.UpdateCode(code);
            module.UpdateFormPart(control);
            project.AddModule(module);
            registry[$"P.{name}"] = UserControlComponentClass.ForModule($"P.{name}", control, registry);
        }
        string Events(string shown) => UserControlMouseTests.Mouse("UserControl", shown + " own") + UserControlMouseTests.Mouse("Label1", shown + " Label1") + UserControlMouseTests.Mouse("Image1", shown + " Image1");
        Add("Wa", "BackStyle = 0\nWindowless = -1\n" + Inner, Events("a"));
        Add("Wc", "BackStyle = 0\nWindowless = -1\n" + Inner, Events("c") + "Private Sub UserControl_HitTest(X As Single, Y As Single, HitResult As Integer)\nHitResult = 3\nEnd Sub\n");
        Add("Wt", "BackStyle = 0\n" + Inner, Events("t"));
        var up = "Debug.Print \"m own MouseUp \" & Button & \" \" & X & \",\" & Y\n";
        Add("Wm", "Begin VB.Label Label1\nCaption = \"abc\"\nHeight = 300\nLeft = 60\nTabIndex = 0\nTop = 60\nWidth = 600\nEnd\n",
            "Public Mode As Integer\n" + UserControlMouseTests.Mouse("UserControl", "m own", Act(1)).Replace(up, up + Act(11)) + UserControlMouseTests.Mouse("Label1", "m Label1")
            + "Public Sub Under()\nLabel1.Visible = False\nLabel1.Move 600, 750\nEnd Sub\n");
        Add("We", "", "Public Event Click()\n" + UserControlMouseTests.Mouse("UserControl", "e own", "RaiseEvent Click\n"));
        string Placed(string kind, string name, int left, int top, int tab, string index = "") =>
            $"Begin P.{kind} {name}\nHeight = 1200\n{index}Left = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = 2400\nEnd\n";
        var form = new FormDeserializer().Deserialize(project, "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 12600\nClientHeight = 7200\n"
            + Placed("Wa", "a1", 120, 120, 1) + Placed("Wc", "c1", 5280, 120, 3) + Placed("Wt", "t1", 7860, 120, 4) + Placed("Wm", "m1", 120, 1800, 5) + Placed("Wm", "m2", 2700, 1800, 6)
            + Placed("We", "e1", 5280, 1800, 7, "Index = 0\n") + "Begin VB.TextBox Text2\nHeight = 300\nLeft = 10800\nTabIndex = 8\nTop = 6600\nWidth = 900\nEnd\n"
            + "Begin VB.Label Label9\nCaption = \"under\"\nHeight = 600\nLeft = 2820\nTabIndex = 9\nTop = 2400\nWidth = 1800\nEnd\nEnd\nAttribute VB_Name = \"Form1\"\n"
            + UserControlMouseTests.Mouse("Form", "form") + UserControlMouseTests.Mouse("Label9", "form Label9")
            + "Private Sub e1_Click(Index As Integer)\nDebug.Print \"form e1 Click \" & Index\nOn Error Resume Next\nIf Index = 1 Then Unload e1(1): Debug.Print \"unloaded, error \" & Err.Number\nEnd Sub\n",
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }
}
