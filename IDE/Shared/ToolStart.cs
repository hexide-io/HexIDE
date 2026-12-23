using System.Diagnostics;
using System.Text;

namespace HexIDE.Shared;

/// <summary>A language server or debug adapter HexIDE won't start, with the reason in words for the person who set it up.</summary>
internal sealed class ToolStartException(string reason) : Exception(reason);

/// <summary>
/// The start info of every language server and debug adapter HexIDE starts, built here and nowhere else: which program a
/// command names, and how the arguments HexIDE fills in reach it. Compiled into each project that starts one, and internal there.
/// </summary>
/// <remarks>
/// <para>
/// <b>A program is never looked for in a current folder.</b> <c>cmd.exe</c> looks in the tool's own before <c>PATH</c>, and that's the
/// project's folder, so what's in there came with the project. A tool is told not to look there. An adapter is told only where
/// <c>cmd.exe</c> starts it, since the program it runs is the user's own and is to find others as it does without a debugger.
/// HexIDE's own current folder is its program's from the moment it starts. Nothing here relies on that, since an add-in could
/// move it: a name is found by <see cref="Find"/> and not by the system.
/// </para>
/// <para>
/// <b>What HexIDE fills in is one argument, whatever the folder is called.</b> A program's arguments are split as it would split
/// them, then filled in. A <c>.cmd</c> or <c>.bat</c> is read by <c>cmd.exe</c> first, so a filled-in argument is quoted for that too, and
/// a value that quotes can't hold is refused. An entry that names a shell itself has its value checked, not quoted, unless it's
/// plainly a script's argument: only whoever wrote the entry knows how many times it's read.
/// </para>
/// <para>
/// <b>What this leaves alone:</b> every argument that isn't filled in, and a program that starts another with what it was given.
/// </para>
/// </remarks>
internal static class ToolStart
{
    private const string DirectoryPlaceholder = "{workspaceDir}";
    private const string UriPlaceholder = "{workspaceUri}";

    /// <summary>Tells cmd.exe, and any program that asks Windows, to leave the current folder out when it looks for a program.</summary>
    internal const string NoCurrentFolder = "NoDefaultCurrentDirectoryInExePath";

    private static readonly string[] PosixShells = ["sh", "bash", "zsh", "dash", "ash", "ksh", "mksh", "fish", "csh", "tcsh"];

    // PowerShell's options that can come before -File, and those of them that take a value.
    private static readonly string[] PowerShellOptions = ["-noprofile", "-nop", "-nologo", "-noninteractive", "-noni", "-sta", "-mta"];
    private static readonly string[] PowerShellValueOptions = ["-executionpolicy", "-ep", "-windowstyle", "-workingdirectory", "-wd"];

    private enum Reader { Program, Batch, Cmd, PosixShell, PowerShell }

    /// <summary>
    /// The start info for <paramref name="command"/>, with no window and no shell. The caller adds what it redirects.
    /// </summary>
    /// <param name="command">A path, or the name of a program on <c>PATH</c>.</param>
    /// <param name="text">The arguments as one line, used where <paramref name="list"/> is null.</param>
    /// <param name="list">The arguments one by one.</param>
    /// <param name="workingDirectory">Where the tool runs; empty for HexIDE's own current folder.</param>
    /// <param name="environment">
    /// The entry's own variables, which win over what's set here; null removes one. An empty <see cref="NoCurrentFolder"/> removes that
    /// one too: Windows asks only whether it's there, and a server's entry can't say null.
    /// </param>
    /// <param name="directory">What <c>{workspaceDir}</c> becomes, or null where nothing asks for it.</param>
    /// <param name="uri">What <c>{workspaceUri}</c> becomes, or null where nothing asks for it.</param>
    /// <param name="adapter">
    /// It's a debug adapter. Every argument of one is to arrive as it's written, as if each were filled in.
    /// </param>
    /// <exception cref="ToolStartException">It can't be started as asked, with the reason.</exception>
    public static ProcessStartInfo Info(string command, string? text, IReadOnlyList<string>? list, string workingDirectory,
        IEnumerable<KeyValuePair<string, string?>>? environment, string? directory = null, string? uri = null, bool adapter = false)
    {
        var info = new ProcessStartInfo
        {
            FileName = Find(command),
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var fill = new Filling(directory, uri);
        var reader = ReaderOf(info.FileName);
        if (OperatingSystem.IsWindows() && (!adapter || reader is Reader.Batch or Reader.Cmd)) info.Environment[NoCurrentFolder] = "1";
        foreach (var (name, value) in environment ?? [])
            if (value is null || (value.Length == 0 && OperatingSystem.IsWindows() && name.Equals(NoCurrentFolder, StringComparison.OrdinalIgnoreCase)))
                info.Environment.Remove(name);
            else info.Environment[name] = value;
        if (list is null && !fill.Applies(text ?? ""))
            info.Arguments = text ?? "";
        else if (reader == Reader.Batch)
            info.Arguments = list is null ? BatchLine(text!, fill) : BatchLine(list, fill, literal: adapter);
        else if (reader == Reader.Cmd && list is null)
            info.Arguments = fill.InShell(text!, reader, info.FileName);
        else
        {
            var arguments = list ?? [.. Split(text!).Select(argument => argument.Value)];
            for (var i = 0; i < arguments.Count; i++)
                info.ArgumentList.Add(IsCode(reader, arguments, i) ? fill.InShell(arguments[i], reader, info.FileName) : fill.In(arguments[i]));
        }
        return info;
    }

    /// <summary>
    /// The full path of the program <paramref name="command"/> names. A path that isn't a full one is taken from HexIDE's own folder.
    /// A name is the first of that name beside HexIDE, in Windows' own folders or on <c>PATH</c>.
    /// </summary>
    /// <exception cref="ToolStartException">Nothing of that name is found.</exception>
    public static string Find(string command)
    {
        command = command.Trim();
        // As .NET reads a command that's already in quotes.
        if (OperatingSystem.IsWindows() && command.Length > 1 && command[0] == '"' && command[^1] == '"') command = command[1..^1];
        if (Path.IsPathFullyQualified(command)) return command;
        if (command.Contains('/') || (OperatingSystem.IsWindows() && command.AsSpan().ContainsAny('\\', ':')))
            return Path.GetFullPath(command, OwnFolder);

        var file = OperatingSystem.IsWindows() && !Path.HasExtension(command) ? command + ".exe" : command;
        return Folders().Select(folder => Path.Join(folder, file)).FirstOrDefault(IsProgram)
            ?? throw new ToolStartException($"no program called '{command}' was found on PATH");
    }

    private static string OwnFolder =>
        Path.GetDirectoryName(Environment.ProcessPath) is { Length: > 0 } folder ? folder : AppContext.BaseDirectory;

    private static IEnumerable<string> Folders()
    {
        yield return OwnFolder;
        // The same folder, unless HexIDE is run through the dotnet program.
        yield return AppContext.BaseDirectory;
        if (OperatingSystem.IsWindows())
        {
            yield return Environment.SystemDirectory;
            yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        }
        // A folder on PATH that isn't a full path, an empty one included, is one inside the current folder.
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            if (entry.Trim().Trim('"') is var folder && Path.IsPathFullyQualified(folder))
                yield return folder;
    }

    private static bool IsProgram(string path)
    {
        if (!File.Exists(path)) return false;
        const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        return OperatingSystem.IsWindows() || (File.GetUnixFileMode(path) & execute) != 0;
    }

    private static Reader ReaderOf(string program)
    {
        // Windows drops dots and spaces from the end of a file's name, so "x.cmd." is x.cmd.
        var name = Path.GetFileName(program).TrimEnd(' ', '.').ToLowerInvariant();
        if (OperatingSystem.IsWindows())
        {
            if (name.EndsWith(".cmd", StringComparison.Ordinal) || name.EndsWith(".bat", StringComparison.Ordinal)) return Reader.Batch;
            if (name.EndsWith(".exe", StringComparison.Ordinal)) name = name[..^4];
            if (name == "cmd") return Reader.Cmd;
        }
        return name is "powershell" or "pwsh" ? Reader.PowerShell
            : PosixShells.Contains(name) ? Reader.PosixShell
            : Reader.Program;
    }

    // Whether a shell could read this argument as commands. Its options aren't worked out: "-ce", "-c -o pipefail" and a server's own
    // "-f" have each been read wrongly. It's data only where the shell is plainly given a script, and this is what follows it.
    private static bool IsCode(Reader reader, IReadOnlyList<string> arguments, int index)
    {
        var script = reader switch
        {
            Reader.Program => 0,
            Reader.PosixShell => arguments[0].Length > 0 && arguments[0][0] is not ('-' or '+') ? 0 : -1,
            Reader.PowerShell => PowerShellScript(arguments),
            _ => -1,
        };
        return script < 0 || index < script;
    }

    // Where the script is in "-File x.ps1", with only options known to come before it, or -1.
    private static int PowerShellScript(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i < arguments.Count; i++)
        {
            var option = arguments[i].ToLowerInvariant();
            if (option is "-file" or "-f")
                return i + 1 < arguments.Count && arguments[i + 1].EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) ? i + 1 : -1;
            if (PowerShellValueOptions.Contains(option)) i++;
            else if (!PowerShellOptions.Contains(option)) return -1;
        }
        return -1;
    }

    private static string BatchLine(IReadOnlyList<string> list, Filling fill, bool literal)
    {
        var line = new StringBuilder();
        foreach (var argument in list)
        {
            if (line.Length > 0) line.Append(' ');
            AppendBatchArgument(line, argument, fill, literal);
        }
        return line.ToString();
    }

    // The line with each filled-in argument quoted and everything else as it was written.
    private static string BatchLine(string text, Filling fill)
    {
        var line = new StringBuilder();
        var from = 0;
        foreach (var (start, end, argument) in Split(text))
        {
            if (!fill.Applies(argument)) continue;
            line.Append(text, from, start - from);
            AppendBatchArgument(line, argument, fill, literal: false);
            from = end;
        }
        return line.Append(text, from, text.Length - from).ToString();
    }

    // One argument for a .cmd or .bat, which cmd.exe reads before the script does.
    private static void AppendBatchArgument(StringBuilder line, string argument, Filling fill, bool literal)
    {
        var filled = fill.Applies(argument);
        if (!filled && !(literal && argument.AsSpan().ContainsAny(Special)))
        {
            line.Append(Pasted(argument));
            return;
        }

        var value = filled ? fill.InBatch(argument) : argument;
        if (!filled && Expands(argument, escapesAllowed: true)) throw Unquotable("one of its arguments");
        // cmd.exe knows no backslash escape for a quote, so one inside this argument ends the quoting, and one left open before it
        // turns it inside out. What the quotes were to hold would be read as commands.
        if (value.AsSpan().ContainsAny(Special) && (value.Contains('"') || LeavesQuoteOpen(line.ToString())))
            throw Unquotable("one of its arguments");
        line.Append(value.Contains('"') ? Pasted(value) : Quoted(value));
    }

    // Whether cmd.exe is inside quotes at the end of this: every quote starts or ends them, but for one after a caret outside them.
    private static bool LeavesQuoteOpen(string line)
    {
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == '^' && !quoted) i++;
        }
        return quoted;
    }

    // Which argument, but never what it says: one can be a key, and a reason reaches the log (#7652).
    private static ToolStartException Unquotable(string what) => new(
        $"it's started through a .cmd or .bat file, and {what} can't be given to one safely. Name the program the file starts instead");

    // What cmd.exe acts on outside quotes, and what it acts on inside them too.
    private static readonly System.Buffers.SearchValues<char> Special = System.Buffers.SearchValues.Create("&|<>^%\r\n\0");

    // Whether cmd.exe could read a variable's name in this, which it does inside quotes as well. %CMDCMDLINE% holds quotes of its own,
    // so it can end the quoting. An address's escapes, such as %20, aren't names.
    private static bool Expands(string value, bool escapesAllowed)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] is '\r' or '\n' or '\0') return true;
            if (value[i] != '%') continue;
            if (!escapesAllowed || i + 2 >= value.Length || !char.IsAsciiHexDigit(value[i + 1]) || !char.IsAsciiHexDigit(value[i + 2])) return true;
        }
        return false;
    }

    /// <summary>An argument in quotes, as Windows programs and .NET read them.</summary>
    internal static string Quoted(string argument)
    {
        var result = new StringBuilder("\"");
        var slashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\') { slashes++; continue; }
            result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
            result.Append(c);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }

    // As .NET puts an argument from ArgumentList on the line.
    private static string Pasted(string argument) =>
        argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"') ? argument : Quoted(argument);

    /// <summary>
    /// The arguments one line holds and where each is, split as .NET splits <see cref="ProcessStartInfo.Arguments"/>: by spaces and tabs
    /// outside double quotes, where a quote after an odd number of backslashes, or a second one inside quotes, is a literal one.
    /// </summary>
    internal static List<(int Start, int End, string Value)> Split(string? line)
    {
        var arguments = new List<(int, int, string)>();
        if (line is null) return arguments;
        for (var i = 0; ;)
        {
            while (i < line.Length && line[i] is ' ' or '\t') i++;
            if (i >= line.Length) return arguments;

            var start = i;
            var value = new StringBuilder();
            var quoted = false;
            while (i < line.Length && (quoted || line[i] is not (' ' or '\t')))
            {
                var slashes = 0;
                while (i < line.Length && line[i] == '\\') { slashes++; i++; }
                if (slashes > 0)
                {
                    if (i == line.Length || line[i] != '"') { value.Append('\\', slashes); continue; }
                    value.Append('\\', slashes / 2);
                    if (slashes % 2 == 0) continue;
                    value.Append('"');
                }
                else if (line[i] != '"') value.Append(line[i]);
                else if (quoted && i + 1 < line.Length && line[i + 1] == '"') { value.Append('"'); i++; }
                else quoted = !quoted;
                i++;
            }
            arguments.Add((start, i, value.ToString()));
        }
    }

    // The workspace placeholders and what they become, put in with one pass, so nothing in a folder's name is filled in again.
    private sealed class Filling(string? directory, string? uri)
    {
        public bool Applies(string argument) =>
            (directory is not null && argument.Contains(DirectoryPlaceholder, StringComparison.Ordinal))
            || (uri is not null && argument.Contains(UriPlaceholder, StringComparison.Ordinal));

        public string In(string argument)
        {
            var result = new StringBuilder();
            for (var i = 0; i < argument.Length;)
            {
                if (directory is not null && string.CompareOrdinal(argument, i, DirectoryPlaceholder, 0, DirectoryPlaceholder.Length) == 0)
                {
                    result.Append(directory);
                    i += DirectoryPlaceholder.Length;
                }
                else if (uri is not null && string.CompareOrdinal(argument, i, UriPlaceholder, 0, UriPlaceholder.Length) == 0)
                {
                    result.Append(uri);
                    i += UriPlaceholder.Length;
                }
                else result.Append(argument[i++]);
            }
            return result.ToString();
        }

        public string InBatch(string argument)
        {
            if (argument.Contains(DirectoryPlaceholder, StringComparison.Ordinal) && directory is not null
                && (directory.Contains('"') || Expands(directory, escapesAllowed: false)))
                throw Unquotable($"the folder '{directory}'");
            return In(argument);
        }

        // Text a shell reads as commands: the value goes in as it is, and only if the shell can't act on any of it.
        public string InShell(string argument, Reader reader, string program)
        {
            Check(DirectoryPlaceholder, directory, "%");
            Check(UriPlaceholder, uri, "");
            return In(argument);

            void Check(string placeholder, string? value, string alsoCmd)
            {
                if (value is null || !argument.Contains(placeholder, StringComparison.Ordinal)) return;
                var acted = reader == Reader.Cmd
                    ? value.Any(c => char.IsControl(c) || "&|<>^\"".Contains(c) || alsoCmd.Contains(c))
                    : value.EnumerateRunes().Any(rune => !Rune.IsLetterOrDigit(rune) && !(rune.IsAscii && " /\\:._-+@~=,%".Contains((char)rune.Value)));
                if (acted)
                    throw new ToolStartException($"'{Path.GetFileName(program)}' would read part of '{value}' as a command. Name the "
                        + "program to start as the command itself, with its arguments as a list");
            }
        }
    }
}
