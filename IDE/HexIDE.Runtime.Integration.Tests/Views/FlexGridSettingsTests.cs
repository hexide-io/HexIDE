using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// An MSFlexGrid's Redraw, Font, border and the like, its headings, and where its cells are (#9046). The programs are the ones VB6 SP6 ran, native and p-code alike (2026-12-26), and beside
/// each is what it wrote: in-box-controls-the-msflexgrid.md.
/// </summary>
public class FlexGridSettingsTests
{
    private static string Data(string file) =>
        File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "FlexGrid", file)).ReplaceLineEndings("\n");

    private static OptionTabStopTests.Run Start(string program, params string[] saved) => OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", saved) + program).ReplaceLineEndings("\r\n"));

    /// <summary>A text's width and a font's height come from Windows' own fonts, which another machine hasn't: there only what isn't a size is compared.</summary>
    private static string Shown(string? line) => OperatingSystem.IsWindows() ? line?.TrimEnd() ?? "nothing" : Regex.Replace(line?.TrimEnd() ?? "nothing", @"\d{3,}", "#");

    [AvaloniaTheory]
    [InlineData("settings", "xMSFlexGrid.Move 60, 60, 5000, 3000")]
    [InlineData("headings", "xMSFlexGrid.Move 60, 60, 6200, 3400")]
    public void Settings_places_and_headings_answer_as_in_VB6(string name, string load)
    {
        var program = Data(name + "-program.txt");
        // Off Windows Font.Name takes only a font that's there, and a font has other sizes (#6873).
        if (!OperatingSystem.IsWindows()) program = program.Replace(" .Font.Name = \"MS Sans Serif\": .Font.Size = 8.25:", "");
        var programs = Regex.Matches(program, @"Public Sub (P\d+)\(\).*?End Sub", RegexOptions.Singleline);
        // What each program wrote in VB6, with an empty line between them.
        var expected = Data(name + ".txt").TrimEnd('\n').Split("\n\n").Select(rows => FlexGridRowsTests.AShortListStays(rows.Split('\n'))).ToArray();
        programs.Should().HaveCount(expected.Length);
        using var run = Start($"Private Sub Form_Load()\n    {load}\nEnd Sub\n{program}");
        var wrong = new List<string>();
        for (var i = 0; i < expected.Length; i++)
        {
            if (!OperatingSystem.IsWindows() && Regex.IsMatch(programs[i].Value, @"\.Font\.(Name|Size)")) continue;
            run.Printed.Clear();
            run.Call(programs[i].Groups[1].Value);
            run.Errors.Should().BeEmpty("{0} has run", programs[i].Groups[1].Value);
            for (var n = 0; n < Math.Max(expected[i].Length, run.Printed.Count); n++)
                if (Shown(run.Printed.ElementAtOrDefault(n)) is var actual && actual != Shown(expected[i].ElementAtOrDefault(n)))
                    wrong.Add($"VB6: {expected[i].ElementAtOrDefault(n)}\n    is:  {actual}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>The grid's own lines in a form's file, and everything it read right after Load.</summary>
    [AvaloniaFact]
    public void Saved_grids_load_as_in_VB6()
    {
        var wrong = new List<string>();
        var grids = Regex.Matches(Data("saved.txt"), @"((?: {6}.*\n)*)> (.*)\n");
        grids.Should().HaveCount(23);
        foreach (Match grid in grids)
        {
            var saved = Regex.Matches(grid.Groups[1].Value, @" {6}BeginProperty(?:.*\n)*? {6}EndProperty| {6}\S.*").Select(line => line.Value).ToArray();
            using var run = Start(Data("saved-program.txt"), saved);
            run.Call("State");
            run.Errors.Should().BeEmpty(grid.Groups[1].Value);
            if (Shown(run.Printed[0]) != Shown(grid.Groups[2].Value)) wrong.Add($"{grid.Groups[1].Value}VB6: {grid.Groups[2].Value}\n    is:  {run.Printed[0]}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }
}
