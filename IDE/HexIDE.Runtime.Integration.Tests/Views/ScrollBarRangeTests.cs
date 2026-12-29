using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Min and Max that move a scroll bar's Value, and the Change it raises (#8867). The lines are what VB6 SP6 logged on 2026-12-25, native and p-code alike, and
/// the same before Show and after it: the assignment, Min, Max and Value after it, and the events, C for Change with the Value it read.
/// </summary>
public class ScrollBarRangeTests
{
    private const string Rows = """
        H loaded: 0 32767 0
        H Min=10: Min 10 Max 32767 Value 10 | C10
        H Max=0: Min 10 Max 0 Value 10 |
        H Value=7: Min 10 Max 0 Value 7 | C7
        H Min=3: Min 3 Max 0 Value 3 | C3
        H Max=5: Min 3 Max 5 Value 3 |
        H Max=20: Min 3 Max 20 Value 3 |
        H Min=8: Min 8 Max 20 Value 8 | C8
        H Min=8: Min 8 Max 20 Value 8 |
        H Value=8: Min 8 Max 20 Value 8 |
        H Max=8: Min 8 Max 8 Value 8 |
        H Max=2: Min 8 Max 2 Value 8 |
        H Min=0: Min 0 Max 2 Value 2 | C2
        H Value=2: Min 0 Max 2 Value 2 |
        H Max=1: Min 0 Max 1 Value 1 | C1
        H Max=-5: Min 0 Max -5 Value 0 | C0
        H Min=-9: Min -9 Max -5 Value -5 | C-5
        H Value=-7: Min -9 Max -5 Value -7 | C-7
        H Min=-6: Min -6 Max -5 Value -6 | C-6
        H Max=-6: Min -6 Max -6 Value -6 |
        H Min=32767: Min 32767 Max -6 Value -6 |
        H Max=-32768: Min 32767 Max -32768 Value -6 |
        H Value=0: Min 32767 Max -32768 Value 0 | C0
        H Max=5: Min 32767 Max 5 Value 5 | C5
        H Min=5: Min 5 Max 5 Value 5 |
        H LargeChange=5: Min 5 Max 5 Value 5 |
        H SmallChange=9: Min 5 Max 5 Value 5 |
        H Enabled=False: Min 5 Max 5 Value 5 |
        H Max=9: Min 5 Max 9 Value 5 |
        H Value=6: Min 5 Max 9 Value 6 | C6
        H Visible=False: Min 5 Max 9 Value 6 |
        H Value=7: Min 5 Max 9 Value 7 | C7
        H Min=8: Min 8 Max 9 Value 8 | C8
        V loaded: 0 32767 0 C8
        V Min=10: Min 10 Max 32767 Value 10 | C10
        V Max=0: Min 10 Max 0 Value 10 |
        V Value=7: Min 10 Max 0 Value 7 | C7
        V Min=3: Min 3 Max 0 Value 3 | C3
        V Max=5: Min 3 Max 5 Value 3 |
        V Max=20: Min 3 Max 20 Value 3 |
        V Min=8: Min 8 Max 20 Value 8 | C8
        V Min=8: Min 8 Max 20 Value 8 |
        V Value=8: Min 8 Max 20 Value 8 |
        V Max=8: Min 8 Max 8 Value 8 |
        V Max=2: Min 8 Max 2 Value 8 |
        V Min=0: Min 0 Max 2 Value 2 | C2
        V Value=2: Min 0 Max 2 Value 2 |
        V Max=1: Min 0 Max 1 Value 1 | C1
        V Max=-5: Min 0 Max -5 Value 0 | C0
        V Min=-9: Min -9 Max -5 Value -5 | C-5
        V Value=-7: Min -9 Max -5 Value -7 | C-7
        V Min=-6: Min -6 Max -5 Value -6 | C-6
        V Max=-6: Min -6 Max -6 Value -6 |
        V Min=32767: Min 32767 Max -6 Value -6 |
        V Max=-32768: Min 32767 Max -32768 Value -6 |
        V Value=0: Min 32767 Max -32768 Value 0 | C0
        V Max=5: Min 32767 Max 5 Value 5 | C5
        V Min=5: Min 5 Max 5 Value 5 |
        V LargeChange=5: Min 5 Max 5 Value 5 |
        V SmallChange=9: Min 5 Max 5 Value 5 |
        V Enabled=False: Min 5 Max 5 Value 5 |
        V Max=9: Min 5 Max 9 Value 5 |
        V Value=6: Min 5 Max 9 Value 6 | C6
        V Visible=False: Min 5 Max 9 Value 6 |
        V Value=7: Min 5 Max 9 Value 7 | C7
        V Min=8: Min 8 Max 9 Value 8 | C8
        HD loaded: 20 50 30 C8
        HD Min=10: Min 10 Max 50 Value 30 |
        HD Max=0: Min 10 Max 0 Value 10 | C10
        HD Value=7: Min 10 Max 0 Value 7 | C7
        HD Min=3: Min 3 Max 0 Value 3 | C3
        HD Max=5: Min 3 Max 5 Value 3 |
        HD Max=20: Min 3 Max 20 Value 3 |
        HD Min=8: Min 8 Max 20 Value 8 | C8
        HD Min=8: Min 8 Max 20 Value 8 |
        HD Value=8: Min 8 Max 20 Value 8 |
        HD Max=8: Min 8 Max 8 Value 8 |
        HD Max=2: Min 8 Max 2 Value 8 |
        HD Min=0: Min 0 Max 2 Value 2 | C2
        HD Value=2: Min 0 Max 2 Value 2 |
        HD Max=1: Min 0 Max 1 Value 1 | C1
        HD Max=-5: Min 0 Max -5 Value 0 | C0
        HD Min=-9: Min -9 Max -5 Value -5 | C-5
        HD Value=-7: Min -9 Max -5 Value -7 | C-7
        HD Min=-6: Min -6 Max -5 Value -6 | C-6
        HD Max=-6: Min -6 Max -6 Value -6 |
        HD Min=32767: Min 32767 Max -6 Value -6 |
        HD Max=-32768: Min 32767 Max -32768 Value -6 |
        HD Value=0: Min 32767 Max -32768 Value 0 | C0
        HD Max=5: Min 32767 Max 5 Value 5 | C5
        HD Min=5: Min 5 Max 5 Value 5 |
        HD LargeChange=5: Min 5 Max 5 Value 5 |
        HD SmallChange=9: Min 5 Max 5 Value 5 |
        HD Enabled=False: Min 5 Max 5 Value 5 |
        HD Max=9: Min 5 Max 9 Value 5 |
        HD Value=6: Min 5 Max 9 Value 6 | C6
        HD Visible=False: Min 5 Max 9 Value 6 |
        HD Value=7: Min 5 Max 9 Value 7 | C7
        HD Min=8: Min 8 Max 9 Value 8 | C8
        """;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_assignment_raises_what_VB6_raised(bool shown)
    {
        var expected = Rows.Split('\n', StringSplitOptions.TrimEntries);
        var code = string.Concat(expected.Select(row =>
        {
            var (bar, step) = (row[..row.IndexOf(' ')], row[(row.IndexOf(' ') + 1)..row.IndexOf(':')]);
            return step == "loaded"
                ? $"Debug.Print \"{bar} loaded: \" & {bar}.Min & \" \" & {bar}.Max & \" \" & {bar}.Value & ev\n"
                : $"ev = \"\": {bar}.{step}: Debug.Print \"{bar} {step}: Min \" & {bar}.Min & \" Max \" & {bar}.Max & \" Value \" & {bar}.Value & \" |\" & ev\n";
        }));
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 6000
               ClientHeight = 4000
               Begin VB.HScrollBar H
                  Left = 100
                  Top = 100
                  Width = 2000
                  Height = 255
               End
               Begin VB.VScrollBar V
                  Left = 100
                  Top = 500
                  Width = 255
                  Height = 2000
               End
               Begin VB.HScrollBar HD
                  Left = 600
                  Top = 500
                  Width = 2000
                  Height = 255
                  Max = 50
                  Min = 20
                  Value = 30
               End
            End
            Attribute VB_Name = "Form1"
            Private ev As String
            Private Sub Form_Load()
            {(shown ? "" : "Assign")}
            End Sub
            Public Sub Assign()
            {code}
            End Sub
            {string.Concat(new[] { "H", "V", "HD" }.Select(bar => $"Private Sub {bar}_Change()\nev = ev & \" C\" & {bar}.Value\nEnd Sub\nPrivate Sub {bar}_Scroll()\nev = ev & \" S\"\nEnd Sub\n"))}
            """.ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink())!;
        project.AddForm(form);
        List<string> printed = [];
        List<Exception> faults = [];
        void Print(string line) => printed.Add(line.TrimEnd());
        void Faulted(VBWindowContext context, Exception error) => faults.Add(error);
        VBDebugConsole.Output += Print;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out var window);
            Dispatcher.UIThread.RunJobs();
            if (shown)
                window.Context.ExecuteSub("Assign");
            Dispatcher.UIThread.RunJobs();

            faults.Should().BeEmpty();
            printed.Should().HaveCount(expected.Length);
            printed.Zip(expected).Where(pair => pair.First != pair.Second).Select(pair => $"{pair.Second} in VB6, {pair.First} here").Should().BeEmpty();
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= Print;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
        }
    }
}
