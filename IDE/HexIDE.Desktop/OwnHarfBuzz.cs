using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Serilog;

namespace HexIDE.Startup;

/// <summary>Keeps the HarfBuzz that Avalonia brings apart from the system's, on Linux (#9225).</summary>
/// <remarks>
/// <para>
/// The first program to start after a font was added reads all fonts anew. FreeType 2.14 loads the system's HarfBuzz for that, for everything in the process. The copy that Avalonia
/// brings looks up its own functions by name, each at its first use, and so it found some of the system's. Two versions of HarfBuzz then shared an object, and the process ended with
/// "free(): invalid pointer" before it had shown a window. Loaded before any font is asked for, and with every function looked up at once, the copy finds its own.
/// </para>
/// <para>
/// The vendor's mend is mono/SkiaSharp#5352. HarfBuzzSharp 8.3.1.3, which Avalonia 12 brings, and 8.3.1.5 don't have it, and 15.0.0.100 does. This goes once Avalonia brings one that does.
/// </para>
/// </remarks>
internal static partial class OwnHarfBuzz
{
    private const string FileName = "libHarfBuzzSharp.so";
    private const int LookUpEverythingNow = 2; // RTLD_NOW, the same on every processor

    /// <summary>To be called before anything asks for a font. Without the file, or if it doesn't load, the start goes on as it did before.</summary>
    internal static void LoadFirst(ILogger? log)
    {
        if (OperatingSystem.IsLinux()) LoadFirst(log, AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string, AppContext.BaseDirectory);
    }

    internal static void LoadFirst(ILogger? log, string? searched, string beside)
    {
        if (Find(searched, beside, File.Exists) is not { } path)
            log?.Warning("The app's own {File:l} wasn't found, so a start right after a font was added can fail", FileName);
        else if (Load(path, out var error) == 0)
            log?.Warning("The app's own {File:l} didn't load first, so a start right after a font was added can fail: {Error:l}", FileName, error);
    }

    /// <summary>The file that .NET loads when HarfBuzz is first called: the first in the folders that it searches, and then the one beside the app.</summary>
    internal static string? Find(string? searched, string beside, Func<string, bool> exists) =>
        (searched ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries).Append(beside).Select(folder => Path.Join(folder, FileName)).FirstOrDefault(exists);

    internal static nint Load(string path, out string? error)
    {
        try
        {
            var handle = Open(path, LookUpEverythingNow);
            error = handle == 0 ? Marshal.PtrToStringUTF8(LastError()) : null;
            return handle;
        }
        // An older system has these two in another library. Its FreeType doesn't load HarfBuzz either.
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            error = e.Message;
            return 0;
        }
    }

    [LibraryImport("libc", EntryPoint = "dlopen", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Open(string path, int mode);

    [LibraryImport("libc", EntryPoint = "dlerror")]
    private static partial nint LastError();
}
