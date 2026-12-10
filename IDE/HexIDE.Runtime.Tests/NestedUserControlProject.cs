using System.IO;
using System.Linq;
using System.Text;

namespace HexIDE.Runtime.Tests;

// The placements from docs/vb6-fidelity-oracle/a-usercontrol-inside-another-and-its-events.md (#6584).
internal static class NestedUserControlProject
{
    internal static string WritePair(string directory, bool innerFirst, string innerCode = "", string outerCode = "",
        string formCode = "")
    {
        Write(directory, "Inner.ctl", Control("Inner", code: innerCode));
        Write(directory, "Outer.ctl", Control("Outer", Placed("Inner", "Inner1", shade: 4)
            + Placed("Inner", "ina", shade: 7, array: true), outerCode));
        return WriteProject(directory, "Outer", innerFirst ? ["Inner", "Outer"] : ["Outer", "Inner"], formCode);
    }

    internal static string WriteChain(string directory)
    {
        var types = Enumerable.Range(0, 30).Select(i => $"Level{i}").ToArray();
        for (var i = 0; i < types.Length; i++)
        {
            var children = i + 1 < types.Length ? Placed(types[i + 1], $"Child{i + 1}") : "";
            Write(directory, types[i] + ".ctl", Control(types[i], children));
        }
        return WriteProject(directory, types[0], types);
    }

    internal static string WriteFanOut(string directory, bool inForm)
    {
        string[] types = ["Outer", "Branch", "Twig", "Tip", "Leaf"];
        for (var i = 1; i < types.Length; i++)
        {
            var children = i + 1 < types.Length ? TenPlacements(types[i + 1]) : "";
            Write(directory, types[i] + ".ctl", Control(types[i], children));
        }
        // A Branch costs 1111 instances. Nine take 9999, the tenth is carried, and a Leaf still fits.
        var placements = TenPlacements("Branch") + Placed("Leaf", "LastFits", tabIndex: 10)
            + Placed("Leaf", "FirstOver", tabIndex: 11);
        if (inForm)
            return WriteProject(directory, types[0], types[1..], formPlacements: placements);
        Write(directory, "Outer.ctl", Control("Outer", placements));
        return WriteProject(directory, "Outer", types);
    }

    internal static string WriteLabelFanOut(string directory, bool inForm, int labels)
    {
        Write(directory, "Leaf.ctl", Control("Leaf", Labels(labels)));
        Write(directory, "Branch.ctl", Control("Branch", TenPlacements("Leaf")));
        var placements = TenPlacements("Branch");
        if (inForm)
            return WriteProject(directory, "Branch", ["Branch", "Leaf"], formPlacements: placements);
        Write(directory, "Outer.ctl", Control("Outer", placements));
        return WriteProject(directory, "Outer", ["Outer", "Branch", "Leaf"]);
    }

    private static string TenPlacements(string type) =>
        string.Concat(Enumerable.Range(0, 10).Select(i => Placed(type, $"{type}{i}", tabIndex: i)));

    internal static string WriteProject(string directory, string outer, string[] controls, string formCode = "",
        string? formPlacements = null)
    {
        Write(directory, "Form1.frm", Form(outer, formCode, formPlacements));
        const string project = "Probe.vbp";
        Write(directory, project, "Type=Exe\nForm=Form1.frm\n"
            + string.Concat(controls.Select(name => $"UserControl={name}.ctl\n"))
            + "Startup=\"Form1\"\nName=\"p6584\"\n");
        return Path.Combine(directory, project);
    }

    internal static string Form(string outer, string code = "", string? placements = null) =>
        "VERSION 5.00\nBegin VB.Form Form1 \n"
        + "   ClientHeight    =   1500\n   ClientWidth     =   3000\n"
        + "   ScaleHeight     =   1500\n   ScaleWidth      =   3000\n"
        + (placements ?? Placed(outer, "uc1")) + "End\nAttribute VB_Name = \"Form1\"\n" + code;

    internal static string Control(string name, string children = "", string code = "") =>
        $"VERSION 5.00\nBegin VB.UserControl {name} \n"
        + "   ClientHeight    =   1500\n   ClientLeft      =   0\n   ClientTop       =   0\n"
        + "   ClientWidth     =   3000\n   ScaleHeight     =   1500\n   ScaleWidth      =   3000\n"
        + children + $"End\nAttribute VB_Name = \"{name}\"\n" + code;

    internal static string Placed(string type, string name, int? shade = null, bool array = false, int? tabIndex = null) =>
        $"   Begin p6584.{type} {name} \n      Height          =   600\n"
        + (array ? "      Index           =   0\n" : "")
        + $"      Left            =   {(array ? 1440 : 120)}\n      TabIndex        =   {tabIndex ?? (array ? 1 : 0)}\n"
        + "      Top             =   120\n      Width           =   1200\n"
        + "      _ExtentX        =   2117\n      _ExtentY        =   1058\n"
        + (shade is { } value ? $"      Shade           =   {value}\n" : "") + "   End\n";

    internal static string Labels(int count) => string.Concat(Enumerable.Range(0, count).Select(i =>
        $"   Begin VB.Label Label{i} \n      Caption         =   \"Label{i}\"\n      Height          =   240\n"
        + $"      Left            =   120\n      TabIndex        =   {i}\n      Top             =   120\n"
        + "      Width           =   600\n   End\n"));

    internal static void Write(string directory, string name, string text) =>
        File.WriteAllText(Path.Combine(directory, name), text.ReplaceLineEndings("\r\n"), Encoding.ASCII);
}
