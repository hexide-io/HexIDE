using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 saves: #1087, issuecomment-6427372779 and issuecomment-6428228813.
public class StatusBarPersistenceTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    internal static string Corpus(string folder)
    {
        foreach (var half in new[] { "saved", "pending" })
        {
            var path = Path.Join(RepoTree.Root(), "corpus", "inbox-controls", half, folder, "Form1.frm");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException(folder);
    }

    [Theory]
    [InlineData("statusbar")]
    [InlineData("statusbar-picture")]
    public void Measured_saves_round_trip_byte_for_byte(string folder)
    {
        var path = Corpus(folder);
        var bytes = File.ReadAllBytes(path);
        var source = Encoding.UTF8.GetString(bytes);
        var companion = Path.ChangeExtension(path, ".frx");
        var originalFrx = File.Exists(companion) ? File.ReadAllBytes(companion) : null;
        var blobs = originalFrx == null ? null : FrxDeserializer.Read(originalFrx, source);
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe");
        var form = new FormDeserializer().Deserialize(project, source, new Sink(), frxBlobs: blobs)!;
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, frx) = new FormSerializer().Serialize(form, "Form1.frm");
        Encoding.UTF8.GetBytes(text).Should().Equal(bytes);
        if (originalFrx == null) frx.Should().BeNull();
        else frx.Should().Equal(originalFrx);
    }

    // s0–s4 recreate the VB6 SP6 saves described in #6554 (oracle PR #6560).
    internal static string FontForm(VBFont? formFont = null, VBFont? barFont = null)
    {
        static string Block(VBFont? font, string indent, string guid) => font is { } value
            ? $"""
                {indent}BeginProperty Font {guid}
                {indent}   Name            =   "{value.FontFamilyName}"
                {indent}   Size            =   {value.Size.ToString(CultureInfo.InvariantCulture)}
                {indent}   Charset         =   0
                {indent}   Weight          =   {value.Weight}
                {indent}   Underline       =   0   'False
                {indent}   Italic          =   0   'False
                {indent}   Strikethrough   =   0   'False
                {indent}EndProperty

                """
            : "";

        return $$"""
            VERSION 5.00
            Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
            Begin VB.Form Form1{{" "}}
               Caption         =   "Form1"
               ClientHeight    =   4500
               ClientLeft      =   60
               ClientTop       =   345
               ClientWidth     =   6000
            {{Block(formFont, "   ", "")}}   LinkTopic       =   "Form1"
               ScaleHeight     =   4500
               ScaleWidth      =   6000
               StartUpPosition =   3  'Windows Default
               Begin VB.CommandButton Command1{{" "}}
                  Caption         =   "Command1"
                  Height          =   375
                  Left            =   120
                  TabIndex        =   0
                  Top             =   120
                  Width           =   1215
               End
               Begin MSComctlLib.StatusBar StatusBar1{{" "}}
                  Align           =   2  'Align Bottom
                  Height          =   375
                  Left            =   0
                  TabIndex        =   1
                  Top             =   4125
                  Width           =   6000
                  _ExtentX        =   10583
                  _ExtentY        =   661
                  _Version        =   393216
                  BeginProperty Panels {8E3867A5-8586-11D1-B16A-00C0F0283628}{{" "}}
                     NumPanels       =   1
                     BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628}{{" "}}
                     EndProperty
                  EndProperty
            {{Block(barFont, "      ", "{0BE35203-8F91-11CE-9DE3-00AA004BB851} ")}}   End
            End
            Attribute VB_Name = "Form1"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            Option Explicit

            """.ReplaceLineEndings("\r\n");
    }

    private static FormDefinition Load(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source, new Sink())!;

    private static ComponentInstance Bar(FormDefinition form) =>
        form.Components.Single(c => c.BaseClass is StatusBarComponentClass);

    [Fact]
    public void With_the_default_form_font_an_absent_StatusBar_Font_stays_absent()
    {
        var source = FontForm();
        var (text, _) = new FormSerializer().Serialize(Load(source), "Form1.frm");
        text.Should().Be(source);
        var (saved, _) = new VbFrmFormatDeserializer().Deserialize(text);
        saved.SubComponents.Single(c => c.Name == "StatusBar1").Properties.Should().NotContainKey("Font");
    }

    // VB6 SP6 Ctrl+S measurements, 2026-12-12 (#6861).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StatusBar_writes_MousePointer_then_any_Font_and_OLEDropMode_after_Panels(bool withFontAndDropMode)
    {
        const string mousePointer = "      MousePointer    =   2\r\n";
        var dropMode = withFontAndDropMode ? "      OLEDropMode     =   1\r\n" : "";
        var fixture = FontForm(barFont: withFontAndDropMode ? new VBFont("Arial", 9.75, bold: true) : null);
        var version = fixture.IndexOf("      _Version", StringComparison.Ordinal);
        var barEnd = fixture.IndexOf("   End\r\nEnd\r\n", version, StringComparison.Ordinal);
        var fontStart = withFontAndDropMode
            ? fixture.IndexOf("      BeginProperty Font ", version, StringComparison.Ordinal)
            : barEnd;
        var font = fixture[fontStart..barEnd];
        var source = fixture[..version] + mousePointer + font + dropMode + fixture[version..fontStart] + fixture[barEnd..];
        var expected = fixture[..fontStart] + mousePointer + font + dropMode + fixture[barEnd..];

        var (text, _) = new FormSerializer().Serialize(Load(source), "Form1.frm");
        text.Should().Be(expected);
    }

    // VB6 SP6 Ctrl+S cases s1 and s2, 2026-12-14, oracle PR #7019 (#6861). The input puts the lines out of VB6's
    // order: s1 has MousePointer and MouseIcon first, and s2 has OLEDropMode, Enabled and the Font first, and
    // MousePointer and MouseIcon last.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StatusBar_writes_MousePointer_Enabled_Font_MouseIcon_then_OLEDropMode_after_Panels(bool s2)
    {
        const string mousePointer = "      MousePointer    =   99\r\n";
        const string mouseIcon = "      MouseIcon       =   \"Form1.frx\":0000\r\n";
        var enabled = s2 ? "      Enabled         =   0   'False\r\n" : "";
        var dropMode = s2 ? "      OLEDropMode     =   1\r\n" : "";
        var fixture = FontForm(barFont: s2 ? new VBFont("Arial", 9.75, bold: true) : null);
        var version = fixture.IndexOf("      _Version", StringComparison.Ordinal);
        var barEnd = fixture.IndexOf("   End\r\nEnd\r\n", version, StringComparison.Ordinal);
        var fontStart = s2 ? fixture.IndexOf("      BeginProperty Font ", version, StringComparison.Ordinal) : barEnd;
        var font = fixture[fontStart..barEnd];
        var source = s2
            ? fixture[..version] + dropMode + enabled + font + fixture[version..fontStart] + mousePointer + mouseIcon + fixture[barEnd..]
            : fixture[..version] + mousePointer + mouseIcon + fixture[version..barEnd] + fixture[barEnd..];
        var expected = fixture[..fontStart] + mousePointer + enabled + font + mouseIcon + dropMode + fixture[barEnd..];
        var record = RichTextBoxPersistenceTests.MouseIconRecord();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source, new Sink(),
            FrxDeserializer.Read(record, source))!;

        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        text.Should().Be(expected);
        companion.Should().Equal(record);
    }

    [Theory]
    [InlineData("Courier New", 9.75, "MS Sans Serif", 8.25)] // s2
    [InlineData(null, 0, "Arial", 9.75)] // s3
    [InlineData("Tahoma", 8.25, "Tahoma", 8.25)] // s4
    public void Explicit_StatusBar_fonts_round_trip_after_Panels(string? formName, double formSize, string barName, double barSize)
    {
        var barFont = new VBFont(barName, barSize);
        var source = FontForm(formName is null ? null : new VBFont(formName, formSize), barFont);
        var (text, frx) = new FormSerializer().Serialize(Load(source), "Form1.frm");
        Encoding.ASCII.GetBytes(text).Should().Equal(Encoding.ASCII.GetBytes(source));
        frx.Should().BeNull();
        Bar(Load(text)).GetPropertyOrDefault(VBProperties.FontProperty).Should().Be(barFont);
    }

    [Fact]
    public void A_designer_Font_edit_writes_the_StatusBar_Font_after_Panels()
    {
        var formFont = new VBFont("Tahoma", 8.25);
        var editedFont = new VBFont("Arial", 9.75);
        var form = Load(FontForm(formFont));
        Bar(form).SetProperty(VBProperties.FontProperty, editedFont);

        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().Be(FontForm(formFont, editedFont));
    }
}
