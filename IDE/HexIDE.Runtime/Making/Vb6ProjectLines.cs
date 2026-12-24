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
                throw Refused(number, "has a character in its name that isn't plain text");
            if (inSection)
                continue;
            if (key.Equals("ExeName32", StringComparison.OrdinalIgnoreCase))
                name = Only(name, line, key, number);
            else if (key.Equals(Vb6ProjectPaths.MakePathKey, StringComparison.OrdinalIgnoreCase))
                folder = Only(folder, line, key, number);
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
            throw Refused("the project file names another program than the one HexIDE was about to make");

        // Without an ExeName32, or with an empty one, VB6 names the program after the project file, with the extension of its type,
        // and takes no notice of Path32 (measured, SP6).
        string? BesideTheProject() =>
            ConfinedPath.Join(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + Path.GetExtension(program));

        string? InItsFolder(string file)
        {
            var directory = Path.GetDirectoryName(path)!;
            if (folder is not { Length: > 0 })
                return ConfinedPath.Join(directory, file);
            if (!IsPlainFolder(folder))
                throw Refused($"the project file's {Vb6ProjectPaths.MakePathKey} line gives neither a whole path nor one from the project's folder");
            return ConfinedPath.Join(Path.Combine(directory, Vb6ProjectPaths.ToHostPath(folder)), file);
        }
    }

    // The value of a line that may be there once, as VB6 writes it: the key first, and the value in two quotes with none inside.
    private static string Only(string? already, string line, string key, int number)
    {
        if (already is not null)
            throw Refused(number, $"is a second {key} line");
        var value = line[(line.IndexOf('=') + 1)..];
        if (!line.StartsWith(key + "=", StringComparison.Ordinal) || value.Length < 2 || value[0] != '"' || value[^1] != '"'
            || value.AsSpan(1, value.Length - 2).IndexOfAny('"', '\0') >= 0)
            throw Refused(number, $"doesn't give {key} as VB6 writes it, in plain quotes");
        return value[1..^1];
    }

    // A path from the project's folder, a drive's root or a share. `C:x` and `\x` need a current folder or drive as well.
    private static bool IsPlainFolder(string folder) =>
        folder[0] is '\\' or '/' ? folder.Length > 1 && folder[1] is '\\' or '/'
            : folder.IndexOf(':') is var colon && (colon < 0 || colon == 1 && folder.Length > 2 && folder[2] is '\\' or '/');

    private static bool IsPlain(string text) => text.All(c => c is >= ' ' and <= '~');

    private static InvalidOperationException Refused(int line, string why) => Refused($"line {line} of the project file {why}");

    private static InvalidOperationException Refused(string why) => new(why + ", so nothing was built.");
}
