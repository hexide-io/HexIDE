using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 IDE runtime measurements in #6227 (oracle PR #6484).
public class ListBoxLoadedHeightTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string error) => throw new Exception(error); }

    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 8.25, 765, 0, 645)]
    [InlineData("MS Sans Serif", 8.25, 254, 0, 254)]
    [InlineData("Arial", 12, 765, 0, 600)]
    [InlineData("MS Sans Serif", 8.25, 765, 1, 735)]
    // VB6 SP6 IDE runtime measurement in #6493 (oracle PR #6518).
    [InlineData("Arial", 12, 120, 1, 60)]
    public void Form_load_reads_the_measured_height(string font, double size, int loaded, int style, int expected)
    {
        var form = LoadForm(font, size, loaded, style, "Debug.Print List1.Height");
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                printed.Should().Equal($" {expected} ");
            }
            finally { window.Close(); }
        }
        finally { VBDebugConsole.Output -= printed.Add; }
    }

    // The checkbox height is the row counted by the snap (#6493, oracle PR #6518). VB6 draws that row too: a page of a
    // running checkbox list shows whole rows of the plain row plus 2 pixels, in six fonts (oracle PR #6533).
    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 8.25, 0, 13)]
    [InlineData("MS Sans Serif", 8.25, 1, 15)]
    [InlineData("Arial", 12, 0, 18)]
    [InlineData("Arial", 12, 1, 20)]
    // #6540 uses the design-time row metrics from oracle PR #6518 for drawing individual rows.
    [InlineData("Small Fonts", 6.75, 0, 11)]
    [InlineData("Small Fonts", 5.25, 0, 8)]
    [InlineData("Small Fonts", 3.75, 0, 6)]
    [InlineData("Times New Roman", 18, 0, 27)]
    [InlineData("Small Fonts", 6.75, 1, 13)]
    [InlineData("Small Fonts", 5.25, 1, 13)]
    [InlineData("Small Fonts", 3.75, 1, 13)]
    [InlineData("Times New Roman", 18, 1, 29)]
    public void Running_list_uses_the_integral_row_height(string font, double size, int style, int expected)
    {
        var form = LoadForm(font, size, 1000, style, "List1.AddItem \"first\"");
        VBLoader.RunForm(form, CancellationToken.None, out var window);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var list = window.GetVisualDescendants().OfType<VBListBox>().Single();
            list.ContainerFromIndex(0)!.Bounds.Height.Should().Be(expected);
        }
        finally { window.Close(); }
    }

    private static FormDefinition LoadForm(string font, double size, int loaded, int style, string loadCode)
    {
        var styleLine = style == 1 ? "Style = 1" : "";
        var source = FormattableString.Invariant($"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.ListBox List1
                  Width = 1500
                  Height = {loaded}
                  {styleLine}
                  BeginProperty Font
                     Name = "{font}"
                     Size = {size}
                     Weight = 400
                     Italic = 0
                  EndProperty
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                {loadCode}
            End Sub
            """).ReplaceLineEndings("\r\n");
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, new Sink())!;
        project.AddForm(form);
        return form;
    }
}
