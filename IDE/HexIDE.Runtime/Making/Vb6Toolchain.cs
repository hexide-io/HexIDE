using System.Diagnostics;
using System.Text.RegularExpressions;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using Serilog;

namespace HexIDE.Runtime.Making;

/// <summary>
/// VB6's own toolchain, <c>VB6.EXE /make</c>, which the Basic provider registers for VB6's projects after HexIDE's runner
/// (#3411 slice 2.8, #5621, #6812): Make with VB6, and the build Run > Start with VB6 runs first.
/// </summary>
/// <remarks>
/// <para>
/// Moved from the IDE's <c>Vb6ToolchainService</c>, which keeps what a user meets: its dialogs, the trust prompts, the
/// compiler's diagnostics in the editor, and starting the program. This finds the compiler, builds, and reads its log into
/// diagnostics, so the IDE parses none of VB6's text.
/// </para>
/// <para>
/// <b>Where the compiler is comes from the user's machine, never from a project:</b> the <c>VB6_EXE</c> variable, then
/// VB6's install folders, read once when this is made. Nothing a project holds changes which program starts.
/// </para>
/// </remarks>
internal class Vb6Toolchain : IProjectToolchain
{
    /// <summary>What tells it apart from the provider's other toolchain for VB6's projects, HexIDE's runner.</summary>
    internal const string ToolchainId = "vb6.compiler";

    /// <summary>Its name, in the provider's own language pack, under a key the provider's grant covers.</summary>
    internal const string Caption = "Str.Vb6Toolchain.ToolchainCaption";

    private static readonly string[] DefaultPaths =
    [
        @"C:\Program Files (x86)\Microsoft Visual Studio\VB98\VB6.EXE",
        @"C:\Program Files\Microsoft Visual Studio\VB98\VB6.EXE",
        @"C:\Program Files (x86)\Microsoft Visual Basic\VB6.EXE",
        @"C:\Program Files\Microsoft Visual Basic\VB6.EXE",
    ];

    // A build is bounded so a VB6 that stalls on a modal (missing reference, licence prompt, …) can't
    // hang the IDE indefinitely. Generous: a large real project can take a while to compile.
    private static readonly TimeSpan BuildTimeout = TimeSpan.FromSeconds(180);

    // What vb6.exe actually writes to /out, measured rather than assumed -- see "What `/make` writes to
    // `/out`, and what "Line N" counts" in docs/vb6-fidelity-oracle/what-make-writes-to-out-and-what-line-n-counts.md:
    //
    //     <CRLF>Compile Error in File '<ABSOLUTE path>', Line <N> : <message><CRLF>Build of 'x.exe' failed.
    //
    // Note the spaces either side of the colon, and that the path is absolute even where the .vbp named
    // the file relatively.
    //
    // This used to match `path(N) : error C0001: ...`, which is a C compiler's format and nothing VB6 has
    // ever produced -- so every compiler diagnostic was silently dropped and that consumer had never once
    // had live traffic (#477). Anchored on `', Line ` and on ` : ` rather than on the message, because a
    // message may contain both a colon and an apostrophe and a path may contain either.
    private static readonly Regex ErrorRegex = new(
        @"^Compile Error in File '(?<path>.+)', Line (?<line>\d+) : (?<message>.*)$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The compiler this runs, or null when none was found.</summary>
    public string? Vb6ExePath { get; }

    public string Id => ToolchainId;

    public string CaptionKey => Caption;

    /// <summary>
    /// Installed wherever the machine names the compiler, on any host, as before #6812: a host that runs Windows programs
    /// some other way is its user's to set up. With none found, a host that isn't Windows says that's why.
    /// </summary>
    public ToolchainAvailability Availability =>
        Vb6ExePath is not null ? ToolchainAvailability.Installed
        : OperatingSystem.IsWindows() ? ToolchainAvailability.NotInstalled
        : ToolchainAvailability.UnsupportedPlatform;

    // VB6 builds 32-bit programs only (reasoned, design section 7).
    public System.Runtime.InteropServices.Architecture TargetArchitecture(ProjectDefinition project) =>
        System.Runtime.InteropServices.Architecture.X86;

    // Declared, not measured: VB6 may run a project's UserControl code while it makes, which a VB6 probe is to settle. Until
    // then making with it counts as running the project's code, so code from outside this computer is asked about first.
    public BuildRunsProjectCode RunsProjectCode => BuildRunsProjectCode.Runs;

    // Run > Start with VB6 starts what it made.
    public bool CanStartWhatItMade => true;

    // VB6 builds the project where it is: it writes AutoIncrementVer back into the project file and registers an ActiveX
    // output at its final location, which a packaged copy would lose. Said outright, though it's the default.
    public ToolchainBuildInput BuildInput => ToolchainBuildInput.ProjectInPlace;

    /// <summary>
    /// What the project file has VB6 pass to its compiler and linker, unless it's known to name no file. LINK takes the last of a
    /// repeated switch, and these come after VB6's own, so <c>/OUT:</c> among them puts the program somewhere the IDE never judged,
    /// over whatever is there (measured, native code and p-code).
    /// </summary>
    /// <exception cref="InvalidOperationException">A line of the file can't be read for certain, so what VB6 would do with it isn't known.</exception>
    public IReadOnlyList<string> SwitchesToAgree(string projectFile) => SwitchesOf(File.ReadAllBytes(projectFile));

    private static IReadOnlyList<string> SwitchesOf(byte[] projectFile)
    {
        Vb6ProjectLines.Read(projectFile);
        return Vb6BuildSwitches.Unvouched(projectFile);
    }

    /// <summary>
    /// What VB6 opens for the project on another computer. It reads the project file itself, so it opens a member that HexIDE
    /// refused when the project loaded, and lines HexIDE doesn't model (measured, #7806).
    /// </summary>
    public ToolchainReads ReadsElsewhere(string projectFile) => Vb6BuildReads.Elsewhere(projectFile);

    public Vb6Toolchain()
    {
        var envPath = Environment.GetEnvironmentVariable("VB6_EXE");
        Vb6ExePath = envPath != null && File.Exists(envPath)
            ? envPath
            : DefaultPaths.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Builds the project into the program with VB6, from its own project file or a copy holding unsaved work. A failed build
    /// reports the errors VB6's log names, each in the document it's in; one that succeeded wrote the program.
    /// </summary>
    public async Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Read again here, from the file VB6 is about to read: one that nobody was asked about, or that changed since, builds nothing.
        var projectFile = File.ReadAllBytes(request.ProjectFile);
        if (!SwitchesOf(projectFile).SequenceEqual(request.AgreedSwitches))
            throw new InvalidOperationException(
                "the project file gives VB6 compiler or linker switches that weren't agreed to, or that changed since, so nothing was built.");
        Vb6ProjectLines.CheckProgram(projectFile, request.ProjectFile, request.Program);
        // And the files it opens elsewhere: a folder on the way to one can have become a link since the question.
        var reads = ReadsElsewhere(request.ProjectFile);
        if (reads.Refused.Count > 0 || reads.ToAgree.Except(request.AgreedReads, HexIDE.IO.HostFilePath.Comparer).Any())
            throw new InvalidOperationException(
                "building the project would open files on another computer that weren't agreed to, so nothing was built.");
        if (await BuildAndPublishAsync(request.Project, request.ProjectFile, request.Program, request.KeepRecovery) is not { } run)
            return null;
        return run.ExitCode == 0
            ? new ToolchainResult(true, run.Output, [], [request.Program])
            : new ToolchainResult(false, run.Output,
                [.. ParseVb6Errors(run.Output, request.Project, request.CopiedMembers).Select(found => new ToolchainDiagnostic(found.uri, found.diagnostic))],
                []);
    }

    private async Task<Vb6CompilerRun?> BuildAndPublishAsync(ProjectDefinition project, string projectFile, string destination,
        Action<string> keepRecovery)
    {
        string? staging = null;
        try
        {
            var folder = Path.GetDirectoryName(destination)!;
            if (project.ProjectType != VBProjectType.EXE || !Directory.Exists(folder))
                return await BuildInPlaceAsync(project, projectFile, destination, keepRecovery);

            var original = File.ReadAllBytes(projectFile);
            // /outdir writes AutoIncrementVer projects back and ActiveX outputs register in place
            // (oracle PR #4756, issue #4757). Those must keep building at their final location.
            if (Regex.IsMatch(System.Text.Encoding.Latin1.GetString(original),
                    @"^[\t ]*AutoIncrementVer[\t ]*=[\t ]*1[\t ]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                return await BuildInPlaceAsync(project, projectFile, destination, keepRecovery);

            staging = Path.Combine(folder, ".hexide-vb6make-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            Vb6CompilerRun? outcome;
            try
            {
                outcome = await RunVb6Async(projectFile, staging);
            }
            finally
            {
                RestoreMakePath(projectFile, original);
            }
            if (outcome?.ExitCode == 0)
            {
                var staged = Path.Combine(staging, Path.GetFileName(destination));
                using (var stream = new FileStream(staged, FileMode.Open, FileAccess.Write, FileShare.None))
                    stream.Flush(flushToDisk: true);
                try
                {
                    File.Move(staged, destination, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Windows' message doesn't name the file ("Access to the path is denied."), and an exe that's
                    // running is the usual reason, so say which one couldn't be replaced.
                    return new Vb6CompilerRun(1, destination + ": " + ex.Message);
                }
            }
            return outcome;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Vb6CompilerRun(1, ex.Message);
        }
        finally
        {
            if (staging is not null)
            {
                try { Directory.Delete(staging, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warning(ex, "Could not remove VB6 staging folder {Path}", staging);
                }
            }
        }
    }

    private async Task<Vb6CompilerRun?> BuildInPlaceAsync(ProjectDefinition project, string projectFile, string destination,
        Action<string> keepRecovery)
    {
        string? recovery = null;
        if (Directory.Exists(Path.GetDirectoryName(destination)) && File.Exists(destination))
        {
            recovery = destination + "." + Guid.NewGuid().ToString("N") + ".recovery";
            var created = false;
            try
            {
                using var input = File.OpenRead(destination);
                using var copy = new FileStream(recovery, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                created = true;
                input.CopyTo(copy);
                copy.Flush(flushToDisk: true);
            }
            catch
            {
                if (created) TryDeleteRecovery(recovery);
                throw;
            }
        }

        Vb6CompilerRun? outcome;
        try
        {
            outcome = await RunVb6Async(projectFile, null);
        }
        catch
        {
            // A build that never reported is settled as a failed one: the copy goes only where it's no longer needed.
            if (recovery is not null) SettleAfterFailure(recovery);
            throw;
        }
        if (outcome?.ExitCode == 0)
        {
            try
            {
                using var output = new FileStream(destination, FileMode.Open, FileAccess.Write, FileShare.None);
                output.Flush(flushToDisk: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Could not flush VB6 output {Path}", destination);
            }
            if (recovery is not null) TryDeleteRecovery(recovery);
            return outcome;
        }

        if (recovery is not null) SettleAfterFailure(recovery);
        return outcome;

        void SettleAfterFailure(string copy)
        {
            try
            {
                var unchanged = File.Exists(destination) &&
                    File.ReadAllBytes(destination).AsSpan().SequenceEqual(File.ReadAllBytes(copy));
                if (!unchanged)
                {
                    // Registration timing is unmeasured (#4952); only a Standard EXE is safe to restore.
                    if (project.ProjectType != VBProjectType.EXE)
                    {
                        keepRecovery(copy);
                        return;
                    }
                    AtomicFileWriter.Copy(copy, destination);
                }
                TryDeleteRecovery(copy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Could not restore VB6 output {Path}; previous output kept at {Recovery}", destination, copy);
                keepRecovery(copy);
            }
        }
    }

    private static void TryDeleteRecovery(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not remove VB6 recovery copy {Path}", path);
        }
    }

    private static void RestoreMakePath(string projectPath, byte[] original)
    {
        var updated = File.ReadAllBytes(projectPath);
        if (original.AsSpan().SequenceEqual(updated)) return;

        // Latin-1 is a byte-preserving view: repair the ASCII key without re-encoding the rest
        // of VB6's write-back, including its line endings and any ANSI or UTF-8 source bytes.
        var codec = System.Text.Encoding.Latin1;
        var pathLine = new Regex(@"^[\t ]*Path32[\t ]*=[^\r\n]*(?:\r\n|\r|\n|$)",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        var previous = pathLine.Match(codec.GetString(original));
        var text = codec.GetString(updated);
        if (pathLine.IsMatch(text))
            text = pathLine.Replace(text, _ => previous.Success ? previous.Value : "", 1);
        else if (previous.Success)
            text += (text.EndsWith('\n') || text.EndsWith('\r') ? "" : "\r\n") + previous.Value;
        AtomicFileWriter.WriteAllBytes(projectPath, codec.GetBytes(text));
    }

    /// <summary>
    /// What starts the compiler for one build: <see cref="Vb6ExePath"/>, found on this machine, with the project's file
    /// and the folders as its arguments. Nothing in the project picks the program (#5621).
    /// </summary>
    internal ProcessStartInfo StartInfo(string projectPath, string? outputDirectory, string logPath) =>
        new(Vb6ExePath ?? throw new InvalidOperationException("VB6.EXE wasn't found, so nothing can be built with it."))
        {
            Arguments = $"/make \"{projectPath}\" /out \"{logPath}\"" +
                (outputDirectory is null ? "" : $" /outdir \"{outputDirectory}\""),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

    /// <summary>
    /// Runs the compiler once, or returns null if it had to be killed for exceeding
    /// <see cref="BuildTimeout"/>.
    ///
    /// <para>
    /// Separated from the diagnostics handling around it so that handling can be exercised at all. VB6 is
    /// Windows-only and installed on developer machines rather than on CI, so a test that has to start the
    /// real compiler is a test that never runs — which is how this method's caller came to erase every
    /// form's diagnostics on every build with nothing to catch it. Overriding this is the seam that lets a
    /// test say "the compiler exited 0" without one being present.
    /// </para>
    /// </summary>
    internal virtual async Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
    {
        // VB6.exe is a GUI app: under /make it writes compile errors to the file named by /out, not
        // reliably to stdout/stderr. Capture the /out log (the authoritative error source) as well as
        // the console streams, then parse all of them together.
        var logPath = Path.Combine(Path.GetTempPath(), $"hexide-vb6make-{Guid.NewGuid():N}.log");

        using var process = Process.Start(StartInfo(projectPath, outputDirectory, logPath))!;

        // Drain both pipes immediately (a chatty child could otherwise fill a pipe buffer and deadlock),
        // and bound the wait by BuildTimeout. On timeout, kill the tree — which also unblocks the reads.
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(BuildTimeout);

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
            catch { /* already exited */ }
            TryDeleteLog(logPath);
            return null;
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        var logText = ReadAndDeleteLog(logPath);

        return new Vb6CompilerRun(
            process.ExitCode,
            string.Join("\n", new[] { logText, stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }

    private static string ReadAndDeleteLog(string logPath)
    {
        try
        {
            if (!File.Exists(logPath)) return "";
            // Decoded rather than File.ReadAllText, which assumes UTF-8. The log is ANSI (measured), so
            // a non-ASCII character anywhere in the absolute path becomes U+FFFD before the regex sees it
            // -- and the path is how a diagnostic finds its document, so every error in that project would
            // be dropped in silence. Vb6TextFile.Decode covers Latin-1 with no new dependency; a true ANSI
            // codepage would need System.Text.Encoding.CodePages, a package, and a licence row for it.
            var bytes = File.ReadAllBytes(logPath);
            var text = Vb6TextFile.Decode(bytes, Vb6TextFile.DetectEncoding(bytes, Vb6TextEncoding.Ansi));
            File.Delete(logPath);
            return text;
        }
        catch { return ""; }
    }

    private static void TryDeleteLog(string logPath)
    {
        try { if (File.Exists(logPath)) File.Delete(logPath); }
        catch { /* best-effort */ }
    }

    /// <summary>
    /// The log parser, for tests. Materialised, because every caller wants to index it and a lazy sequence
    /// over a regex reads as a list that is sometimes empty for a different reason than it looks.
    /// </summary>
    internal static System.Collections.Generic.IReadOnlyList<(string uri, Diagnostic diagnostic)> ParseForTests(
        string output, ProjectDefinition project) => [.. ParseVb6Errors(output, project, new Dictionary<string, string>())];

    private static System.Collections.Generic.IEnumerable<(string uri, Diagnostic diagnostic)> ParseVb6Errors(
        string output, ProjectDefinition project, IReadOnlyDictionary<string, string> copiedMembers)
    {
        foreach (Match m in ErrorRegex.Matches(output))
        {
            var filePath = m.Groups["path"].Value.Trim();
            var printed = int.Parse(m.Groups["line"].Value);
            var message = m.Groups["message"].Value.Trim();

            // By PATH, across every kind. It used to match forms only, by file stem -- so a .bas, a .cls,
            // a .ctl and a .pag were all dropped, and a form whose file was not named after it was dropped
            // too. The compiler prints an absolute path; that identifies a document exactly.
            // An error in a member's copy (#749) is that member's: the compiler prints the copy's path, as the project file it
            // built spells it, apart from case (measured, oracle PR #6650).
            var document = DocumentLookup.FindByPath([project], copiedMembers.GetValueOrDefault(filePath, filePath));
            if (document is null) continue;

            var line = EditorLineOf(document, printed);
            var range = new HexIDE.Lsp.Messages.Range(new Position(line, 0), new Position(line, 999));

            // vb6.exe writes no severity: the log says "Compile Error in File" and nothing else, and a
            // compile error is never a warning. Read from the format rather than parsed out of it.
            yield return (
                DocumentWireName.For(document),
                new Diagnostic(range, message, DiagnosticSeverity.Error, "VB6 Compiler"));
        }
    }

    /// <summary>
    /// Turns the line number <c>vb6.exe</c> printed into a 0-based line in the editor's buffer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>VB6's <c>N</c> is a 0-based index into the CODE VIEW</b>, which is the file minus its header and
    /// minus <b>every</b> logical <c>Attribute</c> line and its continuations, module-level and procedure-level
    /// alike. Measured in the oracle, including #968. Both of the obvious readings are wrong: it is not a file line, and it
    /// is not 1-based.
    /// </para>
    /// <para>
    /// <b>Counted rather than offset.</b> The hidden total is not a constant per file kind -- a class
    /// module with two procedure attributes above the error hides fifteen lines where one without them
    /// hides thirteen. So this walks the buffer skipping exactly what VB6 skipped, which needs no table
    /// and cannot drift from one.
    /// </para>
    /// <para>
    /// <b>The buffer is the whole file (#273 task 3.2), so the header's lines come first.</b> A form's or a
    /// designer module's designer block, and a module's own header, are all lines VB6 did not count, so the
    /// walk is over the code and the header's line count is added after. Inside the code a form's
    /// <c>Attribute</c> run and every procedure-level one are skipped, as VB6 skipped them.
    /// </para>
    /// </remarks>
    internal static int EditorLineOf(DocumentIdentity document, int printedLine)
    {
        var code = document.Module?.Code ?? document.Form?.Code;
        var header = document.Module is { } module ? FormCodeText.Prefix(module)
            : document.Form is { } form ? FormCodeText.Prefix(form) : "";
        var headerLines = header.Count(c => c == '\n');
        if (string.IsNullOrEmpty(code)) return headerLines + Math.Max(printedLine, 0);

        var lines = code.Replace("\r\n", "\n").Split('\n');
        var counted = -1;
        var continued = false;
        var hidden = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (!continued) hidden = IsHiddenFromVb6LineCount(lines[i]);
            continued = ReadOnlyRegions.EndsWithContinuation(lines[i].AsSpan());
            if (hidden) continue;
            if (++counted == printedLine) return headerLines + i;
        }

        // Past the end of what we hold. Clamped rather than dropped: the developer is better served by a
        // marker on the last line with the compiler's message than by silence about a build that failed.
        return headerLines + Math.Max(lines.Length - 1, 0);
    }

    /// <summary>A logical line the compiler did not count when numbering the code view.</summary>
    private static bool IsHiddenFromVb6LineCount(string line) =>
        line.TrimStart().StartsWith("Attribute ", StringComparison.OrdinalIgnoreCase);
}

/// <summary>What one run of <c>VB6.EXE /make</c> reported.</summary>
/// <param name="ExitCode">Zero when the compiler produced a program.</param>
/// <param name="Output">Its <c>/out</c> log and console output, joined, which <see cref="Vb6Toolchain"/> reads its errors from.</param>
internal sealed record Vb6CompilerRun(int ExitCode, string Output);
