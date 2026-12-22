using System.IO;
using System.Linq;

namespace HexIDE.IDE.Profiles;

internal static class ProfilePaths
{
    public static string[] Components(string reference) => reference.Replace('\\', '/').Split('/');

    public static bool IsSafeReference(string reference) => Components(reference).All(component =>
        component.Length > 0 && !component.EndsWith('.') && !component.EndsWith(' ')
        && !component.Any(c => c < ' ' || "<>:\"|?*".Contains(c)) && !IsDeviceName(component));

    internal static bool IsDeviceName(string component) => HexIDE.IO.ConfinedPath.IsDeviceName(component);

    // A preflight only: the future loader must protect the actual reads from concurrent replacement. Each part's own
    // attributes are read through OwnAttributes, since off Windows File.GetAttributes stats a link's target as well (#7189).
    public static bool HasLink(string directory, string reference)
    {
        var current = Path.GetFullPath(directory);
        foreach (var component in new[] { "" }.Concat(Components(reference)))
        {
            if (component.Length > 0)
                current = Path.Combine(current, component);
            try
            {
                if ((HexIDE.IO.LocalPath.OwnAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
        return false;
    }
}
