using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A form's WindowState (#1152), against what vb6.exe gave in the guest's console session, native and p-code alike (the
/// oracle's "A form's WindowState").
/// </summary>
public class WindowStateTests
{
    [AvaloniaFact]
    public void Minimizing_from_code_or_the_window_raises_one_resize_with_the_new_state()
    {
        var source = Form[..Form.IndexOf("Private Sub", StringComparison.Ordinal)] + """
            Private Sub Form_Load()
                WindowState = 1
                WindowState = 0
                Debug.Print "loaded"
            End Sub
            Private Sub Form_Resize()
                Debug.Print "resize " & Me.WindowState
            End Sub
            Public Sub Minimize()
                Me.WindowState = 1
                Debug.Print "after " & Form1.WindowState
            End Sub
            """.ReplaceLineEndings("\r\n") + "\r\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, source, new NullSink())!);
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window);
            Dispatcher.UIThread.RunJobs();
            printed.Should().StartWith("loaded", "resize 0");
            printed.Clear();

            window.ExecuteSub("Minimize");
            Dispatcher.UIThread.RunJobs();
            printed.Should().Equal("resize 1", "after 1");
            printed.Clear();

            // Reassigning the current state is not another transition.
            window.WindowState = WindowState.Minimized;
            Dispatcher.UIThread.RunJobs();
            printed.Should().BeEmpty();

            window.WindowState = WindowState.Normal;
            Dispatcher.UIThread.RunJobs();
            printed.Clear();
            // The same property notification is used by a native minimize button.
            window.WindowState = WindowState.Minimized;
            Dispatcher.UIThread.RunJobs();
            printed.Should().Equal("resize 1");
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= printed.Add;
        }
    }

    // #8008: a-forms-resize-activate-and-deactivate.md (minimised, maximised and restored) and a-forms-windowstate.md
    // (#2389, caption button). Left and Top come from the window itself, which stays where it is without a real desktop.
    [AvaloniaTheory]
    [InlineData(false, false, false, 1.0)]
    [InlineData(true, false, false, 1.0)]
    [InlineData(false, true, false, 1.0)]
    [InlineData(true, true, false, 1.5)]
    [InlineData(false, false, true, 1.0)]
    public void A_shown_form_reads_the_minimized_size_and_its_own_again_once_restored(
        bool menu, bool native, bool pixels, double scaling)
    {
        var geometry = """
            Public Sub ReadGeometry(ByVal phase As String)
                Dim late As Object
                Set late = Me
                Debug.Print phase & "|" & WindowState & "|" & Me.Width & "|" & Me.Height & "|" & Me.ScaleWidth & "|" & Me.ScaleHeight
                Debug.Print "named|" & Form1.Width & "|" & Form1.Height & "|" & Form1.ScaleWidth & "|" & Form1.ScaleHeight
                Debug.Print "object|" & late.Width & "|" & late.Height & "|" & late.ScaleWidth & "|" & late.ScaleHeight
            End Sub
            Private Sub Form_Resize()
                ReadGeometry "resize"
            End Sub
            Public Sub Prepare()
                Me.Move 1200, 900, 6000, 3585
            End Sub
            Public Sub Minimize()
                Me.WindowState = 1
                ReadGeometry "read"
            End Sub
            Public Sub Restore()
                Me.WindowState = 0
                ReadGeometry "read"
            End Sub
            """;
        var menuBlock = menu ? """
               Begin VB.Menu mnuFile
                  Caption = "&File"
               End
            """ : "";
        var scaleMode = pixels ? "   ScaleMode = 3 'Pixel" : "";
        WithGeometryForm(menuBlock + "\n" + scaleMode, geometry, scaling, (window, printed) =>
        {
            window.ExecuteSub("Prepare");
            Dispatcher.UIThread.RunJobs();
            printed.Clear();
            window.ExecuteSub("ReadGeometry", [new("read")]);

            printed[0].Should().StartWith("read|0|6000|3585|");
            var normal = printed[0]["read|0|".Length..];
            if (menu)
                normal.Should().StartWith("6000|3585|5760|").And.NotBe("6000|3585|5760|3000", "the menu bar takes some of the height");
            else
                normal.Should().Be(pixels ? "6000|3585|384|200" : "6000|3585|5760|3000");
            printed.Should().Equal("read|0|" + normal, "named|" + normal, "object|" + normal);
            printed.Clear();

            ChangeState(WindowState.Minimized, "Minimize");
            const string minimized = "2400|420|0|0";
            printed.Should().Equal(
                "resize|1|" + minimized, "named|" + minimized, "object|" + minimized,
                "read|1|" + minimized, "named|" + minimized, "object|" + minimized);
            printed.Clear();

            ChangeState(WindowState.Normal, "Restore");
            printed.Should().Equal(
                "resize|0|" + normal, "named|" + normal, "object|" + normal,
                "read|0|" + normal, "named|" + normal, "object|" + normal);

            void ChangeState(WindowState state, string procedure)
            {
                if (native)
                    window.WindowState = state;
                else
                    window.ExecuteSub(procedure);
                Dispatcher.UIThread.RunJobs();
                if (native)
                    window.ExecuteSub("ReadGeometry", [new("read")]);
            }
        });
    }

    // #8008 records the early exit and the error from an unguarded Resize.
    [AvaloniaTheory]
    [InlineData("If ScaleHeight = 0 Then Exit Sub", null)]
    [InlineData("", "width error 380")]
    public void Resize_can_skip_layout_or_raise_380_from_a_negative_width(string guard, string? minimizedOutput)
    {
        WithGeometryForm("""
               Begin VB.TextBox Text1
                  Width = 480
                  Height = 300
               End
            """, $$"""
            Private Sub Form_Resize()
                {{guard}}
                On Error Resume Next
                Text1.Width = ScaleWidth - 240
                Debug.Print "width error " & Err.Number
            End Sub
            """, 1, (window, printed) =>
        {
            printed.Should().Equal("width error 0");
            printed.Clear();
            window.WindowState = WindowState.Minimized;
            Dispatcher.UIThread.RunJobs();
            if (minimizedOutput is null)
                printed.Should().BeEmpty();
            else
                printed.Should().Equal(minimizedOutput);
            printed.Clear();
            window.WindowState = WindowState.Normal;
            Dispatcher.UIThread.RunJobs();
            printed.Should().Equal("width error 0");
        });
    }

    [AvaloniaFact]
    public void A_top_aligned_PictureBox_keeps_its_width_through_minimize_and_restore()
    {
        WithGeometryForm("""
               Begin VB.PictureBox Picture1
                  Align = 1
                  Width = 900
                  Height = 300
               End
            """, """
            Private Sub Form_Resize()
                ReadWidth
            End Sub
            Public Sub ReadWidth()
                Debug.Print "width " & Picture1.Width
            End Sub
            """, 1, (window, printed) =>
        {
            printed.Should().Equal("width 5760");
            window.WindowState = WindowState.Minimized;
            Dispatcher.UIThread.RunJobs();
            window.ExecuteSub("ReadWidth");
            window.WindowState = WindowState.Normal;
            Dispatcher.UIThread.RunJobs();
            window.ExecuteSub("ReadWidth");
            printed.Should().Equal("width 5760", "width 5760", "width 5760", "width 5760", "width 5760");
        });
    }

    private static void WithGeometryForm(string body, string code, double scaling,
        Action<VBFormRuntime, List<string>> check)
    {
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               ClientWidth = 5760
               ClientHeight = 3000
            {{body}}
            End
            Attribute VB_Name = "Form1"
            {{code}}
            """;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n") + "\r\n", new NullSink())!);
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window);
            window.SetRenderScaling(scaling);
            Dispatcher.UIThread.RunJobs();
            check(window, printed);
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= printed.Add;
        }
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Form =
        "VERSION 5.00\r\n"
        + "Begin VB.Form Form1\r\n"
        + "   Caption         =   \"p\"\r\n"
        + "   ClientHeight    =   3000\r\n"
        + "   ClientLeft      =   60\r\n"
        + "   ClientTop       =   450\r\n"
        + "   ClientWidth     =   4500\r\n"
        + "   ScaleHeight     =   3000\r\n"
        + "   ScaleWidth      =   4500\r\n"
        + "   WindowState     =   2  'Maximized\r\n"
        + "End\r\n"
        + "Attribute VB_Name = \"Form1\"\r\n"
        + "Private Sub Form_Load()\r\n"
        + "    On Error Resume Next\r\n"
        + "    Debug.Print \"load \" & WindowState & \" \" & TypeName(WindowState)\r\n"
        + "    WindowState = 1\r\n"
        + "    Debug.Print \"load-set1 \" & WindowState\r\n"
        + "    WindowState = 2\r\n"
        + "End Sub\r\n"
        + "Public Sub Probe()\r\n"
        + "    On Error Resume Next\r\n"
        + "    Debug.Print \"shown \" & WindowState\r\n"
        + "    WindowState = 0\r\n"
        + "    Debug.Print \"set0 \" & WindowState\r\n"
        + "    WindowState = 3\r\n"
        + "    Debug.Print \"set3 \" & WindowState & \" \" & Err.Number: Err.Clear\r\n"
        + "    WindowState = -1\r\n"
        + "    Debug.Print \"set-1 \" & WindowState & \" \" & Err.Number: Err.Clear\r\n"
        + "    WindowState = 1.6\r\n"
        + "    Debug.Print \"set1.6 \" & WindowState & \" \" & Err.Number: Err.Clear\r\n"
        + "    WindowState = \"0\"\r\n"
        + "    Debug.Print \"setstr \" & WindowState & \" \" & Err.Number: Err.Clear\r\n"
        + "    WindowState = Null\r\n"
        + "    Debug.Print \"setnull \" & WindowState & \" \" & Err.Number: Err.Clear\r\n"
        + "End Sub\r\n"
        + "\r\n";

    [AvaloniaTheory]
    [InlineData("WindowState")]
    [InlineData("Me.WindowState")]
    [InlineData("Form1.WindowState")]
    public void It_reads_0_until_shown_takes_the_file_s_state_and_refuses_what_vb6_exe_refused(string member)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var codeStart = Form.IndexOf("Private Sub", StringComparison.Ordinal);
        var source = Form[..codeStart] + Form[codeStart..].Replace("WindowState", member);
        project.AddForm(new FormDeserializer().Deserialize(project, source, new NullSink())!);
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window);
            for (var i = 0; i < 20; i++)
                Dispatcher.UIThread.RunJobs();
            window.ExecuteSub("Probe");
            for (var i = 0; i < 20; i++)
                Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= print;
        }

        // Hidden, it reads 0 whatever was set; shown, the state Load left it in, 2. Then each value as vb6.exe took it.
        printed.Should().Equal(
            "load 0 Integer",
            "load-set1 0",
            "shown 2",
            "set0 0",
            "set3 0 380",
            "set-1 0 380",
            "set1.6 2 0",
            "setstr 0 0",
            "setnull 0 94");
    }
}
