using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// An <c>Optional</c> Variant that the caller left out, in a form's and a control's properties and methods (#7995). VB6's own rows, as in
/// <c>ArgumentLeftOutTests</c>.
/// </summary>
public class ArgumentLeftOutOnAFormTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_row_answers_as_in_VB6(bool error5)
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "ArgumentLeftOut", "rows.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();
        rows.Length.Should().BeGreaterThan(45);
        var wrong = rows.SelectMany(row =>
        {
            // Each on a form of its own, since some of them change it.
            var given = Run(row[0].StartsWith("expr") ? "On Error Resume Next\nr = " + row[1] + "\nSay Err.Number, r"
                : "On Error GoTo Bad\n" + row[1] + "\nSay 0, r\nExit Sub\nBad:\nSay Err.Number, r", error5);
            var expected = row[error5 ? 3 : 2];
            var marked = row[0].EndsWith("!b") || row[0].EndsWith(error5 ? "!e" : "!v");
            return (expected == given) == marked ? new[] { $"{row[1]}: {expected} in VB6, {given} here" } : [];
        }).ToArray();

        string.Join("\n", wrong).Should().BeEmpty();
    }

    // The control that the row names, if it's one of these.
    private static string FromALibrary(string body) => string.Concat(
        from type in (string[])["MSComctlLib.ProgressBar", "MSComctlLib.Slider", "MSComctlLib.ListView", "MSComctlLib.TreeView", "MSFlexGridLib.MSFlexGrid", "MSComctlLib.TabStrip",
            "MSComctlLib.Toolbar", "MSComctlLib.StatusBar"]
        let name = type[(type.IndexOf('.') + 1)..] + "1"
        where body.Contains(name)
        select $"   Begin {type} {name}\n      Height = 300\n      Left = 100\n      Top = 1500\n      Width = 600\n   End\n");

    private static string Run(string body, bool error5)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var form = new FormDeserializer().Deserialize(project, $$"""
            VERSION 5.00
            Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
            Object = "{5E9E78A0-531B-11CF-91F6-C2863C385E30}#1.0#0"; "MSFLXGRD.OCX"
            Begin VB.Form Form1
               Caption = "F"
               ClientHeight = 3000
               ClientWidth = 4000
               ScaleHeight = 3000
               ScaleWidth = 4000
               Begin VB.ListBox List1
                  Height = 450
                  Left = 100
                  Top = 900
                  Width = 900
               End
               Begin VB.PictureBox P1
                  AutoRedraw = -1
                  Height = 600
                  Left = 1500
                  Top = 100
                  Width = 600
               End
               Begin VB.TextBox Text1
                  Height = 300
                  Left = 100
                  Text = "t"
                  Top = 100
                  Width = 900
               End
            {{FromALibrary(body)}}
            End
            Attribute VB_Name = "Form1"
            Dim said As String
            Private Sub Form_Load()
                On Error GoTo Ended
                R0{{(error5 ? " CVErr(5)" : "")}}
            Ended:
                Me.Tag = "said " & said
            End Sub
            Private Sub Say(ByVal e As Long, r As Variant)
                If e <> 0 Then
                    said = "err " & e
                ElseIf IsError(r) Then
                    said = "Error"
                Else
                    said = TypeName(r) & " [" & CStr(r) & "]"
                End If
            End Sub
            Private Sub R0(Optional v)
                Dim r, o As Object
                Set o = Form1
            {{body}}
            End Sub

            """.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out var window);
            Dispatcher.UIThread.RunJobs();
            return window.Tag is string tag && tag.StartsWith("said ") ? tag[5..] : "ended";
        }
        catch (NotImplementedException) { return "refused"; }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
