// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

public class FrxOffsetGrammarTests
{
    private static string FormWithPicture(string offset, bool onForm)
    {
        var picture = $"Picture         =   \"Form1.frx\":{offset}\n";
        var formPicture = onForm ? "   " + picture : "";
        var controlPicture = onForm ? "" : "      " + picture;
        return $$"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption         =   "Form1"
               ClientHeight    =   1500
               ClientLeft      =   60
               ClientTop       =   360
               ClientWidth     =   3000
               LinkTopic       =   "Form1"
            {{formPicture}}   ScaleHeight     =   1500
               ScaleWidth      =   3000
               StartUpPosition =   3  'Windows Default
               Begin VB.PictureBox Picture1
                  Height          =   735
                  Left            =   120
            {{controlPicture}}      ScaleHeight     =   675
                  ScaleWidth      =   1395
                  TabIndex        =   0
                  Top             =   120
                  Width           =   1455
               End
            End
            Attribute VB_Name = "Form1"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            Option Explicit

            """.ReplaceLineEndings("\r\n");
    }

    // https://github.com/hexide-io/HexIDE/issues/6382 records the VB6 repro and the four- and five-digit corpus rows.
    [Theory]
    [InlineData("A000", false)]
    [InlineData("A000", true)]
    [InlineData("B0000", false)]
    [InlineData("9000", false)]
    [InlineData("DEFDEC", false)] // The requested hex run also has a keyword spelling.
    public void A_picture_offset_parses_in_the_designer_prefix(string offset, bool onForm)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(
            FormWithPicture(offset, onForm));

        diagnostics.Should().BeEmpty();
        tree!.module().controlProperties().Should().NotBeNull();
    }

    [Theory]
    [InlineData("A00")]
    [InlineData("A00G")]
    public void Other_identifiers_are_still_rejected_as_offsets(string offset)
    {
        VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(FormWithPicture(offset, false))
            .Diagnostics.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("Debug.Print \"A\"", "Debug.Print \"B\"")]
    [InlineData("x = \"A\"", "Beep")]
    [InlineData("x = \"A\"", "Dead")]
    [InlineData("x = \"A\"", "Face")]
    public void A_colon_after_a_string_still_separates_two_statements(string first, string second)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree($"""
            Sub Main()
                {first}:{second}
            End Sub
            Sub Dead()
            End Sub
            Sub Face()
            End Sub
            """);

        diagnostics.Should().BeEmpty();
        var block = tree!.module().moduleBody().moduleBodyElement(0).subStmt().block();
        block.colonSep().Should().ContainSingle();
        block.blockStmt().Select(statement => statement.GetText()).Should().Equal(first, second);
    }
}
