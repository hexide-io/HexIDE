using System;
using System.Linq;
using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Which lines have a project's own control painted again, from inside its Paint and from outside (#9267). VB6 SP6, native and p-code:
/// docs/vb6-fidelity-oracle/a-usercontrols-own-members.md.
/// </summary>
public class UserControlPaintAgainTests
{
    private const string On = "UserControl.AutoRedraw = True: ";
    private const string Off = "UserControl.AutoRedraw = False";
    private const string Line = "UserControl.Line (0, 0)-(500, 500), vbRed: ";

    /// <summary>The Paints that <paramref name="act"/> sets off, or a Refresh with <paramref name="paint"/> in the handler, which stops at 50.</summary>
    private static int Paints(string paint, string before, string act)
    {
        using var shown = new UserControlPaintStopsTests.Shown(
            "Private Sub Command1_Click()\nIf uc1.Mode = 0 Then\nuc1.Before\nElseIf uc1.Mode = 1 Then\nuc1.Act\nElse\nDebug.Print \"paints \" & uc1.N\nEnd If\nuc1.Mode = uc1.Mode + 1\nEnd Sub\n",
            "Public N As Long, Mode As Long\nPrivate going As Boolean, x As Variant\n"
            + $"Private Sub UserControl_Paint()\nN = N + 1\nIf Not going Or N > 50 Then Exit Sub\n{paint}\nEnd Sub\n"
            + $"Public Sub Before()\n{before}\nEnd Sub\nPublic Sub Act()\nN = 0: going = True\n{act}\nEnd Sub\n");
        // Three clicks, with events between them.
        for (var i = 0; i < 3; i++)
            shown.Click();
        shown.Faults.Should().BeEmpty();
        return int.Parse(shown.Written.Split("\r\n").Single(line => line.StartsWith("paints ", StringComparison.Ordinal))["paints ".Length..]);
    }

    [AvaloniaTheory]
    [InlineData("", Off, 1)]
    [InlineData("", On + Off, 1)]
    [InlineData("", Line + On + Off, 1)]
    [InlineData("", "UserControl.Cls", 1)]
    [InlineData("", "UserControl.BackColor = IIf(UserControl.BackColor = vbRed, vbBlue, vbRed)", 1)]
    [InlineData("", "UserControl.Width = UserControl.Width", 1)]
    [InlineData("UserControl.BorderStyle = 1", "UserControl.BorderStyle = 1", 1)]
    [InlineData("", "UserControl.BorderStyle = 1", 2)]
    // VB6 comes to no end with these either.
    [InlineData("", On + Line + Off, 51)]
    [InlineData("UserControl.Appearance = 0", "UserControl.Appearance = 0", 51)]
    [InlineData("", "UserControl.BorderStyle = 1 - UserControl.BorderStyle", 51)]
    public void From_inside_its_Paint(string before, string line, int paints) =>
        Paints(line, before, "UserControl.Refresh").Should().Be(paints);

    [AvaloniaTheory]
    [InlineData("", Off, 0)]
    [InlineData(On, Off, 0)]
    [InlineData("", On + Off, 0)]
    [InlineData(On, Line + Off, 1)]
    [InlineData(On + Line, Off, 0)]
    [InlineData(On + Line + Off, On + Off, 0)]
    [InlineData(On + Line + Off, On + Line + Off, 1)]
    [InlineData(On, "UserControl.Cls: " + Off, 1)]
    [InlineData(On, "UserControl.BackColor = vbYellow: " + Off, 1)]
    [InlineData(On, "UserControl.PSet (10, 10), vbRed: " + Off, 1)]
    [InlineData(On, "UserControl.Print \"x\": " + Off, 1)]
    [InlineData(On, "x = UserControl.hDC: " + Off, 0)]
    [InlineData(On, "UserControl.CurrentX = 100: " + Off, 0)]
    [InlineData("", Line + On + Off, 0)]
    [InlineData("", Line, 0)]
    [InlineData(On, Line, 0)]
    [InlineData("", "UserControl.Appearance = 1", 1)]
    [InlineData("", "UserControl.BackColor = UserControl.BackColor", 0)]
    public void From_outside(string before, string line, int paints) =>
        Paints("", before.TrimEnd(' ', ':'), line.TrimEnd(' ', ':')).Should().Be(paints);
}
