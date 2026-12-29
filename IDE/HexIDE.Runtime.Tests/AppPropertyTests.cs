using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 Standard EXE, native and p-code: https://github.com/hexide-io/HexIDE/issues/8842.
public class AppPropertyTests : BaseVBTestFixture
{
    [Fact]
    public async Task Initial_values_have_the_measured_types()
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, """
            Debug.Print App.OLEServerBusyTimeout
            Debug.Print App.OLERequestPendingTimeout
            Debug.Print App.OLEServerBusyRaiseError
            Debug.Print App.OLEServerBusyMsgText
            Debug.Print App.OLERequestPendingMsgText
            Debug.Print App.OLEServerBusyMsgTitle
            Debug.Print App.OLERequestPendingMsgTitle
            Debug.Print App.NonModalAllowed
            Debug.Print App.RetainedProject
            Debug.Print App.UnattendedApp
            """);
        vb.SetAppInfo(new AppInfo(Title: "Zed"));
        await vb.Execute();
        AssertDebugLog([new(10000L), new(5000L), false, "", "", "Zed", "Zed", true, false, false]);
    }

    public static IEnumerable<object[]> Assignments()
    {
        // A null cell raises the row's error and keeps the value assigned before the probe.
        foreach (var (input, timeout, raise, text, error) in new (string, long?, bool?, string?, long)[]
        {
            ("100", 100, true, "100", 0),
            ("0", 0, false, "0", 0),
            ("2147483647", 2147483647, true, "2147483647", 0),
            ("-1", null, true, "-1", 380),
            ("-2147483648", null, true, "-2147483648", 380),
            ("True", null, true, "True", 380),
            ("2.5", 2, true, "2.5", 0),
            ("3.5", 4, true, "3.5", 0),
            ("\"7\"", 7, true, "7", 0),
            ("\"x\"", null, null, "x", 13),
            ("\"\"", null, null, "", 13),
            ("Empty", 0, false, "", 0),
            ("False", 0, false, "False", 0),
            ("Null", null, null, null, 94),
            ("3000000000", null, true, "3000000000", 6),
            ("CVErr(5)", null, null, null, 13),
            ("Array(1)", null, null, null, 13)
        })
        {
            foreach (var prefix in new[] { "OleServerBusy", "OleRequestPending" })
            {
                yield return [prefix + "Timeout", "7", input, timeout ?? 7L, timeout is null ? error : 0L];
                yield return [prefix + "MsgText", "\"mine\"", input, text ?? "mine", text is null ? error : 0L];
                yield return [prefix + "MsgTitle", "\"mine\"", input, text ?? "mine", text is null ? error : 0L];
            }
            yield return ["OleServerBusyRaiseError", raise is true ? "False" : "True", input, raise ?? true, raise is null ? error : 0L];
        }
    }

    [Theory]
    [MemberData(nameof(Assignments))]
    public async Task Assignment_converts_or_leaves_the_old_value(string member, string seed, string input, object expected, long error)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($"""
            App.{member} = {seed}
            On Error Resume Next
            App.{member} = {input}
            Debug.Print Err.Number
            Debug.Print App.{member}
            """);
        AssertDebugLog([new(error), expected switch
        {
            long number => new(number),
            bool flag => new(flag),
            _ => new((string)expected)
        }]);
    }

    [Theory]
    [InlineData("OleServerBusyMsgTitle", "OleRequestPendingMsgTitle")]
    [InlineData("OleRequestPendingMsgTitle", "OleServerBusyMsgTitle")]
    public async Task Each_title_follows_App_Title_until_overridden_and_can_follow_again(string member, string other)
    {
        await Run($"""
            App.Title = "Zed"
            Debug.Print App.{member}
            App.{member} = "mine"
            App.Title = "Two"
            Debug.Print App.{member}
            Debug.Print App.{other}
            App.{member} = ""
            Debug.Print App.{member}
            App.Title = "Zed"
            Debug.Print App.{member}
            App.{member} = "mine"
            App.{member} = "Zed"
            App.Title = "Two"
            Debug.Print App.{member}
            """);
        AssertDebugLog(["Zed", "mine", "Two", "Two", "Zed", "Two"]);
    }

    [Theory]
    [InlineData("NonModalAllowed")]
    [InlineData("RetainedProject")]
    [InlineData("UnattendedApp")]
    public async Task Direct_assignment_is_a_compile_error(string member)
    {
        var run = () => Run($"App.{member} = True");
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Can't assign to read-only property*");
    }

    [Theory]
    [InlineData("o.NonModalAllowed = False", 383L)]
    [InlineData("o.RetainedProject = True", 382L)]
    [InlineData("o.UnattendedApp = True", 382L)]
    [InlineData("CallByName App, \"NonModalAllowed\", VbLet, False", 383L)]
    [InlineData("CallByName App, \"RetainedProject\", VbLet, True", 382L)]
    [InlineData("CallByName App, \"UnattendedApp\", VbLet, True", 382L)]
    public async Task Late_bound_assignment_to_a_read_only_property_is_trappable(string statement, long error)
    {
        await Run($"""
            Dim o As Object
            Set o = App
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(error)]);
    }

    [Fact]
    public async Task Late_bound_access_shares_the_programs_App_properties()
    {
        await Run("""
            Dim o As Object
            Set o = App
            o.OleServerBusyTimeout = 100
            CallByName App, "OleRequestPendingTimeout", VbLet, "7"
            Debug.Print CallByName(App, "OleServerBusyTimeout", VbGet)
            Debug.Print o.OleRequestPendingTimeout
            Debug.Print App.OleServerBusyTimeout
            Debug.Print App.OleRequestPendingTimeout
            """);
        AssertDebugLog([new(100L), new(7L), new(100L), new(7L)]);
    }

    public static IEnumerable<object[]> WindowsMembers()
    {
        foreach (var member in new[] { "hInstance", "ThreadID" })
        {
            yield return [member, $"Debug.Print App.{member}"];
            yield return [member, $"Debug.Print o.{member}"];
            yield return [member, $"Debug.Print CallByName(App, \"{member}\", VbGet)"];
            yield return [member, $"App.{member} = 1"];
            yield return [member, $"o.{member} = 1"];
            yield return [member, $"CallByName App, \"{member}\", VbLet, 1"];
            yield return [member, $"Set App.{member} = Nothing"];
            yield return [member, $"Set o.{member} = Nothing"];
            yield return [member, $"CallByName App, \"{member}\", VbSet, Nothing"];
        }
    }

    [Theory]
    [MemberData(nameof(WindowsMembers))]
    public async Task Windows_member_refuses_only_when_reached(string member, string statement)
    {
        var run = () => Run($"""
            Dim o As Object
            Set o = App
            On Error Resume Next
            Debug.Print "before"
            {statement}
            Debug.Print "after"
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage($"*App.{member}*#6383*");
        AssertDebugLog(["before"]);
    }

    [Fact]
    public async Task All_twelve_members_can_appear_in_an_uncalled_procedure()
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, """
            Sub Unused()
                Debug.Print App.hInstance
                Debug.Print App.ThreadID
                Debug.Print App.OleServerBusyTimeout
                Debug.Print App.OleRequestPendingTimeout
                Debug.Print App.OleServerBusyRaiseError
                Debug.Print App.OleServerBusyMsgText
                Debug.Print App.OleRequestPendingMsgText
                Debug.Print App.OleServerBusyMsgTitle
                Debug.Print App.OleRequestPendingMsgTitle
                Debug.Print App.NonModalAllowed
                Debug.Print App.RetainedProject
                Debug.Print App.UnattendedApp
            End Sub
            Sub Main()
                Debug.Print "done"
            End Sub
            """);
        await vb.RunStartupSubMain();
        AssertDebugLog(["done"]);
    }
}
