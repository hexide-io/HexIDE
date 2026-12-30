using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A form written by hand, by a script or by an assistant often has no <c>_ExtentX</c> and <c>_ExtentY</c> for a control of VB6's
/// OCXs, which VB6 always writes. Such a form is read and written like any other (#9238).
/// </summary>
public class InBoxControlWithoutExtentsTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    internal static string Form(string type, string own = "") =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n   ClientHeight    =   3195\r\n   ClientLeft      =   60\r\n"
        + "   ClientTop       =   345\r\n   ClientWidth     =   4680\r\n   ScaleHeight     =   3195\r\n   ScaleWidth      =   4680\r\n"
        + $"   Begin {type} Control1 \r\n      Height          =   375\r\n      Left            =   0\r\n      TabIndex        =   0\r\n"
        + $"      Top             =   2820\r\n      Width           =   4680\r\n{own}   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static FormDefinition Read(string source)
    {
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink);
        sink.Errors.Should().BeEmpty();
        return form!;
    }

    public static IEnumerable<TheoryDataRow<string>> TypeNames() => FormDeserializer.InBoxComponents
        .SelectMany(control => control.Libraries.Select(library => library.TypeName(control.ControlClassName)))
        .Append("MSComctlLib.TreeView").Distinct().Select(name => new TheoryDataRow<string>(name));

    [Theory]
    [MemberData(nameof(TypeNames))]
    public void Every_control_can_be_written(string type)
    {
        var form = Read(Form(type));

        var write = () => new FormSerializer().Serialize(form, "Form1.frm").frmText;

        write.Should().NotThrow().Which.Should().Contain($"Begin {type} Control1");
    }

    private const string Version = "      _Version        =   393216\r\n";

    private static string Extents(int x, int y) => $"      _ExtentX        =   {x}\r\n      _ExtentY        =   {y}\r\n";

    // VB6 SP6, 2026-12-29: it shows a control at its extents and not at its Width and Height, and one without the two lines, or with one of
    // them, at a small fixed size. With the size's own extents the form looks the same in both.
    [Theory]
    [InlineData("MSComctlLib.StatusBar", "", 8255, 661)]
    [InlineData("MSComctlLib.StatusBar", "      Align           =   2  'Align Bottom\r\n", 8255, 661)]
    [InlineData("MSComctlLib.TabStrip", "", 8255, 661)]
    [InlineData("TabDlg.SSTab", "", 8255, 661)]
    [InlineData("MSComctlLib.Slider", "", 8255, 661)]
    public void Missing_extents_are_written_from_the_size_and_nothing_else_changes(string type, string align, int x, int y)
    {
        var whole = Read(Form(type, align + Extents(5001, 688) + Version));
        whole.CanSaveFaithfully.Should().BeTrue();
        var (withThem, _) = new FormSerializer().Serialize(whole, "Form1.frm");
        withThem.Should().Contain(Extents(5001, 688));

        foreach (var lines in new[] { "", "      _ExtentX        =   5001\r\n" })
        {
            var form = Read(Form(type, align + lines + Version));

            form.CanSaveFaithfully.Should().BeTrue();
            var (written, _) = new FormSerializer().Serialize(form, "Form1.frm");
            written.Should().Be(withThem.Replace(Extents(5001, 688), Extents(x, y)));
            new FormSerializer().Serialize(Read(written), "Form1.frm").frmText.Should().Be(written);
        }
    }
}
