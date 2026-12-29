namespace HexIDE.Runtime.RichText;

internal sealed partial class RtfDocument
{
    /// <summary>What a SelRTF puts in, in which the last line's end is a text as the others are (measured, #9004).</summary>
    public static RtfDocument ReadSelection(string source, RtfCharacterFormat plain) => RtfReader.Read(source, plain, saved: false, selection: true);

    /// <summary>What isn't RTF is a plain text in <paramref name="plain"/>, and RTF that names no fonts starts in it (measured, #9004).</summary>
    public static RtfDocument Read(string source, RtfCharacterFormat? plain = null, bool saved = false) => RtfReader.Read(source, plain ?? new(), saved, selection: false);
}
