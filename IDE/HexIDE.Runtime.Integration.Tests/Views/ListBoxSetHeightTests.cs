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
/// A ListBox's Height as code sets it, in whole rows (#8897). Each line is a statement and the Height that VB6 SP6 read back after it for each of the lists, on
/// 2026-12-25, native and p-code alike, in Form_Load and on a form already shown (docs/vb6-fidelity-oracle/a-listboxs-loaded-height-in-whole-rows.md).
/// </summary>
public class ListBoxSetHeightTests
{
    private const string Rows = """
        Height = 1000    |  840 |  960 |  840 |  840 | 1000 | 1000 |  840 |  870
        Height = 1000    |  840 |  960 |  840 |  840 | 1000 | 1000 |  840 |  870
        Height = 1005    |  840 |  960 |  840 |  840 | 1005 | 1005 |  840 |  870
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Width = 1400     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Width = 1400     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Left = Left      |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Left = Left + 15 |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Height = 1100    | 1035 |  960 | 1035 | 1035 | 1005 | 1100 | 1035 |  870
        Height = 300     |  255 |  285 |  255 |  255 |  225 |  300 |  255 |  330
        Height = 10      |  255 |   60 |  255 |  255 |  225 |  255 |  255 |  330
        Height = 2000    | 1815 | 1860 | 1815 | 1815 | 1980 | 2000 | 1815 | 1950
        Height = 652     |  652 |  510 |  652 |  652 |  615 |  652 |  652 |  600
        Height = 658     |  645 |  510 |  645 |  645 |  615 |  658 |  645 |  600
        MOVE 1000        |  840 |  960 |  840 |  840 | 1000 | 1000 |  840 |  870
        MOVE 495         |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        MOVELEFT         |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  330
        Height = 1230    | 1230 | 1185 | 1230 | 1230 | 1200 | 1230 | 1230 | 1140
        FontSize = 12    |  960 | 1050 |  960 |  960 |  930 | 1230 |  960 | 1140
        Height = 1000    |  960 |  720 |  960 |  960 |  930 | 1000 |  960 |  870
        FontSize = 8.25  |  840 |  510 |  840 |  840 |  810 | 1000 |  840 |  690
        FontBold = True  |  840 |  510 |  840 |  840 |  810 | 1000 |  840 |  690
        FontBold = False |  840 |  510 |  840 |  840 |  810 | 1000 |  840 |  690
        Height = 1000    |  840 |  960 |  840 |  840 | 1000 | 1000 |  840 |  900
        Visible = False  |  840 |  960 |  840 |  840 | 1000 | 1000 |  840 |  900
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        Visible = True   |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        Enabled = False  |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        Height = 1100    | 1035 |  960 | 1035 | 1035 | 1005 | 1100 | 1035 |  900
        ADD              | 1035 |  960 | 1035 | 1035 | 1005 | 1100 | 1035 |  900
        Height = 495     |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        ADD              |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        Refresh          |  450 |  285 |  450 |  450 |  420 |  495 |  450 |  480
        """;

    [AvaloniaTheory]
    [InlineData(1, "")]
    [InlineData(2, "Style = 1 'Checkbox")]
    [InlineData(3, "MultiSelect = 2 'Extended")]
    [InlineData(4, "Columns = 2")]
    [InlineData(5, "Appearance = 0 'Flat")]
    [InlineData(6, "IntegralHeight = 0 'False")]
    [InlineData(7, "Visible = 0 'False")]
    [InlineData(8, "BeginProperty Font\nName = \"Arial\"\nSize = 12\nCharset = 0\nWeight = 400\nUnderline = 0 'False\nItalic = 0 'False\nStrikethrough = 0 'False\nEndProperty")]
    public void Each_statement_leaves_the_height_that_VB6_leaves(int column, string saved)
    {
        var rows = Rows.Split('\n').Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToArray();
        var code = string.Concat(rows.Select(row => row[0] switch
        {
            "MOVE 1000" => "List1.Move List1.Left, List1.Top, 1500, 1000",
            "MOVE 495" => "List1.Move List1.Left, List1.Top, 1500, 495",
            "MOVELEFT" => "List1.Move List1.Left + 15",
            "ADD" => "List1.AddItem \"one more\"",
            var step => "List1." + step.Replace("= Left", "= List1.Left"),
        } + "\nDebug.Print List1.Height\n"));

        Run(code, "Height = 1230\n" + saved).Zip(rows).Where(pair => pair.First != pair.Second[column])
            .Select(pair => $"{pair.Second[0]} is {pair.Second[column]} in VB6, {pair.First} here").Should().BeEmpty();
    }

    // Reasoned: another font's rows aren't in the table, so the height is kept, as it was.
    [AvaloniaFact]
    public void A_font_whose_rows_nobody_measured_keeps_the_height() =>
        Run("List1.FontName = \"Georgia\": List1.Height = 1000\nDebug.Print List1.Height\n", "Height = 1230").Should().Equal("1000");

    private static List<string> Run(string code, string saved)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 7000
               ClientWidth = 9000
               Begin VB.ListBox List1
                  Left = 120
                  Top = 120
                  Width = 1500
            {saved}
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
            {code}
            End Sub

            """.ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink())!;
        project.AddForm(form);
        List<string> printed = [];
        List<Exception> faults = [];
        void Print(string line) => printed.Add(line.Trim());
        void Faulted(VBWindowContext context, Exception error) => faults.Add(error);
        VBDebugConsole.Output += Print;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += Faulted;
        VBWindowContext.CompileError += Faulted;
        using var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out _);
            Dispatcher.UIThread.RunJobs();
            faults.Should().BeEmpty();
            return printed;
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= Print;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }
}
