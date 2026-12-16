using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 native and p-code, measured for oracle PR #7240 and recorded in #7107's slice 1 brief.
public class PrinterObjectTests : BaseVBTestFixture
{
    [Theory]
    [InlineData(false, "Printer")]
    [InlineData(true, "pRiNtEr")]
    public async Task The_library_objects_are_available_with_or_without_Option_Explicit(bool explicitDeclarations, string name)
    {
        await Run((explicitDeclarations ? "Option Explicit\n" : "") + $"""
            Debug.Print TypeName({name})
            Debug.Print TypeName(Printers)
            Debug.Print TypeName(Printers.Count)
            Debug.Print VarType(Printers.Count)
            Debug.Print Printers.Count
            """);
        AssertDebugLog(["Printer", "Object", "Integer", new Vb6Value(2L), new Vb6Value(1)]);
    }

    [Theory]
    [InlineData(true, 11906, 16838)]
    [InlineData(false, 12240, 15840)]
    public async Task The_PDF_device_reads_the_measured_defaults_and_types(bool metric, int width, int height)
    {
        (string Member, string Type, Vb6Value Value)[] defaults =
        [
            ("DeviceName", "String", "PDF"), ("Port", "String", "PDF:"), ("DriverName", "String", "winspool"),
            ("ScaleMode", "Integer", 1), ("ScaleLeft", "Single", new(0f)), ("ScaleTop", "Single", new(0f)),
            ("ScaleWidth", "Single", new((float)width)), ("ScaleHeight", "Single", new((float)height)),
            ("Width", "Long", new((long)width)), ("Height", "Long", new((long)height)),
            ("TwipsPerPixelX", "Single", new(2.4f)), ("TwipsPerPixelY", "Single", new(2.4f)),
            ("CurrentX", "Single", new(0f)), ("CurrentY", "Single", new(0f)), ("Page", "Integer", 1),
            ("FontName", "String", "Arial"), ("FontSize", "Single", new(8.28f)),
            ("FontBold", "Boolean", false), ("FontItalic", "Boolean", false),
            ("FontUnderline", "Boolean", false), ("FontStrikethru", "Boolean", false),
            ("Font.Name", "String", "Arial"), ("Font.Size", "Currency", Vb6Value.NewCurrency(8.28m)),
            ("Font.Bold", "Boolean", false), ("Font.Italic", "Boolean", false),
            ("Font.Charset", "Integer", 0), ("Font.Weight", "Integer", 400),
            ("ForeColor", "Long", new(0L)), ("FillColor", "Long", new(0L)), ("FillStyle", "Integer", 1),
            ("DrawWidth", "Integer", 1), ("DrawStyle", "Integer", 0), ("DrawMode", "Integer", 13),
            ("FontTransparent", "Boolean", true), ("Orientation", "Integer", 1), ("PaperSize", "Integer", metric ? 9 : 1),
            ("Copies", "Integer", 1), ("ColorMode", "Integer", 2), ("Duplex", "Integer", 0),
            ("PrintQuality", "Integer", 600), ("PaperBin", "Integer", 15), ("Zoom", "Long", new(0L)),
            ("TrackDefault", "Boolean", true),
        ];
        var code = string.Join('\n', defaults.Select(row =>
            $"Debug.Print TypeName(Printer.{row.Member}), Printer.{row.Member}"));
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code)
        {
            PrinterRegion = new System.Globalization.RegionInfo(metric ? "DE" : "US"),
        };
        await vb.Execute();
        AssertDebugLog(defaults.SelectMany(row => new Vb6Value[] { row.Type, row.Value }).ToList());
    }

    [Fact]
    public async Task The_Font_is_one_object_for_the_life_of_its_printer()
    {
        await Run("""
            Debug.Print TypeName(Printer.Font)
            Debug.Print Printer.Font Is Printer.Font
            """);
        AssertDebugLog(["Font", true]);
    }

    [Fact]
    public async Task Printers_assigned_to_an_Object_keeps_its_measured_Count_type()
    {
        await Run("""
            Dim devices As Object
            Set devices = Printers
            Debug.Print TypeName(devices), TypeName(devices.Count), devices.Count
            Debug.Print TypeName(devices(0)), devices(0).DeviceName
            """);
        AssertDebugLog(["Object", "Integer", new Vb6Value(1), "Printer", "PDF"]);
    }

    [Fact]
    public async Task Default_Item_and_For_Each_give_fresh_objects_for_the_one_device()
    {
        await Run("""
            Debug.Print TypeName(Printers(0)), Printers(0).DeviceName
            Debug.Print TypeName(Printers.Item(0)), Printers.Item(0).DeviceName
            Debug.Print Printer Is Printers(0)
            Debug.Print Printers(0) Is Printers(0)
            Dim p As Printer
            For Each p In Printers
                Debug.Print TypeName(p), p.DeviceName, p Is Printer
            Next
            """);
        AssertDebugLog(["Printer", "PDF", "Printer", "PDF", false, false, "Printer", "PDF", false]);
    }

    [Theory]
    [InlineData("Printers.Count", 9)]
    [InlineData("-1", 9)]
    [InlineData("1.5", 9)]
    [InlineData("2.5", 9)]
    [InlineData("\"2\"", 9)]
    [InlineData("\"Microsoft Print to PDF\"", 13)]
    // In range after the conversion: VB6 read Printers(1.5) and Printers("2") as Printers(2) (oracle PR #7240).
    [InlineData("0.4", 0)]
    [InlineData("\"0\"", 0)]
    public async Task An_index_is_converted_before_checking_the_one_devices_bounds(string index, long error)
    {
        await Run($"""
            On Error Resume Next
            Dim p As Object
            Set p = Printers({index})
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(error)]);
    }

    [Fact]
    public async Task Set_Printer_accepts_a_collection_item_and_its_next_read_still_differs_from_a_fresh_item()
    {
        await Run("""
            Option Explicit
            On Error Resume Next
            Set Printer = Printers(0)
            Debug.Print Err.Number, Printer Is Printers(0)
            """);
        AssertDebugLog([new(0L), false]);
    }

    [Fact]
    public async Task Set_Printer_accepts_a_printer_held_in_a_variable()
    {
        // Whether Printer Is chosen afterwards was not measured, so it is not pinned here.
        await Run("""
            Dim chosen As Object
            Set chosen = Printers(0)
            Set Printer = chosen
            Debug.Print Printer.DeviceName
            """);
        AssertDebugLog(["PDF"]);
    }

    [Fact]
    public async Task Set_Printer_to_Nothing_is_91_and_leaves_it_unchanged()
    {
        await Run("""
            On Error Resume Next
            Set Printer = Nothing
            Debug.Print Err.Number, Printer.DeviceName
            """);
        AssertDebugLog([new(91L), "PDF"]);
    }

    [Fact]
    public async Task Set_Printer_to_a_form_held_in_an_Object_is_13()
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, """
            Dim f As Object
            Set f = Me
            On Error Resume Next
            Set Printer = f
            Debug.Print Err.Number
            """, primaryKind: InterpreterModuleKind.Form);
        context.AllocVariable(rootEnv, "Me", Vb6Value.NewObject(vb.NewFormInstance(vb.PrimaryModule)));
        await vb.Execute();
        AssertDebugLog([new(13L)]);
    }

    [Theory]
    [InlineData("DeviceName", "\"changed\"")]
    [InlineData("DriverName", "\"changed\"")]
    [InlineData("Port", "\"changed\"")]
    [InlineData("Page", "2")]
    [InlineData("TwipsPerPixelX", "1")]
    [InlineData("hDC", "0")]
    public async Task Writing_a_measured_read_only_member_through_Object_is_383(string member, string value)
    {
        await Run($"""
            On Error Resume Next
            Dim p As Object
            Set p = Printer
            p.{member.ToLowerInvariant()} = {value}
            Debug.Print Err.Number, Err.Description
            """);
        AssertDebugLog([new(383L), $"'{member}' property is read-only"]);
    }

    [Theory]
    [InlineData("Printer.Print", "Print", 7107)]
    [InlineData("Printer.Print \"x\"", "Print", 7107)]
    [InlineData("Printer.Print ; Tab(3); \"x\",", "Print", 7107)]
    [InlineData("With Printer\n    .Print \"x\"\nEnd With", "Print", 7107)]
    [InlineData("Printer.NewPage", "NewPage", 7107)]
    [InlineData("Printer.PSet (1, 2)", "PSet", 7107)]
    [InlineData("Printer.Line (1, 2)-(3, 4)", "Line", 7107)]
    [InlineData("Printer.Circle (1, 2), 3", "Circle", 7107)]
    [InlineData("Printer.PaintPicture Nothing, 0, 0", "PaintPicture", 7107)]
    [InlineData("Debug.Print Printer.TextWidth(\"x\")", "TextWidth", 7107)]
    [InlineData("Debug.Print Printer.TextHeight(\"x\")", "TextHeight", 7107)]
    [InlineData("Printer.Scale (0, 0)-(10, 10)", "Scale", 7107)]
    [InlineData("Debug.Print Printer.ScaleX(1)", "ScaleX", 7107)]
    [InlineData("Debug.Print Printer.ScaleY(1)", "ScaleY", 7107)]
    [InlineData("Printer.FontSize = 12", "FontSize", 7107)]
    [InlineData("Printer.Font.Name = \"Courier New\"", "Font.Name", 7107)]
    [InlineData("Set Printer.Font = Printer.Font", "Font", 7107)]
    [InlineData("Printer.TwipsPerPixelY = 1", "TwipsPerPixelY", 7107)]
    [InlineData("Debug.Print Printer.hDC", "hDC", 6383)]
    [InlineData("Debug.Print Printer.P", "P", 7107)]
    public async Task Unimplemented_printer_members_name_their_issue(string statement, string member, int issue)
    {
        var run = () => Run($"On Error Resume Next\n{statement}\nDebug.Print \"continued\"");
        (await run.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should()
            .ContainEquivalentOf($"Printer.{member}").And.Contain($"#{issue}");
        debug.Should().BeEmpty();
    }

    [Theory]
    [InlineData("EndDoc")]
    [InlineData("KillDoc")]
    public async Task Ending_an_empty_document_leaves_the_page_and_position_alone(string method)
    {
        await Run($"""
            On Error Resume Next
            Printer.{method}
            Debug.Print Err.Number, Printer.Page, Printer.CurrentX, Printer.CurrentY
            """);
        AssertDebugLog([new(0L), new(1), new(0f), new(0f)]);
    }
}
