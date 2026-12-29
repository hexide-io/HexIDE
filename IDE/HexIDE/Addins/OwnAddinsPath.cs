using System;
using System.IO;
using HexIDE.IDE;
using HexIDE.IO;
using Serilog;

namespace HexIDE.Addins;

/// <summary>
/// The folder for the add-ins a person installs, beside their settings (#8605). HexIDE's own lie with the program, and an update
/// replaces that: on a Mac the whole application, with everything in it.
/// </summary>
/// <remarks>
/// It follows <c>--user-data-dir</c>, as all of a profile does. Being writable without an administrator, it gets every check the
/// program's folder gets: signature, withdrawn list, links and the question.
/// </remarks>
internal static class OwnAddinsPath
{
    public static string Directory => UserDataPath.For("addins");

    /// <summary>Whether the folder stays on this computer. One that is a link to another computer, or that can't be followed, isn't read:
    /// listing it would contact that computer, at every start (#7882).</summary>
    internal static bool IsHere(string directory)
    {
        try
        {
            if (AddinPackagePath.LeadsElsewhere(directory) is not { } elsewhere)
                return true;
            Log.Warning("The folder for installed add-ins, {Directory}, is a link that leads to another computer, or that can't be followed, "
                + "so it isn't read: {Target}", directory, elsewhere);
        }
        // This is asked as HexIDE starts, which must go on without the person's add-ins.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error(ex, "Whether the folder for installed add-ins, {Directory}, is a link can't be told, so it isn't read", directory);
        }
        return false;
    }

    /// <summary><see cref="Directory"/>, made if it isn't there yet, so that somebody who is told of it finds it. A link that's there is left
    /// as it is and isn't followed (measured on Windows 2026-12-27).</summary>
    public static string Made() => Made(Directory);

    internal static string Made(string directory)
    {
        try
        {
            FilePermissions.CreateOwnFolder(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "The folder for installed add-ins, {Directory}, couldn't be made", directory);
        }
        return directory;
    }
}
