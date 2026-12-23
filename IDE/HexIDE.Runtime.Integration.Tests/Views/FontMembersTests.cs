using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control's and a form's FontSize, FontBold, FontItalic, FontUnderline and FontStrikethru at run time (#1343), and a
/// TextBox's own Font (#915). The form is vb6.exe's probe, and every line it prints is a line vb6.exe logged for the same
/// statements, native and p-code alike (the oracle's "A font's FontSize, FontBold and the rest"). The probe's
/// <c>Font.Weight</c> and <c>Font.Size</c> are covered separately by the object tests below (#934).
/// </summary>
public class FontMembersTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static string Font(string name, string size, int weight = 400, bool italic = false, int charset = 0,
        bool underline = false) =>
        "      BeginProperty Font\r\n"
        + $"         Name            =   \"{name}\"\r\n"
        + $"         Size            =   {size}\r\n"
        + $"         Charset         =   {charset}\r\n"
        + $"         Weight          =   {weight}\r\n"
        + (underline ? "         Underline       =   -1  'True\r\n" : "         Underline       =   0   'False\r\n")
        + (italic ? "         Italic          =   -1  'True\r\n" : "         Italic          =   0   'False\r\n")
        + "         Strikethrough   =   0   'False\r\n"
        + "      EndProperty\r\n";

    private static string Label(string name, int top, string font = "") =>
        $"   Begin VB.Label {name}\r\n"
        + "      Caption         =   \"a\"\r\n"
        + font
        + "      Height          =   375\r\n"
        + "      Left            =   120\r\n"
        + $"      Top             =   {top}\r\n"
        + "      Width           =   2000\r\n"
        + "   End\r\n";

    private static string Probe(string code, string formFont, string labelFont, string? textBoxFont,
        string extraControls) =>
        "VERSION 5.00\r\n"
        + "Begin VB.Form Form1\r\n"
        + "   Caption         =   \"ftprobe\"\r\n"
        + "   ClientHeight    =   3000\r\n"
        + "   ClientLeft      =   60\r\n"
        + "   ClientTop       =   450\r\n"
        + "   ClientWidth     =   4500\r\n"
        + "   ScaleHeight     =   3000\r\n"
        + "   ScaleWidth      =   4500\r\n"
        + formFont
        + "   Begin VB.TextBox Text1\r\n"
        + (textBoxFont ?? Font("Arial", "9.75"))
        + "      Height          =   495\r\n"
        + "      Left            =   120\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Text            =   \"x\"\r\n"
        + "      Top             =   120\r\n"
        + "      Width           =   2000\r\n"
        + "   End\r\n"
        + Label("Label1", 720, labelFont)
        + Label("Label2", 1200, Font("Tahoma", "12", 700, italic: true))
        + Label("Label3", 1600, Font("Arial", "10"))
        + Label("Label4", 2000, Font("MS Sans Serif", "10"))
        + Label("Label5", 2400, Font("Arial", "0.1"))
        + Label("Label6", 2800, Font("Arial", "12", 600))
        + extraControls
        + "End\r\n"
        + "Attribute VB_Name = \"Form1\"\r\n"
        + "Option Explicit\r\n"
        + "Private Function D(c As Object) As String\r\n"
        + "    D = \"[\" & c.FontName & \" \" & c.FontSize & \" b=\" & c.FontBold & \" i=\" & c.FontItalic & \" u=\" & c.FontUnderline _\r\n"
        + "        & \" s=\" & c.FontStrikethru & \"]\"\r\n"
        + "End Function\r\n"
        + "Private Function FontState(c As Object) As String\r\n"
        + "    Dim f As StdFont\r\n"
        + "    Set f = c.Font\r\n"
        + "    FontState = f.Name & \"|\" & f.Size & \"|\" & f.Weight & \"|\" & f.Charset & \"|\" & f.Bold _\r\n"
        + "        & \"|\" & f.Italic & \"|\" & c.FontUnderline & \"|\" & c.FontStrikethru\r\n"
        + "End Function\r\n"
        + "Private Sub Sizes(c As Object, ByVal tag As String, values As Variant)\r\n"
        + "    Dim v As Variant\r\n"
        + "    On Error Resume Next\r\n"
        + "    For Each v In values\r\n"
        + "        c.FontSize = v\r\n"
        + "        Debug.Print tag & \" FontSize=\" & TypeName(v) & \" \" & v & \" -> \" & c.FontSize & \" err=\" & Err.Number: Err.Clear\r\n"
        + "    Next v\r\n"
        + "End Sub\r\n"
        + "Private Sub Form_Load()\r\n"
        + "    Dim v As Variant\r\n"
        + "    On Error Resume Next\r\n"
        // The code comes from raw strings, whose lines end as the checkout ends them, and a .frm's end in CR-LF.
        + code.ReplaceLineEndings("\r\n")
        + "End Sub\r\n"
        + "\r\n";

    private static List<string> Run(string code, Action<Dictionary<string, TemplatedControl>>? after = null,
        string formFont = "", string labelFont = "", string? textBoxFont = null, string extraControls = "",
        string? moduleCode = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, Probe(code, formFont, labelFont, textBoxFont,
            extraControls), new NullSink())!);
        if (moduleCode is not null)
        {
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            module.UpdateCode(moduleCode);
            project.AddModule(module);
        }
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window);
            for (var i = 0; i < 20; i++)
                Dispatcher.UIThread.RunJobs();
            after?.Invoke(window.GetLogicalDescendants().OfType<TemplatedControl>()
                .Where(c => VBProps.GetName(c) is not null).ToDictionary(c => VBProps.GetName(c)!));
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= print;
        }
        return printed;
    }

    [AvaloniaFact]
    public void Bare_Font_in_Form_Load_sets_the_forms_Font()
    {
        // docs/vb6-fidelity-oracle/a-controls-font-object.md, "A form's own Font, unqualified" (#6816).
        Run("""
                Font.Size = 12
                Font.Bold = True
                Debug.Print Me.Font.Size & " " & Me.Font.Bold

            """).Should().Equal("12 True");
    }

    [AvaloniaFact]
    public void A_local_Font_variable_still_shadows_the_forms_Font()
    {
        // #822's form-member lookup keeps locals first, as required by #6816.
        Run("""
                Dim Font As Object
                Set Font = Label1.Font
                Font.Size = 12
                Debug.Print Label1.Font.Size & " " & Me.Font.Size

            """).Should().Equal("12 8.25");
    }

    [AvaloniaFact]
    public void Bare_Font_Name_runs_the_6816_repro_on_Windows()
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows GDI");
        Run("""
                Font.Name = "Arial"
                Font.Size = 12
                Debug.Print Me.Font.Name & " " & Me.Font.Size

            """).Should().Equal("Arial 12");
    }

    public static TheoryData<string, string, string, string, string> RealizedFontNames()
    {
        var rows = new TheoryData<string, string, string, string, string>();
        void Add(string start, string name, string members, string expected)
        {
            rows.Add("Me", start, name, members, expected);
            rows.Add("Label1", start, name, members, expected);
        }

        // docs/vb6-fidelity-oracle/a-fonts-name-assigned-at-run-time.md and #6816's table (oracle PRs #6875 and #6877).
        Add("Arial", "arial", "Name Size Charset Weight", "Arial|8.25|0|400");
        Add("Arial", "Tahoma", "Name Size Charset Weight", "Tahoma|8.25|0|400");
        Add("Arial", "Wingdings", "Name Charset", "Wingdings|2");
        Add("Arial", "Courier", "Name Size", "Courier|9.75");
        Add("Arial", "Arial Black", "Name Weight Bold", "Arial Black|900|True");
        Add("Arial bold", "Tahoma", "Name Bold Weight", "Tahoma|True|700");
        Add("Arial styled", "Tahoma", "Name Italic FontUnderline FontStrikethru", "Tahoma|True|True|True");
        Add("Arial Black", "Tahoma", "Name Weight Bold", "Tahoma|700|True");
        Add("Wingdings", "Arial", "Name Charset", "Arial|0");
        Add("Arial 14.25", "Tahoma", "Name Size", "Tahoma|14.25");
        Add("Arial 14.25", "Courier", "Name Size", "Courier|12");
        Add("Tahoma", "NoSuchFont", "Name Size", "Arial|8.25");
        Add("Tahoma", "", "Name Size", "Arial|8.25");
        Add("fresh", "NoSuchFont", "Name Size", "Arial|8.25");
        Add("fresh", "", "Name Size", "Arial|8.25");
        Add("Wingdings", "NoSuchFont", "Name Charset", "Wingdings|2");
        rows.Add("Label1", "saved Arial 18", "Wingdings", "Name Size Charset", "Wingdings|18|2");
        rows.Add("Label1", "saved Arial 18", "NoSuchFont", "Name Size Charset", "Arial|18|0");
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(RealizedFontNames))]
    public void Object_Font_Name_reads_the_face_Windows_realizes(string target, string start, string name,
        string members, string expected)
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows GDI");
        if (name == "Courier" && !WindowsFontMapper.HasFamily("Courier"))
            throw Xunit.Sdk.SkipException.ForSkip("Requires the Windows Courier raster font family");

        var saved = start switch
        {
            "fresh" => "",
            "Arial bold" => Font("Arial", "8.25", 700),
            "Arial Black" => Font("Arial Black", "8.25", 900),
            "Wingdings" => Font("Wingdings", "8.25", charset: 2),
            "Arial 14.25" => Font("Arial", "14.25"),
            "Arial styled" => Font("Arial", "8.25"),
            "saved Arial 18" => Font("Arial", "18"),
            _ => Font(start, "8.25"),
        };
        var readback = string.Join(" & \"|\" & ", members.Split(' ').Select(member =>
            member.StartsWith("Font", StringComparison.Ordinal) ? $"{target}.{member}" : $"{target}.Font.{member}"));
        var setStyles = start == "Arial styled"
            ? $"{target}.FontItalic = True: {target}.FontUnderline = True: {target}.FontStrikethru = True\n"
            : "";
        Run($"""
                {setStyles}{target}.Font.Name = "{name}"
                Debug.Print "err=" & Err.Number
                Debug.Print {readback}

            """, formFont: target == "Me" ? saved : "", labelFont: target == "Label1" ? saved : "")
            .Should().Equal("err=0", expected);
    }

    public static TheoryData<string, string> FontNameVariantValues()
    {
        var rows = new TheoryData<string, string>();
        foreach (var value in new[] { "5", "\"5\"", "2.5", "True", "12345678", "#1/2/2003#", "Empty", "\"\"" })
        {
            rows.Add("Form1", value);
            rows.Add("Text1", value);
        }
        return rows;
    }

    // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/issues/6873 (oracle PR #7065).
    [AvaloniaTheory]
    [MemberData(nameof(FontNameVariantValues))]
    public void Object_Font_Name_realizes_the_Variants_text_on_Windows(string target, string value)
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows GDI");
        RunObjectFontNameWrite(target, $"Dim f As StdFont: Set f = {target}.Font\nv = {value}\nf.Name = v")
            .Should().Equal("err=0", "Arial|8.25|False|0");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Text1")]
    public void Object_Font_Name_realizes_a_literal_numbers_text_on_Windows(string target)
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows GDI");
        RunObjectFontNameWrite(target, $"{target}.Font.Name = 5").Should().Equal("err=0", "Arial|8.25|False|0");
    }

    [AvaloniaTheory]
    [InlineData("Form1", "Null")]
    [InlineData("Text1", "Null")]
    [InlineData("Form1", "CVErr(5)")]
    [InlineData("Text1", "CVErr(5)")]
    public void Object_Font_Name_raises_13_for_Null_or_Error_in_a_Variant(string target, string value)
    {
        RunObjectFontNameWrite(target, $"Dim f As StdFont: Set f = {target}.Font\nv = {value}\nf.Name = v")
            .Should().Equal("err=13", "MS Sans Serif|8.25|False|0");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Text1")]
    public void Object_Font_Name_raises_13_for_a_literal_Null(string target)
    {
        RunObjectFontNameWrite(target, $"{target}.Font.Name = Null")
            .Should().Equal("err=13", "MS Sans Serif|8.25|False|0");
    }

    private static List<string> RunObjectFontNameWrite(string target, string assignment)
    {
        using var locale = VbLocale.Use(new CultureInfo("en-GB", useUserOverride: false));
        return Run($"""
                {assignment}
                Debug.Print "err=" & Err.Number
                Debug.Print {target}.Font.Name & "|" & {target}.Font.Size & "|" & {target}.Font.Bold & "|" & {target}.Font.Charset

            """, textBoxFont: "");
    }

    [AvaloniaFact]
    public void Off_Windows_Font_Name_keeps_the_other_members_and_reaches_every_owner()
    {
        if (OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires the non-Windows font policy");
        var family = FontManager.Current.SystemFonts.First(f => f.Name != f.Name.ToLowerInvariant()).Name;
        Run($"""
                Label1.FontBold = True
                Label1.FontItalic = True
                Label1.FontUnderline = True
                Label1.FontStrikethru = True
                Set Text1.Font = Label1.Font
                Label1.Font.Name = "{family.ToLowerInvariant()}"
                Debug.Print Label1.Font.Name & "|" & Text1.Font.Name & "|" & (Label1.Font Is Text1.Font)
                Debug.Print Label1.Font.Size & "|" & Label1.Font.Weight & "|" & Label1.Font.Charset
                Debug.Print Text1.FontItalic & "|" & Text1.FontUnderline & "|" & Text1.FontStrikethru

            """, controls =>
        {
            AttachedProperties.GetFont(controls["Label1"]).Should().Be(AttachedProperties.GetFont(controls["Text1"]));
            AttachedProperties.GetFont(controls["Text1"])!.Value.FontFamilyName.Should().Be(family);
        }, labelFont: Font("Wingdings", "12", charset: 2))
            .Should().Equal($"{family}|{family}|True", "12|700|2", "True|True|True");
    }

    [AvaloniaFact]
    public void Label_FontName_still_refuses_an_unknown_name_and_keeps_the_font()
    {
        // docs/vb6-fidelity-oracle/the-fonts-a-form-names.md and #6816.
        Run("""
                Label1.FontName = "Arial"
                Label1.FontName = "NoSuchFont123"
                Debug.Print Err.Number & " " & Label1.FontName & " " & Label1.FontSize

            """).Should().Equal("380 Arial 8.25");
    }

    [AvaloniaTheory]
    [InlineData("5", "380")]
    [InlineData("Null", "94")]
    public void TextBox_FontName_keeps_its_measured_errors(string value, string error)
    {
        // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/issues/6873.
        Run($"""
                Text1.FontName = {value}
                Debug.Print CStr(Err.Number)

            """).Should().Equal(error);
    }

    [AvaloniaFact]
    public void The_font_members_read_with_vb6_exe_s_types_and_a_file_s_sizes_as_it_gave_them()
    {
        Run("""
                Debug.Print "types " & TypeName(Text1.FontName) & " " & TypeName(Text1.FontSize) & " " & TypeName(Text1.FontBold) & " " _
                    & TypeName(Text1.FontItalic) & " " & TypeName(Text1.FontUnderline) & " " & TypeName(Text1.FontStrikethru)
                Debug.Print "design Text1 " & D(Text1) & " Label1 " & D(Label1) & " Label2 " & D(Label2) & " Form " & D(Me)
                Debug.Print "design Label3 Arial 10 -> " & Label3.FontSize & "; Label4 MS Sans Serif 10 -> " & Label4.FontSize _
                    & "; Label5 Arial 0.1 -> " & Label5.FontSize & "; Label6 weight 600 bold=" & Label6.FontBold

            """).Should().Equal(
            "types String Single Boolean Boolean Boolean Boolean",
            "design Text1 [Arial 9.75 b=False i=False u=False s=False] Label1 [MS Sans Serif 8.25 b=False i=False u=False s=False]"
            + " Label2 [Tahoma 12 b=True i=True u=False s=False] Form [MS Sans Serif 8.25 b=False i=False u=False s=False]",
            "design Label3 Arial 10 -> 9.75; Label4 MS Sans Serif 10 -> 9.75; Label5 Arial 0.1 -> 1.5; Label6 weight 600 bold=True");
    }

    [AvaloniaFact]
    public void FontSize_takes_the_size_vb6_exe_gave_and_refuses_what_it_refused()
    {
        // The probe's second TrueType face was Lucida Console. Linux has none, and FontName took it there only once it
        // joined the Windows fonts it always takes (#1370). This uses Courier New, which the every-height run measured
        // exactly as it measured Lucida Console.
        Run("""
                Sizes Text1, "Text1/Arial", Array(8, 9, 10, 11, 12, 13, 14, 16, 7.5, 9.7, 36, 0.5, 1, 9.375, 11.625, 0.1, 0, -1, 2000, 2048, 2160, 2161, 1E+30, "12", "abc", Null, True)
                Text1.FontName = "Courier New"
                Sizes Text1, "Text1/Courier", Array(10, 13, 9.375)
                Sizes Label1, "Label1/MSSansSerif", Array(9, 10, 11, 12, 13, 14, 16, 7.5, 36, 0.5)
                Sizes Me, "Form/MSSansSerif", Array(9, 13)

            """).Should().Equal(
            "Text1/Arial FontSize=Integer 8 -> 8.25 err=0",
            "Text1/Arial FontSize=Integer 9 -> 9 err=0",
            "Text1/Arial FontSize=Integer 10 -> 9.75 err=0",
            "Text1/Arial FontSize=Integer 11 -> 11.25 err=0",
            "Text1/Arial FontSize=Integer 12 -> 12 err=0",
            "Text1/Arial FontSize=Integer 13 -> 12.75 err=0",
            "Text1/Arial FontSize=Integer 14 -> 14.25 err=0",
            "Text1/Arial FontSize=Integer 16 -> 15.75 err=0",
            "Text1/Arial FontSize=Double 7.5 -> 7.5 err=0",
            "Text1/Arial FontSize=Double 9.7 -> 9.75 err=0",
            "Text1/Arial FontSize=Integer 36 -> 36 err=0",
            "Text1/Arial FontSize=Double 0.5 -> 1.5 err=0",
            "Text1/Arial FontSize=Integer 1 -> 1.5 err=0",
            "Text1/Arial FontSize=Double 9.375 -> 9.75 err=0",
            "Text1/Arial FontSize=Double 11.625 -> 12 err=0",
            "Text1/Arial FontSize=Double 0.1 -> 1.5 err=0",
            "Text1/Arial FontSize=Integer 0 -> 1.5 err=380",
            "Text1/Arial FontSize=Integer -1 -> 1.5 err=380",
            "Text1/Arial FontSize=Integer 2000 -> 2000.25 err=0",
            "Text1/Arial FontSize=Integer 2048 -> 2048.25 err=0",
            "Text1/Arial FontSize=Integer 2160 -> 2160 err=0",
            "Text1/Arial FontSize=Integer 2161 -> 2160 err=6",
            "Text1/Arial FontSize=Double 1E+30 -> 2160 err=6",
            "Text1/Arial FontSize=String 12 -> 12 err=0",
            "Text1/Arial FontSize=String abc -> 12 err=13",
            "Text1/Arial FontSize=Null  -> 12 err=13",
            "Text1/Arial FontSize=Boolean True -> 12 err=380",
            "Text1/Courier FontSize=Integer 10 -> 9.75 err=0",
            "Text1/Courier FontSize=Integer 13 -> 12.75 err=0",
            "Text1/Courier FontSize=Double 9.375 -> 9.75 err=0",
            "Label1/MSSansSerif FontSize=Integer 9 -> 8.25 err=0",
            "Label1/MSSansSerif FontSize=Integer 10 -> 9.75 err=0",
            "Label1/MSSansSerif FontSize=Integer 11 -> 9.75 err=0",
            "Label1/MSSansSerif FontSize=Integer 12 -> 12 err=0",
            "Label1/MSSansSerif FontSize=Integer 13 -> 12 err=0",
            "Label1/MSSansSerif FontSize=Integer 14 -> 13.5 err=0",
            "Label1/MSSansSerif FontSize=Integer 16 -> 15 err=0",
            "Label1/MSSansSerif FontSize=Double 7.5 -> 8.25 err=0",
            "Label1/MSSansSerif FontSize=Integer 36 -> 36 err=0",
            "Label1/MSSansSerif FontSize=Double 0.5 -> 8.25 err=0",
            "Form/MSSansSerif FontSize=Integer 9 -> 8.25 err=0",
            "Form/MSSansSerif FontSize=Integer 13 -> 12 err=0");
    }

    [AvaloniaFact]
    public void The_Boolean_members_coerce_as_vb6_exe_s_did_and_each_keeps_the_rest_of_the_font()
    {
        Run("""
                Text1.FontName = "Arial": Text1.FontSize = 12
                For Each v In Array(True, False, 1, 0, -1, 2, "True", "x", Null, 0.4)
                    Text1.FontBold = v
                    Debug.Print "FontBold=" & TypeName(v) & " " & v & " -> " & Text1.FontBold & " err=" & Err.Number: Err.Clear
                Next v
                For Each v In Array(True, False, 1, "x", Null)
                    Text1.FontItalic = v
                    Debug.Print "FontItalic=" & TypeName(v) & " " & v & " -> " & Text1.FontItalic & " err=" & Err.Number: Err.Clear
                Next v
                For Each v In Array(True, False, 1, 0, "True", "x", Null, 0.4)
                    Label1.FontUnderline = v
                    Debug.Print "FontUnderline=" & TypeName(v) & " " & v & " -> " & Label1.FontUnderline & " err=" & Err.Number: Err.Clear
                    Label1.FontStrikethru = v
                    Debug.Print "FontStrikethru=" & TypeName(v) & " " & v & " -> " & Label1.FontStrikethru & " err=" & Err.Number: Err.Clear
                Next v
                Text1.FontBold = True: Text1.FontItalic = True: Text1.FontUnderline = True: Text1.FontStrikethru = True
                Debug.Print "all on " & D(Text1)
                Text1.FontName = "Courier New"
                Debug.Print "after FontName " & D(Text1)
                Text1.FontSize = 20
                Debug.Print "after FontSize " & D(Text1)
                Text1.FontBold = False
                Debug.Print "after FontBold=False " & D(Text1)
                Me.FontSize = 13
                Debug.Print "form 13 " & D(Me) & " Text1 " & D(Text1)

            """).Should().Equal(
            "FontBold=Boolean True -> True err=0",
            "FontBold=Boolean False -> False err=0",
            "FontBold=Integer 1 -> True err=0",
            "FontBold=Integer 0 -> False err=0",
            "FontBold=Integer -1 -> True err=0",
            "FontBold=Integer 2 -> True err=0",
            "FontBold=String True -> True err=0",
            "FontBold=String x -> True err=13",
            "FontBold=Null  -> True err=94",
            "FontBold=Double 0.4 -> True err=0",
            "FontItalic=Boolean True -> True err=0",
            "FontItalic=Boolean False -> False err=0",
            "FontItalic=Integer 1 -> True err=0",
            "FontItalic=String x -> True err=13",
            "FontItalic=Null  -> True err=94",
            "FontUnderline=Boolean True -> True err=0",
            "FontStrikethru=Boolean True -> True err=0",
            "FontUnderline=Boolean False -> False err=0",
            "FontStrikethru=Boolean False -> False err=0",
            "FontUnderline=Integer 1 -> True err=0",
            "FontStrikethru=Integer 1 -> True err=0",
            "FontUnderline=Integer 0 -> False err=0",
            "FontStrikethru=Integer 0 -> False err=0",
            "FontUnderline=String True -> True err=0",
            "FontStrikethru=String True -> True err=0",
            "FontUnderline=String x -> True err=13",
            "FontStrikethru=String x -> True err=13",
            "FontUnderline=Null  -> True err=94",
            "FontStrikethru=Null  -> True err=94",
            "FontUnderline=Double 0.4 -> True err=0",
            "FontStrikethru=Double 0.4 -> True err=0",
            "all on [Arial 12 b=True i=True u=True s=True]",
            "after FontName [Courier New 12 b=True i=True u=True s=True]",
            "after FontSize [Courier New 20.25 b=True i=True u=True s=True]",
            "after FontBold=False [Courier New 20.25 b=False i=True u=True s=True]",
            "form 13 [MS Sans Serif 12 b=False i=False u=False s=False] Text1 [Courier New 20.25 b=False i=True u=True s=True]");
    }

    [AvaloniaFact]
    public void A_change_of_family_keeps_the_size_as_it_reads_and_a_bitmap_font_gives_way_to_Arial()
    {
        Run("""
                Label1.FontName = "Arial": Label1.FontSize = 9
                Debug.Print "Arial 9 -> " & Label1.FontSize
                Label1.FontName = "MS Sans Serif"
                Debug.Print "then MS Sans Serif -> " & Label1.FontSize
                Label1.FontName = "Arial"
                Debug.Print "then Arial -> " & Label1.FontSize
                Label1.FontName = "System"
                Debug.Print "then System -> " & Label1.FontSize
                Label1.FontName = "Arial"
                Debug.Print "then Arial -> " & Label1.FontSize
                Label1.FontName = "MS Sans Serif"
                Label1.FontSize = 300
                Debug.Print "MS Sans Serif 300 -> " & Label1.FontName & " " & Label1.FontSize
                Label1.FontSize = 9
                Debug.Print "then 9 -> " & Label1.FontName & " " & Label1.FontSize
                Label1.FontName = "MS Sans Serif"
                Debug.Print "then MS Sans Serif -> " & Label1.FontName & " " & Label1.FontSize

            """).Should().Equal(
            "Arial 9 -> 9",
            "then MS Sans Serif -> 8.25",
            "then Arial -> 8.25",
            "then System -> 9.75",
            "then Arial -> 9.75",
            "MS Sans Serif 300 -> Arial 300",
            "then 9 -> Arial 9",
            "then MS Sans Serif -> MS Sans Serif 8.25");
    }

    [AvaloniaFact]
    public void A_TextBox_draws_in_its_own_font_and_a_change_from_code_redraws_it()
    {
        Run("""
                Text1.FontSize = 12
                Text1.FontBold = True

            """, controls =>
        {
            var box = controls["Text1"];
            box.FontFamily.Name.Should().Be("Arial");
            // 12 points draw at 16 pixels (#910).
            box.FontSize.Should().Be(16);
            box.FontWeight.Should().Be(Avalonia.Media.FontWeight.Bold);
        });
    }

    [AvaloniaFact]
    public void Every_family_s_table_answers_at_the_heights_where_vb6_exe_s_changed()
    {
        // Spot checks against the measured tables: the edges of runs, and where a bitmap font gives way to Arial.
        static (double, string) Snap(string family, double pixels) => VbFontSizes.Snap(family, pixels * 0.75);

        Snap("Arial", 1).Should().Be((1.5, "Arial"));
        Snap("Modern", 1).Should().Be((0.75, "Modern"));
        Snap("MS Sans Serif", 12).Should().Be((8.25, "MS Sans Serif"));
        Snap("MS Sans Serif", 78).Should().Be((60, "MS Sans Serif"));
        Snap("MS Sans Serif", 385).Should().Be((240, "MS Sans Serif"));
        Snap("MS Sans Serif", 386).Should().Be((289.5, "Arial"));
        Snap("System", 22).Should().Be((9.75, "System"));
        Snap("System", 23).Should().Be((19.5, "System"));
        Snap("System", 400).Should().Be((78, "System"));
        Snap("Terminal", 209).Should().Be((108, "Terminal"));
        Snap("Terminal", 210).Should().Be((157.5, "Arial"));
        Snap("Fixedsys", 161).Should().Be((72, "Fixedsys"));
        Snap("Fixedsys", 162).Should().Be((121.5, "Arial"));
        Snap("Courier", 94).Should().Be((75, "Courier"));
        Snap("Small Fonts", 154).Should().Be((115.5, "Arial"));
        Snap("MS Shell Dlg", 9).Should().Be((8.25, "MS Shell Dlg"));
        Snap("MS Shell Dlg", 16).Should().Be((12, "MS Shell Dlg"));
    }

    // VB6 SP6 native/p-code measurements: https://github.com/hexide-io/HexIDE/issues/4781.
    [AvaloniaTheory]
    [InlineData("Dim f As Object: Set f = New StdFont")]
    [InlineData("Dim f As Object: Set f = New stdole.StdFont")]
    [InlineData("Dim f As New StdFont")]
    [InlineData("Dim f As New stdole.StdFont")]
    public void Standalone_StdFont_starts_with_the_measured_members(string declaration)
    {
        // #4781 explicitly permits retaining ControlFont’s TypeName; this is not a VB6 TypeName measurement.
        Run(declaration + "\n" + """
                Debug.Print f.Name & " " & f.Size & " " & f.Weight & " " & f.Charset
                Debug.Print f.Bold & " " & f.Italic & " " & f.Underline & " " & f.Strikethrough
                Debug.Print TypeName(f) & " " & TypeName(Text1.Font)

            """).Should().Equal("MS Sans Serif 8.25 400 0", "False False False False", "Font Font");
    }

    [AvaloniaTheory]
    [InlineData("f.Size = 10", "MS Sans Serif 9.75 400 False False False False 0")]
    [InlineData("f.Name = \"Arial\": f.Size = 10", "Arial 9.75 400 False False False False 0")]
    [InlineData("f.Bold = True", "Arial 8.25 700 True False False False 0")]
    [InlineData("f.Weight = 600", "MS Sans Serif 8.25 700 True False False False 0")]
    [InlineData("f.Italic = True", "MS Sans Serif 8.25 400 False True False False 0")]
    [InlineData("f.Underline = True", "MS Sans Serif 8.25 400 False False True False 0")]
    [InlineData("f.Strikethrough = True", "MS Sans Serif 8.25 400 False False False True 0")]
    [InlineData("f.Name = \"Courier New\": f.Size = 9.75", "Courier New 9.75 400 False False False False 0")]
    [InlineData("f.Name = \"Tahoma\": f.Size = 10.5: f.Bold = True: f.Italic = True", "Tahoma 10.5 700 True True False False 0")]
    public void Standalone_StdFont_assignments_read_the_measured_values(string assignments, string expected)
    {
        Run("Dim f As Object: Set f = New StdFont\n" + assignments + "\n" + """
                Debug.Print f.Name & " " & f.Size & " " & f.Weight & " " & f.Bold & " " & f.Italic _
                    & " " & f.Underline & " " & f.Strikethrough & " " & f.Charset

            """).Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Standalone_StdFont_attaches_to_a_control_and_later_mutations_redraw_it()
    {
        Run("""
                Dim f As New StdFont
                f.Name = "Arial": f.Size = 10
                Set Text1.Font = f
                f.Bold = True
                Debug.Print Text1.Font Is f
                Debug.Print Text1.FontName & " " & Text1.FontSize & " " & Text1.Font.Bold

            """, controls =>
        {
            controls["Text1"].FontFamily.Name.Should().Be("Arial");
            controls["Text1"].FontSize.Should().Be(13);
            controls["Text1"].FontWeight.Should().Be(Avalonia.Media.FontWeight.Bold);
        }).Should().Equal("True", "Arial 9.75 True");
    }

    // #4741's review: before this, an unread StdFont made bold through the control it shares was written to a
    // PropertyBag as the untouched font, weight 0. Whether sharing realizes it is unmeasured, so the write refuses.
    [AvaloniaFact]
    public void An_unread_StdFont_shared_with_a_control_is_not_written_to_a_PropertyBag()
    {
        Run("""
                Dim f As New StdFont, p As New PropertyBag
                Set Text1.Font = f
                Text1.FontBold = True
                Debug.Print "before"
                p.WriteProperty "F", f
                Debug.Print "written"

            """).Should().Equal("before");
    }

    [AvaloniaFact]
    public void Font_is_an_object_with_the_measured_members_and_types()
    {
        Run("""
                Debug.Print TypeName(Me.Font) & " " & TypeName(Label1.Font) & " " & TypeName(Text1.Font)
                Debug.Print Label1.Font.Name & " " & Label1.Font.Size & " " & TypeName(Label1.Font.Size)
                Debug.Print Label1.Font.Bold & " " & Label1.Font.Italic & " " & Label1.Font.Weight & " " & Label1.Font.Charset

            """).Should().Equal("Font Font Font", "MS Sans Serif 8.25 Currency", "False False 400 0");
    }

    [AvaloniaFact]
    public void Font_uses_Name_as_its_default_member()
    {
        Run("""
                v = Label1.Font
                Debug.Print TypeName(v) & " " & v
                Debug.Print CStr(Label1.Font)
                Label1.Font = "Arial"
                Debug.Print Label1.Font.Name

            """).Should().Equal("String MS Sans Serif", "MS Sans Serif", "Arial");
    }

    [AvaloniaFact]
    public void Font_references_are_stable_and_separate_from_the_form()
    {
        Run("""
                Debug.Print Label1.Font Is Label1.Font
                Debug.Print Me.Font Is Label1.Font

            """).Should().Equal("True", "False");
    }

    [AvaloniaFact]
    public void Set_Font_shares_changes_in_both_directions_and_redraws_every_owner()
    {
        // The measured 9 was on Arial, which the probe had given the Label by then (a-controls-font-object.md).
        Run("""
                Set Text1.Font = Label1.Font
                Label1.Font.Size = 12
                Debug.Print Text1.FontSize & " " & Text1.Font.Size
                Label1.FontBold = True
                Debug.Print Text1.Font.Bold & " " & Text1.Font.Weight
                Text1.FontBold = False
                Debug.Print Label1.Font.Bold & " " & Label1.Font.Weight
                Text1.FontBold = True
                Label1.Font.Size = 9
                Debug.Print CStr(Text1.FontSize)
                Debug.Print Text1.Font Is Label1.Font

            """, controls =>
        {
            controls["Text1"].FontSize.Should().Be(12);
            controls["Label1"].FontSize.Should().Be(12);
            controls["Text1"].FontWeight.Should().Be(Avalonia.Media.FontWeight.Bold);
        }, labelFont: Font("Arial", "8.25")).Should().Equal("12 12", "True 700", "False 400", "9", "True");
    }

    // The sizes are the measured FontSize ones, in a-fonts-fontsize-fontbold-and-the-rest.md: the object and the scalar
    // always agreed (#7585). Before, 9 and 12 were kept as given in every font.
    [AvaloniaTheory]
    [InlineData("MS Sans Serif", "8.25", "12")]
    [InlineData("MS Serif", "8.25", "12")]
    [InlineData("Small Fonts", "8.25", "12")]
    [InlineData("Courier", "9.75", "12")]
    [InlineData("System", "9.75", "9.75")]
    [InlineData("Fixedsys", "9", "9")]
    [InlineData("Terminal", "9", "12")]
    [InlineData("Arial", "9", "12")]
    public void Font_Size_9_and_12_are_rounded_to_a_size_the_font_has(string family, string nine, string twelve)
    {
        Run("""
                Dim c As Variant
                For Each c In Array(Label1, Dir1)
                    c.Font.Size = 9
                    Debug.Print c.Font.Name & " " & c.Font.Size & " " & c.FontSize
                    c.Font.Size = 12
                    Debug.Print c.Font.Name & " " & c.Font.Size & " " & c.FontSize
                Next

            """, labelFont: Font(family, "24"), extraControls: "   Begin VB.DirListBox Dir1\r\n" + Font(family, "24")
                + "      Height          =   900\r\n      Left            =   120\r\n      Top             =   2400\r\n"
                + "      Width           =   1500\r\n   End\r\n")
            .Should().Equal($"{family} {nine} {nine}", $"{family} {twelve} {twelve}",
                $"{family} {nine} {nine}", $"{family} {twelve} {twelve}");
    }

    [AvaloniaFact]
    public void Font_alias_Size_14_reads_the_measured_Arial_size_and_updates_shared_controls()
    {
        // vb6.exe native and p-code: docs/vb6-fidelity-oracle/a-controls-font-object.md.
        Run("""
                Label1.Font = "Arial"
                Dim f As Object
                Set f = Label1.Font
                f.Size = 14
                Debug.Print Label1.FontSize & " " & f.Size & " " & TypeName(f.Size)
                Set Text1.Font = Label1.Font
                Debug.Print Text1.FontName & " " & Text1.FontSize
                Label1.Font.Size = 9
                Debug.Print Text1.FontSize & " " & (Text1.Font Is f)

            """).Should().Equal("14.25 14.25 Currency", "Arial 14.25", "9 True");
    }

    [AvaloniaFact]
    public void Set_Font_Nothing_raises_380_without_replacing_the_font()
    {
        Run("""
                Dim f As Object
                Set f = Label1.Font
                Set Label1.Font = Nothing
                Debug.Print CStr(Err.Number)
                Debug.Print Label1.Font Is f

            """).Should().Equal("380", "True");
    }

    [AvaloniaFact]
    public void Set_Font_on_a_removed_control_keeps_the_measured_735_guard()
    {
        Run("""
                Dim c As Control
                Set c = Controls.Add("VB.Label", "Late")
                Controls.Remove "Late"
                Set c.Font = Label1.Font
                Debug.Print CStr(Err.Number)

            """).Should().Equal("735");
    }

    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    [InlineData("ComboBox")]
    [InlineData("ListBox")]
    [InlineData("Frame")]
    [InlineData("PictureBox")]
    public void Every_existing_font_bearing_control_reads_a_Font_object(string type)
    {
        TemplatedControl control = type switch
        {
            "CommandButton" => new VBCommandButton(),
            "CheckBox" => new VBCheckBox(),
            "OptionButton" => new VBOptionButton(),
            "ComboBox" => new VBComboBox(),
            "ListBox" => new VBListBox(),
            "Frame" => new VBFrame(),
            _ => new VBPictureBox(),
        };
        AttachedProperties.SetFont(control, VBFont.Default);
        AvaloniaInteroperability.TryGet(control, VBProperties.FontProperty, out var font).Should().BeTrue();
        VB6BuiltIns.DebugTypeName(font).Should().Be("Font");
    }

    // #7585, docs/vb6-fidelity-oracle/a-controls-font-object.md, "Every member written".
    // The saved-font sequences probe the nine controls. The form exercises the same path and has its own Values rows.
    public static TheoryData<string, bool> SavedControlFonts()
    {
        var rows = new TheoryData<string, bool>();
        foreach (var control in new[] { "Label", "TextBox", "CommandButton", "CheckBox", "OptionButton",
            "Frame", "ListBox", "ComboBox", "PictureBox", "Form" })
        {
            rows.Add(control, false);
            rows.Add(control, true);
        }
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(SavedControlFonts))]
    public void Font_members_read_back_after_each_assignment(string control, bool arial)
    {
        var savedFont = arial ? Font("Arial", "12", 700, underline: true) : "";
        var isForm = control == "Form";
        var target = isForm ? "Me" : "TestControl";
        var extra = isForm ? "" : $"   Begin VB.{control} TestControl\r\n"
            + "      Height = 495\r\n      Width = 2000\r\n      TabIndex = 10\r\n"
            + savedFont + "   End\r\n";
        var family = arial ? "Arial" : "MS Sans Serif";
        var initialSize = arial ? "12" : "8.25";
        var size = arial ? "14.25" : "13.5";
        Run($"""
                Dim f As StdFont
                Set f = {target}.Font
                Debug.Print FontState({target})
                Debug.Print f.Underline & " " & f.Strikethrough
                {target}.Font.Underline = True
                {target}.Font.Strikethrough = True
                {target}.Font.Italic = True
                Debug.Print FontState({target})
                {target}.Font.Bold = True
                Debug.Print FontState({target})
                {target}.Font.Size = 14
                Debug.Print FontState({target})
                {target}.Font.Bold = False
                Debug.Print FontState({target})
                {target}.Font.Weight = 700
                Debug.Print FontState({target})
                {target}.Font.Weight = 400
                Debug.Print FontState({target})
                {target}.Font.Charset = 161
                Debug.Print FontState({target})
                {target}.Font.Underline = False
                Debug.Print FontState({target})
                Debug.Print D({target})
                Debug.Print f.Underline & " " & f.Strikethrough
                {target}.FontUnderline = True
                Debug.Print f.Underline & " " & f.Strikethrough
                Debug.Print CStr(Err.Number)

            """, formFont: isForm ? savedFont : "", extraControls: extra).Should().Equal(
                arial ? "Arial|12|700|0|True|False|True|False" : "MS Sans Serif|8.25|400|0|False|False|False|False",
                arial ? "True False" : "False False",
                arial ? "Arial|12|700|0|True|True|True|True" : "MS Sans Serif|8.25|400|0|False|True|True|True",
                $"{family}|{initialSize}|700|0|True|True|True|True",
                $"{family}|{size}|700|0|True|True|True|True",
                $"{family}|{size}|400|0|False|True|True|True",
                $"{family}|{size}|700|0|True|True|True|True",
                $"{family}|{size}|400|0|False|True|True|True",
                $"Arial|{size}|400|161|False|True|True|True",
                $"Arial|{size}|400|161|False|True|False|True",
                $"[Arial {size} b=False i=True u=False s=True]", "False True", "True True", "0");
    }

    // #7585, a-controls-font-object.md, "Values". Each assignment starts with a fresh Arial 12 descriptor.
    public static TheoryData<string, string, int, string> ControlFontValues()
    {
        var rows = new TheoryData<string, string, int, string>();
        foreach (var target in new[] { "Label1", "Text1", "Me" })
        {
            void Add(string assignment, string state = "Arial|12|400|0|False|False|False|False", int error = 0) =>
                rows.Add(target, assignment, error, state);

            foreach (var (value, size) in new[] { ("0.5", "1.5"), ("1", "1.5"), ("1.4", "1.5"), ("8.4", "8.25"),
                ("9", "9"), ("10.3", "10.5"), ("CCur(11)", "11.25"), ("CDate(11)", "11.25"),
                ("1638", "1638"), ("1639", "1638.75"), ("2160", "2160"), ("3000", "3000"), ("\"12\"", "12") })
                Add("Size = " + value, $"Arial|{size}|400|0|False|False|False|False");
            foreach (var value in new[] { "0", "-1", "Empty", "True" })
                Add("Size = " + value, error: 380);
            Add("Size = 70000", error: 6);
            foreach (var value in new[] { "\"abc\"", "\"\"", "Null", "Me", "Array(1)", "CVErr(5)" })
                Add("Size = " + value, error: 13);

            foreach (var value in new[] { "5", "0.4", "0.6", "\"True\"", "\"1\"" })
                Add("Bold = " + value, "Arial|12|700|0|True|False|False|False");
            foreach (var value in new[] { "0", "Empty" })
                Add("Bold = " + value);
            foreach (var value in new[] { "\"x\"", "Null", "Me", "Array(1)", "CVErr(5)" })
                Add("Bold = " + value, error: 13);
            foreach (var value in new[] { "5", "0.6" })
                Add("Underline = " + value, "Arial|12|400|0|False|False|True|False");
            Add("Underline = Empty");
            Add("Underline = \"x\"", error: 13);
            Add("Underline = Null", error: 13);
            Add("Italic = Null", error: 13);
            Add("Strikethrough = Null", error: 13);

            foreach (var value in new[] { "0", "1", "100", "300", "549", "550", "550.5", "Empty" })
                Add("Weight = " + value);
            foreach (var value in new[] { "551", "600", "900", "1000", "\"700\"" })
                Add("Weight = " + value, "Arial|12|700|0|True|False|False|False");
            foreach (var value in new[] { "-1", "1001", "32767", "True" })
                Add("Weight = " + value, error: 380);
            Add("Weight = 40000", error: 6);
            Add("Weight = \"x\"", error: 13);
            Add("Weight = Null", error: 13);

            foreach (var value in new[] { "0", "1", "Empty" })
                Add("Charset = " + value);
            Add("Charset = 2", "Wingdings|12|400|2|False|False|False|False");
            Add("Charset = 128", "MS PGothic|12|400|128|False|False|False|False");
            foreach (var (value, charset) in new[] { ("161", 161), ("204", 204), ("238", 238), ("255", 255), ("\"161\"", 161) })
                Add("Charset = " + value, $"Arial|12|400|{charset}|False|False|False|False");
            Add("Charset = 256", error: 380);
            Add("Charset = -1", error: 380);
            Add("Charset = 40000", error: 6);
            Add("Charset = Null", error: 13);
        }
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(ControlFontValues))]
    public void Control_Font_values_and_refusals_read_back_as_measured(string target, string assignment, int error,
        string state)
    {
        var arial = Font("Arial", "12");
        Run($"""
                {target}.Font.{assignment}
                Debug.Print CStr(Err.Number)
                Debug.Print FontState({target})

            """, formFont: arial, labelFont: arial, textBoxFont: arial)
            .Should().Equal(error.ToString(CultureInfo.InvariantCulture), state);
    }

    [AvaloniaFact]
    public void Object_Size_accepts_3000_and_scalar_Size_keeps_its_overflow_limit()
    {
        // #7585 and a-fonts-fontsize-fontbold-and-the-rest.md.
        Run("""
                Me.Font.Size = 3000
                Debug.Print Me.Font.Size & " " & Err.Number
                Me.FontSize = 3000
                Debug.Print Me.FontSize & " " & Err.Number

            """, formFont: Font("Arial", "12")).Should().Equal("3000 0", "3000 6");
    }

    [AvaloniaTheory]
    [InlineData("Me.Font.Size = 14", "Me.FontSize")]
    [InlineData("Font.Size = 14", "Me.FontSize")]
    [InlineData("Me.Label1.Font.Size = 14", "Label1.FontSize")]
    [InlineData("ChangeFont", "Label1.FontSize")]
    [InlineData("Indexed(0).Font.Size = 14", "Indexed(0).FontSize")]
    public void Form_and_control_array_routes_reach_the_live_Font(string assignment, string readback)
    {
        Run($"""
                {assignment}
                Debug.Print CStr({readback})
                Debug.Print CStr(Err.Number)

            """, extraControls: "   Begin VB.Label Indexed\r\n      Index = 0\r\n   End\r\n",
            moduleCode: """
                Public Sub ChangeFont()
                    Form1.Label1.Font.Size = 14
                End Sub
                """).Should().Equal("13.5", "0");
    }

    // #7585, a-controls-font-object.md: a Font object is live through direct and indirect references.
    [AvaloniaTheory]
    [InlineData("Label1.Font.Size = 14", "13.5|True")]
    [InlineData("Dim f As StdFont\nSet f = Label1.Font\nf.Size = 14", "13.5|True")]
    [InlineData("Dim f As Object\nSet f = Label1.Font\nf.Size = 14", "13.5|True")]
    [InlineData("With Label1.Font\n    .Size = 14\nEnd With", "13.5|True")]
    [InlineData("With Label1\n    .Font.Bold = False\nEnd With", "8.25|False")]
    public void Control_Font_assignments_reach_the_live_object(string assignment, string expected)
    {
        Run(assignment + "\nDebug.Print Label1.FontSize & \"|\" & Label1.FontBold\nDebug.Print CStr(Err.Number)\n",
            labelFont: Font("MS Sans Serif", "8.25", 700)).Should().Equal(expected, "0");
    }

    // #7585, a-controls-font-object.md, "Set and Let of the whole Font".
    [AvaloniaTheory]
    [InlineData("Set Me.Font = Nothing", "380")]
    [InlineData("Set Font = Nothing", "380")]
    [InlineData("Set Form1.Font = Nothing", "380")]
    [InlineData("Set o.Font = Nothing", "380")]
    [InlineData("Me.Font = Nothing", "13")]
    [InlineData("Form1.Font = Nothing", "13")]
    [InlineData("Set Form1.Font = Form1", "13")]
    public void Invalid_form_Font_assignment_leaves_the_reference_in_place(string assignment, string error)
    {
        Run($"""
                Dim f As StdFont, o As Object
                Set f = Me.Font
                Set o = Me
                {assignment}
                Debug.Print CStr(Err.Number)
                Debug.Print CStr(Me.Font Is f)

            """).Should().Equal(error, "True");
    }

    [AvaloniaFact]
    public void Loaded_fonts_are_separate_until_Set_and_only_shared_owners_change()
    {
        Run("""
                Label1.Font.Size = 14
                Debug.Print Label1.FontSize & " " & Text1.FontSize & " " & Me.FontSize
                Set Text1.Font = Label1.Font
                Text1.Font.Size = 18
                Text1.Font.Underline = True
                Debug.Print Label1.FontSize & " " & Text1.FontSize & " " & Me.FontSize
                Debug.Print Label1.FontUnderline & " " & Text1.FontUnderline & " " & Me.FontUnderline

            """, textBoxFont: "").Should().Equal("13.5 8.25 8.25", "18 18 8.25", "True True False");
    }

    [AvaloniaFact]
    public void Object_Size_refits_an_AutoSize_label_like_the_scalar_Size()
    {
        Run("""
                Dim oldHeight As Single
                Label1.AutoSize = True
                Mirror.AutoSize = True
                oldHeight = Label1.Height
                Label1.Font.Size = 18
                Mirror.FontSize = 18
                Debug.Print CStr(Label1.Height > oldHeight)
                Debug.Print CStr(Label1.Width = Mirror.Width And Label1.Height = Mirror.Height)

            """, extraControls: Label("Mirror", 100)).Should().Equal("True", "True");
    }

    [AvaloniaTheory]
    [InlineData("Arial", "Charset", 20)]
    [InlineData("MS Sans Serif", "Charset", 128)]
    [InlineData("MS Sans Serif", "Weight", 551)]
    [InlineData("Arial", "Size", 2161)]
    [InlineData("Arial", "Size", 3001)]
    public void Unmeasured_control_Font_values_refuse_without_changing_the_font(string family, string member, int value)
    {
        var control = new VBLabel();
        var descriptor = new VBFont(family, 12);
        AttachedProperties.SetFont(control, descriptor);
        Action write = () => ControlFont.Get(control).TrySetProperty(member, new Vb6Value(value));
        write.Should().Throw<NotImplementedException>()
            .WithMessage($"Assigning this value to Font.{member} is not implemented (#7585)");
        AttachedProperties.GetFont(control).Should().Be(descriptor);
    }

    [AvaloniaFact]
    public void Off_Windows_an_unknown_Font_Name_is_refused_with_issue_6873()
    {
        if (OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires the non-Windows font policy");
        var control = new VBLabel();
        AttachedProperties.SetFont(control, VBFont.Default);
        Action write = () => ControlFont.Get(control).TrySetProperty("Name", new Vb6Value("NoSuchFont123"));
        write.Should().Throw<NotImplementedException>().WithMessage("Assigning this value to Font.Name is not implemented (#6873)");
        AttachedProperties.GetFont(control).Should().Be(VBFont.Default);
    }

    [AvaloniaTheory]
    [InlineData("Long", 12, 6)]
    [InlineData("Empty", 12, 380)]
    [InlineData("Double", 10.5, 0)]
    [InlineData("Currency", 11.25, 0)]
    [InlineData("String", 12, 0)]
    [InlineData("Date", 11.25, 0)]
    [InlineData("Boolean", 12, 380)]
    public void Font_Size_uses_the_measured_input_conversions(string type, double expected, int error)
    {
        // #7585, a-controls-font-object.md, "Values".
        var value = type switch
        {
            "Long" => new Vb6Value(70000L),
            "Empty" => new Vb6Value(Vb6Value.ValueType.EmptyVariant),
            "Double" => new Vb6Value(10.3),
            "Currency" => Vb6Value.NewCurrency(11m),
            "String" => new Vb6Value("12"),
            "Date" => new Vb6Value(new VbDate(11)),
            _ => new Vb6Value(true),
        };
        var control = new VBLabel();
        AttachedProperties.SetFont(control, new VBFont("Arial", 12));
        var font = ControlFont.Get(control);
        if (error == 0)
            font.TrySetProperty("Size", value).Should().BeTrue();
        else
        {
            Action write = () => font.TrySetProperty("Size", value);
            write.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(error);
        }
        font.TryGetProperty("Size", out var size).Should().BeTrue();
        size.Should().Be(Vb6Value.NewCurrency((decimal)expected));
    }

    [AvaloniaTheory]
    [InlineData("DriveListBox")]
    [InlineData("DirListBox")]
    [InlineData("FileListBox")]
    [InlineData("Data")]
    public void Font_on_a_placeholder_refuses_as_not_implemented(string type)
    {
        var componentClass = PlaceholderComponentClass.ForType($"VB.{type}");
        var control = componentClass.Instantiate(new ComponentInstance(componentClass, "Control1"));
        Action read = () => AvaloniaInteroperability.TryGet(control, VBProperties.FontProperty, out _);
        read.Should().Throw<NotImplementedException>();
        Action write = () => AvaloniaInteroperability.TrySet(control, VBProperties.FontProperty, new Vb6Value("Arial"));
        write.Should().Throw<NotImplementedException>();
    }

    // #7585 covers nine intrinsic control types. These real filesystem lists keep HexIDE's existing Font path.
    [AvaloniaTheory]
    [InlineData("DriveListBox")]
    [InlineData("DirListBox")]
    [InlineData("FileListBox")]
    public void Filesystem_list_Font_objects_keep_their_existing_member_support(string type)
    {
        Run("""
                Debug.Print TypeName(TestControl.Font)
                TestControl.Font.Size = 12
                Debug.Print CStr(TestControl.Font.Size)

            """, controls =>
        {
            var font = ControlFont.Get(controls["TestControl"]);
            Action read = () => font.TryGetProperty("Underline", out _);
            Action write = () => font.TrySetProperty("Bold", new Vb6Value(false));
            read.Should().Throw<NotImplementedException>();
            write.Should().Throw<NotImplementedException>();
        }, extraControls: $"   Begin VB.{type} TestControl\r\n      Height = 495\r\n      Width = 2000\r\n   End\r\n")
            .Should().Equal("Font", "12");
    }

    [AvaloniaTheory]
    [InlineData("Underline", false)]
    [InlineData("Underline", true)]
    [InlineData("Strikethrough", false)]
    [InlineData("Strikethrough", true)]
    public void Control_Font_flags_read_the_same_value_as_the_scalar_alias(string member, bool expected)
    {
        var control = new VBLabel();
        AttachedProperties.SetFont(control, VBFont.Default);
        AvaloniaInteroperability.TryGet(control, VBProperties.FontProperty, out var font).Should().BeTrue();
        var scalar = member == "Underline" ? "FontUnderline" : "FontStrikethru";
        FontMembers.TrySet(control, scalar, new Vb6Value(expected)).Should().BeTrue();
        ((ICSharpPropertyBag)font.Value!).TryGetProperty(member, out var value).Should().BeTrue();
        value.Should().Be(new Vb6Value(expected));
    }

    [AvaloniaTheory]
    [InlineData("HScrollBar")]
    [InlineData("VScrollBar")]
    // A Timer's Font is one of its measured absent members (#801): the binding table doesn't resolve it, and the
    // statement executor raises 438. TimerMemberTests owns that case.
    [InlineData("Shape")]
    [InlineData("Line")]
    [InlineData("Image")]
    public void Controls_without_a_Font_raise_438(string type)
    {
        Control control = type switch
        {
            "HScrollBar" => new VBScrollBar { Orientation = Avalonia.Layout.Orientation.Horizontal },
            "VScrollBar" => new VBScrollBar { Orientation = Avalonia.Layout.Orientation.Vertical },
            "Shape" => new VBShape(),
            "Line" => new VBLine(0, 0, 0, 0),
            _ => new VBImage(),
        };
        Action read = () => AvaloniaInteroperability.TryGet(control, VBProperties.FontProperty, out _);
        read.Should().Throw<VBRunTimeException>()
            .Which.Error.ErrNo.Should().Be(438);
        Action write = () => AvaloniaInteroperability.TrySet(control, VBProperties.FontProperty,
            new Vb6Value("Arial"));
        write.Should().Throw<VBRunTimeException>()
            .Which.Error.ErrNo.Should().Be(438);
    }

    // Every member and error measured in https://github.com/hexide-io/HexIDE/issues/4807 (SP6, native/p-code).
    [AvaloniaTheory]
    [InlineData("Name = \"Verdana\"", "0|Verdana|8.25|400|0|False|False|False|False")]
    [InlineData("Name = \"Times New Roman\"", "0|Times New Roman|8.25|400|0|False|False|False|False")]
    [InlineData("Name = \"Wingdings\"", "0|Wingdings|8.25|400|2|False|False|False|False")]
    [InlineData("Name = \"Symbol\"", "0|Symbol|8.25|400|2|False|False|False|False")]
    [InlineData("Name = \"Courier\"", "0|Courier|9.75|400|0|False|False|False|False")]
    [InlineData("Name = \"No Such Font\"", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Name = \"\"", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Name = 5", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Name = Null", "13|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Size = 12", "0|MS Sans Serif|12|400|0|False|False|False|False")]
    [InlineData("Size = 9", "0|Arial|9|400|0|False|False|False|False")]
    [InlineData("Size = 14", "0|Arial|14.25|400|0|False|False|False|False")]
    [InlineData("Size = 7.5", "0|Small Fonts|7.5|400|0|False|False|False|False")]
    [InlineData("Size = 20", "0|Arial|20.25|400|0|False|False|False|False")]
    [InlineData("Size = 1", "0|Arial|1.5|400|0|False|False|False|False")]
    [InlineData("Size = 2048", "0|Arial|2048.25|400|0|False|False|False|False")]
    [InlineData("Size = 2160", "0|Arial|2160|400|0|False|False|False|False")]
    [InlineData("Size = \"11\"", "0|Arial|11.25|400|0|False|False|False|False")]
    [InlineData("Size = \"10\"", "0|MS Sans Serif|9.75|400|0|False|False|False|False")]
    [InlineData("Size = 0", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Size = -1", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Size = 100000", "6|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Size = \"x\"", "13|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Size = Null", "13|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Name = \"Arial\": f.Size = 12", "0|Arial|12|400|0|False|False|False|False")]
    [InlineData("Name = \"Arial\": f.Size = 7", "0|Arial|6.75|400|0|False|False|False|False")]
    [InlineData("Bold = True: f.Bold = False", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Bold = 1", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Bold = \"True\"", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Bold = Null", "13|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Italic = True: f.Italic = False", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Underline = True: f.Underline = False", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Strikethrough = True: f.Strikethrough = False", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 0", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 100", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 550", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 551", "0|MS Sans Serif|8.25|700|0|True|False|False|False")]
    [InlineData("Weight = 900", "0|MS Sans Serif|8.25|700|0|True|False|False|False")]
    [InlineData("Weight = 1000", "0|MS Sans Serif|8.25|700|0|True|False|False|False")]
    [InlineData("Weight = 700", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Weight = -1", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 32767", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Charset = 0", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Charset = 1", "0|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Charset = 128", "0|MS PGothic|8.25|400|128|False|False|False|False")]
    [InlineData("Charset = 255", "0|Arial|8.25|400|255|False|False|False|False")]
    [InlineData("Charset = 256", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Charset = -1", "380|MS Sans Serif|8.25|400|0|False|False|False|False")]
    [InlineData("Name = \"Verdana\": f.Charset = 2", "0|Wingdings|8.25|400|2|False|False|False|False")]
    // Measured 2026-11-19 in #4807's review (SP6, native/p-code): Bold, and Weight 400 or 700, make MS Sans Serif read Arial.
    [InlineData("Bold = True", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Bold = -1", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Bold = False", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Bold = 0", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 400", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Weight = 600", "0|MS Sans Serif|8.25|700|0|True|False|False|False")]
    [InlineData("Weight = 700: f.Bold = False", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Italic = True: f.Bold = True", "0|Arial|8.25|700|0|True|True|False|False")]
    [InlineData("Size = 12: f.Weight = 700", "0|Arial|12|700|0|True|False|False|False")]
    [InlineData("Size = 12: f.Bold = True", "0|Arial|12|700|0|True|False|False|False")]
    [InlineData("Bold = True: f.Size = 12", "0|Arial|12|700|0|True|False|False|False")]
    [InlineData("Bold = True: f.Weight = 400", "0|Arial|8.25|400|0|False|False|False|False")]
    [InlineData("Size = 10", "0|MS Sans Serif|9.75|400|0|False|False|False|False")]
    [InlineData("Size = 9.75", "0|MS Sans Serif|9.75|400|0|False|False|False|False")]
    [InlineData("Size = 10.5", "0|Arial|10.5|400|0|False|False|False|False")]
    [InlineData("Size = 9: f.Name = \"Verdana\"", "0|Verdana|9|400|0|False|False|False|False")]
    [InlineData("Name = \"Verdana\": f.Size = 12", "0|Verdana|12|400|0|False|False|False|False")]
    [InlineData("Name = \"Wingdings\": f.Size = 9", "0|Wingdings|9|400|2|False|False|False|False")]
    [InlineData("Name = \"Arial\": f.Bold = True", "0|Arial|8.25|700|0|True|False|False|False")]
    [InlineData("Name = \"Arial\": f.Bold = True: f.Bold = False", "0|Arial|8.25|400|0|False|False|False|False")]
    public void Standalone_assignments_match_every_measured_member(string assignment, string expected)
    {
        var actual = Run("Dim f As Object: Set f = New StdFont\nOn Error Resume Next\nf." + assignment + "\n" + """
            Debug.Print "" & Err.Number
            Debug.Print "" & f.Name
            Debug.Print "" & f.Size
            Debug.Print "" & f.Weight
            Debug.Print "" & f.Charset
            Debug.Print "" & f.Bold
            Debug.Print "" & f.Italic
            Debug.Print "" & f.Underline
            Debug.Print "" & f.Strikethrough

            """);
        actual.Should().Equal(expected.Split('|'));
    }
}
