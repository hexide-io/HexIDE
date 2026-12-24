using System;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;

namespace HexIDE.Runtime.Making;

/// <summary>
/// A strict reading of the project file VB6 is about to build. HexIDE works out where the program goes from its own reading of that
/// file. A file whose lines can't be read for certain isn't built.
/// </summary>
/// <remarks>
/// <b>It refuses what isn't plain, rather than guess what VB6 makes of it.</b> A project file VB6 saved is always plain. The reading
/// that opens a project stays as forgiving as it was.
/// </remarks>
internal static class Vb6ProjectLines
{
    /// <summary>What the file says of the program it makes: <c>ExeName32</c> and <c>Path32</c>, each null without a line for it.</summary>
    internal readonly record struct Program(string? Name, string? Folder);

    /// <exception cref="InvalidOperationException">A line can't be read for certain. The message gives its number.</exception>
    internal static Program Read(byte[] projectFile)
    {
        // Latin-1 gives every byte a character, so nothing is joined or lost before it's looked at.
        // Zero bytes that end the file are no line of it.
        var text = Encoding.Latin1.GetString(projectFile).TrimEnd('\0', '\r', '\n');
        string? name = null, folder = null;
        var inSection = false;
        var number = 0;
        for (var start = 0; start < text.Length;)
        {
            number++;
            var end = text.IndexOf('\n', start);
            var line = end < 0 ? text[start..] : text[start..end];
            start = end < 0 ? text.Length : end + 1;

            line = line.TrimEnd('\r');
            if (line.Contains('\r'))
                throw Refused(number, "has a line end in the middle of it");
            // A zero byte in a value changes nothing about the line (measured, SP6).
            if (line.Any(c => c is < ' ' and not ('\t' or '\0') or '\x7f'))
                throw Refused(number, "has a control character in it");
            var content = line.Trim(' ', '\t');
            if (content.Length == 0)
                continue;

            if (content[0] == '[')
            {
                if (content.IndexOf(']') != content.Length - 1 || !IsPlain(content))
                    throw Refused(number, "isn't a plain section heading");
                inSection = true;
                continue;
            }

            var equals = content.IndexOf('=');
            var key = equals < 0 ? content : content[..equals].TrimEnd(' ', '\t');
            if (!IsPlain(key))
                throw Refused(number, $"has a character{(equals < 0 ? "" : " before the =")} that isn't plain ASCII, or that can't be seen");
            var isName = key.Equals("ExeName32", StringComparison.OrdinalIgnoreCase);
            if (!isName && !key.Equals(Vb6ProjectPaths.MakePathKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (inSection)
                throw Refused(number, $"is {(isName ? "an" : "a")} {key} line after a section heading, where VB6 doesn't write one");
            if (isName)
                name = Only(name, line, key, number, bare: true);
            else
            {
                folder = Only(folder, line, key, number, bare: false);
                if (folder.Length > 0 && !IsPlainFolder(folder))
                    throw Refused(number, $"gives {key} as neither a whole path nor one from the project's folder");
            }
        }
        return new(Decoded(name), Decoded(folder));

        // VB6 reads the file in the machine's code page, whatever it was saved in.
        static string? Decoded(string? value) =>
            value is null ? null : Vb6TextEncoding.Ansi.GetEncoding().GetString(Encoding.Latin1.GetBytes(value));
    }

    /// <summary>
    /// Refuses a build whose project file names another program than <paramref name="program"/>, the one that was judged and asked
    /// about, as when the file has changed since.
    /// </summary>
    internal static void CheckProgram(byte[] projectFile, string path, string program)
    {
        var (name, folder) = Read(projectFile);
        var written = string.IsNullOrEmpty(name) ? BesideTheProject() : InItsFolder(name);
        if (written is null || !HostFilePath.Comparer.Equals(written, LocalPath.FullPath(program)))
            throw new InvalidOperationException("the project file names another program than the one HexIDE was about to make, so nothing was "
                + "built. Open the project again, and build it again.");

        // Without an ExeName32, or with an empty one, VB6 names the program after the project file, with the extension of its type,
        // and takes no notice of Path32 (measured, SP6).
        string? BesideTheProject() =>
            ConfinedPath.Join(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + Path.GetExtension(program));

        string? InItsFolder(string file)
        {
            var directory = Path.GetDirectoryName(path)!;
            return ConfinedPath.Join(folder is { Length: > 0 } ? Path.Combine(directory, Vb6ProjectPaths.ToHostPath(folder)) : directory, file);
        }
    }

    // The value of a line that may be there once, as VB6 writes it: the key first, and the value in two quotes with none inside.
    // A plain program name may also have no quotes: VB6 gives the program exactly that name (measured, SP6).
    private static string Only(string? already, string line, string key, int number, bool bare)
    {
        if (already is not null)
            throw Refused(number, $"is a second {key} line");
        var value = line[(line.IndexOf('=') + 1)..];
        var plain = line.StartsWith(key + "=", StringComparison.Ordinal);
        if (plain && bare && value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            return value;
        if (!plain || value.Length < 2 || value[0] != '"' || value[^1] != '"'
            || value.AsSpan(1, value.Length - 2).IndexOfAny('"', '\0') >= 0)
            throw Refused(number, $"doesn't give {key} as VB6 writes it, in plain quotes");
        return value[1..^1];
    }

    // A path from the project's folder, a drive's root or a share. `C:x` and `\x` need a current folder or drive as well.
    private static bool IsPlainFolder(string folder) =>
        folder[0] is '\\' or '/' ? folder.Length > 1 && folder[1] is '\\' or '/'
            : folder.IndexOf(':') is var colon && (colon < 0 || colon == 1 && folder.Length > 2 && folder[2] is '\\' or '/');

    private static bool IsPlain(string text) => text.All(c => c is >= ' ' and <= '~');

    private static InvalidOperationException Refused(int line, string why) =>
        new($"line {line} of the project file {why}, so nothing was built.");
}
