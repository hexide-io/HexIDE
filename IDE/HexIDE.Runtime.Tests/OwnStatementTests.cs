using System;
using System.IO;
using System.Linq;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A procedure of the program's own with the name of one of VB6's statements (#8845): it's called, and VB6's own statement doesn't run. Measured on VB6 SP6,
/// native and p-code alike: docs/vb6-fidelity-oracle/a-procedure-of-your-own-named-like-a-statement.md.
/// </summary>
public class OwnStatementTests : BaseVBTestFixture
{
    private static readonly string[] Names = ["AppActivate", "Beep", "ChDir", "ChDrive", "DeleteSetting", "FileCopy", "Kill", "Load", "MkDir", "Randomize", "Reset",
        "RmDir", "SavePicture", "SaveSetting", "SendKeys", "SetAttr", "Unload"];

    private static string Own(string name, string visibility = "Public") =>
        $"{visibility} Sub {name}(Optional a, Optional b, Optional c, Optional d, Optional e)\nDebug.Print \"{name} \" & IsMissing(a) & IsMissing(b) & IsMissing(c) & IsMissing(d) & IsMissing(e)\nEnd Sub\n";

    public static TheoryData<string> Statements => [.. Names];

    // The statement with as many arguments as it takes itself is the case in which VB6's own ran.
    [Theory]
    [MemberData(nameof(Statements))]
    public async Task It_is_called_with_any_number_of_arguments(string name)
    {
        var lines = new (string Written, string Missing)[]
        {
            ("", "TrueTrueTrueTrueTrue"), (" \"zz.zz\"", "FalseTrueTrueTrueTrue"), (" \"zz.zz\", 5", "FalseFalseTrueTrueTrue"), (" \"zz.zz\", 5, 6", "FalseFalseFalseTrueTrue"),
            (" 1, 2, 3, 4", "FalseFalseFalseFalseTrue"), (" 1, 2, 3, 4, 5", "FalseFalseFalseFalseFalse"), (" b:=2, a:=1", "FalseFalseTrueTrueTrue"), (" 1, , 3", "FalseTrueFalseTrueTrue"),
        };

        await Run("Go\nSub Go()\n" + string.Concat(lines.Select(line => $"{name}{line.Written}\nIf True Then {name}{line.Written}\n")) + "End Sub\n" + Own(name));

        AssertDebugLog([.. lines.SelectMany(line => Enumerable.Repeat(new Vb6Value(name + " " + line.Missing), 2))]);
    }

    [Theory]
    [MemberData(nameof(Statements))]
    public async Task From_a_class_and_from_another_module(string name)
    {
        await RunModulesAndClasses($"Dim c As New C1\nc.Go\nOther", [("Module2", Own(name)), ("Module3", $"Public Sub Other()\n{name} 1\n{name} 1, 2\nEnd Sub\n")],
            [("C1", $"Private Sub {name}(Optional a)\nDebug.Print \"the class's\"\nEnd Sub\nPublic Sub Go()\n{name}\n{name} 1\nEnd Sub\n")]);

        AssertDebugLog(["the class's", "the class's", $"{name} FalseTrueTrueTrueTrue", $"{name} FalseFalseTrueTrueTrue"]);
    }
    // What VB6's own statement would do to the disk. The file and the folders are still as they were.
    private async Task OnTheDisk(Func<string, Task> run, Action<string>? check = null)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-own-").FullName;
        var (current, file) = (Directory.GetCurrentDirectory(), Path.Join(folder, "a.txt"));
        try
        {
            await File.WriteAllTextAsync(file, "kept", TestContext.Current.CancellationToken);
            Directory.CreateDirectory(Path.Join(folder, "empty"));
            await run(folder);
            if (check is null)
            {
                Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(path => Path.GetFileName(path)).Order().Should().Equal("a.txt", "empty");
                (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Should().Be("kept");
                (File.GetAttributes(file) & FileAttributes.ReadOnly).Should().Be(0);
                Directory.GetCurrentDirectory().Should().Be(current);
            }
            else
                check(folder);
        }
        finally
        {
            Directory.SetCurrentDirectory(current);
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("Kill", "f")]
    [InlineData("FileCopy", "f, f & \"2\"")]
    [InlineData("SetAttr", "f, vbReadOnly")]
    [InlineData("MkDir", "d & \"\\new\"")]
    [InlineData("RmDir", "d & \"\\empty\"")]
    [InlineData("ChDir", "d")]
    [InlineData("ChDrive", "d")]
    public Task Nothing_on_the_disk_changes(string name, string arguments) => OnTheDisk(async folder =>
    {
        var paths = $"Dim d, f\nd = \"{folder}\"\nf = d & \"\\a.txt\"\n";
        await Run($"Go\nSub Go()\n{paths}{name} {arguments}\nEnd Sub\nPrivate Sub {name}(a, Optional b)\nDebug.Print \"own\"\nEnd Sub");
        await RunModules($"{paths}{name} {arguments}", ("Module2", $"Public Function {name}(a, Optional b)\nDebug.Print \"another module's\"\nEnd Function"));
        await RunClasses("Dim c As New C1\nc.Go", ("C1", $"Private Sub {name}(ByVal a, Optional ByVal b)\nDebug.Print \"the class's\"\nEnd Sub\nPublic Sub Go()\n{paths}{name} {arguments}\nEnd Sub"));

        AssertDebugLog(["own", "another module's", "the class's"]);
    });

    // VB6's own runs beside what isn't a procedure this module can call: another module's Private one, an event, a Type, a class with the name.
    [Theory]
    [InlineData("Private Sub Kill(s)\nDebug.Print \"private\"\nEnd Sub", "", "")]
    [InlineData("Private Declare Sub Kill Lib \"hxnodll\" (ByVal s As String)", "", "")]
    [InlineData("", "Private Type Kill\na As Long\nEnd Type", "")]
    [InlineData("", "", "Kill")]
    [InlineData("", "", "")]
    public Task Otherwise_its_VB6s_own(string module2, string module1, string className) => OnTheDisk(async folder =>
    {
        await RunModulesAndClasses($"{module1}\nKill \"{folder}\\a.txt\"", [("Module2", module2)], className == "" ? [] : [(className, "Public Zz As Long")]);

        AssertDebugLog([]);
    }, folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse());

    [Fact]
    public Task Beside_an_event_of_the_name() => OnTheDisk(
        folder => RunClasses("Dim c As New C1\nc.Go", ("C1", $"Event Kill(ByVal s As String)\nPublic Sub Go()\nKill \"{folder}\\a.txt\"\nEnd Sub")),
        folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse());

    // The DLL's is called, and there's no such DLL.
    [Theory]
    [InlineData("Private", "")]
    [InlineData("", "Public")]
    public Task A_Declare_of_the_name_is_the_programs_own(string here, string elsewhere) => OnTheDisk(async folder =>
    {
        const string declare = " Declare Sub Kill Lib \"hxnodll\" (ByVal s As String)\n";
        var run = () => RunModules($"{(here == "" ? "" : here + declare)}Kill \"{folder}\\a.txt\"", ("Module2", elsewhere == "" ? "" : elsewhere + declare));

        await run.Should().ThrowAsync<Exception>().Where(ex => ex is VBRunTimeException || ex is NotImplementedException);
    });

    [Fact]
    public Task Two_modules_with_one_are_ambiguous() => OnTheDisk(async folder =>
    {
        var run = () => RunModules($"Kill \"{folder}\\a.txt\"", ("Module2", "Public Sub Kill(s)\nEnd Sub"), ("Module3", "Public Sub Kill(s)\nEnd Sub"));

        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Ambiguous name detected: Kill*");
    });

    // A variable is given ByRef, unless it's in brackets.
    [Theory]
    [MemberData(nameof(Statements))]
    public async Task Its_arguments_are_those_of_a_call(string name)
    {
        if (name is "Beep" or "Reset")
            return;   // no arguments in VB6's probe
        await Run($"Go\nSub Go()\nDim v, s(1)\nv = 1: {name} v: Debug.Print CStr(v)\nv = 1: {name} (v): Debug.Print CStr(v)\ns(1) = 1: {name} s(1): Debug.Print CStr(s(1))\nEnd Sub\n"
            + $"Sub {name}(a)\na = \"wrote\"\nEnd Sub");

        AssertDebugLog(["wrote", "1", "wrote"]);
    }

    // Without a procedure of the name, a line that VB6's statement can't be isn't run, and nothing else is done in its place.
    [Theory]
    [MemberData(nameof(Statements))]
    public async Task Without_one_a_wrong_number_of_arguments_is_refused(string name)
    {
        var run = () => Run($"{name} 1, 2, 3, 4, 5\nDebug.Print \"went on\"");

        await run.Should().ThrowAsync<Exception>().Where(ex => ex is VBCompileErrorException || ex is NotImplementedException);
        AssertDebugLog([]);
        if (name is "Beep" or "Reset" or "Randomize")
            return;
        run = () => Run($"{name}\nDebug.Print \"went on\"");
        await run.Should().ThrowAsync<Exception>().Where(ex => ex is VBCompileErrorException || ex is NotImplementedException);
        AssertDebugLog([]);
    }

    // Each way that names VB6's own, by the library, its module and by Call (measured).
    private static readonly string[] Ways = ["{0} {1}", "Call {0}({1})", "VBA.{0} {1}", "VBA.FileSystem.{0} {1}", "Call VBA.{0}({1})", "Call VBA.FileSystem.{0}({1})", "FileSystem.{0} {1}", "Call FileSystem.{0}({1})"];

    // A procedure of the name that goes on to VB6's own: the usual way to write one.
    [Fact]
    public async Task A_wrapper_goes_on_to_VB6s_own()
    {
        foreach (var way in Ways.Skip(2))
            await OnTheDisk(async folder =>
            {
                await Run($"Kill \"{folder}\\a.txt\"\nPublic Sub Kill(ByVal f As String)\nDebug.Print \"own\"\nIf Len(Dir(f)) Then {string.Format(way, "Kill", "f")}\nEnd Sub");

                AssertDebugLog(["own"]);
                debug.Clear();
            }, folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse(way));
    }

    [Theory]
    [InlineData("Kill", "d & \"\\a.txt\"", "empty")]
    [InlineData("FileCopy", "d & \"\\a.txt\", d & \"\\b.txt\"", "a.txt,b.txt,empty")]
    [InlineData("MkDir", "d & \"\\new\"", "a.txt,empty,new")]
    [InlineData("RmDir", "d & \"\\empty\"", "a.txt")]
    public async Task VB6s_own_runs_by_each_way(string name, string arguments, string left)
    {
        foreach (var way in Ways)
            await OnTheDisk(folder => Run($"Dim d\nd = \"{folder}\"\n{string.Format(way, name, arguments)}"),
                folder => string.Join(",", Directory.EnumerateFileSystemEntries(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)).Should().Be(left, way));
    }

    [Fact]
    public async Task VB6s_own_ChDir_SetAttr_and_Reset_run_by_each_way()
    {
        foreach (var way in Ways)
        {
            var reset = string.Format(way, "Reset", "").Replace("()", "").TrimEnd();
            await OnTheDisk(async folder =>
            {
                await Run($"Dim d\nd = \"{folder}\"\n{string.Format(way, "SetAttr", "d & \"\\a.txt\", vbReadOnly")}\nDebug.Print GetAttr(d & \"\\a.txt\") And vbReadOnly\nSetAttr d & \"\\a.txt\", vbNormal\n"
                    + $"Open d & \"\\a.txt\" For Input As #1\n{reset}\nDebug.Print FreeFile\n{string.Format(way, "ChDir", "d & \"\\empty\"")}\nDebug.Print Right$(CurDir$, 5)");

                AssertDebugLog([new Vb6Value(1L), 1, "empty"]);
                debug.Clear();
            }, _ => { });
        }
    }

    // What it isn't: a function, one of the other library or module, and a call with another number of arguments. VB6 doesn't compile any of them.
    // The module's name in front, `FileSystem.Kill f`, where the program has something of that name (measured).
    private const string Disk = "Public Sub Kill(a)\nDebug.Print \"own Kill\"\nEnd Sub\nPublic Sub FileCopy(a, b)\nDebug.Print \"own FileCopy\"\nEnd Sub\n"
        + "Public Sub SetAttr(a, b)\nDebug.Print \"own SetAttr\"\nEnd Sub\nPublic Sub MkDir(a)\nDebug.Print \"own MkDir\"\nEnd Sub\nPublic Sub RmDir(a)\nDebug.Print \"own RmDir\"\nEnd Sub\n"
        + "Public Sub ChDir(a)\nDebug.Print \"own ChDir\"\nEnd Sub\nPublic Sub Beep()\nDebug.Print \"own Beep\"\nEnd Sub\nPublic Sub Randomize()\nDebug.Print \"own Randomize\"\nEnd Sub\n";

    private const string OwnFunction = "Function {0}() As Disk\nSet {0} = New Disk\nEnd Function\n", OwnProperty = "Property Get {0}() As Disk\nSet {0} = New Disk\nEnd Property\n";

    public static TheoryData<string, string, string, string> OwnModuleNames()
    {
        var data = new TheoryData<string, string, string, string>();
        foreach (var (module, statement) in new[]
        {
            ("FileSystem", "Kill f"), ("FileSystem", "FileCopy f, f & \"2\""), ("FileSystem", "SetAttr f, vbReadOnly"), ("FileSystem", "MkDir d & \"\\new\""), ("FileSystem", "RmDir d & \"\\empty\""),
            ("FileSystem", "ChDir d"), ("Interaction", "Beep"), ("Math", "Randomize"),
            // Where the library's module hasn't the statement, and two that hold only constants.
            ("Strings", "Kill f"), ("Conversion", "Kill f"), ("DateTime", "Kill f"), ("Information", "Kill f"), ("Financial", "Kill f"), ("Constants", "Kill f"), ("KeyCodeConstants", "Kill f"),
        })
            foreach (var (here, elsewhere) in new[] { (OwnFunction, ""), (OwnProperty, ""), ("", "Public " + OwnFunction), ("", "Public " + OwnProperty), ("Private {0} As New Disk\n", "") })
                data.Add(module, statement, string.Format(here, module), string.Format(elsewhere, module));
        return data;
    }

    [Theory]
    [MemberData(nameof(OwnModuleNames))]
    public Task Something_of_the_programs_own_goes_before_the_librarys_module(string module, string statement, string here, string elsewhere) => OnTheDisk(async folder =>
    {
        var called = statement.Split(' ')[0];
        var arguments = statement[called.Length..].Trim();

        await RunModulesAndClasses($"{(here.StartsWith("Private") ? here : "")}Go\nSub Go()\nDim d, f\nd = \"{folder}\"\nf = d & \"\\a.txt\"\n{module}.{statement}\nCall {module}.{called}{(arguments.Length > 0 ? $"({arguments})" : "")}\n"
            + $"With {module}\n.{statement}\nEnd With\nEnd Sub\n{(here.StartsWith("Private") ? "" : here)}", [("Module2", elsewhere)], [("Disk", Disk)]);

        AssertDebugLog([.. Enumerable.Repeat(new Vb6Value("own " + called), 3)]);
    });

    // Another module's Private one isn't seen, a class or a Type doesn't hide it, and with VBA. in front it's always the library's (measured).
    [Theory]
    [InlineData("FileSystem.Kill f", "", "Private " + OwnFunction)]
    [InlineData("FileSystem.Kill f", "", "")]
    [InlineData("FileSystem.Kill f", "", "Public Type FileSystem\na As Long\nEnd Type")]
    [InlineData("FileSystem.Kill f", "", "", "FileSystem")]
    [InlineData("VBA.FileSystem.Kill f", OwnFunction, "")]
    [InlineData("VBA.FileSystem.Kill f", "", "Public " + OwnFunction)]
    public Task Otherwise_the_librarys_module_is_meant(string statement, string here, string elsewhere, string className = "Disk") => OnTheDisk(async folder =>
    {
        await RunModulesAndClasses($"Go\nSub Go()\nDim f\nf = \"{folder}\\a.txt\"\n{statement}\nEnd Sub\n{string.Format(here, "FileSystem")}", [("Module2", string.Format(elsewhere, "FileSystem"))], [(className, Disk)]);

        debug.Should().BeEmpty();
    }, folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse());

    // What can't be asked for a Kill doesn't make way for the library's either. Most of these don't compile in VB6, and the last is error 438 (measured).
    [Theory]
    [InlineData("Function FileSystem() As Long\nEnd Function", "", "Module2")]
    [InlineData("Sub FileSystem()\nEnd Sub", "", "Module2")]
    [InlineData("Property Let FileSystem(x)\nEnd Property", "", "Module2")]
    [InlineData("Const FileSystem = 5", "", "Module2")]
    [InlineData("", "Public FileSystem As Long", "Module2")]
    [InlineData("", "Public Enum FileSystem\nfsA = 1\nEnd Enum", "Module2")]
    [InlineData("", "Public Sub Other()\nEnd Sub", "FileSystem")]
    [InlineData("Function FileSystem() As Object\nSet FileSystem = New Bare\nEnd Function", "", "Module2")]
    public Task Where_it_has_no_Kill_the_file_stays(string here, string elsewhere, string module) => OnTheDisk(async folder =>
    {
        var declared = here.StartsWith("Const") ? here + "\n" : "";

        await FluentActions.Awaiting(() => RunModulesAndClasses($"{declared}Go\nSub Go()\nFileSystem.Kill \"{folder}\\a.txt\"\nEnd Sub\n{(declared.Length > 0 ? "" : here)}", [(module, elsewhere)], [("Bare", "Public n As Long")]))
            .Should().ThrowAsync<Exception>();
    });

    [Theory]
    [InlineData("VBA.Load {0}", "Method or data member not found")]
    [InlineData("VBA.Unload {0}", "Method or data member not found")]
    [InlineData("VBA.SavePicture {0}, {0}", "Method or data member not found")]
    [InlineData("VBA.Strings.Kill {0}", "Method or data member not found")]
    [InlineData("Strings.Kill {0}", "Method or data member not found")]
    [InlineData("VBA.Strings.SaveSetting {0}, 1, 1, 1", "Method or data member not found")]
    [InlineData("VB.SaveSetting {0}, 1, 1, 1", "Method or data member not found")]
    [InlineData("VB.Kill {0}", "Method or data member not found")]
    [InlineData("VBA.Kill", "Argument not optional")]
    [InlineData("VBA.Kill {0}, 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Call Kill", "Argument not optional")]
    [InlineData("Call Kill({0}, 5)", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Kill {0}, 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Kill {0},", "Syntax error")]
    [InlineData("VBA.Kill {0},", "Syntax error")]
    [InlineData("VBA.Kill ByVal {0}", "")]
    [InlineData("VBA.FileCopy {0}", "Argument not optional")]
    [InlineData("VBA.FileCopy , {0}", "Argument not optional")]
    [InlineData("VBA.MkDir", "Argument not optional")]
    [InlineData("VBA.Reset 5", "Wrong number of arguments or invalid property assignment")]
    [InlineData("x = Kill({0})", "")]
    [InlineData("x = VBA.Kill({0})", "")]
    public Task What_VB6s_own_doesnt_take_is_refused(string line, string message) => OnTheDisk(async folder =>
    {
        var run = () => Run($"Dim x\nOn Error Resume Next\n{string.Format(line, $"\"{folder}\\a.txt\"")}\nDebug.Print \"went on\"");

        var error = await run.Should().ThrowAsync<VBCompileErrorException>();
        if (message != "")
            error.WithMessage("Compile error:\n\n" + message);
        AssertDebugLog([]);
    });

    [Fact]
    public Task A_Function_of_the_name_is_called_in_an_expression_and_by_Call() => OnTheDisk(async folder =>
    {
        await RunModules($"Dim x, f\nf = \"{folder}\\a.txt\"\nx = Kill(f)\nDebug.Print CStr(x)\nCall Kill(f)\nx = Module2.Kill(f)", ("Module2", "Public Function Kill(f)\nDebug.Print \"own\"\nKill = 7\nEnd Function"));
        await Run($"Call Kill(\"{folder}\\a.txt\")\nPrivate Sub Kill(f)\nDebug.Print \"here\"\nEnd Sub");

        AssertDebugLog(["own", "7", "own", "own", "here"]);
    });

    [Fact]
    public Task Call_passes_over_another_modules_Private_one() => OnTheDisk(
        folder => RunModules($"Call Kill(\"{folder}\\a.txt\")", ("Module2", "Private Sub Kill(f)\nDebug.Print \"private\"\nEnd Sub")),
        folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse());

    // Whatever else of the program's own has the name, VB6 doesn't compile the statement. It never runs in that thing's place.
    public static TheoryData<string, string, string, string, string> OtherMeanings()
    {
        var rows = new TheoryData<string, string, string, string, string>();
        foreach (var (name, arguments) in new[] { ("Kill", "f"), ("FileCopy", "f, f & \"2\""), ("SetAttr", "f, vbReadOnly"), ("MkDir", "d & \"\\new\""), ("RmDir", "d & \"\\empty\""), ("ChDir", "d"), ("ChDrive", "d") })
        {
            rows.Add(name, arguments, $"Property Let {name}(v)\nEnd Property", "", "Invalid use of property");
            rows.Add(name, arguments, $"Property Get {name}()\nEnd Property", "", "Invalid use of property");
            rows.Add(name, arguments, "", $"Public Property Let {name}(v)\nEnd Property", "Invalid use of property");
            rows.Add(name, arguments, $"Private {name} As String", "", "Expected procedure, not variable");
            rows.Add(name, arguments, "", $"Public {name} As String", "Expected procedure, not variable");
            rows.Add(name, arguments, $"Const {name} = 1", "", "Expected procedure, not variable");
            rows.Add(name, arguments, $"Enum E1\n{name} = 1\nEnd Enum", "", "Expected procedure, not variable");
            rows.Add(name, arguments, "", $"Public Enum {name}\nzz = 1\nEnd Enum", "Expected variable or procedure, not enum type");
        }
        return rows;
    }

    [Theory]
    [MemberData(nameof(OtherMeanings))]
    public Task Another_thing_of_the_name_is_refused(string name, string arguments, string here, string elsewhere, string message) => OnTheDisk(async folder =>
    {
        foreach (var line in new[] { $"{name} {arguments}", $"Call {name}({arguments})" })
        {
            var run = () => RunModules($"{here}\nGo\nSub Go()\nDim d, f\nd = \"{folder}\"\nf = d & \"\\a.txt\"\nOn Error Resume Next\n{line}\nDebug.Print \"went on\"\nEnd Sub", ("Module2", elsewhere));
            (await run.Should().ThrowAsync<VBCompileErrorException>(line)).WithMessage("Compile error:\n\n" + message);
        }
        AssertDebugLog([]);
    });

    [Theory]
    [InlineData("Go\nSub Go()\nDim Kill\nKill \"{0}\"\nEnd Sub", "", "Expected procedure, not variable")]
    [InlineData("Go 1\nSub Go(Kill)\nKill \"{0}\"\nEnd Sub", "", "Expected procedure, not variable")]
    [InlineData("Kill \"{0}\"", "Kill", "Expected variable or procedure, not module")]
    public Task A_local_a_parameter_and_a_module_of_the_name_are_refused(string code, string module, string message) => OnTheDisk(async folder =>
    {
        var run = () => RunModules(code.Replace("{0}", folder + "\\a.txt"), module == "" ? [] : [(module, "Public Sub Other()\nEnd Sub")]);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("Compile error:\n\n" + message);
    });

    // `Kill (v)` gives the object's default member, as `Foo (v)` does, and 450 for a Collection.
    [Fact]
    public async Task An_object_in_brackets_is_its_value()
    {
        await RunClasses("""
            Go
            Sub Go()
                Dim v, c As New Collection, k As New K1
                On Error Resume Next
                Set v = k
                Foo (v)
                Kill (v)
                Set v = c
                Foo (v)
                Debug.Print "Foo " & Err.Number
                Err.Clear
                Kill (v)
                Debug.Print "Kill " & Err.Number
                Kill v
                Kill 1
            End Sub
            Private Sub Kill(x)
                Debug.Print "Kill " & TypeName(x)
            End Sub
            Private Sub Foo(x)
                Debug.Print "Foo " & TypeName(x)
            End Sub
            """, ("K1", "Public Property Get Value() As Long\nAttribute Value.VB_UserMemId = 0\nValue = 5\nEnd Property"));

        AssertDebugLog(["Foo Long", "Kill Long", "Foo 450", "Kill 450", "Kill Collection", "Kill Integer"]);
    }

    // At a line's start and with a colon, each of them but Randomize is a label, beside an own procedure of the name and without one.
    [Theory]
    [MemberData(nameof(Statements))]
    public async Task With_a_colon_its_a_label(string name)
    {
        var label = name != "Randomize";
        var jumps = label ? $"GoTo {name}\nDebug.Print \"passed over\"\n{name}:\nDebug.Print \"there\"\n" : "";
        var handler = label ? $"On Error GoTo {name}\nError 5\nDebug.Print \"passed over\"\nExit Sub\n{name}: Debug.Print CStr(Err.Number)\n" : "";
        foreach (var own in new[] { "", Own(name) })
            await Run($"One\nTwo\nThree\nSub One()\n{jumps}End Sub\nSub Two()\n{handler}End Sub\nSub Three()\n{name}: Debug.Print \"after\"\nEnd Sub\n{own}");

        string[] expected = label ? ["there", "5", "after"] : ["after"];
        AssertDebugLog([.. expected.Concat(label ? expected : ["Randomize TrueTrueTrueTrueTrue", "after"]).Select(text => new Vb6Value(text))]);
    }

    // Wherever a statement can stand, and every module reads in the parser's fast pass.
    [Fact]
    public async Task In_every_kind_of_block()
    {
        const string lines = "Kill 1\nKill\nKill \"a\", 5\nKill (1)\nKill b:=2, a:=1\n";
        await Run($"Go\nSub Go()\nDim i, c As New Collection\nIf False Then Beep Else Kill 1\nIf False Then\nElse\n{lines}End If\nWith c\n{lines}End With\nFor i = 1 To 1\n{lines}Next\nDo\n{lines}Loop While False\n"
            + $"Select Case 1\nCase 1: Kill 1: Kill 1, 2\nEnd Select\nWhile i < 3: Kill i: i = i + 1: Wend\nEnd Sub\nSub Kill(Optional a, Optional b)\nDebug.Print \"own\"\nEnd Sub");

        AssertDebugLog([.. Enumerable.Repeat(new Vb6Value("own"), 1 + 4 * 5 + 2 + 1)]);
    }

    [Fact]
    public void All_forms_are_read_in_the_fast_pass()
    {
        var code = string.Concat(Names.Select(name => $"Sub T{name}()\n{name}\n{name} 1\n{name} 1, 2\n{name} (1), 2, 3\nCall {name}(1)\nVBA.{name} 1\n{(name == "Randomize" ? "" : name + ":\n")}End Sub\n{Own(name)}"));
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code, "Module1", null, null);

        vb.ModuleParsePredictionMode.Should().Be(Antlr4.Runtime.Atn.PredictionMode.SLL);
    }

    // And the other way round: the name is somebody's, but not one that this procedure can see, so VB6's own runs and the file goes (measured, each row).
    [Theory]
    [InlineData("", "Private Kill As String\nPublic Sub Z()\nKill = 1\nEnd Sub", "", "")]
    [InlineData("", "Private Const Kill = 1", "", "")]
    [InlineData("", "Private Enum E1\nKill = 1\nEnd Enum", "", "")]
    [InlineData("", "Private Property Let Kill(v)\nEnd Property", "", "")]
    [InlineData("", "Public Type T1\nKill As Long\nEnd Type", "", "")]
    [InlineData("", "Public Sub Z()\nGoTo Kill\nKill:\nEnd Sub", "", "")]
    [InlineData("Sub Z()\nDim Kill\nKill = 5\nEnd Sub\nSub Y(Kill)\nKill = 5\nEnd Sub", "", "", "Z\nY 1")]
    [InlineData("Private Type T1\nKill As Long\nEnd Type", "", "", "Dim r As T1\nr.Kill = 1")]
    [InlineData("", "", "C1|Public Kill As String\nPublic Property Let Reset(v)\nEnd Property", "Dim c As New C1\nc.Kill = 1")]
    [InlineData("", "", "Kill|Public Zz As Long", "Dim c As New Kill\nc.Zz = 1")]
    public Task VB6s_own_runs_beside_a_name_out_of_sight(string here, string module2, string className, string first) => OnTheDisk(async folder =>
    {
        var parts = className.Split('|');
        await RunModulesAndClasses($"{here}\nGo\nSub Go()\n{first}\nKill \"{folder}\\a.txt\"\nOpen \"{folder}\\r.tmp\" For Output As #1\nReset\nDebug.Print CStr(FreeFile)\nEnd Sub",
            [("Module2", module2)], className == "" ? [] : [(parts[0], parts[1])]);

        AssertDebugLog(["1"]);
    }, folder => File.Exists(Path.Join(folder, "a.txt")).Should().BeFalse());

    // A class isn't in the way, but what stands beside it is.
    [Theory]
    [InlineData("Dim Kill As String", "", "Expected procedure, not variable")]
    [InlineData("", "Dim Kill As New Kill", "Expected procedure, not variable")]
    [InlineData("Property Let Kill(v)\nEnd Property", "", "Invalid use of property")]
    public Task A_class_of_the_name_hides_nothing(string here, string local, string message) => OnTheDisk(async folder =>
    {
        var run = () => RunClasses($"{here}\nGo\nSub Go()\n{local}\nKill \"{folder}\\a.txt\"\nEnd Sub", ("Kill", "Public Zz As Long"));

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("Compile error:\n\n" + message);
    });

    // A variable FileSystem is the program's own object, and its Kill is called.
    [Fact]
    public Task A_variable_named_like_the_librarys_module_comes_first() => OnTheDisk(async folder =>
    {
        await RunClasses($"Dim FileSystem As New C1\nFileSystem.Kill \"{folder}\\a.txt\"\nCall FileSystem.Kill(\"{folder}\\a.txt\")", ("C1", "Public Sub Kill(f)\nDebug.Print \"the object's\"\nEnd Sub"));

        AssertDebugLog(["the object's", "the object's"]);
    });

    [Fact]
    public async Task The_settings_by_their_library_and_its_module()
    {
        foreach (var way in new[] { "VBA.", "VBA.Interaction.", "Interaction.", "" })
            await Run($"{way}SaveSetting \"hxq\", \"s\", \"k\", \"v\"\nDebug.Print GetSetting(\"hxq\", \"s\", \"k\", \"?\")\nCall {way}DeleteSetting(\"hxq\", \"s\")\nDebug.Print GetSetting(\"hxq\", \"s\", \"k\", \"?\")");

        AssertDebugLog([.. Enumerable.Repeat(new Vb6Value[] { new("v"), new("?") }, 4).SelectMany(row => row)]);
    }
}
