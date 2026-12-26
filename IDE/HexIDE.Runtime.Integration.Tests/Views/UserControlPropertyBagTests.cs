using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // vb6.exe SP6 F5, 2026-11-23: https://github.com/hexide-io/HexIDE/issues/4741.
    [AvaloniaTheory]
    [InlineData("5", "Integer", "5")]
    [InlineData("-32768", "Integer", "-32768")]
    [InlineData("32768", "Long", "32768")]
    [InlineData("-32769", "Long", "-32769")]
    [InlineData("-2147483648", "Long", "-2147483648")]
    [InlineData("2147483648", "Double", "2147483648")]
    [InlineData("999999999999999", "Double", "999999999999999")]
    [InlineData("-999999999999999", "Double", "-999999999999999")]
    [InlineData("1000000000000000", "Decimal", "1000000000000000")]
    [InlineData("-1000000000000000", "Decimal", "-1000000000000000")]
    [InlineData("79228162514264337593543950335", "Decimal", "79228162514264337593543950335")]
    [InlineData("79228162514264337593543950336", "Double", "7.922816251426434E+28")]
    [InlineData("9999999.", "Single", "9999999")]
    [InlineData("8388609.", "Single", "8388609")]
    [InlineData("1.5E+3", "Single", "1500")]
    [InlineData("1e5", "Single", "100000")]
    [InlineData("10000000.", "Double", "10000000")]
    [InlineData("16777216.", "Double", "16777216")]
    [InlineData("1E+14", "Double", "100000000000000")]
    [InlineData("1E+15", "Decimal", "1000000000000000")]
    [InlineData("1E+28", "Decimal", "10000000000000000000000000000")]
    [InlineData("0.0001", "Currency", "0.0001")]
    [InlineData("10000000.5", "Currency", "10000000.5")]
    [InlineData("0.00015", "Decimal", "0.00015")]
    [InlineData("37623.1702083333", "Decimal", "37623.1702083333")]
    [InlineData("&HFFFF", "Long", "65535")]
    [InlineData("&HFFFFFFFF", "Integer", "-1")]
    [InlineData("&H8000000F&", "Long", "-2147483633")]
    [InlineData("&HFF&", "Integer", "255")]
    [InlineData("&O177777", "Long", "65535")]
    [InlineData("-0", "Integer", "0")]
    [InlineData("1.0", "Single", "1")]
    [InlineData("1.00000", "Single", "1")]
    [InlineData("1.5E1", "Single", "15")]
    [InlineData("1D+3", "Single", "1000")]
    [InlineData("1E+300", "Double", "1E+300")]
    [InlineData("1.50", "Currency", "1.5")]
    [InlineData("-1.5E-3", "Currency", "-0.0015")]
    [InlineData("922337203685477.5807", "Currency", "922337203685477.5807")]
    [InlineData("1.23456", "Decimal", "1.23456")]
    [InlineData("1.5E-4", "Decimal", "0.00015")]
    [InlineData("922337203685478.5", "Decimal", "922337203685478.5")]
    [InlineData("1E-30", "Double", "1E-30")]
    [InlineData("0.0", "Currency", "0")]
    [InlineData("0.00", "Currency", "0")]
    [InlineData("-0.0", "Currency", "0")]
    [InlineData("0.", "Single", "0")]
    [InlineData("-1  'True", "Integer", "-1")]
    [InlineData("5 'comment", "Integer", "5")]
    public void UserControl_bag_reads_saved_numeric_types(string text, string type, string value)
    {
        using var run = BagRun("N1 = " + text, "v = PropBag.ReadProperty(\"N1\")\nDebug.Print TypeName(v)\nDebug.Print v");
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed[0].Should().Be(new Vb6Value(type));
        // Compare numbers, avoiding a claim about VB6's display precision.
        var actual = run.Lib.Printed[1];
        if (type == "Double")
            System.Convert.ToDouble(actual.Value, System.Globalization.CultureInfo.InvariantCulture).Should()
                .Be(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
        else
            System.Convert.ToDecimal(actual.Value, System.Globalization.CultureInfo.InvariantCulture).Should()
                .Be(decimal.Parse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture));
    }

    [AvaloniaTheory]
    [InlineData("+5")]
    [InlineData("1#")]
    [InlineData("1!")]
    [InlineData("1@")]
    [InlineData("True")]
    [InlineData("abc")]
    [InlineData("1,5")]
    [InlineData("&H100000000")]
    [InlineData("-&H10")]
    [InlineData("")]
    public void UserControl_bag_omits_refused_text(string text)
    {
        using var run = BagRun("N1 = " + text, "On Error Resume Next\nDebug.Print PropBag.ReadProperty(\"N1\")\nDebug.Print Err.Number");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(327L));
    }

    // The /make refusal for an open quote is measured in docs/vb6-fidelity-oracle/a-usercontrols-own-propertybag.md (#4741, #7916).
    [AvaloniaFact]
    public void UserControl_bag_refuses_an_unterminated_string()
    {
        Action load = () =>
        {
            using var run = BagRun("N1 = \"abc", "On Error Resume Next\nDebug.Print PropBag.ReadProperty(\"N1\")\nDebug.Print Err.Number");
        };
        load.Should().Throw<InvalidOperationException>()
            .WithMessage("Failed to parse form file: Line 11: Property N1 in uc1 could not be loaded.");
    }

    [AvaloniaTheory]
    [InlineData("Height")]
    [InlineData("Left")]
    [InlineData("Top")]
    [InlineData("Width")]
    [InlineData("TabIndex")]
    [InlineData("Index")]
    [InlineData("Tag")]
    [InlineData("Visible")]
    [InlineData("ToolTipText")]
    [InlineData("TabStop")]
    [InlineData("CausesValidation")]
    [InlineData("DragMode")]
    [InlineData("HelpContextID")]
    [InlineData("WhatsThisHelpID")]
    [InlineData("Name")]
    public void UserControl_bag_excludes_extender_names(string name)
    {
        // A saved Tag needs quotes (#4988, more-texts-a-frm-line-can-hold.md).
        var text = name == "Tag" ? "\"q\"" : "0";
        using var run = BagRun($"{name} = {text}", $"On Error Resume Next\nDebug.Print PropBag.ReadProperty(\"{name}\")\nDebug.Print Err.Number");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(327L));
    }

    [AvaloniaTheory]
    [InlineData("\"a\" \"b\"", "a")]
    [InlineData("\"x\" 'comment", "x")]
    [InlineData("\" a \"", " a ")]
    [InlineData("\"a\"\"b\"", "a\"b")]
    public void UserControl_bag_reads_quoted_text(string text, string expected)
    {
        using var run = BagRun("S1 = " + text, "v = PropBag.ReadProperty(\"S1\")\nDebug.Print TypeName(v)\nDebug.Print v");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("String"), new Vb6Value(expected));
    }

    [AvaloniaTheory]
    [InlineData("N1 = 5\nN1 = 9", "PropBag.ReadProperty(\"n1\")", "Integer", "5")]
    [InlineData("N1 = 5", "PropBag.ReadProperty(\"N1\", \"9\")", "Integer", "5")]
    [InlineData("N1 = 5", "PropBag.ReadProperty(\"N1\", 9.5)", "Integer", "5")]
    [InlineData("S4 = \"12\"", "PropBag.ReadProperty(\"S4\", 0)", "String", "12")]
    [InlineData("B1 = -1", "PropBag.ReadProperty(\"B1\", False)", "Integer", "-1")]
    [InlineData("", "PropBag.ReadProperty(\"U1\", 7)", "Integer", "7")]
    [InlineData("", "PropBag.ReadProperty(\"U1\", \"x\")", "String", "x")]
    [InlineData("", "PropBag.ReadProperty(\"U1\", Empty)", "Empty", "")]
    [InlineData("_ExtentX = 2646", "PropBag.ReadProperty(\"_ExtentX\")", "Integer", "2646")]
    [InlineData("_ExtentY = 2646", "PropBag.ReadProperty(\"_ExtentY\")", "Integer", "2646")]
    public void UserControl_bag_reads_names_and_defaults(string lines, string expression, string type, string value)
    {
        using var run = BagRun(lines, $"v = {expression}\nDebug.Print TypeName(v)\nDebug.Print CStr(v)");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(type), new Vb6Value(value));
    }

    [AvaloniaTheory]
    [InlineData("Debug.Print PropBag.ReadProperty(\"U1\")", 327, "Data value named 'U1' not found")]
    [InlineData("PropBag.WriteProperty \"N1\", 9", 425, "Invalid object use")]
    [InlineData("v = PropBag.Contents", 70, "Permission denied")]
    [InlineData("PropBag.Contents = Empty", 70, "Permission denied")]
    public void UserControl_bag_reports_measured_errors(string statement, int number, string description)
    {
        using var run = BagRun("N1 = 5", $"On Error Resume Next\n{statement}\nDebug.Print Err.Number\nDebug.Print Err.Description\nDebug.Print PropBag.ReadProperty(\"N1\")");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value((long)number), new Vb6Value(description), new Vb6Value(5));
    }

    [AvaloniaFact]
    public void UserControl_bag_has_PropertyBag_typename()
    {
        using var run = BagRun("", "Debug.Print TypeName(PropBag)");
        run.Lib.Printed.Should().Equal(new Vb6Value("PropertyBag"));
    }

    // #6800 measured ReadProperties receiving the live template's WriteProperties value.
    [AvaloniaFact]
    public async System.Threading.Tasks.Task UserControl_bag_loaded_element_reads_the_value_written_by_the_template()
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 1, extra: "Index = 0\nN1 = 0"), controlCode: """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print CStr(PropBag.ReadProperty("N1"))
            End Sub
            Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
                PropBag.WriteProperty "N1", 5&
            End Sub
            """);
        await run.Code("Load uc1(1)");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("0"), new Vb6Value("5"));
    }

    // VB6 SP6 native and p-code, https://github.com/hexide-io/HexIDE/issues/6800 (oracle PRs #6854 and #6857).
    [AvaloniaTheory]
    [InlineData("5", "Integer", "v = 5")]
    [InlineData("5&", "Long", "v = 5&")]
    [InlineData("\"changed\"", "String", "v = \"changed\"")]
    [InlineData("True", "Boolean", "v = True")]
    [InlineData("1.5!", "Single", "v = 1.5!")]
    [InlineData("1.5#", "Double", "v = 1.5#")]
    [InlineData("1.5@", "Currency", "v = 1.5@")]
    [InlineData("#1/2/2000#", "Date", "v = #1/2/2000#")]
    [InlineData("CByte(7)", "Integer", "v = 7")]
    [InlineData("Empty", "String", "v = \"\"")]
    [InlineData("Null", "Null", "IsNull(v)")]
    public async Task Loaded_UserControl_bag_preserves_measured_values(string written, string type, string matches)
    {
        using var run = LoadBagRun($"PropBag.WriteProperty \"Value\", {written}", $"""
            v = PropBag.ReadProperty("Value")
            Debug.Print TypeName(v)
            Debug.Print {matches}
            """);
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(type), new Vb6Value(true));
    }

    [AvaloniaTheory]
    [InlineData("PropBag.WriteProperty \"Value\", Nothing", 0)]
    [InlineData("PropBag.WriteProperty \"Value\", 5, 5", 0)]
    [InlineData("PropBag.WriteProperty \"Value\", \"same\", \"same\"", 0)]
    [InlineData("PropBag.WriteProperty \"Value\", True, True", 0)]
    [InlineData("PropBag.WriteProperty \"Value\", Array(1, \"two\", 3.5)", 328)]
    [InlineData("PropBag.WriteProperty \"Other\", 5", 0)]
    public async Task Loaded_UserControl_bag_uses_the_read_default_or_raises_327(string write, int writeError)
    {
        using var run = LoadBagRun($"On Error Resume Next\n{write}\nDebug.Print Err.Number\nErr.Clear", """
            On Error Resume Next
            v = PropBag.ReadProperty("Value")
            Debug.Print Err.Number
            Err.Clear
            Debug.Print PropBag.ReadProperty("Value", "fallback")
            """);
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value((long)writeError), new Vb6Value(327L), new Vb6Value("fallback"));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Loaded_UserControl_bag_raises_5_for_an_empty_name(bool writing)
    {
        const string write = "On Error Resume Next\nPropBag.WriteProperty \"\", 6\nDebug.Print Err.Number";
        const string read = "On Error Resume Next\nv = PropBag.ReadProperty(\"\", 0)\nDebug.Print Err.Number";
        using var run = LoadBagRun(writing ? write : "PropBag.WriteProperty \"Value\", 6", writing ? "" : read);
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(5L));
    }

    [AvaloniaTheory]
    [InlineData("5", "5")]
    [InlineData("True", "True")]
    public async Task Loaded_UserControl_bag_writes_names_in_their_string_form(string name, string key)
    {
        using var run = LoadBagRun($"PropBag.WriteProperty {name}, 6", $"Debug.Print PropBag.ReadProperty(\"{key}\")");
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(6));
    }

    [AvaloniaTheory]
    [InlineData("2", "Integer", "v = 2")]
    [InlineData("\"two\"", "String", "v = \"two\"")]
    public async Task Loaded_UserControl_bag_reads_the_last_write(string last, string type, string matches)
    {
        using var run = LoadBagRun($"PropBag.WriteProperty \"Dup\", 1\nPropBag.WriteProperty \"Dup\", {last}", $"""
            v = PropBag.ReadProperty("Dup")
            Debug.Print TypeName(v)
            Debug.Print {matches}
            """);
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(type), new Vb6Value(true));
    }

    [AvaloniaTheory]
    [InlineData("\"Value\"")]
    [InlineData("\"Value\", 0")]
    public async Task Loaded_UserControl_bag_raises_425_for_a_read_while_writing(string arguments)
    {
        using var run = LoadBagRun($"""
            PropBag.WriteProperty "Value", 5
            On Error Resume Next
            Dim v As Variant
            v = PropBag.ReadProperty({arguments})
            Debug.Print Err.Number
            Err.Clear
            """, "Debug.Print PropBag.ReadProperty(\"Value\")");
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(425L), new Vb6Value(5));
    }

    [AvaloniaTheory]
    [InlineData("CDec(5)")]
    [InlineData("CVErr(5)")]
    [InlineData("original", "Set original = New Collection")]
    [InlineData("5, CDec(5)")]
    [InlineData("5, CVErr(5)")]
    [InlineData("5, original", "Set original = New Collection")]
    public async Task Loaded_UserControl_bag_refuses_unmeasured_values_and_defaults(string arguments, string setup = "")
    {
        using var run = LoadBagRun($"Dim original As Object\n{setup}\nPropBag.WriteProperty \"Value\", {arguments}", "");
        Func<Task> load = () => LoadChangedBag(run);
        await load.Should().ThrowExactlyAsync<NotImplementedException>()
            .WithMessage("UserControl PropertyBag use during Load is unmeasured (#6848)");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Loaded_UserControl_bag_copies_a_StdFont_at_write_time(bool changeAfterWrite)
    {
        using var run = LoadBagRun("""
            Set Original = New StdFont
            Original.Name = "Arial"
            Original.Size = 12
            Original.Bold = True
            Original.Underline = True
            Original.Strikethrough = True
            PropBag.WriteProperty "Value", Original
            """ + (changeAfterWrite ? "\nOriginal.Name = \"Courier New\"\nOriginal.Bold = False" : ""), """
            Set v = PropBag.ReadProperty("Value")
            Set source = Form1.uc1(0).Original
            Debug.Print v Is source
            Debug.Print TypeName(v)
            Debug.Print v.Name
            Debug.Print v.Size = 12
            Debug.Print v.Bold
            Debug.Print v.Italic
            Debug.Print v.Underline
            Debug.Print v.Strikethrough
            Debug.Print v.Weight = 700
            Debug.Print v.Charset = 0
            v.Bold = False
            Debug.Print source.Bold
            source.Italic = True
            Debug.Print v.Italic
            """, "Public Original As Object");
        await LoadChangedBag(run);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(false), new Vb6Value("Font"), new Vb6Value("Arial"),
            new Vb6Value(true), new Vb6Value(true), new Vb6Value(false), new Vb6Value(true), new Vb6Value(true),
            new Vb6Value(true), new Vb6Value(true), new Vb6Value(!changeAfterWrite), new Vb6Value(false));
    }

    [AvaloniaFact]
    public async Task Loaded_UserControl_bag_can_install_a_copy_of_the_templates_own_Font()
    {
        using var run = LoadBagRun("PropBag.WriteProperty \"Value\", UserControl.Font", """
            Set v = PropBag.ReadProperty("Value")
            Debug.Print v.Name
            Debug.Print v.Size = 12
            Debug.Print v Is Form1.uc1(0).OwnFont
            Set UserControl.Font = v
            Debug.Print UserControl.Font Is v
            UserControl.Font.Bold = True
            Debug.Print v.Bold
            Set source = Form1.uc1(0).OwnFont
            Debug.Print source.Bold
            """, """
            Public Sub ChangeFont()
                UserControl.Font.Name = "Arial"
                UserControl.Font.Size = 12
            End Sub
            Public Property Get OwnFont() As Object
                Set OwnFont = UserControl.Font
            End Property
            """);
        await LoadChangedBag(run, "uc1(0).ChangeFont");
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("Arial"), new Vb6Value(true), new Vb6Value(false),
            new Vb6Value(true), new Vb6Value(true), new Vb6Value(false));
    }

    [AvaloniaFact]
    public async Task Loaded_UserControl_bag_copies_a_bitmap_picture()
    {
        var folder = Directory.CreateTempSubdirectory("usercontrol-bag-");
        try
        {
            var input = Path.Combine(folder.FullName, "input.bmp");
            var output = Path.Combine(folder.FullName, "output.bmp");
            File.WriteAllBytes(input, SavePictureTests.Fixture("x24.bmp"));
            using var run = LoadBagRun($"Set Original = LoadPicture(\"{input}\")\nPropBag.WriteProperty \"Value\", Original", $"""
                Set v = PropBag.ReadProperty("Value")
                Set source = Form1.uc1(0).Original
                Debug.Print v Is source
                Debug.Print v.Type
                Debug.Print v.Width = source.Width
                Debug.Print v.Height = source.Height
                SavePicture v, "{output}"
                """, "Public Original As Object");
            await LoadChangedBag(run);
            run.Faults.Should().BeEmpty();
            run.RunTimeErrors.Should().BeEmpty();
            run.Lib.Printed.Should().Equal(new Vb6Value(false), new Vb6Value(1), new Vb6Value(true), new Vb6Value(true));
            File.ReadAllBytes(output).Should().Equal(SavePictureTests.Fixture("o_x24.bmp.out"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static Run LoadBagRun(string write, string read, string members = "") => new("", blocks: ArrayBlock, controlCode: $$"""
        Private changedAtRunTime As Boolean
        {{members}}
        Public Property Let Changed(ByVal NewValue As Boolean)
            changedAtRunTime = NewValue
            PropertyChanged "Changed"
        End Property
        Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
            If Not Ambient.UserMode Then Exit Sub
            If Not changedAtRunTime Then Exit Sub
            {{write}}
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            If Extender.Index <> 1 Then Exit Sub
            Dim v As Variant
            Dim source As Object
            {{read}}
        End Sub
        """);

    private static Task LoadChangedBag(Run run, string setup = "") =>
        run.Code($"uc1(0).Changed = True\n{setup}\nLoad uc1(1)");

    private const string SavedFont = """
        BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}
            Name = "Arial"
            Size = 12
            Charset = 0
            Weight = 700
            Underline = 0 'False
            Italic = -1 'True
            Strikethrough = 0 'False
        EndProperty
        """;

    // VB6 SP6 native, p-code and IDE: docs/vb6-fidelity-oracle/a-usercontrols-own-propertybag.md#a-font-block (#5533).
    [AvaloniaTheory]
    [InlineData("Font")]
    [InlineData("FONT")]
    public void UserControl_bag_reads_the_saved_Font(string name)
    {
        using var run = BagRun(SavedFont, $"""
            Set v = PropBag.ReadProperty("{name}")
            Debug.Print IsObject(v)
            Debug.Print TypeName(v)
            Debug.Print v.Name
            Debug.Print CDec(v.Size)
            Debug.Print v.Bold
            Debug.Print v.Italic
            Debug.Print v.Underline
            Debug.Print v.Strikethrough
            Debug.Print CDec(v.Weight)
            Debug.Print CDec(v.Charset)
            """);
        run.Faults.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(true), new Vb6Value("Font"), new Vb6Value("Arial"),
            Vb6Value.NewDecimal(12m), new Vb6Value(true), new Vb6Value(true), new Vb6Value(false),
            new Vb6Value(false), Vb6Value.NewDecimal(700m), Vb6Value.NewDecimal(0m));
    }

    // Standalone persistence of a Font read from a .frm block is unmeasured (#5533).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Standalone_bag_refuses_to_write_a_UserControl_Font(bool readMember)
    {
        using var run = BagRun(SavedFont,
            "Dim target As New PropertyBag\nSet v = PropBag.ReadProperty(\"Font\")\n"
            + (readMember ? "Debug.Print v.Name\n" : "Debug.Print \"before write\"\n")
            + "target.WriteProperty \"Font\", v");
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Be("PropertyBag StdFont stream or realization is unmeasured (#4741)");
        run.Lib.Printed.Should().Equal(new Vb6Value(readMember ? "Arial" : "before write"));
    }

    [AvaloniaTheory]
    [InlineData("N1 = \"Form1.frx\":0000")]
    [InlineData("BeginProperty Other\nName = \"Arial\"\nEndProperty")]
    [InlineData("BeginProperty Font\nName = \"Arial\"\nEndProperty")]
    public void UserControl_bag_refuses_unmeasured_saved_shapes(string lines)
    {
        var name = lines.StartsWith("BeginProperty Font", System.StringComparison.Ordinal) ? "Font"
            : lines.StartsWith("BeginProperty Other", System.StringComparison.Ordinal) ? "Other" : "N1";
        using var run = BagRun(lines, $"Debug.Print PropBag.ReadProperty(\"{name}\")");
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Contain("#4741");
    }

    [AvaloniaTheory]
    [InlineData("v = PropBag.ReadProperty()")]
    [InlineData("v = PropBag.ReadProperty(\"N1\", 1, 2)")]
    [InlineData("v = PropBag.ReadProperty(5)")]
    [InlineData("PropBag.WriteProperty \"N1\"")]
    [InlineData("PropBag.WriteProperty 5, 1")]
    public void UserControl_bag_refuses_unmeasured_calls(string statement)
    {
        using var run = BagRun("N1 = 5", statement);
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Contain("#4741");
    }

    [AvaloniaTheory]
    [InlineData("PropBag.Foo")]
    [InlineData("v = PropBag.Foo")]
    [InlineData("PropBag.Foo = 1")]
    public void UserControl_bag_unknown_member_is_a_compile_error(string statement)
    {
        using var run = BagRun("", statement);
        run.CompileErrors.Should().ContainSingle().Which.Message.Should().Contain("Method or data member not found");
    }

    // Regression guard: designer-data leniency must not reach executable code (passes on main).
    [AvaloniaFact]
    public void UserControl_bag_does_not_hide_an_unterminated_string_in_code()
    {
        var act = () => BagRun("N1 = 5", "Debug.Print \"abc");
        act.Should().Throw<VBCompileErrorException>().WithMessage("*Syntax error*");
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task UserControl_bag_does_not_raise_WriteProperties_on_unload()
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 0, extra: "N1 = 5"), controlCode:
            "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print PropBag.ReadProperty(\"N1\")\nEnd Sub\n"
            + "Private Sub UserControl_WriteProperties(PropBag As PropertyBag)\nDebug.Print \"write\"\nEnd Sub\n");
        await run.Context.UnloadAsync(1);
        run.Lib.Printed.Should().Equal(new Vb6Value(5));
    }

    // A saved file indents the line after an unterminated string, here the block's End (#4741's review).
    [AvaloniaFact]
    public void UserControl_bag_refuses_an_unterminated_string_before_an_indented_End()
    {
        Action load = () =>
        {
            using var run = new Run("", blocks: "Begin P.Dial uc1\n   Height = 375\n   Width = 1200\n   Top = 0\n   Left = 120\n"
                + "   TabIndex = 0\n   N1 = \"abc\n   End\n",
                controlCode: "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print PropBag.ReadProperty(\"N1\", \"omitted\")\nEnd Sub\n");
        };
        load.Should().Throw<InvalidOperationException>()
            .WithMessage("Failed to parse form file: Line 11: Property N1 in uc1 could not be loaded.");
    }

    private static Run BagRun(string lines, string code) => new("", blocks: Block("P.Dial", "uc1", 0, extra: lines),
        controlCode: "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDim v As Variant\n" + code + "\nEnd Sub\n",
        frxBlobs: new System.Collections.Generic.Dictionary<int, byte[]> { [0] = [0] });
}
