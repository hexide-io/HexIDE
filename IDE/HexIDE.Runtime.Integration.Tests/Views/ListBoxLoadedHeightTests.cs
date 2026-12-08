using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Threading;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 IDE runtime measurements in #6227 (oracle PR #6484).
public class ListBoxLoadedHeightTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string error) => throw new Exception(error); }

    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 8.25, 765, 645)]
    [InlineData("MS Sans Serif", 8.25, 254, 254)]
    [InlineData("Arial", 12, 765, 600)]
    public void Form_load_reads_the_measured_height(string font, double size, int loaded, int expected)
    {
        var source = FormattableString.Invariant($"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.ListBox List1
                  Width = 1500
                  Height = {loaded}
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
                Debug.Print List1.Height
            End Sub
            """).ReplaceLineEndings("\r\n");
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, new Sink())!;
        project.AddForm(form);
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
}
