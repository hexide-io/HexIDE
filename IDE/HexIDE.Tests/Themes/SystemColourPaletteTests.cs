using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Classic.CommonControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Tests.Infrastructure;
using HexIDE.Themes;

namespace HexIDE.Tests.Themes;

/// <summary>
/// VB6's system colours are the program's own (#806): the Basic provider defines all 25 under keys of its own, which a
/// running program, a made one and the design canvas read, and no theme pack can name. Each is the value Windows 10's
/// GetSysColor gives.
/// </summary>
public class SystemColourPaletteTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    // Read back with Point in vb6.exe on Windows 10 (oracle PR #5501, all-25-system-colours-on-windows-10.md).
    private static readonly IReadOnlyDictionary<VbSystemColor, string> Windows10 = new Dictionary<VbSystemColor, string>
    {
        [VbSystemColor.Scrollbar] = "#C8C8C8", [VbSystemColor.Desktop] = "#000000",
        [VbSystemColor.Activecaption] = "#99B4D1", [VbSystemColor.Inactivecaption] = "#BFCDDB",
        [VbSystemColor.Menu] = "#F0F0F0", [VbSystemColor.Window] = "#FFFFFF",
        [VbSystemColor.Windowframe] = "#646464", [VbSystemColor.Menutext] = "#000000",
        [VbSystemColor.Windowtext] = "#000000", [VbSystemColor.Captiontext] = "#000000",
        [VbSystemColor.Activeborder] = "#B4B4B4", [VbSystemColor.Inactiveborder] = "#F4F7FC",
        [VbSystemColor.Appworkspace] = "#ABABAB", [VbSystemColor.Highlight] = "#0078D7",
        [VbSystemColor.Highlighttext] = "#FFFFFF", [VbSystemColor.Btnface] = "#F0F0F0",
        [VbSystemColor.Btnshadow] = "#A0A0A0", [VbSystemColor.Graytext] = "#6D6D6D",
        [VbSystemColor.Btntext] = "#000000", [VbSystemColor.Inactivecaptiontext] = "#000000",
        [VbSystemColor.Btnhighlight] = "#FFFFFF", [VbSystemColor._3DDKSHADOW] = "#696969",
        [VbSystemColor._3DLIGHT] = "#E3E3E3", [VbSystemColor.Infotext] = "#000000",
        [VbSystemColor.Infobk] = "#FFFFE1",
    };

    [Fact]
    public void The_provider_defines_each_system_colour_at_its_Windows_10_value()
    {
        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var colour in Enum.GetValues<VbSystemColor>())
            expected.Add("VBSystemColor." + colour, Windows10[colour]);
        // The themed menu bar is a separate brush measured on Windows 10 (oracle PR #7283).
        expected.Add("VBSystemColor.MenuBarThemed", "#FFFFFF");

        Palette().Should().Equal(expected);
    }

    // A mistyped key resolves to nothing and draws nothing, which no build catches.
    [Fact]
    public void Every_system_colour_key_named_in_the_source_is_one_the_provider_defines()
    {
        var defined = Palette().Keys.ToHashSet(StringComparer.Ordinal);
        var named = new Regex(@"VBSystemColor\.[A-Za-z_0-9]+");
        var unknown = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Join(RepoTree.Root(), "IDE"), "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || !(file.EndsWith(".axaml", StringComparison.Ordinal) || file.EndsWith(".cs", StringComparison.Ordinal)))
                continue;
            foreach (Match match in named.Matches(File.ReadAllText(file)))
                if (!defined.Contains(match.Value))
                    unknown.Add($"{Path.GetRelativePath(RepoTree.Root(), file)}: {match.Value}");
        }

        unknown.Should().BeEmpty();
    }

    [Fact]
    public void Nothing_in_the_runtime_reads_a_key_a_theme_pack_can_set()
    {
        var systemColours = typeof(SystemColors).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .ToLookup(property => property.GetValue(null), property => $"{nameof(SystemColors)}.{property.Name}");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, _) in ColorKeyMapping.Table.Values)
        {
            if (key is string name)
            {
                names.Add(name);
                continue;
            }

            var properties = systemColours[key];
            properties.Should().NotBeEmpty("the source scan needs a SystemColors property name for {0}", key);
            names.UnionWith(properties);
        }

        var named = new Regex(@"\b(?:" + string.Join("|", names.Select(Regex.Escape)) + @")\b");
        var root = RepoTree.Root();
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Join(root, "IDE", "HexIDE.Runtime"), "*.*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || !(file.EndsWith(".axaml", StringComparison.Ordinal) || file.EndsWith(".cs", StringComparison.Ordinal)))
                continue;

            var path = Path.GetRelativePath(root, file);
            var lineNumber = 0;
            foreach (var line in File.ReadLines(file))
            {
                lineNumber++;
                foreach (Match match in named.Matches(line))
                    hits.Add($"{path}:{lineNumber}: {match.Value}");
            }
        }

        hits.Count.Should().Be(0, "the runtime must use its own resource keys{0}{1}",
            Environment.NewLine, string.Join(Environment.NewLine, hits));
    }

    // Each key the runtime's system-colour dictionary defines, with its colour as written.
    private static SortedDictionary<string, string> Palette()
    {
        var dictionary = XDocument.Load(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime", "BuiltinControls", "SystemColors.axaml"));
        var palette = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var brush in dictionary.Descendants().Where(element => element.Name.LocalName == "SolidColorBrush"))
            palette.Add((string)brush.Attribute(Xaml + "Key")!, ((string)brush.Attribute("Color")!).ToUpperInvariant());
        return palette;
    }
}
