using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Views;

// HexIDE's load refusal for the placeholder reported in https://github.com/hexide-io/HexIDE/issues/7534.
public class UnloadedUserControlTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unloaded_UserControl_refuses_before_Form_Initialize(bool insidePictureBox)
    {
        var project = await LoadProject(insidePictureBox);

        var (printed, refusal) = Run(project);

        printed.Should().BeEmpty("the run should refuse before Initialize (output: {0}, refusal: {1})",
            string.Join(", ", printed), refusal?.Message ?? "none");
        refusal.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("HexIDE cannot create Gauge1 (P.Gauge), because its UserControl didn't load.");
    }

    [AvaloniaFact]
    public async Task An_unloaded_UserControl_refuses_before_MDIForm_Initialize()
    {
        var project = await LoadProject(insidePictureBox: true, mdi: true);

        var (printed, refusal) = Run(project);

        printed.Should().BeEmpty();
        refusal.Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task A_loaded_UserControl_runs_Form_Initialize()
    {
        var project = await LoadProject(insidePictureBox: false, validControl: true);

        var (printed, refusal) = Run(project);

        refusal.Should().BeNull();
        printed.Should().StartWith("Initialize");
    }

    // VB6 runs the form with the new name at once: "a-control-vb6-cannot-load-renders-as-an-empty-box.md" (#9259).
    [AvaloniaTheory]
    [InlineData("Shop", "Gauge"), InlineData("P", "Knob")]
    public async Task A_UserControl_renamed_since_its_form_was_read_runs(string projectName, string name)
    {
        var project = await LoadProject(insidePictureBox: false, validControl: true);
        var module = project.Modules.Single();
        project.Name = projectName;
        module.FormPart!.Components[0].SetProperty(VBProperties.NameProperty, name);
        module.Name = name;

        var (printed, refusal) = Run(project);

        refusal.Should().BeNull();
        printed.Should().Equal("Initialize", name);
    }

    // A loaded .ctl must still run on an MDI child, beside #7494's own MDI exclusion of the placeholder.
    [AvaloniaFact]
    public async Task A_loaded_UserControl_runs_on_an_MDI_child()
    {
        var project = await LoadProject(insidePictureBox: false, validControl: true, mdiChild: true);

        var (printed, refusal) = Run(project);

        refusal.Should().BeNull();
        printed.Should().Equal("Initialize", "Gauge");
    }

    internal static async Task<ProjectDefinition> LoadProject(bool insidePictureBox, bool mdi = false, bool validControl = false,
        bool mdiChild = false, string gaugeFormName = "Form1")
    {
        const string gauge = """
            Begin P.Gauge Gauge1
               Left = 120
               Top = 120
               Height = 600
               Width = 1200
            End
            """;
        var placement = insidePictureBox ? $"""
            Begin VB.PictureBox Picture1
               Align = 1
               Height = 900
               Width = 3000
               {gauge}
            End
            """ : gauge;
        var formType = mdi ? "MDIForm" : "Form";
        var dir = ResolvedTemp.CreateDirectory("hexide-unloaded-uc-");
        try
        {
            Write("Gauge.ctl", validControl ? """
                VERSION 5.00
                Begin VB.UserControl Gauge
                   ClientHeight = 600
                   ClientWidth = 1200
                End
                Attribute VB_Name = "Gauge"
                """ : "Attribute VB_Name = \"Gauge\"");
            Write(gaugeFormName + ".frm", $"""
                VERSION 5.00
                Begin VB.{formType} {gaugeFormName}
                   {(mdiChild ? "MDIChild = -1" : "")}
                   ClientHeight = 1500
                   ClientWidth = 3000
                   {placement}
                End
                Attribute VB_Name = "{gaugeFormName}"
                Private Sub {formType}_Initialize()
                    Debug.Print "Initialize"
                End Sub
                Private Sub {formType}_Load()
                    Debug.Print TypeName(Gauge1)
                End Sub
                """);
            if (mdiChild)
                Write("MDIForm1.frm", $"""
                    VERSION 5.00
                    Begin VB.MDIForm MDIForm1
                       ClientHeight = 3000
                       ClientWidth = 4000
                    End
                    Attribute VB_Name = "MDIForm1"
                    Private Sub MDIForm_Load()
                        {gaugeFormName}.Show
                    End Sub
                    """);
            Write("P.vbp", $"""
                Type=Exe
                Form={gaugeFormName}.frm
                {(mdiChild ? "Form=MDIForm1.frm" : "")}
                UserControl=Gauge.ctl
                Startup="{(mdiChild ? "MDIForm1" : gaugeFormName)}"
                Name="P"
                """);

            var loaded = await new ProjectLoader().LoadAsync(Path.Combine(dir, "P.vbp"), Substitute.For<IDeserializeErrorSink>());
            var project = loaded.Project;
            var expectedClass = validControl ? typeof(UserControlComponentClass) : typeof(PlaceholderComponentClass);
            ProjectLoader.BuildUserControlRegistry(project)["P.Gauge"].Should().BeOfType(expectedClass);
            var gaugeForm = project.Forms.Single(form => form.Name == gaugeFormName);
            var component = gaugeForm.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Gauge1");
            component.BaseClass.Should().BeOfType(expectedClass);
            component.Container!.GetPropertyOrDefault(VBProperties.NameProperty).Should().Be(insidePictureBox ? "Picture1" : gaugeFormName);
            return project;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        void Write(string name, string text) => File.WriteAllText(Path.Combine(dir, name), text.ReplaceLineEndings("\r\n") + "\r\n");
    }

    private static (List<string> Printed, NotImplementedException? Refusal) Run(ProjectDefinition project)
    {
        var printed = new List<string>();
        using var cancel = new CancellationTokenSource();
        VBDebugConsole.Output += printed.Add;
        try
        {
            _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);
            Dispatcher.UIThread.RunJobs();
            return (printed, null);
        }
        catch (NotImplementedException refusal)
        {
            return (printed, refusal);
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= printed.Add;
        }
    }
}
