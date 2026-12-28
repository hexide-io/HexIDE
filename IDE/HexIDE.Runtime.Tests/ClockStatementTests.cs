using Avalonia.Controls;
using Avalonia.Layout;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// vb6.exe SP6, native and p-code, measured 2026-11-18: https://github.com/hexide-io/HexIDE/issues/4681.
// Error 91 text: docs/vb6-fidelity-oracle/a-member-used-on-something-that-is-not-an-object.md.
public class ClockStatementTests : BaseVBTestFixture
{
    // SP6 native and p-code under four regional formats: always mm-dd-yyyy, and a 24-hour hh:mm:ss
    // (docs/vb6-fidelity-oracle/the-librarys--forms.md). Until #8138 a bare Date$ stopped the program, and VBA.Date$ was a Date.
    [Theory]
    [InlineData("en-GB")]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public async Task Date_and_Time_as_Strings_follow_no_regional_setting(string culture)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new(culture);
        try
        {
            await Run("""
                Dim t As String, n As Date
                Debug.Print TypeName(Date$) & TypeName(Time$) & TypeName(VBA.Date$) & TypeName(VBA.DateTime.Time$) & TypeName(Date$())
                Debug.Print (Date$ = Format$(Month(Now), "00") & "-" & Format$(Day(Now), "00") & "-" & Year(Now)) & (VBA.Date$ = Date$) & (VBA.DateTime.Date$ = Date$())
                Debug.Print Len(Date$) & " " & Len(Time$) & " " & Len(Date$ & " " & Time$) & " " & Mid$(Date$, 3, 1) & Mid$(Date$, 6, 1) & Mid$(Time$, 3, 1) & Mid$(Time$, 6, 1)
                n = Now: t = Time$
                Debug.Print Abs(CLng(Left$(t, 2)) * 3600& + CLng(Mid$(t, 4, 2)) * 60 + CLng(Right$(t, 2)) - (Hour(n) * 3600& + Minute(n) * 60 + Second(n))) Mod 86399 < 5
                """);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
        AssertDebugLog([new Vb6Value("StringStringStringStringString"), new Vb6Value("TrueTrueTrue"), new Vb6Value("10 8 19 --::"), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("Timer!", "Single")]
    [InlineData("Rnd!", "Single")]
    [InlineData("FreeFile%", "Integer")]
    [InlineData("Error$", "String")]
    public async Task A_library_function_read_bare_through_its_own_character(string read, string type)
    {
        await Run($"Debug.Print TypeName({read})");
        AssertDebugLog([new Vb6Value(type)]);
    }

    public static IEnumerable<object[]> MeasuredRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
        {
            foreach (var (setup, value, error) in new (string, string, int)[]
            {
                ("", "Date", 70),
                ("", "CStr(Date)", 70),
                ("", "Now", 70),
                ("Dim v As Variant\nv = Date\n", "v", 70),
                ("Dim v As Variant\nv = CStr(Date)\n", "v", 70),
                ("", "CDbl(Date)", 13),
                ("", "\"garbage\"", 13),
                ("", "\"\"", 13),
                ("", "Null", 13),
                ("Dim a(1) As Integer\n", "a", 13),
                ("Dim o As Object\n", "o", 91)
            })
                yield return [statement, setup, value, error];
        }
    }

    // SP6 native and p-code, Basic User: https://github.com/hexide-io/HexIDE/issues/4733
    // Measurement: https://github.com/hexide-io/HexIDE/pull/4777.
    public static IEnumerable<object[]> AdditionalMeasuredRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var (value, error) in new (string, int)[]
            {
                ("CInt(5)", 13), ("CLng(5)", 13), ("CByte(5)", 13), ("CSng(5)", 13),
                ("CLng(Date)", 13), ("CCur(CLng(Date))", 13), ("CDec(CLng(Date))", 13),
                ("-1", 13), ("True", 13), ("Empty", 13), ("CVErr(5)", 13),
                ("CInt(0)", 13), ("CSng(0.5)", 13), ("CCur(0.5)", 13),
                ("\"12/31/9999\"", 70), ("\"1/1/100\"", 70), ("\"1/1/99\"", 70),
                ("CDate(-1)", 70), ("\"1/1/10000\"", 13), ("\"25:00\"", 13)
            })
                yield return [statement, value, error];
    }

    // `Date$ = x` and `Time$ = x` store x in a String and read that by a rule of their own. Measured on SP6 on 2026-12-25, native and p-code
    // alike, unelevated under en-GB: https://github.com/hexide-io/HexIDE/issues/8790. 70 is a value taken, by a program with no right to set the clock.
    public static TheoryData<string, int, int> TextStatementRows()
    {
        var rows = new TheoryData<string, int, int>();
        void Add(int date, int time, params string[] values)
        {
            foreach (var value in values) rows.Add(value, date, time);
        }
        Add(94, 94, "Null", "MakeNull()");
        Add(5, 5, "Empty", "\"\"", "True", "False", "-1", "CSng(0.5)", "CDbl(Date)", "Now", "\"garbage\"", "\"1/1/10000\"", "\"25:00\"", "MakeText(\"abc\")", "MakeText(\"2026-12-22\")");
        Add(5, 70, "5", "0", "5&", "CByte(5)", "CCur(5)", "CDec(5)", "\"5\"", "MakeLong()");
        Add(70, 5, "Date", "MakeVariant(Date)", "CStr(Date)", "\"12/31/9999\"", "MakeDate()");
        Add(13, 13, "CVErr(5)", "Array(1)");
        Add(91, 91, "ob", "MakeNothing()");
        Add(438, 438, "MakePlain()");
        Add(70, 5, "\"12-22-2026\"", "\"1/1/0\"", "\"1/1/99\"", "\"1/1/1752\"", "\"99-99-9999\"", "\"0/0/0\"", "\"2/30/2026\"", "\" 1/1/99 \"");
        Add(5, 5, "\"12/22-2026\"", "\"12.22.2026\"", "\"2026-12-22\"", "\"1/1\"", "\"1/1/02026\"", "\"22-Dec-2026\"", "\"1/1/2026 1:00\"", "\"1 /1/99\"");
        Add(5, 70, "\"05\"", "\"5:5\"", "\"23:59:59\"", "\" 5:05 \"");
        Add(5, 5, "\"24\"", "\"24:00\"", "\"23:60\"", "\"005\"", "\"1:001\"", "\"5:\"", "\":30\"", "\"12:30:15.5\"", "\"12.30\"", "\"12:30 PM\"", "\"10:00:00 PM\"", "\"1a\"", "\"5 :30\"");
        return rows;
    }

    [Theory]
    [MemberData(nameof(TextStatementRows))]
    public async Task The_dollar_statements_read_text_by_their_own_rule(string value, int date, int time)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new("en-GB");
        try
        {
            await RunClasses($"""
                Dim ob As Object
                Function Made(ByVal v As Variant) As Object
                    Dim c As New ClockAnything
                    If IsObject(v) Then Set c.Held = v Else c.Held = v
                    Set Made = c
                End Function
                Function MakeNull(): Set MakeNull = Made(Null): End Function
                Function MakeText(ByVal s As String): Set MakeText = Made(s): End Function
                Function MakeLong(): Set MakeLong = Made(5&): End Function
                Function MakeDate(): Set MakeDate = Made(Date): End Function
                Function MakeNothing(): Set MakeNothing = Made(Nothing): End Function
                Function MakePlain(): Set MakePlain = New ClockPlain: End Function
                Function MakeVariant(ByVal v As Variant) As Variant: MakeVariant = v: End Function
                On Error Resume Next
                Date$ = {value}
                Debug.Print Err.Number
                Err.Clear
                Time$ = {value}
                Debug.Print Err.Number
                """,
                ("ClockPlain", "Public Tag As Long\n"),
                ("ClockAnything", """
                    Public Held As Variant
                    Public Function Value() As Variant
                    Attribute Value.VB_UserMemId = 0
                        If IsObject(Held) Then Set Value = Held Else Value = Held
                    End Function

                    """));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
        AssertDebugLog([new Vb6Value((long)date), new Vb6Value((long)time)]);
    }

    [Theory]
    [InlineData("Date$ = qi", "Type mismatch")]
    [InlineData("Time$ = qi", "Type mismatch")]
    [InlineData("Date$ = Nothing", "Invalid use of object")]
    [InlineData("Time$ = Nothing", "Invalid use of object")]
    public async Task The_dollar_statements_don_t_compile_with(string statement, string message)
    {
        var run = () => Run($"Dim qi(1) As Integer\nOn Error Resume Next\n{statement}\n");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage($"*{message}*");
    }

    [Theory]
    [MemberData(nameof(AdditionalMeasuredRows))]
    public async Task AdditionalMeasuredConversionBeforePermission(string statement, string value, int error)
    {
        await Run($"On Error Resume Next\n{statement} = {value}\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value((long)error)]);
    }

    [Theory]
    [InlineData("Date", "ClockValue")]
    [InlineData("Date", "Object")]
    [InlineData("Time", "ClockValue")]
    [InlineData("Time", "Object")]
    public async Task DateDefaultMemberIsRead(string statement, string declaredType)
    {
        await RunClasses($"Dim c As {declaredType}\nSet c = New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
            ("ClockValue", "Public Function Value() As Date\nAttribute Value.VB_UserMemId = 0\nValue = Date\nEnd Function\n"));
        AssertDebugLog([new Vb6Value(70L)]);
    }

    // SP6 native and p-code, unelevated: https://github.com/hexide-io/HexIDE/issues/7557
    // Measurement: https://github.com/hexide-io/HexIDE/pull/7682.
    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    [InlineData("Date$")]
    [InlineData("Time$")]
    public async Task ObjectWithoutDefaultMemberRaises438(string statement)
    {
        await RunClasses($"Dim c As ClockValue\nSet c = New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
            ("ClockValue", "Public Tag As Long\n"));
        AssertDebugLog([new Vb6Value(438L)]);
    }

    public static IEnumerable<object[]> NonDateDefaultRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var (type, value) in new[] { ("Integer", "5"), ("Double", "5#"), ("Boolean", "True"),
                ("Variant", "Empty"), ("Variant", "Null") })
                yield return [statement, type, value];
        foreach (var statement in new[] { "Date", "Time" })
            yield return [statement, "Long", "5"];
    }

    [Theory]
    [MemberData(nameof(NonDateDefaultRows))]
    public async Task NonDateOrStringDefaultRaises13(string statement, string type, string value)
    {
        await RunClasses($"Dim c As ClockValue\nSet c = New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
            ("ClockValue", $"Public Function Value() As {type}\nAttribute Value.VB_UserMemId = 0\nValue = {value}\nEnd Function\n"));
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Theory]
    [InlineData("Date", "Nothing")]
    [InlineData("Time", "Nothing")]
    [InlineData("Date", "New ClockDate")]
    [InlineData("Time", "New ClockDate")]
    public async Task ObjectDefaultRaises13WithoutReadingASecondDefault(string statement, string value)
    {
        await RunClasses($"Dim c As ClockValue\nSet c = New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
            ("ClockValue", $"Public Function Value() As Object\nAttribute Value.VB_UserMemId = 0\nSet Value = {value}\nEnd Function\n"),
            ("ClockDate", "Public Function Value() As Date\nAttribute Value.VB_UserMemId = 0\nDebug.Print \"Second default read\"\nValue = Date\nEnd Function\n"));
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Theory]
    [InlineData("Date", "ClockValue")]
    [InlineData("Date", "Object")]
    [InlineData("Time", "ClockValue")]
    [InlineData("Time", "Object")]
    public async Task StringDefaultMemberIsRead(string statement, string declaredType)
    {
        await RunClasses($"Dim c As {declaredType}\nSet c = New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
            ("ClockValue", "Public Function Value() As String\nAttribute Value.VB_UserMemId = 0\nValue = CStr(Date)\nEnd Function\n"));
        AssertDebugLog([new Vb6Value(70L)]);
    }

    // SP6 native and p-code: https://github.com/hexide-io/HexIDE/issues/7557 (round 2),
    // measurement https://github.com/hexide-io/HexIDE/pull/7716.
    [Theory]
    [InlineData("Date", "Text1", "CStr(Date)", 70)]
    [InlineData("Date", "o", "CStr(Date)", 70)]
    [InlineData("Time", "Text1", "CStr(Date)", 70)]
    [InlineData("Time", "o", "CStr(Date)", 70)]
    [InlineData("Date", "Text1", "\"garbage\"", 13)]
    [InlineData("Date", "o", "\"garbage\"", 13)]
    [InlineData("Time", "Text1", "\"garbage\"", 13)]
    [InlineData("Time", "o", "\"garbage\"", 13)]
    public async Task TextBoxDefaultMemberIsRead(string statement, string value, string text, long error)
    {
        context.AllocVariable(rootEnv, "Text1", new Vb6Value(new VBTextBox()));
        await Run($"""
            Text1.Text = {text}
            Dim o As Object
            Set o = Text1
            On Error Resume Next
            {statement} = {value}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    public static IEnumerable<object[]> OddByteStringRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var (value, error) in new[] { ("\"A\" & ChrB(66)", 13L), ("CStr(Date) & ChrB(65)", 70L) })
                foreach (var returnType in new[] { "", "String", "Variant" })
                    yield return [statement, value, returnType, error];
    }

    [Theory]
    [MemberData(nameof(OddByteStringRows))]
    public async Task OddByteStringConvertsItsText(string statement, string value, string returnType, long error)
    {
        if (returnType.Length == 0)
            await Run($"On Error Resume Next\n{statement} = {value}\nDebug.Print Err.Number");
        else
            await RunClasses($"Dim c As New ClockValue\nOn Error Resume Next\n{statement} = c\nDebug.Print Err.Number",
                ("ClockValue", $"""
                    Public Property Get Value() As {returnType}
                    Attribute Value.VB_UserMemId = 0
                    Value = {value}
                    End Property
                    """));
        AssertDebugLog([new Vb6Value(error)]);
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task DefaultGetterIsReadOnce(string statement)
    {
        await RunClasses($"""
            Dim c As New ClockValue
            On Error Resume Next
            {statement} = c
            Debug.Print Err.Number
            Debug.Print c.Reads
            """,
            ("ClockValue", """
                Public Reads As Long

                Public Property Get Value() As Date
                Attribute Value.VB_UserMemId = 0
                Reads = Reads + 1
                Value = Date
                End Property
                """));
        AssertDebugLog([new Vb6Value(70L), new Vb6Value(1L)]);
    }

    public static IEnumerable<object[]> LateBoundControlRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var (control, setup, error) in new (string, string, long)[]
            {
                ("Label", "ctl.Caption = CStr(Date)", 70), ("Label", "ctl.Caption = \"garbage\"", 13),
                ("ComboBox", "ctl.Text = CStr(Date)", 70), ("ComboBox", "ctl.Text = \"garbage\"", 13),
                ("Frame", "ctl.Caption = CStr(Date)", 70), ("Frame", "ctl.Caption = \"garbage\"", 13),
                ("DTPicker", "", 70), ("MonthView", "", 70),
                ("ListBox", "", 13), ("CheckBox", "", 13), ("OptionButton", "", 13),
                ("CommandButton", "ctl.Caption = CStr(Date)", 13), ("HScrollBar", "", 13),
                ("PictureBox", "", 13), ("Timer", "", 13), ("Image", "", 13), ("UpDown", "", 13)
            })
                yield return [statement, control, setup, error];
    }

    [Theory]
    [MemberData(nameof(LateBoundControlRows))]
    public async Task LateBoundControlUsesItsMeasuredConversion(string statement, string control, string setup, long error)
    {
        await CheckControl(statement, CreateControl(control), lateBound: true, setup, error);
    }

    // The five controls also measured early-bound (oracle PR #7716).
    [Theory]
    [InlineData("Date", "Label", 70)]
    [InlineData("Time", "Label", 70)]
    [InlineData("Date", "DTPicker", 70)]
    [InlineData("Time", "DTPicker", 70)]
    [InlineData("Date", "Timer", 13)]
    [InlineData("Time", "Timer", 13)]
    [InlineData("Date", "PictureBox", 13)]
    [InlineData("Time", "PictureBox", 13)]
    [InlineData("Date", "CheckBox", 13)]
    [InlineData("Time", "CheckBox", 13)]
    public async Task EarlyBoundControlUsesItsMeasuredConversion(string statement, string control, long error)
    {
        Control instance = control switch
        {
            "Label" => new VBLabel(),
            "DTPicker" => new VBDTPicker(),
            "Timer" => new VBTimer(),
            "PictureBox" => new VBPictureBox(),
            _ => new VBCheckBox(),
        };
        context.AllocVariable(rootEnv, "ctl", new Vb6Value(instance));
        await Run((control == "Label" ? "ctl.Caption = CStr(Date)\n" : "")
            + $"On Error Resume Next\n{statement} = ctl\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(error)]);
    }

    // VB6 SP6 native and p-code, 2026-12-22 and 2026-12-23: https://github.com/hexide-io/HexIDE/issues/7696.
    // The file lists and VScrollBar are also in docs/vb6-fidelity-oracle/the-date-and-time-statements.md (PR #7837).
    public static IEnumerable<object[]> ControlRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var lateBound in new[] { false, true })
                foreach (var control in new[] { "HScrollBar", "VScrollBar", "ListBox", "OptionButton", "CommandButton",
                    "Frame", "ComboBox", "Image", "PictureBox", "CheckBox", "Timer", "Shape", "Line" })
                    yield return [statement, control, lateBound];
    }

    [Theory]
    [MemberData(nameof(ControlRows))]
    public async Task NewControlDefaultRaises13(string statement, string control, bool lateBound)
    {
        await CheckControl(statement, CreateControl(control), lateBound, "", 13);
    }

    // Text that converts is 70, so the control's default is read, by name too.
    [Theory]
    [InlineData("Date", "Frame", "Caption")]
    [InlineData("Time", "Frame", "Caption")]
    [InlineData("Date", "ComboBox", "Text")]
    [InlineData("Time", "ComboBox", "Text")]
    public async Task EarlyBoundControlWithConvertibleTextRaises70(string statement, string control, string property)
    {
        await CheckControl(statement, CreateControl(control), lateBound: false, $"ctl.{property} = CStr(Date)", 70);
    }

    // These follow the same rule from their own measured defaults. The clock statements themselves weren't measured with them (#7696).
    [Theory]
    [InlineData("Date", "Slider", 13)]
    [InlineData("Time", "FlatScrollBar", 13)]
    [InlineData("Date", "RichTextBox", 13)]
    [InlineData("Time", "MaskEdBox", 13)]
    [InlineData("Date", "MaskEdBox with a date", 70)]
    public async Task ActiveXControlIsReadByItsDefault(string statement, string control, long error)
    {
        foreach (var lateBound in new[] { false, true })
        {
            Control instance = control switch
            {
                "Slider" => new VBSlider(),
                "FlatScrollBar" => new VBFlatScrollBar(),
                "RichTextBox" => new VBRichTextBox(),
                _ => new VBMaskEdBox(),
            };
            debug.Clear();
            await CheckControl(statement, instance, lateBound, control.EndsWith("date") ? "ctl.Text = CStr(Date)" : "", error);
        }
    }

    public static IEnumerable<object[]> FileSystemListRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var lateBound in new[] { false, true })
                foreach (var control in new[] { "Drive", "Dir", "File" })
                    yield return [statement, control, lateBound];
    }

    [Theory]
    [MemberData(nameof(FileSystemListRows))]
    public async Task FileSystemListDefaultRaises13(string statement, string control, bool lateBound)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-clock-");
        try
        {
            var files = new VbFiles { ReadFileSystemDrives = () => [new FileSystemDrive('C', directory.FullName)] };
            files.ChangeDirectory(directory.FullName);
            Control instance = control switch
            {
                "Drive" => new VBDriveListBox(files),
                "Dir" => new VBDirListBox(files),
                _ => new VBFileListBox(files, new Components.ComponentInstance(Components.FileListBoxComponentClass.Instance, "ctl")),
            };
            await CheckControl(statement, instance, lateBound, "", 13);
        }
        finally
        {
            directory.Delete();
        }
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task DirectoryListWithoutACurrentFolderKeepsItsReadRefusal(string statement)
    {
        context.AllocVariable(rootEnv, "ctl", new Vb6Value(new VBDirListBox(new VbFiles())));
        var run = () => Run($"On Error Resume Next\n{statement} = ctl");
        (await run.Should().ThrowAsync<NotImplementedException>())
            .WithMessage("The filesystem list has no current folder*#164*");
    }

    private static Control CreateControl(string control) => control switch
    {
        "Label" => new VBLabel(),
        "ComboBox" => new VBComboBox(),
        "Frame" => new VBFrame(),
        "DTPicker" => new VBDTPicker(),
        "MonthView" => new VBMonthView(),
        "ListBox" => new VBListBox(),
        "CheckBox" => new VBCheckBox(),
        "OptionButton" => new VBOptionButton(),
        "CommandButton" => new VBCommandButton(),
        "HScrollBar" => new VBScrollBar { Orientation = Orientation.Horizontal },
        "VScrollBar" => new VBScrollBar { Orientation = Orientation.Vertical },
        "PictureBox" => new VBPictureBox(),
        "Timer" => new VBTimer(),
        "Image" => new VBImage(),
        "UpDown" => new VBUpDown(),
        "Shape" => new VBShape(),
        "Line" => new VBLine(0, 0, 0, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(control))
    };

    private async Task CheckControl(string statement, Control instance, bool lateBound, string setup, long error)
    {
        context.AllocVariable(rootEnv, "ctl", new Vb6Value(instance));
        await Run($"""
            {setup}
            Dim o As Object
            Set o = ctl
            On Error Resume Next
            {statement} = {(lateBound ? "o" : "ctl")}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    // Every property of a removed control is 735, its default included (docs/vb6-fidelity-oracle/controls-add-and-controls-remove.md).
    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task RemovedControlRaises735(string statement)
    {
        foreach (var instance in new Control[] { new VBCheckBox(), new VBLabel(), new VBTimer() })
        {
            VBProps.SetRemoved(instance, true);
            context.AllocVariable(rootEnv, "ctl", new Vb6Value(instance));
            debug.Clear();
            await Run($"Dim o As Object\nSet o = ctl\nOn Error Resume Next\n{statement} = o\nDebug.Print Err.Number");
            AssertDebugLog([new Vb6Value(735L)]);
        }
    }

    // The zero-argument Sub is in the oracle (PR #7837); the required and Optional arguments were measured in #7696.
    [Theory]
    [InlineData("Date", "ClockValue")]
    [InlineData("Time", "ClockValue")]
    [InlineData("Date", "Object")]
    [InlineData("Time", "Object")]
    public async Task SubDefaultRequiringAnArgumentRaises449(string statement, string declaredType)
    {
        await CheckClassDefault(statement, declaredType, "Sub Value(ByVal index As Long)", "Sub", "", 449, 0);
    }

    [Theory]
    [InlineData("Date", "ClockValue", false)]
    [InlineData("Time", "ClockValue", false)]
    [InlineData("Date", "Object", false)]
    [InlineData("Time", "Object", false)]
    [InlineData("Date", "ClockValue", true)]
    [InlineData("Time", "ClockValue", true)]
    [InlineData("Date", "Object", true)]
    [InlineData("Time", "Object", true)]
    public async Task SubDefaultRunsOnceBeforeRaising13(string statement, string declaredType, bool optional)
    {
        var parameter = optional ? "Optional ByVal index As Long = 7" : "";
        var body = optional ? "Argument = index" : "";
        await CheckClassDefault(statement, declaredType, $"Sub Value({parameter})", "Sub", body, 13, 1, optional ? 7 : 0);
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task FormThroughObjectRaises450(string statement)
    {
        var code = $"Dim o As Object\nSet o = Me\nOn Error Resume Next\n{statement} = o\nDebug.Print Err.Number";
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code, primaryKind: InterpreterModuleKind.Form);
        context.AllocVariable(rootEnv, "Me", Vb6Value.NewObject(vb.NewFormInstance(vb.PrimaryModule)));
        await vb.Execute();
        AssertDebugLog([new Vb6Value(450L)]);
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task CollectionThroughObjectRaises450(string statement)
    {
        await Run($"Dim o As Object\nSet o = New Collection\nOn Error Resume Next\n{statement} = o\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(450L)]);
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    public async Task MissingRaises13(string statement)
    {
        await Run($"""
            Sub Probe(Optional v As Variant)
                On Error Resume Next
                {statement} = v
                Debug.Print Err.Number
            End Sub
            Probe
            """);
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Theory]
    [InlineData("Date", 19)]
    [InlineData("Time", 19)]
    [InlineData("Date", 20)]
    [InlineData("Time", 20)]
    public async Task AutomationIntegerVariantRaises13(string statement, int varType)
    {
        var value = varType == 19 ? Vb6Value.NewAutomationUnsignedLong(45000) : Vb6Value.NewLongLong(45000);
        context.AllocVariable(rootEnv, "v", value.AsVariant());
        await Run($"Dim w As Variant\nw = v\nDebug.Print CLng(VarType(w))\nOn Error Resume Next\n{statement} = w\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value((long)varType), new Vb6Value(13L)]);
    }

    // Property Get: oracle PR #7837. Function: https://github.com/hexide-io/HexIDE/issues/7696 (2026-12-23).
    public static IEnumerable<object[]> DefaultReturningDateRows()
    {
        foreach (var statement in new[] { "Date", "Time" })
            foreach (var declaredType in new[] { "ClockValue", "Object" })
                foreach (var member in new[] { "Property", "Function" })
                    yield return [statement, declaredType, member];
    }

    [Theory]
    [MemberData(nameof(DefaultReturningDateRows))]
    public async Task DefaultRequiringAnArgumentRaises449(string statement, string declaredType, string member)
    {
        var declaration = member == "Property" ? "Property Get" : member;
        await CheckClassDefault(statement, declaredType, $"{declaration} Value(ByVal index As Long) As Date",
            member, "Value = Date", 449, 0);
    }

    [Theory]
    [MemberData(nameof(DefaultReturningDateRows))]
    public async Task DefaultWithAnOptionalArgumentRunsOnceAndReturnsDate(string statement, string declaredType, string member)
    {
        var declaration = member == "Property" ? "Property Get" : member;
        await CheckClassDefault(statement, declaredType, $"{declaration} Value(Optional ByVal index As Long = 7) As Date",
            member, "Argument = index\nValue = Date", 70, 1, 7);
    }

    private async Task CheckClassDefault(string statement, string declaredType, string declaration, string member,
        string body, long error, long reads, long argument = 0)
    {
        await RunClasses($"""
            Dim c As {declaredType}
            Dim instance As New ClockValue
            Set c = instance
            On Error Resume Next
            {statement} = c
            Debug.Print Err.Number
            Debug.Print instance.Reads
            Debug.Print instance.Argument
            """,
            ("ClockValue", $"""
                Public Reads As Long
                Public Argument As Long

                Public {declaration}
                Attribute Value.VB_UserMemId = 0
                Reads = Reads + 1
                {body}
                End {member}
                """));
        AssertDebugLog([new Vb6Value(error), new Vb6Value(reads), new Vb6Value(argument)]);
    }

    // Whole Type: docs/vb6-fidelity-oracle/the-date-and-time-statements.md, the first #7696 section.
    [Theory]
    [InlineData("Date")]
    [InlineData("Time")]
    [InlineData("Date$")]
    [InlineData("Time$")]
    public async Task WholeTypeRaisesCompileError(string statement)
    {
        var run = () => Run($"""
            Private Type ClockValue
                Day As Long
            End Type
            Dim v As ClockValue
            On Error Resume Next
            {statement} = v
            """);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage(
            "*Only user-defined types defined in public object modules can be coerced to or from a variant or passed to late-bound functions");
    }

    [Fact]
    public async Task DateFieldOfATypeRaises70()
    {
        await Run("""
            Private Type ClockValue
                d As Date
            End Type
            Dim u As ClockValue
            u.d = Date
            On Error Resume Next
            Date = u.d
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(70L)]);
    }

    [Theory]
    [MemberData(nameof(MeasuredRows))]
    public async Task MeasuredConversionBeforePermission(string statement, string setup, string value, int error)
    {
        var before = DateTime.Now;
        await Run(setup + $"""
            On Error Resume Next
            {statement} = {value}
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print CDbl(Date)
            Debug.Print CDbl(Time)
            """);
        var after = DateTime.Now;
        debug[0].Should().Be(new Vb6Value((long)error));
        debug[1].Should().Be(new Vb6Value(error == 70 ? "Permission denied" : error == 13 ? "Type mismatch" : "Object variable or With block variable not set"));
        ((double)debug[2].Value!).Should().BeOneOf(before.Date.ToOADate(), after.Date.ToOADate());
        var time = (double)debug[3].Value!;
        // Time reads whole seconds; allow the second containing either end, including midnight.
        var start = Math.Floor(before.TimeOfDay.TotalSeconds) / 86400;
        var end = Math.Floor(after.TimeOfDay.TotalSeconds) / 86400;
        (start <= end ? time >= start && time <= end : time >= start || time <= end).Should().BeTrue();
    }
}
