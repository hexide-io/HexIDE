using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A form goes while a <c>WithEvents</c> variable of its own still holds a control (#8378). VB6 SP6 raises no error in any of these
/// programs, native and p-code alike (2026-12-24). The lines each one printed there are the ones expected here, but for the Terminate
/// of a form holding a control drawn on it, which VB6 never raises and HexIDE does.
/// </summary>
public class FormHoldingAControlTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Added = "Private WithEvents c As CommandButton\nPrivate Sub Form_Load()\nSet c = Controls.Add(\"VB.CommandButton\", \"c1\")\nDebug.Print \"load\"\nEnd Sub\n";
    private const string Drawn = "Private WithEvents c As TextBox\nPrivate Sub Form_Load()\nSet c = Text1\nDebug.Print \"load\"\nEnd Sub\n";

    private static async Task<List<string>> Run(string form1, string main)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        project.AddForm(new FormDeserializer().Deserialize(project, ($"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 2000
               ClientWidth = 3000
               Begin VB.TextBox Text1
                  Height = 375
                  Width = 1215
               End
            End
            Attribute VB_Name = "Form1"
            {form1}
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "unload"
            End Sub
            Private Sub Form_Terminate()
                Debug.Print "terminate"
            End Sub

            """).ReplaceLineEndings("\r\n"), new NullSink())!);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"Sub Main()\n{main}\nDebug.Print \"end\"\nEnd Sub\n".ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var printed = new List<string>();
        void Faulted(VBWindowContext _, Exception e) => printed.Add("fault: " + e.Message);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        try
        {
            await VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out _,
                debugController: null, commandLine: null, waitForForms: false);
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
        }
    }

    [AvaloniaTheory]
    [InlineData(Added)]
    [InlineData(Drawn)]
    public async Task A_form_unloaded_and_set_to_Nothing_goes_without_an_error(string form1) =>
        (await Run(form1, "Load Form1\nUnload Form1\nSet Form1 = Nothing\nDebug.Print \"after\"")).Should().Equal("load", "unload", "terminate", "after", "end");

    [AvaloniaTheory]
    [InlineData(Added)]
    [InlineData(Drawn)]
    public async Task A_form_made_with_New_goes_without_an_error(string form1) =>
        (await Run(form1, "Dim f As Form1\nSet f = New Form1\nLoad f\nUnload f\nSet f = Nothing\nDebug.Print \"after\"")).Should().Equal("load", "unload", "terminate", "after", "end");

    [AvaloniaTheory]
    [InlineData(Added)]
    [InlineData(Drawn)]
    public async Task A_program_ends_without_an_error_after_the_form_has_closed(string form1) =>
        (await Run(form1, "Load Form1\nUnload Form1\nDebug.Print \"after\"")).Should().Equal("load", "unload", "after", "end", "terminate");
}
