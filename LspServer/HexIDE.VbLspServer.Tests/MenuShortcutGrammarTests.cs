// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

public class MenuShortcutGrammarTests
{
    // VB6 SP6 built ^{F9} in #6542. See docs/vb6-fidelity-oracle/what-vb6-writes-for-a-menu-in-a-frm.md
    // for the measured saved spellings. The other modifier combinations here exercise the server's syntax.
    [Theory]
    [InlineData("^{F9}")]
    [InlineData("{F1}")]
    [InlineData("+{F7}")]
    [InlineData("%{F4}")]
    [InlineData("^+{F2}")]
    [InlineData("^+%O")]
    [InlineData("^O")]
    // VB6's own spellings, from docs/vb6-fidelity-oracle/what-vb6-writes-for-a-menu-in-a-frm.md (#6542's review).
    [InlineData("+^{F1}")]
    [InlineData("^{INSERT}")]
    public void A_menu_shortcut_parses_in_a_form_prefix(string shortcut)
    {
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.Menu mnuTop
                  Caption = "&Tools"
                  Begin VB.Menu mnuBuild
                     Caption = "&Build"
                     Shortcut = {shortcut}
                  End
               End
            End
            Attribute VB_Name = "Form1"
            Option Explicit
            """ + "\n";

        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(source);
        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
    }

    [Fact]
    public void A_form_prefix_still_accepts_literals_and_a_nested_property_guid()
    {
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               Tag = $"metadata"
               ClientHeight = 3000
               BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
                  Name = "Tahoma"
               EndProperty
            End
            Attribute VB_Name = "Form1"
            Option Explicit
            """ + "\n";

        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(source);
        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
    }
}
