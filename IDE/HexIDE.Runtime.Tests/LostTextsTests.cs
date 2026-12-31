using System;
using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A form is read-only where a save would lose a text of a control that VB6 keeps in the companion, and only there (#6731). The save wrote
/// the citation, <c>$"Form1.frx":0000</c>, as the text, and left the record out.
/// </summary>
public class LostTextsTests
{
    private const string Citation = "$\"Form1.frx\":0000";
    private const string Strip = "Begin MSComctlLib.TabStrip c\nBeginProperty Tabs {1EFB6598-857C-11D1-B16A-00C0F0283628}\nNumTabs = 1\n"
        + "BeginProperty Tab1 {1EFB659A-857C-11D1-B16A-00C0F0283628}\n@\nEndProperty\nEndProperty\nEnd\n";
    private const string Panel = "Begin MSComctlLib.StatusBar c\nAlign = 2\nBeginProperty Panels {8E3867A5-8586-11D1-B16A-00C0F0283628}\nNumPanels = 1\n"
        + "BeginProperty Panel1 {8E3867AB-8586-11D1-B16A-00C0F0283628}\n@\nEndProperty\nEndProperty\nEnd\n";
    private const string Button = "Begin MSComctlLib.Toolbar c\nAlign = 1\nBeginProperty Buttons {66833FE8-8583-11D1-B16A-00C0F0283628}\nNumButtons = 1\n"
        + "BeginProperty Button1 {66833FEA-8583-11D1-B16A-00C0F0283628}\n@\nEndProperty\nEndProperty\nEnd\n";
    private const string Menu = "Begin MSComctlLib.Toolbar c\nAlign = 1\nBeginProperty Buttons {66833FE8-8583-11D1-B16A-00C0F0283628}\nNumButtons = 1\n"
        + "BeginProperty Button1 {66833FEA-8583-11D1-B16A-00C0F0283628}\nStyle = 5\nBeginProperty ButtonMenus {66833FEC-8583-11D1-B16A-00C0F0283628}\n"
        + "NumButtonMenus = 1\nBeginProperty ButtonMenu1 {66833FEE-8583-11D1-B16A-00C0F0283628}\n@\nEndProperty\nEndProperty\nEndProperty\nEndProperty\nEnd\n";
    private const string Column = "Begin MSComctlLib.ListView c\nNumItems = 1\nBeginProperty ColumnHeader(1) {BDD1F052-858B-11D1-B16A-00C0F0283628}\n@\n"
        + "Object.Width = 2646\nEndProperty\nEnd\n";
    private const string Images = "Begin MSComctlLib.ImageList c\nBeginProperty Images {2C247F25-8591-11D1-B16A-00C0F0283628}\nNumListImages = 1\n"
        + "BeginProperty ListImage1 {2C247F27-8591-11D1-B16A-00C0F0283628}\nPicture = \"Form1.frx\":000A\n@\nEndProperty\nEndProperty\nEnd\n";

    private static string Own(string type) => $"Begin {type} c\n@\nEnd\n";

    /// <summary>The control, the property as its file has it, and what the sentence calls it, or null where a save gives it back whole.</summary>
    public static TheoryData<string, string, string?> Texts()
    {
        var rows = new TheoryData<string, string, string?>();
        void Add(string control, string? item, params string[] properties)
        {
            foreach (var property in properties)
                rows.Add(control, property, item is null ? null : item + property.Replace("Object.", ""));
        }
        Add(Strip, "Tab1.", "Caption", "Key", "Object.Tag", "Object.ToolTipText");
        Add(Strip.Replace("@", "ImageVarType = 8\n@"), "Tab1.", "ImageKey");
        Add(Images, "ListImage1.", "Key", "Object.Tag");
        // With something in it that HexIDE doesn't know, the whole block is carried.
        Add(Images.Replace("@", "Other = 1\n@"), null, "Key", "Object.Tag");
        Add(Own("MSMask.MaskEdBox"), "", "Format", "Mask", "PromptChar");
        Add(Own("MSComDlg.CommonDialog"), null, "DefaultExt", "DialogTitle", "FileName", "Filter", "FontName", "HelpFile", "HelpKey", "InitDir");
        Add(Own("TabDlg.SSTab"), null, "TabCaption(0)", "TabCaption(1)");
        Add(Panel, null, "Text", "Key", "Object.Tag", "Object.ToolTipText");
        Add(Own("MSComctlLib.Toolbar"), null, "HelpFile");
        Add(Button, null, "Caption", "Key", "Description", "Object.ToolTipText", "Object.Tag");
        Add(Menu, null, "Text", "Key", "Object.Tag");
        Add(Column, null, "Text", "Key", "Object.Tag");
        Add(Own("MSComctlLib.TreeView"), null, "PathSeparator");
        Add(Own("MSComctlLib.ImageCombo"), null, "Text");
        Add(Own("MSComCtl2.DTPicker"), null, "CustomFormat");
        Add(Own("MSFlexGridLib.MSFlexGrid"), null, "FormatString");
        Add(Own("MSWinsockLib.Winsock"), null, "RemoteHost");
        foreach (var type in new[] { "MSComctlLib.TabStrip", "MSComctlLib.ImageList", "MSMask.MaskEdBox", "MSComctlLib.TreeView", "MSComctlLib.ListView" })
            Add(Own(type), null, "Tag");
        return rows;
    }

    // The text, and behind it an empty picture for the ImageList.
    private static readonly byte[] Text = [6, 0, 0, 0, .. "ab\r\ncd"u8];
    private static readonly byte[] Companion = [.. Text, 8, 0, 0, 0, .. "lt\0\0"u8, 0, 0, 0, 0];

    private sealed class Sink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static FormDefinition Read(string controls, byte[]? companion, string root = "VB.Form")
    {
        var source = ($"VERSION 5.00\nBegin {root} Form1\nCaption = \"Form1\"\n" + controls + "End\nAttribute VB_Name = \"Form1\"\n").ReplaceLineEndings("\r\n");
        return new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(),
            companion is null ? null : FrxDeserializer.Read(companion, source))!;
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void A_form_is_read_only_only_where_a_save_would_lose_a_text(string control, string property, string? lost)
    {
        var form = Read(control.Replace("@", $"{property} = {Citation}"), control.Contains("000A") ? Companion : Text);
        form.Components[0].SetProperty(VBProperties.CaptionProperty, "edited");
        var save = () => new FormSerializer().Serialize(form, "Form1.frm");

        if (lost is not null)
        {
            var sentence = $"Saving this form would lose the text of c's {lost}, which is in the form's .frx file. "
                + "HexIDE can't read it from there yet, so it leaves the form's files as they are (#6731).";
            form.CanSaveFaithfully.Should().BeFalse();
            form.UnfaithfulSaveReason.Should().Be(sentence);
            save.Should().Throw<NotImplementedException>().WithMessage(sentence);
            return;
        }
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = save();
        // A short Tag is quoted by a save, as VB6 does it. One with a line break stays in the companion.
        text.Split("\r\n").Single(line => line.Contains("$\"Form1.frx", StringComparison.Ordinal)).Split('=', StringSplitOptions.TrimEntries)
            .Should().Equal(property, control.Contains("000A") ? Citation.Replace("0000", "000C") : Citation);
        FrxDeserializer.Read(companion!, text).Values.Should().ContainEquivalentOf(Text);
    }

    // The quoted text that spells a citation is a text like any other. A picture's citation has no $.
    [Theory]
    [MemberData(nameof(Texts))]
    public void A_quoted_text_stays_editable(string control, string property, string? lost)
    {
        _ = lost;
        var form = Read(control.Replace("@", $"{property} = \"$\"\"Form1.frx\"\":0000\""), control.Contains("000A") ? Companion : Text);

        form.CanSaveFaithfully.Should().BeTrue();
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain("= ").And.Contain("\"$\"\"Form1.frx\"\":0000\"");
    }

    // Its designer half goes back as it was read (#5313).
    [Fact]
    public void An_MDI_form_loses_nothing_and_stays_editable()
    {
        var form = Read(Strip.Replace("@", $"Caption = {Citation}"), Text, "VB.MDIForm");

        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().Contain($"Caption = {Citation}");
        companion.Should().Equal(Text);
    }

    // Whether a UTF-8 file needs a note in the project file is asked of its text, and this one's file stays as it is.
    [Theory]
    [InlineData("é", 2)]
    [InlineData("Ж", 1)]
    public void A_project_file_is_written_beside_such_a_form(string caption, int named)
    {
        var form = Read($"Begin VB.Label l\nCaption = \"{caption}\"\nEnd\n" + Strip.Replace("@", $"Caption = {Citation}"), Text);
        form.TextEncoding = Vb6TextEncoding.Utf8;
        form.AbsolutePath = System.IO.Path.Join(System.IO.Path.GetTempPath(), "Form1.frm");
        form.Owner.AddForm(form);

        var text = new ProjectSerializer().Serialize(form.Owner, System.IO.Path.Join(System.IO.Path.GetTempPath(), "P.vbp"));

        text.Split("Form1.frm").Length.Should().Be(named + 1, "it's named as a form, and with the note once more");
    }
}
