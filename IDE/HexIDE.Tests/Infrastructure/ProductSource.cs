using System.Text.RegularExpressions;

namespace HexIDE.Tests.Infrastructure;

/// <summary>Reads the product's own source, for a test that holds a line the compiler can't.</summary>
internal static class ProductSource
{
    private static readonly string[] Projects = ["HexIDE", "HexIDE.Core", "HexIDE.Lsp", "HexIDE.Dap", "HexIDE.Desktop", "HexIDE.Browser"];
    private static readonly Regex Comments = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline);

    /// <summary>The product files whose code, comments aside, matches <paramref name="names"/>, apart from those named.</summary>
    public static List<string> FilesMatching(Regex names, params string[] allowed) =>
        Matching(RepoRoot(), Projects.Select(project => Path.Join("IDE", project)), names, allowed);

    /// <summary>As <see cref="FilesMatching"/>, over every project of the IDE and the language server but the tests'.</summary>
    public static List<string> FilesInAnyProjectMatching(Regex names, params string[] allowed)
    {
        var root = RepoRoot();
        return Matching(root, new[] { "IDE", "LspServer" }.SelectMany(half => Directory.EnumerateDirectories(Path.Join(root, half)))
            .Select(project => Path.GetRelativePath(root, project)).Where(project => !project.EndsWith("Tests", StringComparison.Ordinal)),
            names, allowed);
    }

    private static List<string> Matching(string root, IEnumerable<string> projects, Regex names, string[] allowed)
    {
        var obj = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
        var bin = $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";

        return projects
            .SelectMany(project => Directory.EnumerateFiles(Path.Join(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains(obj, StringComparison.Ordinal) && !file.Contains(bin, StringComparison.Ordinal))
            .Where(file => !allowed.Contains(Path.GetFileName(file)))
            .Where(file => names.IsMatch(Comments.Replace(File.ReadAllText(file), "")))
            .Select(file => Path.GetRelativePath(root, file))
            .ToList();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, "IDE"))
                                && Directory.Exists(Path.Combine(dir.FullName, "LspServer"))))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Could not locate the repository root from the test output.");
    }
}
