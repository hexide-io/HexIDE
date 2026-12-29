namespace HexIDE.Projects;

/// <summary>Whether a program is still open, so that Windows won't replace its file (#8772).</summary>
internal static class ProgramInUse
{
    /// <summary>
    /// True for a program that's running, and for any file another program holds. Windows says "Access to the path is denied" when
    /// one is replaced, as it does for a read-only file, so this asks in the way that tells them apart: only an open file can't be
    /// shared. Elsewhere a running program's file can be replaced.
    /// </summary>
    internal static bool IsOpen(string program)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        if (!OperatingSystem.IsWindows() || !File.Exists(program))
            return false;
        try
        {
            using var file = new FileStream(program, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException e) when (e.HResult == sharingViolation)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // the write itself says what's wrong
        }
    }
}
