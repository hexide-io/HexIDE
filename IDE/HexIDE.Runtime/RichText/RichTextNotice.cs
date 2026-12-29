using System.Runtime.CompilerServices;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.RichText;

/// <summary>
/// A form with a table or a picture in a RichTextBox's saved text runs, though HexIDE can't draw them yet or give them back as RTF. A line in the Immediate window says so, once for
/// each box and run, so that nobody takes the box for all there is (#9089).
/// </summary>
internal static class RichTextNotice
{
    private static readonly ConditionalWeakTable<object, HashSet<string>> Told = new();

    /// <param name="run">The program, or what stands for it: each form has a library of its own.</param>
    internal static void Tell(object run, IBasicStandardLibrary library, string box, VBRichTextBox text)
    {
        if (text.Document.NotWritten is not { Length: > 0 } missing || !Told.GetOrCreateValue(run).Add(box)) return;
        var undrawn = missing.Where(word => word != RtfDocument.LettersFromRightToLeft).ToArray();
        library.DebugWrite((library.DebugColumn > 0 ? "\r\n" : "") + (undrawn.Length == 0
            ? $"HexIDE can't write {RtfDocument.LettersFromRightToLeft} as RTF yet, and there are some in the text of {box}. Saving the form keeps all of it. Reading TextRTF or SelRTF stops the program.\r\n"
            : $"HexIDE can't show {string.Join(" and ", undrawn.Select(Named))} in the text of {box} yet. The letters are there, and saving the form keeps all of it. Reading TextRTF or SelRTF stops the program.\r\n"));
    }

    private static string Named(string word) => word switch
    {
        "\\trowd" => "the table",
        "\\pict" => "the picture",
        _ => $"what {word} does",
    };
}
