using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// <c>x.P = Text1</c> without <c>Set</c> (#8946): a Property Let that takes a Variant or an object gets the control, the form or the
/// font, and one of a plain type gets the default member's value. Measured on VB6 SP6, native and p-code alike, on 2026-12-25.
/// </summary>
public class ObjectGivenToPropertyLetFormTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static string Let(string name, string type, string index = "") =>
        $"Public Property Let {name}({index}ByVal q As {type})\nDebug.Print \"{name} \" & TypeName(q)\nEnd Property\n";

    private static readonly string Lets = Let("PVar", "Variant") + Let("PObj", "Object") + Let("PHel", "Held") + Let("PLng", "Long");

    private static readonly string Rec = Lets + Let("Txt", "TextBox") + Let("Ctl", "Control") + Let("Str", "String") + Let("Dbl", "Double")
        + Let("Fnt", "StdFont") + Let("Pic", "StdPicture") + Let("IPic", "IPictureDisp") + Let("Frm", "Form") + Let("Frm1", "Form1")
        + Let("IVar", "Variant", "ByVal i As Long, ");

    [AvaloniaTheory]
    [InlineData("x.PVar = Text1", "PVar TextBox; 0")]
    [InlineData("x.PObj = Text1", "PObj TextBox; 0")]
    [InlineData("x.Txt = Text1", "Txt TextBox; 0")]
    [InlineData("x.Ctl = Text1", "Ctl TextBox; 0")]
    [InlineData("x.IVar(1) = Text1", "IVar TextBox; 0")]
    [InlineData("x.Str = Text1", "Str String; 0")]
    [InlineData("x.Dbl = Text1", "13")]
    [InlineData("o.PVar = Text1", "PVar TextBox; 0")]
    [InlineData("o.PObj = Text1", "PObj TextBox; 0")]
    [InlineData("o.PHel = Text1", "13")]
    [InlineData("o.Txt = Text1", "Txt TextBox; 0")]
    [InlineData("o.Ctl = Text1", "Ctl TextBox; 0")]
    [InlineData("o.IVar(1) = Text1", "IVar TextBox; 0")]
    [InlineData("o.Str = Text1", "Str String; 0")]
    [InlineData("o.PLng = Text1", "13")]
    [InlineData("o.Dbl = Text1", "13")]
    [InlineData("o.PVar = Form1", "PVar Form1; 0")]
    [InlineData("o.PObj = Form1", "PObj Form1; 0")]
    [InlineData("x.Frm = Form1", "Frm Form1; 0")]
    [InlineData("o.Frm = Form1", "Frm Form1; 0")]
    [InlineData("x.Frm1 = Form1", "Frm1 Form1; 0")]
    [InlineData("o.Frm1 = Form1", "Frm1 Form1; 0")]
    [InlineData("o.Frm = h", "13")]
    [InlineData("x.Fnt = Form1.Font", "Fnt Font; 0")]
    [InlineData("o.Fnt = Form1.Font", "Fnt Font; 0")]
    [InlineData("x.Fnt = Text1.Font", "Fnt Font; 0")]
    [InlineData("o.Fnt = h", "13")]
    [InlineData("o.Pic = h", "13")]
    // A form's own property.
    [InlineData("Form1.PVar = h", "PVar Held; 0")]
    [InlineData("Form1.PObj = h", "PObj Held; 0")]
    [InlineData("Form1.PHel = h", "PHel Held; 0")]
    [InlineData("Form1.PLng = h", "PLng Long; 0")]
    // A placed UserControl's, by its name and through variables. Its Tag is the container's, and takes the value.
    [InlineData("UC1.PVar = h", "PVar Held; 0")]
    [InlineData("UC1.PObj = h", "PObj Held; 0")]
    [InlineData("UC1.PHel = h", "PHel Held; 0")]
    [InlineData("UC1.PLng = h", "PLng Long; 0")]
    [InlineData("UC1.IVar(1) = h", "IVar Held; 0")]
    [InlineData("UC1.PVar = Text1", "PVar TextBox; 0")]
    [InlineData("UC1.Ctl = Text1", "Ctl TextBox; 0")]
    [InlineData("UC1.PLng = plain", "438")]
    [InlineData("UC1.Tag = h: Debug.Print UC1.Tag", "5; 0")]
    [InlineData("Set o = UC1: o.PVar = h", "PVar Held; 0")]
    [InlineData("Set o = UC1: o.PHel = h", "PHel Held; 0")]
    [InlineData("Set o = UC1: o.IVar(1) = h", "IVar Held; 0")]
    [InlineData("Set o = UC1: o.PLng = plain", "13")]
    [InlineData("Set o = UC1: o.Tag = h: Debug.Print UC1.Tag", "5; 0")]
    [InlineData("Set c = UC1: c.PVar = h", "PVar Held; 0")]
    [InlineData("Set c = UC1: c.PObj = Text1", "PObj TextBox; 0")]
    [InlineData("Set c = UC1: c.PLng = h", "PLng Long; 0")]
    [InlineData("Set c = UC1: c.PLng = plain", "13")]
    [InlineData("Set u = UC1: u.PVar = h", "PVar Held; 0")]
    [InlineData("Set u = UC1: u.PLng = plain", "438")]
    // A control's own property takes the value, as before.
    [InlineData("Text1.Text = Text2: Debug.Print Text1.Text", "second; 0")]
    [InlineData("Text1.Text = h: Debug.Print Text1.Text", "5; 0")]
    public void What_the_property_gets(string statement, string expected) =>
        string.Join("; ", Run($"Dim x As New Rec, o As Object, h As New Held, plain As Object, c As Control, u As UC\nSet o = x: Set plain = New Plain\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)"))
            .Should().Be(expected);

    private static List<string> Run(string load)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        var placed = new FormDeserializer().Deserialize(project,
            "VERSION 5.00\r\nBegin VB.UserControl UC\r\nClientWidth = 600\r\nEnd\r\nAttribute VB_Name = \"UC\"\r\n", new NullSink())!;
        var control = new ModuleDefinition(project, "UC", ModuleKind.UserControl);
        control.UpdateCode((Lets + Let("IVar", "Variant", "ByVal i As Long, ") + Let("Ctl", "Control")).ReplaceLineEndings("\r\n"));
        control.UpdateFormPart(placed);
        project.AddModule(control);
        registry["P.UC"] = UserControlComponentClass.ForModule("P.UC", placed, registry);
        const string controls = "   Begin P.UC UC1\n      Width = 900\n      Height = 600\n   End\n   Begin VB.TextBox Text1\n      Text = \"abc\"\n   End\n   Begin VB.TextBox Text2\n      Text = \"second\"\n   End";
        var text = $"VERSION 5.00\nBegin VB.Form Form1\n   Caption = \"F\"\n{controls}\nEnd\nAttribute VB_Name = \"Form1\"\n"
            + $"Private Sub Form_Load()\n{load}\nEnd Sub\n{Lets}";
        var form = new FormDeserializer().Deserialize(project, text.ReplaceLineEndings("\r\n"), new NullSink(), extraComponents: registry)!;
        project.AddForm(form);
        foreach (var (name, code) in new[]
                 {
                     ("Rec", Rec), ("Plain", "Public N As Long\n"), ("Held", "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nValue = 5\nEnd Property\n")
                 })
        {
            var module = new ModuleDefinition(project, name, ModuleKind.ClassModule);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }

        var printed = new List<string>();
        Action<string> print = printed.Add;
        void OnFaulted(VBWindowContext _, Exception e) => printed.Add(e.ToString());
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => printed.Add(e.ToString());
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => printed.Add(e.ToString());
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out _);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return printed;
    }
}
