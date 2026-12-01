using System.IO;
using System.Reflection;

namespace HexIDE.Runtime.Integration.Tests;

// #5896: --check must refuse before File.Exists, just as project load does.
public sealed class RootedProjectCheckTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-rooted-check-").FullName;
    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void Check_refuses_network_forms_and_modules_and_counts_them_separately()
    {
        var path = Path.Join(directory, "P.vbp");
        File.WriteAllText(path, "Type=Exe\r\nForm=\\\\host\\share\\Form1.frm\r\nModule=Util; \\\\host\\share\\Util.bas\r\n");
        var method = typeof(HexIDE.Standalone.Program).GetMethod("RunCheck", BindingFlags.NonPublic | BindingFlags.Static)!;
        using var output = new StringWriter();
        var previous = Console.Out;
        try
        {
            Console.SetOut(output);
            method.Invoke(null, [path]).Should().Be(1);
            output.ToString().Should().Contain("[REFUSED] Form1.frm").And.Contain("[REFUSED] Util.bas")
                .And.Contain("Forms:   0 OK, 0 failed, 0 missing, 1 refused")
                .And.Contain("Modules: 0 OK, 0 missing, 1 refused").And.NotContain("[MISS]");
            var asked = new List<string>();
            Func<string, bool> exists = member => { asked.Add(member); return File.Exists(member); };
            Func<string, DriveType> driveType = _ => DriveType.Fixed;
            var check = typeof(HexIDE.Standalone.Program).GetMethod("CheckMembers", BindingFlags.NonPublic | BindingFlags.Static)!;
            check.Invoke(null, [path, exists, driveType]).Should().Be(1);
            asked.Should().Equal([path], "refused members never reach File.Exists");
        }
        finally { Console.SetOut(previous); }
    }

    [Fact]
    public void Check_refuses_a_different_mapped_network_drive_without_a_member_lookup()
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows drive roots");
        var ownRoot = Path.GetPathRoot(directory)!;
        var otherRoot = ownRoot.Equals(@"Z:\", StringComparison.OrdinalIgnoreCase) ? @"Y:\" : @"Z:\";
        var path = Path.Join(directory, "P.vbp");
        File.WriteAllText(path, $"Type=Exe\r\nForm={otherRoot}Shared\\Form1.frm\r\nModule=Util; {otherRoot}Shared\\Util.bas\r\n");
        var asked = new List<string>();
        var roots = new List<string>();
        Func<string, bool> exists = member => { asked.Add(member); return File.Exists(member); };
        Func<string, DriveType> driveType = root => { roots.Add(root); return DriveType.Network; };
        var check = typeof(HexIDE.Standalone.Program).GetMethod("CheckMembers", BindingFlags.NonPublic | BindingFlags.Static)!;
        using var output = new StringWriter();
        var previous = Console.Out;
        try
        {
            Console.SetOut(output);
            check.Invoke(null, [path, exists, driveType]).Should().Be(1);
            output.ToString().Should().Contain("[REFUSED] Form1.frm").And.Contain("[REFUSED] Util.bas").And.NotContain("[MISS]");
            asked.Should().Equal(path);
            roots.Should().Equal(otherRoot, otherRoot);
        }
        finally { Console.SetOut(previous); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_loads_a_root_relative_form_and_a_backslashed_module_path(bool relativeProject)
    {
        var path = Path.Join(directory, "P.vbp");
        if (relativeProject)
            path = Path.GetRelativePath(Environment.CurrentDirectory, path);
        var form = Path.Join(directory, "Form1.frm");
        Directory.CreateDirectory(Path.Join(directory, "src"));
        File.WriteAllText(form, "VERSION 5.00\r\nBegin VB.Form Form1\r\nEnd\r\n");
        File.WriteAllText(Path.Join(directory, "src", "Util.bas"), "Attribute VB_Name = \"Util\"\r\n");
        var written = "\\" + form[Path.GetPathRoot(form)!.Length..].Replace('/', '\\');
        File.WriteAllText(path, $"Type=Exe\r\nForm={written}\r\nModule=Util; src\\Util.bas\r\n");
        var check = typeof(HexIDE.Standalone.Program).GetMethod("RunCheck", BindingFlags.NonPublic | BindingFlags.Static)!;
        using var output = new StringWriter();
        var previous = Console.Out;
        try
        {
            Console.SetOut(output);
            check.Invoke(null, [path]).Should().Be(0);
            output.ToString().Should().Contain("[OK]   Form1.frm").And.Contain("[OK]   Util.bas").And.NotContain("[MISS]");
        }
        finally { Console.SetOut(previous); }
    }
}
