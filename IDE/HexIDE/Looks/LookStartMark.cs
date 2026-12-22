namespace HexIDE.Looks;

/// <summary>
/// Remembers a start with a look that ended before anything was drawn (#7491), so a look that crashes the IDE does it once. Such
/// a crash can be on the render thread, where nothing can catch it.
/// </summary>
/// <remarks>
/// Each start holds a file of its own open, naming the look, and deletes it once the main window has been drawn or the IDE has
/// closed as asked. A file nobody holds was left by an IDE that ended in between. Several IDEs can share a profile, so one that's
/// still starting isn't taken for one that crashed.
/// </remarks>
internal sealed class LookStartMark(Func<string> directory)
{
    private const string Extension = ".look";

    private FileStream? mine;

    /// <summary>Whether an earlier start with <paramref name="look"/> ended before anything was drawn.</summary>
    internal bool Failed(string look) => Left().Any(mark => mark.Look == look);

    /// <summary>Marks this start as one with <paramref name="look"/>.</summary>
    /// <exception cref="IOException">The mark can't be kept, so a crash couldn't be remembered.</exception>
    /// <exception cref="UnauthorizedAccessException">As above.</exception>
    internal void Begin(string look)
    {
        Directory.CreateDirectory(directory());
        // Named for nothing: the look's id is what the file holds, never part of a path.
        var file = new FileStream(Path.Combine(directory(), Guid.NewGuid().ToString("N") + Extension),
            FileMode.CreateNew, FileAccess.Write, FileShare.None);
        mine = file;
        try
        {
            file.Write(System.Text.Encoding.UTF8.GetBytes(look));
            file.Flush(flushToDisk: true);
        }
        catch
        {
            // The look won't be applied, so a half-written mark would blame it for a start it had no part in.
            End();
            throw;
        }
    }

    /// <summary>The main window has been drawn, or the IDE is closing as asked.</summary>
    internal void End()
    {
        if (mine is not { } file)
            return;
        mine = null;
        file.Dispose();
        Delete(file.Name);
    }

    /// <summary>Forgets every failed start: the person has chosen a look again.</summary>
    internal void Forget()
    {
        foreach (var (path, _) in Left())
            Delete(path);
    }

    private List<(string Path, string Look)> Left()
    {
        var left = new List<(string, string)>();
        if (!Directory.Exists(directory()))
            return left;
        foreach (var path in Directory.EnumerateFiles(directory(), "*" + Extension))
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                using var reader = new StreamReader(file);
                left.Add((path, reader.ReadToEnd()));
            }
            // Held by an IDE that's starting now.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return left;
    }

    private static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind, it says this start failed, and the next one keeps the core look until a look is chosen again.
            Serilog.Log.Warning(ex, "Looks: a start mark couldn't be deleted");
        }
    }
}
