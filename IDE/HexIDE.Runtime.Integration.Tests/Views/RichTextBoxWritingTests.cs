using System.IO;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What a RichTextBox tells a program that writes into it, and how the text looks (#9004). Every row is VB6's own answer, SP6, native and p-code alike (2026-12-26):
/// a-richtextboxs-text-from-code.md.
/// </summary>
public class RichTextBoxWritingTests
{
    private const string Events = """
        Private ev As String
        Private Sub r_Change()
        ev = ev & "Change "
        End Sub
        Private Sub r_SelChange()
        ev = ev & "SelChange(" & r.SelStart & "," & r.SelLength & ") "
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData("r.Text = \"abc\"", "r.SelBold = True", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelItalic = True", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelColor = 255", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelFontSize = 14", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelFontName = \"Arial\"", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelProtected = True", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelAlignment = 1", "Change | 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelAlignment = 0", "Change | 0,0 [abc]")]
    [InlineData("", "r.SelAlignment = 1", "Change | 0,0 []")]
    [InlineData("", "r.SelBold = True", "| 0,0 []")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelBold = True", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelBold = False", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "r.SelBold = True", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelColor = 255", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelFontSize = 14", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelAlignment = 1", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelProtected = True", "Change | 0,2 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelText = \"Q\"", "SelChange(1,0) Change | 1,0 [Qabc]")]
    [InlineData("r.Text = \"abc\"", "r.SelText = \"\"", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelText = \"\"", "SelChange(0,0) Change | 0,0 [c]")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1", "r.SelText = \"\"", "SelChange(1,0) Change | 1,0 [ac]")]
    [InlineData("", "r.SelText = \"\"", "| 0,0 []")]
    [InlineData("", "r.SelText = \"Q\"", "SelChange(1,0) Change | 1,0 [Q]")]
    [InlineData("", "r.Text = \"\"", "| 0,0 []")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2", "r.Text = \"\"", "SelChange(0,0) Change | 0,0 []")]
    [InlineData("r.Text = \"abc\"", "r.Text = \"\"", "Change | 0,0 []")]
    [InlineData("r.Text = \"abc\"", "r.Text = \"abc\"", "Change | 0,0 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2", "r.Text = \"abc\"", "SelChange(0,0) Change | 0,0 [abc]")]
    [InlineData("", "r.Text = \"abc\"", "Change | 0,0 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3", "r.Text = \"xyz\"", "SelChange(0,0) Change | 0,0 [xyz]")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2", "r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}hello}\"", "SelChange(0,0) Change | 0,0 [hello]")]
    [InlineData("r.Text = \"abc\"", "r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}hello}\"", "Change | 0,0 [hello]")]
    [InlineData("r.Text = \"abc\"", "r.TextRTF = \"\"", "Change | 0,0 []")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2", "r.TextRTF = \"\"", "SelChange(0,0) Change | 0,0 []")]
    [InlineData("", "r.TextRTF = \"\"", "| 0,0 []")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelStart = 2", "SelChange(2,0) | 2,0 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelStart = 0", "SelChange(0,0) | 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelLength = 0", "| 0,0 [abc]")]
    [InlineData("r.Text = \"abc\": r.SelLength = 2", "r.SelLength = 0", "SelChange(0,0) | 0,0 [abc]")]
    [InlineData("r.Text = \"abc\"", "r.SelLength = 9", "SelChange(0,5) | 0,5 [abc]")]
    public void A_statement_raises_what_VB6_raises(string before, string statement, string expected) =>
        RichTextBoxRuntimeTests.Run($"{before}\nev = \"\"\n{statement}\nDebug.Print ev & \"| \" & r.SelStart & \",\" & r.SelLength & \" [\" & r.Text & \"]\"", Events).Should().Equal(expected);

    /// <summary>The selection, the text, the caret's look and each letter's: p plain, r red, b bold, B bold and red, u underlined and struck through.</summary>
    [AvaloniaTheory]
    [InlineData("r.Text = \"big\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.Text = \"new\"", "0,0 [new] p ppp")]
    [InlineData("r.Text = \"big\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelText = \"new\"", "3,0 [new] B BBB")]
    [InlineData("r.Text = \"big\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.SelText = \"\"", "0,0 [] B ")]
    [InlineData("r.Text = \"big\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.Text = \"\": r.Text = \"new\"", "0,0 [new] p ppp")]
    [InlineData("r.Text = \"big\": r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.Text = \"\": r.Text = \"new\"", "0,0 [new] p ppp")]
    [InlineData("r.Text = \"big\": r.SelStart = 3: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelStart = 0: r.SelLength = 3: r.SelText = \"\": r.Text = \"new\"", "0,0 [new] B BBB")]
    [InlineData("r.Text = \"big\": r.SelStart = 3: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelStart = 3", "3,0 [big] p ppp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 0", "0,0 [abc] B Bpp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 1", "1,0 [abc] B Bpp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 2", "2,0 [abc] p Bpp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 0: r.SelText = \"X\"", "1,0 [Xabc] B BBpp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 1: r.SelText = \"X\"", "2,0 [aXbc] B BBpp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 2: r.SelText = \"X\"", "3,0 [abXc] p Bppp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 1: r.SelText = \"X\"", "2,0 [aXbc] p ppBp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 2: r.SelText = \"X\"", "3,0 [abXc] B pBBp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"X\"", "2,0 [aXc] B pBp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelLength = 2: r.SelText = \"X\"", "2,0 [aX] B pB")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 0: r.SelLength = 2: r.SelText = \"X\"", "1,0 [Xc] p pp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 3: r.SelText = \"X\"", "4,0 [abcX] B ppBB")]
    [InlineData("r.Text = \"ab\" & vbCrLf & \"cd\": r.SelStart = 4: r.SelLength = 2: r.SelBold = True: r.SelColor = 255: r.SelStart = 4: r.SelText = \"X\"", "5,0 [ab/Xcd] B ppppBBB")]
    [InlineData("r.Text = \"\": r.SelStart = 0: r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelStart = Len(r.Text): r.SelColor = 0: r.SelText = \"two\" & vbCrLf: r.SelStart = Len(r.Text): r.SelText = \"three\"", "15,0 [one/two/three] p rrrrrpppppppppp")]
    [InlineData("r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}{\\b hello}}\": r.Text = \"new\"", "0,0 [new] b bbb")]
    [InlineData("r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}he{\\b llo}}\": r.SelStart = 4: r.Text = \"new\"", "0,0 [new] p ppp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelUnderline = True: r.SelStrikeThru = True: r.Text = \"new\"", "0,0 [new] u uuu")]
    [InlineData("r.Text = \"abc\": r.SelBold = True: r.SelStart = 0: r.SelText = \"X\"", "1,0 [Xabc] b bppp")]
    [InlineData("r.Text = \"abc\": r.SelBold = True: r.SelLength = 0: r.SelText = \"X\"", "1,0 [Xabc] b bppp")]
    [InlineData("r.Text = \"abc\": r.SelBold = True: r.SelText = \"X\": r.SelText = \"Y\"", "2,0 [XYabc] b bbppp")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelText = \"two\"", "8,0 [one/two] p rrrrrppp")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelStart = Len(r.Text): r.SelText = \"two\"", "8,0 [one/two] p rrrrrppp")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelStart = 0: r.SelStart = Len(r.Text): r.SelText = \"two\"", "8,0 [one/two] p rrrrrppp")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf", "5,0 [one/] p rrrrr")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelStart = 0: r.SelStart = Len(r.Text)", "5,0 [one/] p rrrrr")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\": r.SelStart = 0: r.SelStart = Len(r.Text): r.SelText = \"two\"", "6,0 [onetwo] r rrrrrr")]
    [InlineData("r.Text = \"one\" & vbCrLf: r.SelLength = Len(r.Text): r.SelColor = 255: r.SelStart = Len(r.Text): r.SelText = \"two\"", "8,0 [one/two] p rrrrrppp")]
    [InlineData("r.Text = \"one\": r.SelLength = 3: r.SelColor = 255: r.Text = \"one\" & vbCrLf: r.SelStart = Len(r.Text): r.SelText = \"two\"", "8,0 [one/two] r rrrrrrrr")]
    [InlineData("r.Text = \"one\": r.SelLength = 3: r.SelColor = 255: r.Text = \"abc\": r.SelLength = 3: r.SelText = \"\": r.Text = \"new\"", "0,0 [new] r rrr")]
    [InlineData("r.Text = \"one\": r.SelLength = 3: r.SelColor = 255: r.Text = \"one\" & vbCrLf: r.SelStart = Len(r.Text)", "5,0 [one/] r rrrrr")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\"", "1,0 [ac] B pp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelText = \"X\"", "2,0 [aXc] B pBp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelText = \"X\"", "1,0 [Xbc] B Bpp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelText = \"X\"", "3,0 [abX] B ppB")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelStart = 1: r.SelText = \"X\"", "2,0 [aXc] B pBp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\": r.SelStart = 2: r.SelStart = 1: r.SelText = \"X\"", "2,0 [aXc] p ppp")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 3: r.Text = \"\"", "0,0 [] p ")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelStart = 3: r.Text = \"\"", "0,0 [] B ")]
    [InlineData("r.SelBold = True: r.Text = \"\"", "0,0 [] p ")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.Text = \"\": r.Text = \"\"", "0,0 [] p ")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelBold = True: r.SelStart = 1", "1,0 [abc] b ppp")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelBold = True: r.SelStart = 2: r.SelStart = 1", "1,0 [abc] p ppp")]
    [InlineData("r.Text = \"ab\" & vbCrLf & \"cd\": r.SelStart = 4: r.SelLength = 2: r.SelBold = True: r.SelColor = 255: r.SelStart = 2", "2,0 [ab/cd] p ppppBB")]
    [InlineData("r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}{\\colortbl;\\red255\\green0\\blue0;}\\cf1 one\\par}\": r.SelStart = Len(r.Text): r.SelText = \"two\"", "6,0 [onetwo] r rrrrrr")]
    [InlineData("r.TextRTF = \"{\\rtf1{\\fonttbl{\\f0 Arial;}}{\\colortbl;\\red255\\green0\\blue0;}\\cf1 one}\": r.SelLength = 3: r.SelText = \"\": r.Text = \"new\"", "0,0 [new] r rrr")]
    public void A_written_text_looks_as_in_VB6(string statements, string expected) =>
        RichTextBoxRuntimeTests.Run(statements + """

            Dim t As String, i As Long
            t = r.SelStart & "," & r.SelLength & " [" & Replace(r.Text, vbCrLf, "/") & "] " & Look & " "
            For i = 0 To Len(r.Text) - 1
            r.SelStart = i: r.SelLength = 1: t = t & Look
            Next
            Debug.Print t
            """, """
            Private Function Look() As String
            If r.SelUnderline And r.SelStrikeThru Then
            Look = "u"
            ElseIf r.SelBold Then
            Look = IIf(r.SelColor = 255, "B", "b")
            Else
            Look = IIf(r.SelColor = 255, "r", "p")
            End If
            End Function
            """).Should().Equal(expected);

    [AvaloniaTheory]
    [InlineData("", "True True 0 12 Arial")]
    [InlineData("r.Text = \"new\"", "True True 0 12 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.Text = \"\"", "True True 255 14 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.Text = \"\": r.Text = \"new\"", "True True 0 12 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.Text = \"new\"", "True True 255 14 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.Text = \"\": r.SelText = \"typed\"", "True True 255 14 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.Text = \"\": r.SelBold = True: r.Text = \"new\"", "True True 0 12 Arial")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.SelStart = 3: r.Text = \"new\"", "True True 255 14 Arial")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.SelStart = 3: r.Text = \"new\"", "True True 0 12 Arial")]
    [InlineData("r.Text = \"big\": r.SelStart = 0: r.SelLength = 99: r.SelBold = True: r.SelColor = 255: r.SelFontSize = 14: r.SelFontName = \"Arial\": r.TextRTF = \"\": r.Text = \"new\"", "True True 0 12 Arial")]
    public void A_box_with_its_own_font_comes_back_to_it(string statements, string expected) =>
        RichTextBoxRuntimeTests.Run(statements + "\nDebug.Print r.SelBold & \" \" & r.SelItalic & \" \" & r.SelColor & \" \" & r.SelFontSize & \" \" & r.SelFontName", savedProperties: """
            BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
               Name            =   "Arial"
               Size            =   12
               Charset         =   0
               Weight          =   700
               Underline       =   0   'False
               Italic          =   -1  'True
               Strikethrough   =   0   'False
            EndProperty
            """).Should().Equal(expected);

    /// <summary>The caret's own format isn't in the RTF, and the end of the text has one of its own. ~ is a CR LF.</summary>
    [AvaloniaTheory]
    [InlineData("", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelBold = True: r.SelColor = 255", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.SelBold = True", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~")]
    [InlineData("r.SelColor = 255", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.Text = \"\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255: r.SelText = \"\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 9: r.SelBold = True: r.SelColor = 255: r.SelText = \"\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\b\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelBold = True: r.SelColor = 255: r.SelText = \"\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ac~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 3: r.SelLength = 9: r.SelBold = True: r.SelColor = 255: r.SelStart = 0", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\cf1\\b ~\\par }~")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\f0\\fs17 one~\\par \\cf0 ~\\par }~")]
    [InlineData("r.SelColor = 255: r.SelText = \"one\" & vbCrLf: r.SelText = \"two\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\f0\\fs17 one~\\par \\cf0 two~\\par }~")]
    [InlineData("r.Text = \"one\": r.SelLength = 3: r.SelColor = 255: r.Text = \"two\" & vbCrLf", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 two~\\par ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelBold = True: r.SelColor = 255", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\b\\f0\\fs17 abc\\cf0\\b0 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 9: r.SelColor = 255", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\b c\\b0 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelColor = 255: r.SelLength = 3", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 a\\cf0 bc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 2: r.SelLength = 1: r.SelColor = 16711680: r.SelStart = 0: r.SelLength = 1: r.SelColor = 255", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;\\red0\\green0\\blue255;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 a\\cf0 b\\cf2 c\\cf0 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelFontName = \"Courier New\": r.SelFontName = \"MS Sans Serif\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelStart = 1: r.SelLength = 1: r.SelFontName = \"Arial\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}{\\f1\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\f1 b\\f0 c~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 1: r.SelFontName = \"Courier New\": r.SelStart = 1: r.SelLength = 1: r.SelFontName = \"Arial\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}{\\f1\\fnil\\fcharset0 Arial;}{\\f2\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\f1 b\\f2 c~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelAlignment = 2", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\qc\\lang1033\\f0\\fs17 abc~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelAlignment = 2: r.SelLength = 3: r.SelText = \"\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\qc\\lang1033\\f0\\fs17 ~\\par }~")]
    [InlineData("r.SelAlignment = 2", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\qc\\f0\\fs17 ~\\par }~")]
    [InlineData("r.Text = \"abc\": r.SelLength = 3: r.SelColor = &HFFFFFF", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green255\\blue255;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 abc\\cf0 ~\\par }~")]
    public void The_RTF_is_VB6s(string statements, string expected) =>
        RichTextBoxRuntimeTests.Run(statements + "\nDebug.Print Replace(r.TextRTF, vbCrLf, \"~\")").Should().Equal(expected);

    /// <summary>VB6 writes a fixed space as a word that it reads back as a plain one. HexIDE writes the letter, so the text stays what it was.</summary>
    [AvaloniaFact]
    public void A_fixed_space_comes_back_from_the_RTF() =>
        RichTextBoxRuntimeTests.Run("r.Text = \"a\" & Chr$(160) & \"b\": Debug.Print InStr(r.TextRTF, \"a\\'a0b\") > 0: r.TextRTF = r.TextRTF: Debug.Print CStr(AscW(Mid$(r.Text, 2, 1)))", "")
            .Should().Equal("True", "160");

    /// <summary>
    /// The font table, the code page and the languages, for a box with a Font of its own (name, size, character set) or the usual one, and what's read back. After it the
    /// first letter's font and size.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Verdana|9|0", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 ~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 abc~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Verdana 9")]
    [InlineData("Tahoma|8.25|0", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~", "Tahoma 8.25")]
    [InlineData("Tahoma|8.25|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Tahoma 8.25")]
    [InlineData("Tahoma|8.25|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 ab\\b0 c~\\par }~", "Tahoma 8.25")]
    [InlineData("Tahoma|8.25|0", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Tahoma 8.25")]
    [InlineData("Tahoma|8.25|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Tahoma 8.25")]
    [InlineData("Times New Roman|12|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Times New Roman;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 abc~\\par }~", "Times New Roman 12")]
    [InlineData("Times New Roman|12|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Times New Roman;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs24 ab\\b0 c~\\par }~", "Times New Roman 12")]
    [InlineData("Times New Roman|12|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Times New Roman;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 new~\\par }~", "Times New Roman 12")]
    [InlineData("Courier New|10|0", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\f0\\fs20 ~\\par }~", "Courier New 9.75")]
    [InlineData("Courier New|10|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Courier New 9.75")]
    [InlineData("Courier New|10|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 ab\\b0 c~\\par }~", "Courier New 9.75")]
    [InlineData("Courier New|10|0", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\f0\\fs20 abc~\\par }~", "Courier New 9.75")]
    [InlineData("Courier New|10|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 new~\\par }~", "Courier New 9.75")]
    [InlineData("Arial|9|0", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\fs18 ~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs18 abc~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\fs18 ab\\b0 c~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\fs18 abc~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs18 new~\\par }~", "Arial 9")]
    [InlineData("MS Sans Serif|8.25|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("MS Sans Serif|8.25|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 ab\\b0 c~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("MS Sans Serif|8.25|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("MS Sans Serif|12|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 abc~\\par }~", "MS Sans Serif 12")]
    [InlineData("MS Sans Serif|12|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs24 ab\\b0 c~\\par }~", "MS Sans Serif 12")]
    [InlineData("MS Sans Serif|12|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 new~\\par }~", "MS Sans Serif 12")]
    [InlineData("Georgia|9|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Georgia;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Georgia 9")]
    [InlineData("Georgia|9|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Georgia;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Georgia 9")]
    [InlineData("Georgia|9|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Georgia;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Georgia 9")]
    [InlineData("Lucida Console|9|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Lucida Console;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Lucida Console 9")]
    [InlineData("Lucida Console|9|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Lucida Console;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Lucida Console 9")]
    [InlineData("Lucida Console|9|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Lucida Console;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Lucida Console 9")]
    [InlineData("Symbol|9|2", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 ~\\par }~", "Symbol 9")]
    [InlineData("Symbol|9|2", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Symbol 9")]
    [InlineData("Symbol|9|2", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Symbol 9")]
    [InlineData("Symbol|9|2", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 abc~\\par }~", "Symbol 9")]
    [InlineData("Symbol|9|2", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Symbol 9")]
    [InlineData("Wingdings|9|2", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 ~\\par }~", "Wingdings 9")]
    [InlineData("Wingdings|9|2", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Wingdings 9")]
    [InlineData("Wingdings|9|2", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Wingdings 9")]
    [InlineData("Wingdings|9|2", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 abc~\\par }~", "Wingdings 9")]
    [InlineData("Wingdings|9|2", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Wingdings 9")]
    [InlineData("Courier|9.75|0", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Courier;}}~\\viewkind4\\uc1\\pard\\f0\\fs20 ~\\par }~", "Courier 9.75")]
    [InlineData("Courier|9.75|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Courier 9.75")]
    [InlineData("Courier|9.75|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 ab\\b0 c~\\par }~", "Courier 9.75")]
    [InlineData("Courier|9.75|0", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Courier;}}~\\viewkind4\\uc1\\pard\\f0\\fs20 abc~\\par }~", "Courier 9.75")]
    [InlineData("Courier|9.75|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Courier;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 new~\\par }~", "Courier 9.75")]
    [InlineData("Verdana|9|238", "", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 ~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|238", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|238", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|238", "r.SelText = \"abc\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs18 abc~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|238", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Verdana 9")]
    [InlineData("Segoe UI|9|0", "r.Text = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Segoe UI;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Segoe UI 9")]
    [InlineData("Segoe UI|9|0", "r.Text = \"abc\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Segoe UI;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 c~\\par }~", "Segoe UI 9")]
    [InlineData("Segoe UI|9|0", "r.Text = \"a\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Segoe UI;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 new~\\par }~", "Segoe UI 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 xabc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033\\deflangfe1033{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc\\par }\": r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelBold = True: r.SelText = \"b\": r.TextRTF = r.TextRTF: r.SelStart = 1: r.SelText = \"c\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\b\\f0\\fs17 bc\\b0 ~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.SelBold = True: r.SelText = \"b\": r.TextRTF = r.TextRTF: r.Text = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.TextRTF = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"abc\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 abc~\\par }~", "Verdana 9")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Wingdings\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd~\\par }~", "Wingdings 8.25")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"No Such Font\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 No Such Font;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd~\\par }~", "No Such Font 8.25")]
    [InlineData("Verdana|9|0", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Tahoma\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}{\\f1\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 ab\\f1 cd~\\par }~", "Tahoma 9")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Arial\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs17 ab\\f1 cd~\\par }~", "Arial 8.25")]
    [InlineData("", "r.Text = \"abcd\": r.SelStart = 2: r.SelLength = 2: r.SelFontName = \"Arial\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}{\\f1\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd\\f0 ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 9: r.SelFontName = \"Arial\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs17 abcd~\\par }~", "Arial 8.25")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 9: r.SelFontName = \"Arial\": r.SelFontSize = 10", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs20 abcd~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs20 abc~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\b b\\b0 c\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\b b\\b0 c~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 ab\\f1 cd\\f0 ef\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 ab\\f1 cd\\f0 ef~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f1\\fs20 ab\\f0 cd\\f1 ef\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}{\\f1\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs20 ab\\f1 cd\\f0 ef~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fswiss\\fprq2\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fswiss\\fprq2\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fswiss\\fprq2\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fswiss\\fprq2\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fswiss\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 new~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Wingdings 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset2 Symbol;}}\\uc1\\pard\\lang1033 \\f0\\fs20 ab\\f1 cd\\f0 ef\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 ab\\f1 cd\\f0 ef~\\par }~", "Verdana 10")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Wingdings\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd~\\par }~", "Wingdings 8.5")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Webdings\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Webdings;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd~\\par }~", "Webdings 8.25")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Marlett\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Marlett;}{\\f1\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\f1 cd~\\par }~", "Marlett 8.25")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 abc~\\par }~", "Verdana 10")]
    [InlineData("Verdana|9|238", "r.Text = \"abcd\": r.SelLength = 2: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs18 ab\\b0 cd~\\par }~", "Verdana 9")]
    [InlineData("Arial|9|0", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontName = \"Verdana\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 ab\\f1 cd~\\par }~", "Verdana 9")]
    [InlineData("Arial|9|0", "r.Text = \"abcd\": r.SelStart = 2: r.SelLength = 2: r.SelFontName = \"Verdana\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}{\\f1\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs18 ab\\f1 cd\\f0 ~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.Text = \"ab\" & vbCrLf & \"cd\": r.SelStart = 5: r.SelAlignment = 2", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs18 ab~\\par \\pard\\qc cd~\\par }~", "Arial 9")]
    [InlineData("", "r.Text = \"ab\" & vbCrLf & \"cd\": r.SelStart = 5: r.SelAlignment = 2", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab~\\par \\pard\\qc cd~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Arial|9|0", "r.Text = \"abc\": r.SelLength = 1: r.SelColor = 255", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\fs18 a\\cf0 bc~\\par }~", "Arial 9")]
    [InlineData("Arial|9|0", "r.Text = \"abc\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\fs18 abc~\\par }~", "Arial 9")]
    [InlineData("", "r.Text = \"abcd\": r.SelLength = 2: r.SelFontSize = 8.5", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ab\\fs17 cd~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(233) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\'e9b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}{\\f1\\fnil\\fcharset0 Courier New;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil Arial;}{\\f1\\fnil\\fcharset0 Courier New;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1 Arial;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1\\fnil Arial;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Wingdings 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1\\fnil\\fcharset238 Verdana;}{\\f2\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\f2 c\\par }\"", "{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Wingdings;}{\\f1\\fnil\\fcharset238 Verdana;}{\\f2\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b\\f2 c~\\par }~", "Wingdings 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\ansicpg1250\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}{\\f1\\fnil\\fcharset238 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}{\\f1\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Tahoma 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}{\\f1 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Arial;}{\\f1\\fnil Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Arial 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset1 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\f1 b\\par }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a\\f1 b~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset204 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\par }\"", "{\\rtf1\\ansi\\ansicpg1251\\deff0{\\fonttbl{\\f0\\fnil\\fcharset204 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset255 Terminal;}}\\uc1\\pard\\lang1033 \\f0\\fs20 a\\par }\"", "{\\rtf1\\ansi\\ansicpg850\\deff0{\\fonttbl{\\f0\\fnil\\fcharset255 Terminal;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 a~\\par }~", "Terminal 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 twox~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\b0 \\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\b0 \\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 twox\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\b0 \\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par x\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\b0 \\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b two\\b0 \\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 twox\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}\\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par x\\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}\\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}x\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two\\b0 x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}x\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two\\b0 xx~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}x\\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two\\b0 x~\\par x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}x\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two}x\\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 two\\fs40 \\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 two\\fs40 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 two\\fs40 \\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 twox\\fs40 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 two\\fs40 \\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 two~\\par x\\fs40 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 two\\fs40 \\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 two\\fs40 \\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b \\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b \\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b \\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 ~\\par x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b \\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20\\b \\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 ~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 x~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 ~\\par x~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 new~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 new~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two\\par}\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par \\b0 ~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two\\par}\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par \\b0 x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two\\par}\\par }\": r.SelStart = 99: r.SelText = vbCrLf & \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 two~\\par \\b0 ~\\par x~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two\\par}\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1033 \\f0\\fs20 {\\b two\\par}\\par }\": r.SelLength = 99: r.SelText = \"\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("Verdana|9|238", "r.Text = \"a\" & Chr$(233) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset238 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 a\\'e9b~\\par }~", "Verdana 9")]
    [InlineData("Symbol|9|2", "r.Text = \"a\" & Chr$(183) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset2 Symbol;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 a\\'b7b~\\par }~", "Symbol 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\f0 abc}\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 abc~\\par }~", "Verdana 12")]
    [InlineData("", "r.Text = \"a\" & vbLf & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbLf & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbCr & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCr & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbCr & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCr & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbLf & vbCr & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf & vbCr & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par ~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbLf & vbCr & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par ~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf & vbCr & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbCrLf & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCrLf & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbCrLf & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCrLf & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbLf", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf: r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbLf", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbLf: r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbCrLf", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCrLf: r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbCrLf", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbCrLf: r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par ~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(12) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\page b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(12) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\page b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(12) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\page b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(12) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(11) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\line b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(11) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\line b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(11) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\line b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(11) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(7) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\'07b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(7) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\'07b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(7) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\'07b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(7) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\'07b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(27) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\'1bb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(27) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\'1bb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(27) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\'1bb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(27) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\'1bb~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(173) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\-b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(173) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\-b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(173) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\-b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(173) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\-b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & vbTab & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\tab b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbTab & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\\tab b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & vbTab & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\\tab b~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & vbTab & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\\tab b~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.Text = \"a\" & Chr$(127) & \"b\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\u007Fb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(127) & \"b\": r.SelLength = 99: r.SelBold = True", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs17 a\u007Fb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.SelText = \"a\" & Chr$(127) & \"b\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 a\u007Fb~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("", "r.Text = \"a\" & Chr$(127) & \"b\": r.TextRTF = r.TextRTF", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a\u007Fb~\\par }~", "MS Sans Serif 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abcx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 abcx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 abc\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 abcx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\lang1033 cd\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 ab\\lang1033 cd~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\lang1033 cd\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\lang1033 cd\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 ab\\lang1033 cdx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\b\\f0\\fs17 ab\\lang1033\\b0 cd\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\b\\f0\\fs17 ab\\lang1033\\b0 cd~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\b\\f0\\fs17 ab\\lang1033\\b0 cd\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\b\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\b\\f0\\fs17 ab\\lang1033\\b0 cd\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\b\\f0\\fs17 ab\\lang1033\\b0 cdx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\colortbl ;\\red255\\green0\\blue0;}{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\cf1\\lang1036\\b cd\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 ab\\cf1\\lang1036\\b cd~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\colortbl ;\\red255\\green0\\blue0;}{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\cf1\\lang1036\\b cd\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\colortbl ;\\red255\\green0\\blue0;}{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1031\\f0\\fs17 ab\\cf1\\lang1036\\b cd\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 ab\\cf1\\lang1036\\b cdx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 abc\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 abcx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1024\\f0\\fs17 abc\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1024\\f0\\fs17 abc~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1024\\f0\\fs17 abc\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1024\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\lang1024\\f0\\fs17 abc\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1024\\f0\\fs17 abcx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 ab\\lang1033 cd\\lang1031 ef\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ab\\lang1033 cd\\lang1031 ef~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 ab\\lang1033 cd\\lang1031 ef\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1031\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 ab\\lang1033 cd\\lang1031 ef\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1031{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\f0\\fs17 ab\\lang1033 cd\\lang1031 efx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\endash b\\emdash c\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a-b-c~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\endash b\\emdash c\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\endash b\\emdash c\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a-b-cx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\~b\\-c\\_d\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a b\\-c-d~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\~b\\-c\\_d\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\~b\\-c\\_d\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a b\\-c-dx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\line b\\page c\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par c~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\line b\\page c\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 new~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\f0\\fs17 a\\line b\\page c\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 a~\\par b~\\par cx~\\par }~", "Verdana 8.5")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\b\\f0\\fs20 a\\plain b\\f0\\fs20 c\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 a\\b0\\fs24 b\\fs20 c~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\b\\f0\\fs20 a\\plain b\\f0\\fs20 c\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}\\uc1\\pard\\b\\f0\\fs20 a\\plain b\\f0\\fs20 c\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 a\\b0\\fs24 b\\fs20 cx~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\b\\f1\\fs20 a\\plain b\\par }\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}{\\f1\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 a\\b0\\f1\\fs24 b~\\par }~", "Tahoma 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\b\\f1\\fs20 a\\plain b\\par }\": r.Text = \"new\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 new~\\par }~", "Tahoma 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}{\\f1\\fnil\\fcharset0 Tahoma;}}\\uc1\\pard\\b\\f1\\fs20 a\\plain b\\par }\": r.SelStart = 99: r.SelText = \"x\"", "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Tahoma;}{\\f1\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\b\\f0\\fs20 a\\b0\\f1\\fs24 bx~\\par }~", "Tahoma 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 hello~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 hello~\\par }~", "Verdana 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi Hello \\b World\\b0 !}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 Hello \\b World\\b0 !~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1\\ansi Hello \\b World\\b0 !}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 Hello \\b World\\b0 !~\\par }~", "Verdana 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\fs20 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 hello~\\par }~", "MS Sans Serif 10")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1\\fs20 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs20 hello~\\par }~", "Verdana 10")]
    [InlineData("", "r.TextRTF = \"{\\rtf1{\\colortbl ;\\red255\\green0\\blue0;}\\cf1 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs17 hello~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1{\\colortbl ;\\red255\\green0\\blue0;}\\cf1 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~{\\colortbl ;\\red255\\green0\\blue0;}~\\viewkind4\\uc1\\pard\\cf1\\lang1033\\f0\\fs18 hello~\\par }~", "Verdana 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\f0 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 hello~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1\\f0 hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 hello~\\par }~", "Verdana 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1{\\fonttbl}hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 hello~\\par }~", "MS Sans Serif 12")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1{\\fonttbl}hello}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs24 hello~\\par }~", "Verdana 12")]
    [InlineData("", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\uc1 }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1\\ansi\\deff0\\uc1 }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 ~\\par }~", "Verdana 9")]
    [InlineData("", "r.TextRTF = \"{\\rtf1}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 ~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.TextRTF = \"{\\rtf1}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 ~\\par }~", "Verdana 9")]
    [InlineData("", "r.Text = \"1234\": r.SelStart = 1: r.SelLength = 2: r.SelRTF = \"{\\rtf1\\b X}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs17 1\\b X\\b0 4~\\par }~", "MS Sans Serif 8.25")]
    [InlineData("Verdana|9|0", "r.Text = \"1234\": r.SelStart = 1: r.SelLength = 2: r.SelRTF = \"{\\rtf1\\b X}\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 1\\b X\\b0 4~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"1234\": r.SelStart = 1: r.SelLength = 2: r.SelRTF = \"{\\rtf1\\ansi\\deff0\\uc1 }\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 14~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"1234\": r.SelStart = 1: r.SelRTF = r.SelRTF", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 1234~\\par }~", "Verdana 9")]
    [InlineData("Verdana|9|0", "r.Text = \"1234\": r.SelStart = 1: r.SelLength = 2: r.SelRTF = \"\"", "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Verdana;}}~\\viewkind4\\uc1\\pard\\lang1033\\f0\\fs18 14~\\par }~", "Verdana 9")]
    public void A_boxs_RTF_in_any_font_is_VB6s(string font, string statements, string rtf, string look)
    {
        var own = font.Split('|');
        RichTextBoxRuntimeTests.Run(statements + "\nDebug.Print Replace(r.TextRTF, vbCrLf, \"~\")\nr.SelStart = 0: r.SelLength = 1\nDebug.Print Trim$(r.SelFontName & \" \" & r.SelFontSize)",
            savedProperties: own.Length == 1 ? "" : $$"""
                BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
                   Name            =   "{{own[0]}}"
                   Size            =   {{own[1]}}
                   Charset         =   {{own[2]}}
                   Weight          =   400
                   Underline       =   0   'False
                   Italic          =   0   'False
                   Strikethrough   =   0   'False
                EndProperty
                """).Should().Equal(rtf, look);
    }

    /// <summary>A saved text in another font than the box's own: it's the box's again after it was emptied.</summary>
    [AvaloniaTheory]
    [InlineData("", "hello")]
    [InlineData("r.Text = \"new\"", "Verdana 9")]
    [InlineData("r.Text = \"\": r.Text = \"new\"", "Tahoma 8.25")]
    public void A_saved_texts_font_goes_when_the_box_is_emptied(string statements, string expected) =>
        RichTextBoxRuntimeTests.Run(statements + "\nDebug.Print " + (expected == "hello" ? "r.Text" : "r.SelFontName & \" \" & r.SelFontSize"), savedProperties: """
            TextRTF = "{\rtf1\ansi\deff0{\fonttbl{\f0\fnil\fcharset0 Verdana;}}\viewkind4\uc1\pard\lang1033\f0\fs18 hello\par }"
            BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
               Name            =   "Tahoma"
               Size            =   8.25
               Charset         =   0
               Weight          =   400
               Underline       =   0   'False
               Italic          =   0   'False
               Strikethrough   =   0   'False
            EndProperty
            """).Should().Equal(expected);

    /// <summary>
    /// What a program does with RTF from elsewhere (#9089): TestData/RichTextBox/saved-members.txt has the RTF, the statements, and then VB6's Text and TextRTF with what the
    /// statements told, or for an S row SelText and SelRTF alone. ¶ is a line's end.
    /// </summary>
    [AvaloniaFact]
    public void A_program_can_work_with_RTF_from_elsewhere()
    {
        const string arial = @"{\fonttbl{\f0\fswiss\fcharset0 Arial;}";
        static string Long(string row) => row.Replace("~H", @"{\rtf1\ansi\ansicpg1252\deff0" + arial + @"{\f1\froman\fcharset0 Times New Roman;}}{\colortbl;\red255\green0\blue0;\red0\green0\blue255;}{\stylesheet{ Normal;}{\s1 heading 1;}}")
            .Replace("~A", @"{\rtf1\ansi\ansicpg1252\deff0" + arial + "}").Replace("~F", @"{\rtf1\fbidis\ansi\ansicpg1252\deff0" + arial + "}");
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "saved-members.txt"));
        rows.Should().HaveCount(141);
        var wrong = new List<string>();
        foreach (var row in rows)
        {
            var cell = row.Split('\t');
            var tell = cell[0] == "S" ? "what" : "r.Text & \"!\" & r.TextRTF & what";
            var told = RichTextBoxRuntimeTests.Run($"Dim what As String\nr.TextRTF = \"{Long(cell[1])}\"\n{Long(cell[2])}\nDebug.Print Replace(Replace({tell}, vbCrLf, \"¶\"), vbTab, \"\\t\")",
                savedProperties: OwnFont);
            var expected = $"{cell[3]}!{Long(cell[4])}";
            if (told is not [var seen] || seen != expected) wrong.Add($"{row}\n  is {string.Join(" | ", told)}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\trowd\cellx1000\pard\intbl\f0 One\cell\row\pard{\pict\wbitmap0\picw10\pich10\picwgoal100\pichgoal100 0102030405060708090a0b0c0d0e0f}x\par}", "the table and the picture")]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\pard\shading5000\f0 One\par}", "what \\shading does")]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\info{\title T}}\pard\qc\b\f0 One\par}", null)]
    public void A_form_says_once_what_its_box_cant_show(string rtf, string? missing)
    {
        var told = RichTextBoxRuntimeTests.Run("Debug.Print r.Text", savedProperties: "TextRTF = \"" + rtf + "\"");
        told.Should().Contain(line => line.StartsWith("One", StringComparison.Ordinal));
        told.Where(line => line.StartsWith("HexIDE", StringComparison.Ordinal)).Should().Equal(missing is null ? [] :
            [$"HexIDE can't show {missing} in the text of Form1.r yet. The letters are there, and saving the form keeps all of it. Reading TextRTF or SelRTF stops the program."]);
    }

    [AvaloniaFact]
    public void The_same_box_in_another_form_of_the_run_isnt_named_again()
    {
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\trowd\cellx1000\pard\intbl\f0 One\cell\row}";
        var told = RichTextBoxRuntimeTests.Run("If Forms.Count < 2 Then Dim f As New Form1: f.Show", savedProperties: "TextRTF = \"" + rtf + "\"");
        told.Count(line => line.StartsWith("HexIDE", StringComparison.Ordinal)).Should().Be(1);
    }

    // The box that was asked has Courier New.
    private const string OwnFont = """
        BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
           Name            =   "Courier New"
           Size            =   9.75
           Charset         =   0
           Weight          =   400
        EndProperty
        """;
}
