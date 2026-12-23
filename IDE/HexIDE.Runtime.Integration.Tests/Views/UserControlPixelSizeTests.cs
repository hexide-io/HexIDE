using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A UserControl given places and sizes that aren't whole pixels (#7123). Each line is a statement and what VB6 SP6 logged for it on 2026-12-23, native and
/// p-code alike: the Resize and the Paint it raised, then what the form reads, and what the control reads of itself
/// (docs/vb6-fidelity-oracle/a-usercontrols-own-members.md). They run in VB6's order, on one control.
/// </summary>
public class UserControlPixelSizeTests
{
    [AvaloniaTheory]
    [InlineData("Height = 1200\nLeft = 120\nTop = 120\nWidth = 2400\n", """
            Case 0: Extender.Width = 1111
            Case 1: Extender.Height = 333
            Case 2: Extender.Width = 1118
            Case 3: Extender.Move 500, 600, 1500, 700
            Case 4: UserControl.Width = UserControl.Width
            Case 5: UserControl.Height = 700
            Case 6: UserControl.Width = 1507
            Case 7: UserControl.Width = 1508
            Case 8: UserControl.Size 1507, 1111
        """, """
            u1.Width = 1111 | Resize, own 1110 x 1200, scale 1110 x 1200, extender 1111 x 1200 ⏎ form 120, 120, 1111 x 1200; own 1110 x 1200, scale 1110 x 1200, extender 1111 x 1200
            u1.Width = 1112 | form 120, 120, 1112 x 1200; own 1110 x 1200, scale 1110 x 1200, extender 1112 x 1200
            u1.Width = 1117 | form 120, 120, 1117 x 1200; own 1110 x 1200, scale 1110 x 1200, extender 1117 x 1200
            u1.Width = 1118 | Resize, own 1125 x 1200, scale 1125 x 1200, extender 1118 x 1200 ⏎ Paint ⏎ form 120, 120, 1118 x 1200; own 1125 x 1200, scale 1125 x 1200, extender 1118 x 1200
            u1.Height = 333 | Resize, own 1125 x 330, scale 1125 x 330, extender 1118 x 333 ⏎ form 120, 120, 1118 x 333; own 1125 x 330, scale 1125 x 330, extender 1118 x 333
            u1.Height = 337 | form 120, 120, 1118 x 337; own 1125 x 330, scale 1125 x 330, extender 1118 x 337
            u1.Height = 338 | Resize, own 1125 x 345, scale 1125 x 345, extender 1118 x 338 ⏎ Paint ⏎ form 120, 120, 1118 x 338; own 1125 x 345, scale 1125 x 345, extender 1118 x 338
            u1.Move 500, 600, 1500, 700 | Resize, own 1500 x 705, scale 1500 x 705, extender 1500 x 700 ⏎ Paint ⏎ form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Move 507, 608, 1500, 700 | Resize, own 1500 x 690, scale 1500 x 690, extender 1500 x 700 ⏎ form 507, 608, 1500 x 700; own 1500 x 690, scale 1500 x 690, extender 1500 x 700
            u1.Width = 1500 | form 507, 608, 1500 x 700; own 1500 x 690, scale 1500 x 690, extender 1500 x 700
            u1.Width = 1500.4 | form 507, 608, 1500 x 700; own 1500 x 690, scale 1500 x 690, extender 1500 x 700
            u1.Act 0 | Resize, own 1110 x 705, scale 1110 x 705, extender 1111 x 700 ⏎ Paint ⏎ form 507, 608, 1111 x 700; own 1110 x 705, scale 1110 x 705, extender 1111 x 700
            u1.Act 1 | Resize, own 1110 x 330, scale 1110 x 330, extender 1111 x 333 ⏎ form 507, 608, 1111 x 333; own 1110 x 330, scale 1110 x 330, extender 1111 x 333
            u1.Act 2 | Resize, own 1125 x 330, scale 1125 x 330, extender 1118 x 333 ⏎ Paint ⏎ form 507, 608, 1118 x 333; own 1125 x 330, scale 1125 x 330, extender 1118 x 333
            u1.Act 3 | Resize, own 1500 x 705, scale 1500 x 705, extender 1500 x 700 ⏎ Paint ⏎ form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Act 4 | form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Act 5 | form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Act 6 | form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Act 7 | Resize, own 1515 x 705, scale 1515 x 705, extender 1515 x 705 ⏎ Paint ⏎ form 495, 600, 1515 x 705; own 1515 x 705, scale 1515 x 705, extender 1515 x 705
            u1.Act 8 | Resize, own 1500 x 1110, scale 1500 x 1110, extender 1500 x 1110 ⏎ Paint ⏎ form 495, 600, 1500 x 1110; own 1500 x 1110, scale 1500 x 1110, extender 1500 x 1110
        """)]
    [InlineData("Height = 708\nLeft = 128\nTop = 127\nWidth = 1507\n", """
            Case 0: UserControl.Width = 1200
            Case 1: Extender.Left = 508
            Case 2: UserControl.Height = 900
        """, """
            - | form 128, 127, 1507 x 708; own 1500 x 720, scale 1500 x 720, extender 1507 x 708
            u1.Left = 500 | Resize, own 1515 x 720, scale 1515 x 720, extender 1507 x 708 ⏎ Paint ⏎ form 500, 127, 1507 x 708; own 1515 x 720, scale 1515 x 720, extender 1507 x 708
            u1.Left = 507 | Resize, own 1500 x 720, scale 1500 x 720, extender 1507 x 708 ⏎ form 507, 127, 1507 x 708; own 1500 x 720, scale 1500 x 720, extender 1507 x 708
            u1.Top = 600 | Resize, own 1500 x 705, scale 1500 x 705, extender 1507 x 708 ⏎ form 507, 600, 1507 x 708; own 1500 x 705, scale 1500 x 705, extender 1507 x 708
            u1.Top = 608 | form 507, 608, 1507 x 708; own 1500 x 705, scale 1500 x 705, extender 1507 x 708
            u1.Width = 1500 | form 507, 608, 1500 x 708; own 1500 x 705, scale 1500 x 705, extender 1500 x 708
            u1.Height = 700 | form 507, 608, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Left = 500 | Resize, own 1500 x 690, scale 1500 x 690, extender 1500 x 700 ⏎ form 500, 608, 1500 x 700; own 1500 x 690, scale 1500 x 690, extender 1500 x 700
            u1.Top = 600 | Resize, own 1500 x 705, scale 1500 x 705, extender 1500 x 700 ⏎ Paint ⏎ form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Move 507 | form 507, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Move 500, 600 | form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Move 507, 608 | Resize, own 1500 x 690, scale 1500 x 690, extender 1500 x 700 ⏎ form 507, 608, 1500 x 700; own 1500 x 690, scale 1500 x 690, extender 1500 x 700
            u1.Move 500, 600, 1500 | Resize, own 1500 x 705, scale 1500 x 705, extender 1500 x 700 ⏎ Paint ⏎ form 500, 600, 1500 x 700; own 1500 x 705, scale 1500 x 705, extender 1500 x 700
            u1.Move 508, 607, 1507 | form 508, 607, 1507 x 700; own 1500 x 705, scale 1500 x 705, extender 1507 x 700
            u1.Move 508, 607, 1507, 703 | form 508, 607, 1507 x 703; own 1500 x 705, scale 1500 x 705, extender 1507 x 703
            u1.Top = 600 | form 508, 600, 1507 x 703; own 1500 x 705, scale 1500 x 705, extender 1507 x 703
            u1.Act 0 | Resize, own 1200 x 705, scale 1200 x 705, extender 1200 x 705 ⏎ form 510, 600, 1200 x 705; own 1200 x 705, scale 1200 x 705, extender 1200 x 705
            u1.Act 1 | form 508, 600, 1200 x 705; own 1200 x 705, scale 1200 x 705, extender 1200 x 705
            u1.Act 2 | Resize, own 1200 x 900, scale 1200 x 900, extender 1200 x 900 ⏎ Paint ⏎ form 510, 600, 1200 x 900; own 1200 x 900, scale 1200 x 900, extender 1200 x 900
        """)]
    public void Its_own_size_is_whole_pixels_and_the_forms_is_not(string placed, string acts, string steps)
    {
        var printed = new List<string>();
        var errors = new List<Exception>();
        void Faulted(VBWindowContext context, Exception e) => errors.Add(e);
        void Pump()
        {
            for (var i = 0; i < 10; i++)
                Dispatcher.UIThread.RunJobs();
        }
        using var cancel = new CancellationTokenSource();
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        try
        {
            var lines = steps.Split('\n', StringSplitOptions.TrimEntries).Select(line => line.Split(" | ")).ToList();
            var subs = string.Concat(lines.Select((line, i) => $"Public Sub S{i}()\n{(line[0] == "-" ? "" : line[0])}\nEnd Sub\n"));
            _ = VBLoader.RunForm(Build(placed, acts, subs), cancel.Token, out var window);
            Pump();
            window.Context.ExecuteSub("Begin");
            Pump();
            var got = lines.Select((line, i) =>
            {
                printed.Clear();
                window.Context.ExecuteSub($"S{i}");
                Pump();
                window.Context.ExecuteSub("Reads");
                Pump();
                return $"{i}: {line[0]} | {string.Join(" ⏎ ", printed)}";
            }).ToList();
            errors.Should().BeEmpty();
            var expected = lines.Select((line, i) => $"{i}: {string.Join(" | ", line)}").ToList();
            got.Except(expected).Should().Equal(expected.Except(got));
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private static FormDefinition Build(string placed, string acts, string subs)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        var code = $"""
            Attribute VB_Name = "Us"
            Public Ready As Boolean
            Public Function Sz() As String
            Sz = "own " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height
            End Function
            Private Sub UserControl_Resize()
            If Ready Then Debug.Print "Resize, " & Sz()
            End Sub
            Private Sub UserControl_Paint()
            If Ready Then Debug.Print "Paint"
            End Sub
            Public Sub Act(ByVal i As Integer)
            Select Case i
            {acts}
            End Select
            End Sub
            """.ReplaceLineEndings("\r\n");
        var control = new FormDeserializer().Deserialize(project, $"VERSION 5.00\r\nBegin VB.UserControl Us\r\nClientHeight = 1200\r\nClientWidth = 2400\r\nEnd\r\n{code}",
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        var module = new ModuleDefinition(project, "Us", ModuleKind.UserControl);
        module.UpdateCode(code);
        module.UpdateFormPart(control);
        project.AddModule(module);
        registry["P.Us"] = UserControlComponentClass.ForModule("P.Us", control, registry);
        var form = new FormDeserializer().Deserialize(project, ("VERSION 5.00\nBegin VB.Form Form1\nClientHeight = 6000\nClientWidth = 6000\n"
            + $"Begin P.Us u1\n{placed}TabIndex = 0\nEnd\nEnd\nAttribute VB_Name = \"Form1\"\nPublic Sub Begin()\nu1.Ready = True\nEnd Sub\n"
            + "Public Sub Reads()\nDebug.Print \"form \" & u1.Left & \", \" & u1.Top & \", \" & u1.Width & \" x \" & u1.Height & \"; \" & u1.Sz()\nEnd Sub\n" + subs).ReplaceLineEndings("\r\n"),
            new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }
}
