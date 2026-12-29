using System.Buffers.Binary;
using System.Globalization;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class DateOutsideRangeTests : BaseVBTestFixture
{
    private static readonly CultureInfo EnGb = CultureInfo.GetCultureInfo("en-GB");

    // Recreate the probe's bag edit from docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md (#5970).
    private static string ReadDate(double serial)
    {
        var bytes = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, double.IsNaN(serial) ? Math.CopySign(serial, 1.0) : serial);
        var writes = string.Join(Environment.NewLine, bytes.Select((b, j) => $"b(i + {j}) = {b}"));
        return $"""
            Dim p As New PropertyBag, q As New PropertyBag, b As Variant, pattern As Variant
            Dim i As Long, j As Long, v As Variant
            p.WriteProperty "d", #1/1/2000#
            b = p.Contents
            pattern = Array(0, 0, 0, 0, 192, 213, 225, 64)
            For i = LBound(b) To UBound(b) - 7
                For j = 0 To 7
                    If b(i + j) <> pattern(j) Then Exit For
                Next j
                If j = 8 Then Exit For
            Next i
            If j <> 8 Then Err.Raise 5
            {writes}
            q.Contents = b
            v = q.ReadProperty("d")
            """;
    }

    public static IEnumerable<(string Expression, double Serial)> CalendarReads()
    {
        // Run 1, docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md. NaN's error 5 is HexIDE's deliberate divergence.
        foreach (var expression in new[] { "CStr(v)", "Year(v)" })
        foreach (var serial in new[] { 2958466.0, -657435.0, 1e10, -1e10, 1e300, double.PositiveInfinity, double.NaN })
            yield return (expression, serial);

        // Run 2, docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md.
        foreach (var expression in new[]
        {
            "\"x\" & v", "Format(v)", "Format(v, \"yyyy-mm-dd\")", "FormatDateTime(v)",
            "Month(v)", "Day(v)", "Weekday(v)", "Hour(v)", "DatePart(\"yyyy\", v)", "DateAdd(\"d\", 0, v)",
        })
        foreach (var serial in new[] { 2958466.0, -657435.0, double.PositiveInfinity })
            yield return (expression, serial);
    }

    [Theory]
    [MemberData(nameof(CalendarReads))]
    public async Task Calendar_reads_raise_trappable_error_5(string expression, double serial)
    {
        using var locale = VbLocale.Use(EnGb);
        await Run($"""
            {ReadDate(serial)}
            Dim result As Variant
            On Error Resume Next
            result = {expression}
            Debug.Print Err.Number
            If Err.Number = 0 Then Debug.Print result
            """);
        AssertDebugLog([new Vb6Value(5L)]);
    }

    // The name before the date in DatePart alone, and a Null date before the name (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Theory]
    [InlineData("2958466", 5, 13)]
    [InlineData("-700000", 5, 13)]
    [InlineData("1E+20", 5, 13)]
    [InlineData("\"abc\"", 5, 13)]
    [InlineData("\"\"", 5, 13)]
    [InlineData("CVErr(5)", 5, 13)]
    // Not VB6's, which is 5 for the wrong names here too: an object is asked for its value before any function gets it.
    [InlineData("Nothing", 91, 91)]
    [InlineData("Empty", 5, 0)]
    [InlineData("DateSerial(2000, 1, 2)", 5, 0)]
    [InlineData("Null", 0, 0)]
    public async Task DatePart_looks_at_its_name_first(string date, int wrongName, int rightName)
    {
        await Run($"""
            Dim v As Variant, r As Variant, n As Variant
            On Error Resume Next
            {(date == "Nothing" ? "Set " : "")}v = {date}
            For Each n In Array("dd", "x", "", "yyyy", "Yyyy")
            Err.Clear
            r = DatePart(n, v)
            Debug.Print Err.Number
            Next
            """);
        AssertDebugLog([new Vb6Value((long)wrongName), new Vb6Value((long)wrongName), new Vb6Value((long)wrongName), new Vb6Value((long)rightName), new Vb6Value((long)rightName)]);
    }

    [Theory]
    [InlineData("DateAdd(\"dd\", 1, 2958466)")]
    [InlineData("DateAdd(\"dd\", 1, \"abc\")")]
    [InlineData("DateDiff(\"dd\", 2958466, 1)")]
    [InlineData("DateDiff(\"dd\", \"abc\", 1)")]
    public async Task DateAdd_and_DateDiff_look_at_the_date_first(string expression)
    {
        await Run($"On Error Resume Next\nDim r\nr = {expression}\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(13L)]);
    }

    // Contents and ReadProperty retain the Date subtype (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Theory]
    [InlineData(2958466.0)]
    [InlineData(-657435.0)]
    [InlineData(1e10)]
    [InlineData(-1e10)]
    [InlineData(1e300)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public async Task PropertyBag_returns_a_Date(double serial)
    {
        await Run($"""
            {ReadDate(serial)}
            Debug.Print VarType(v) = 7
            """);
        AssertDebugLog([new Vb6Value(true)]);
    }

    // CDbl returns the original serial (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Theory]
    [InlineData(2958466.0)]
    [InlineData(-657435.0)]
    [InlineData(1e10)]
    [InlineData(-1e10)]
    [InlineData(1e300)]
    public async Task CDbl_reads_the_serial(double serial)
    {
        await Run($"""
            {ReadDate(serial)}
            Debug.Print CDbl(v)
            """);
        debug.Should().ContainSingle().Which.Value.Should().BeOfType<double>().Which.Should().Be(serial);
    }

    // IsDate is True and p-code CDate raises nothing (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Theory]
    [InlineData(2958466.0)]
    [InlineData(-657435.0)]
    [InlineData(double.PositiveInfinity)]
    public async Task IsDate_accepts_the_subtype_and_CDate_does_not_raise(double serial)
    {
        await Run($"""
            {ReadDate(serial)}
            Debug.Print IsDate(v)
            Dim result As Variant
            On Error Resume Next
            result = CDate(v)
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(true), new Vb6Value(0L)]);
    }

    // A Long where it fits, and comparisons read the serial (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Theory]
    [InlineData(2958466, false)]
    [InlineData(-657435, true)]
    public async Task CLng_and_comparisons_read_the_serial(int serial, bool before2000)
    {
        await Run($"""
            {ReadDate(serial)}
            Debug.Print CLng(v)
            Debug.Print v = v
            Debug.Print v < #1/1/2000#
            """);
        AssertDebugLog([new Vb6Value((long)serial), new Vb6Value(true), new Vb6Value(before2000)]);
    }

    // Infinity overflows CLng (docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md).
    [Fact]
    public async Task CLng_of_infinity_raises_6()
    {
        await Run($"""
            {ReadDate(double.PositiveInfinity)}
            Dim result As Variant
            On Error Resume Next
            result = CLng(v)
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(6L)]);
    }

    // In-range control from docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md, under the probe's en-GB locale.
    [Fact]
    public async Task Last_in_range_day_still_reads_as_31_December_9999()
    {
        using var locale = VbLocale.Use(EnGb);
        await Run($"""
            {ReadDate(2958465)}
            Debug.Print CStr(v)
            Debug.Print "x" & v
            Debug.Print Format(v)
            Debug.Print Format(v, "yyyy-mm-dd")
            Debug.Print FormatDateTime(v)
            Debug.Print Year(v)
            Debug.Print Month(v)
            Debug.Print Day(v)
            Debug.Print Weekday(v)
            Debug.Print Hour(v)
            Debug.Print DatePart("yyyy", v)
            Debug.Print DateAdd("d", 0, v) = #12/31/9999#
            Debug.Print VarType(v) = 7
            Debug.Print IsDate(v)
            Debug.Print CDbl(v)
            Debug.Print CLng(v)
            Debug.Print v = v
            Debug.Print v < #1/1/2000#
            Debug.Print CDate(v) = #12/31/9999#
            """);
        AssertDebugLog([
            new Vb6Value("31/12/9999"), new Vb6Value("x31/12/9999"), new Vb6Value("31/12/9999"),
            new Vb6Value("9999-12-31"), new Vb6Value("31/12/9999"),
            new Vb6Value(9999), new Vb6Value(12), new Vb6Value(31), new Vb6Value(6), new Vb6Value(0), new Vb6Value(9999),
            new Vb6Value(true), new Vb6Value(true), new Vb6Value(true), new Vb6Value(2958465.0), new Vb6Value(2958465L),
            new Vb6Value(true), new Vb6Value(false), new Vb6Value(true),
        ]);
    }

    // HexIDE's display policy; VB6's Watch window was outside docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md.
    [Theory]
    [InlineData(2958466.0, "2958466")]
    [InlineData(-657435.0, "-657435")]
    [InlineData(double.PositiveInfinity, "Infinity")]
    [InlineData(double.NaN, "NaN")]
    [InlineData(2958465.0, "9999-12-31 00:00:00")]
    public void ToString_formats_dates_for_the_debugger(double serial, string text) =>
        new VbDate(serial).ToString().Should().Be(text);

    // HexIDE's display policy; VB6's Watch window was outside docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md.
    [Theory]
    [InlineData(2958466.0, "#2958466#")]
    [InlineData(-657435.0, "#-657435#")]
    [InlineData(double.PositiveInfinity, "#Infinity#")]
    [InlineData(double.NaN, "#NaN#")]
    [InlineData(2958465.0, "#9999-12-31 00:00:00#")]
    public async Task Locals_shows_the_Date_at_a_breakpoint(double serial, string text)
    {
        var (dbg, stopped, run) = StartAtDateBreakpoint(serial);
        try
        {
            await stopped.Guarded();
            var date = dbg.GetLocals()!.Locals.Single(n => n.Name == "v");
            date.Value.Should().Be(text);
            date.TypeName.Should().Contain("Date");
        }
        finally
        {
            dbg.Stop();
            await run.Guarded();
        }
    }

    // HexIDE's display policy; VB6's Watch window was outside docs/vb6-fidelity-oracle/a-date-outside-the-date-range.md.
    [Theory]
    [InlineData(2958466.0, "#2958466#")]
    [InlineData(-657435.0, "#-657435#")]
    [InlineData(double.PositiveInfinity, "#Infinity#")]
    [InlineData(double.NaN, "#NaN#")]
    [InlineData(2958465.0, "31/12/9999")]
    public async Task Watch_shows_the_Date_at_a_breakpoint(double serial, string text)
    {
        using var locale = VbLocale.Use(EnGb);
        var (dbg, stopped, run) = StartAtDateBreakpoint(serial);
        try
        {
            await stopped.Guarded();
            var watch = await dbg.EvaluateScopedWatchAsync("v", "Module1.Go");
            watch!.Display.Should().Be(text);
            watch.Ok.Should().BeTrue();
            watch.TypeName.Should().Be("Date");
        }
        finally
        {
            dbg.Stop();
            await run.Guarded();
        }
    }

    private (DebugController Debugger, Task Stopped, Task Run) StartAtDateBreakpoint(double serial)
    {
        var setup = ReadDate(serial);
        var (vb, dbg) = NewDebuggable($"Go\nSub Go()\n{setup}\nDebug.Print 1\nEnd Sub\n");
        dbg.SetBreakpoints("Module1", [setup.ReplaceLineEndings("\n").Count(c => c == '\n') + 4]);
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dbg.Stopped += _ => stop.TrySetResult();
        return (dbg, stop.Task, vb.Execute());
    }
}
