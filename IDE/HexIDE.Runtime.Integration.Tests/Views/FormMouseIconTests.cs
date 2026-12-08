using System.Collections.Generic;
using System.IO;
using System.Threading;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6477 (R1–R20).
public class FormMouseIconTests
{
    [AvaloniaFact]
    public void Untouched_MouseIcon_is_an_empty_picture()
    {
        var run = RunForm("""
            Debug.Print TypeName(MouseIcon) & "|" & MouseIcon.Type & "|" & MouseIcon.Handle & "|" & (MouseIcon Is Nothing)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Picture|0|0|False");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("Me.MouseIcon")]
    [InlineData("f.MouseIcon")]
    public void Set_accepts_LoadPicture_without_a_file(string target)
    {
        var run = RunForm($"""
            Dim f As Form1
            Set f = Me
            Set {target} = LoadPicture()
            Debug.Print {target}.Type & "|" & {target}.Handle
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("o.MouseIcon")]
    public void Set_keeps_the_icon_picture_reference(string target)
    {
        var run = RunForm($"""
            Dim p As Picture, o As Object
            Set p = LoadPicture($ICON$)
            Set o = Me
            Set {target} = p
            Debug.Print ({target} Is p) & "|" & {target}.Type & "|" & MousePointer
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True|3|0");
    }

    // https://github.com/hexide-io/HexIDE/pull/6524 (A6 used a colour cursor).
    [AvaloniaFact]
    public void Set_keeps_the_cursor_picture_reference()
    {
        using var files = new LoadPictureFileTests.Pictures();
        var path = files.Write("image.cur", LoadPictureFileTests.Cursor("32:1"));
        var run = RunForm($"""
            Dim p As Picture
            Set p = LoadPicture({LoadPictureFileTests.Literal(path)})
            Set MouseIcon = p
            Debug.Print (MouseIcon Is p) & "|" & MouseIcon.Type
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True|3");
    }

    [AvaloniaTheory]
    [InlineData("Set Me.MouseIcon")]
    [InlineData("MouseIcon")]
    public void Nothing_becomes_an_empty_picture(string assignment)
    {
        var run = RunForm($"""
            Set MouseIcon = LoadPicture($ICON$)
            {assignment} = Nothing
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & (MouseIcon Is Nothing)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0|False");
    }

    [AvaloniaTheory]
    [InlineData("MouseIcon")]
    [InlineData("Me.MouseIcon")]
    [InlineData("f.MouseIcon")]
    [InlineData("o.MouseIcon")]
    public void Let_accepts_an_icon_picture(string target)
    {
        var run = RunForm($"""
            Dim f As Form1, o As Object
            Set f = Me
            Set o = Me
            {target} = LoadPicture($ICON$)
            Debug.Print {target}.Type & "|" & {target}.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3|847");
    }

    [AvaloniaFact]
    public void Let_Nothing_does_not_read_a_default_member()
    {
        var run = RunForm("MouseIcon = Nothing: Debug.Print MouseIcon.Type & \"|\" & MouseIcon.Handle");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
    }

    [AvaloniaFact]
    public void A_bitmap_raises_380_and_keeps_the_icon()
    {
        var run = RunForm("""
            Dim p As Picture, q As Picture
            Set p = LoadPicture($ICON$)
            Set q = LoadPicture($BITMAP$)
            Set MouseIcon = p
            On Error Resume Next
            Set MouseIcon = q
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon Is p
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value", "True");
    }

    [AvaloniaTheory]
    [InlineData("c")]
    [InlineData("Me")]
    public void A_Collection_or_form_raises_13_and_keeps_the_icon(string value)
    {
        var run = RunForm($"""
            Dim c As New Collection
            Set MouseIcon = LoadPicture($ICON$)
            On Error Resume Next
            Set MouseIcon = {value}
            Debug.Print Err.Number & "|" & Err.Description
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13|Type mismatch", "3|847");
    }

    [AvaloniaFact]
    public void Clearing_MouseIcon_keeps_MousePointer_at_99()
    {
        var run = RunForm("""
            MousePointer = 99
            Debug.Print CStr(MousePointer)
            Set MouseIcon = LoadPicture()
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & MousePointer
            Set MouseIcon = Nothing
            Debug.Print MouseIcon.Type & "|" & MouseIcon.Handle & "|" & MousePointer
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("99", "0|0|99", "0|0|99");
    }

    [AvaloniaFact]
    public void Set_on_a_new_form_runs_Form_Load_first()
    {
        var run = RunForm("""
            Dim k As Form2, p As Picture
            Set p = LoadPicture($ICON$)
            Set k = New Form2
            Debug.Print "new"
            Set k.MouseIcon = p
            Debug.Print (k.MouseIcon Is p) & "|" & k.MouseIcon.Type & "|" & k.MouseIcon.Width
            """, form2Body: "Debug.Print \"loaded\"");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("new", "loaded", "True|3|847");
    }

    [AvaloniaFact]
    public void Reading_from_a_new_form_runs_Form_Load_first()
    {
        var run = RunForm("""
            Dim k As Form2, p As Picture
            Set k = New Form2
            Debug.Print "new"
            Set p = k.MouseIcon
            Debug.Print p.Type & "|" & p.Handle
            """, form2Body: "Debug.Print \"loaded\"");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("new", "loaded", "0|0");
    }

    [AvaloniaFact]
    public void Form_Load_can_set_its_own_MouseIcon() =>
        RunForm("Set MouseIcon = LoadPicture()").Errors.Should().BeEmpty();

    [AvaloniaFact]
    public void A_saved_MouseIcon_can_be_replaced_by_the_program()
    {
        var run = RunForm("Set MouseIcon = LoadPicture(): Debug.Print MouseIcon.Type & \"|\" & MouseIcon.Handle",
            savedMouseIcon: true);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|0");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reading_a_saved_MouseIcon_before_assignment_stays_refused(bool missingCompanion) =>
        RunForm("Debug.Print MouseIcon.Type", savedMouseIcon: true, missingCompanion: missingCompanion).Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Match("Reading Form1's *MouseIcon* is not implemented*");

    [AvaloniaFact]
    public void Set_Picture_on_the_form_stays_refused() =>
        RunForm("Set Picture = LoadPicture()").Errors.Should().ContainSingle()
            .Which.Should().BeOfType<NotImplementedException>().Which.Message
            .Should().Be("Set on Form1's own Picture is not implemented");

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private sealed record FormRun(List<string> Printed, List<Exception> Errors);

    private static FormRun RunForm(string body, string? form2Body = null, bool savedMouseIcon = false, bool missingCompanion = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var pictures = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture");
        string Literal(string name) => "\"" + Path.Combine(pictures, name).Replace("\"", "\"\"") + "\"";
        FormDefinition AddForm(string name, string code, bool saveMouseIcon = false)
        {
            var savedProperty = saveMouseIcon ? """MouseIcon = "Form1.frx":0000""" : "";
            var source = $"""
                VERSION 5.00
                Begin VB.Form {name}
                   Caption = "{name}"
                   ClientWidth = 3000
                   ClientHeight = 1500
                   {savedProperty}
                End
                Attribute VB_Name = "{name}"
                Option Explicit
                Private Sub Form_Load()
                {code}
                End Sub
                """;
            Dictionary<int, byte[]>? records = null;
            if (saveMouseIcon && !missingCompanion)
            {
                var icon = File.ReadAllBytes(Path.Combine(pictures, "x.ico"));
                records = new() { [0] = [.. BitConverter.GetBytes(icon.Length + 8), 0x6C, 0x74, 0, 0,
                    .. BitConverter.GetBytes(icon.Length), .. icon] };
            }
            var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink(), records)!;
            project.AddForm(form);
            return form;
        }
        if (form2Body is not null)
            AddForm("Form2", form2Body);
        var form1 = AddForm("Form1", body.Replace("$ICON$", Literal("x.ico")).Replace("$BITMAP$", Literal("x24.bmp")), savedMouseIcon);

        var run = new FormRun([], []);
        void Faulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void RuntimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void CompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        try
        {
            VBLoader.RunForm(form1, CancellationToken.None, out var window);
            try { Dispatcher.UIThread.RunJobs(); }
            finally { window.Close(); }
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;
    }
}
