using System.Text;
using System.Text.RegularExpressions;
using HexIDE.IDE;

namespace HexIDE.Runtime.Making;

/// <summary>
/// The compiler and linker switches a VB6 project file carries, <c>LinkSwitches</c> and <c>C2Switches</c> under
/// <c>[VBCompiler]</c>, which VB6 hands to <c>LINK.EXE</c> and <c>C2.EXE</c> as they're written. A switch can name a file for the
/// build to write, so the IDE asks about every line this can't vouch for.
/// </summary>
/// <remarks>
/// <b>It asks about what it doesn't recognise, rather than looking for what is known to be dangerous.</b> VB6 reads these lines
/// more freely than they're usually written: after a lone CR or LF, with spaces before the key, in any case, and straight after the
/// header on the header's own line (measured, 2026-12-23). So any line that mentions either key counts, wherever it is, and so does
/// anything else given a value under the header.
/// </remarks>
internal static partial class Vb6BuildSwitches
{
    private const string Section = "VBCompiler";
    private static readonly string[] Keys = ["LinkSwitches", "C2Switches"];

    // The switches known to name no file, each whole. /BASE and the rest take numbers only here: LINK also reads /BASE:@file.
    [GeneratedRegex(@"\A[ \t]*LinkSwitches[ \t]*=(?:[ \t]*[/-](?:"
        + @"(?:LARGEADDRESSAWARE|FIXED|DYNAMICBASE|NXCOMPAT|TSAWARE)(?::NO)?"
        + @"|RELEASE"
        + @"|(?:BASE|STACK|HEAP):(?:0x[0-9A-F]{1,16}|[0-9]{1,20})(?:,(?:0x[0-9A-F]{1,16}|[0-9]{1,20}))?"
        + @"|SUBSYSTEM:(?:WINDOWS|CONSOLE)(?:,[0-9]{1,5}(?:\.[0-9]{1,5})?)?"
        + @"|OPT:(?:REF|NOREF|ICF|NOICF|WIN98|NOWIN98)"
        + @")(?=[ \t]|\z))+[ \t]*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VouchedFor();

    /// <summary>The lines of a project file that give VB6's compiler or linker something this can't vouch for, as written.</summary>
    internal static IReadOnlyList<string> Unvouched(byte[] projectFile)
    {
        // Latin-1 gives every byte a character, so nothing in the file is lost or joined before it's looked at.
        var text = Encoding.Latin1.GetString(projectFile);
        if (!text.Contains(Section, StringComparison.OrdinalIgnoreCase)
            && !Keys.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase)))
            return [];

        var found = new List<string>();
        var inSection = false;
        foreach (var line in text.Split(['\r', '\n']))
        {
            var trimmed = line.Trim(' ', '\t');
            var counts = Keys.Any(key => line.Contains(key, StringComparison.OrdinalIgnoreCase));
            if (trimmed.StartsWith('['))
            {
                inSection = trimmed.Contains(Section, StringComparison.OrdinalIgnoreCase);
                counts |= inSection && !trimmed.EndsWith(']');
            }
            else
                counts |= inSection;
            if (counts && GivesSomething(trimmed) && !VouchedFor().IsMatch(line))
                found.Add(trimmed);
        }
        if (found.Count == 0)
            return [];
        var encoding = Vb6TextFile.DetectEncoding(projectFile, Vb6TextEncoding.Ansi);
        return [.. found.Select(line => Vb6TextFile.Decode(Encoding.Latin1.GetBytes(line), encoding))];
    }

    // `Key=` with nothing after it gives the compiler nothing, and nor does an empty line.
    private static bool GivesSomething(string line) => !line.AsSpan(line.IndexOf('=') + 1).Trim(" \t").IsEmpty;
}
