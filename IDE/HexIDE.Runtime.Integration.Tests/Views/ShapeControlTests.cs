using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/issues/8351.
public class ShapeControlTests
{
    internal static string Form(string controls) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 1500
           ClientWidth = 1800
        {controls}
        End
        Attribute VB_Name = "Form1"
        """;

    internal static string Shape(string properties = "") => $"""
        Begin VB.Shape Shape1
           Left = 600
           Top = 300
           Width = 600
           Height = 600
        {properties}
        End
        """;

    private static readonly (string Name, string Type, long Default, long Changed)[] Members =
    [
        ("BackColor", "Long", -2147483643, 255),
        ("BackStyle", "Integer", 0, 1),
        ("BorderColor", "Long", -2147483640, 255),
        ("BorderStyle", "Integer", 1, 6),
        ("BorderWidth", "Integer", 1, 8192),
        ("FillColor", "Long", 0, 255),
        ("FillStyle", "Integer", 1, 0),
        ("DrawMode", "Integer", 13, 7),
    ];

    public static TheoryData<string, bool, string, long, int> Assignments()
    {
        var rows = new TheoryData<string, bool, string, long, int>();
        foreach (var late in new[] { false, true })
        {
            foreach (var member in Members)
            {
                var (name, type, _, changed) = member;
                if (type == "Long")
                {
                    rows.Add(name, late, "vbRed", 255, 0);
                    rows.Add(name, late, "&H80000005&", -2147483643, 0);
                    foreach (var refused in new[] { "-1", "&H80000019", "&H3000000" })
                        rows.Add(name, late, refused, changed, 380);
                    rows.Add(name, late, "4294967295#", changed, 6);
                }
                else
                {
                    foreach (var refused in name switch
                    {
                        "BackStyle" => new[] { "-1", "2", "1.5", "True" },
                        "BorderStyle" => new[] { "-1", "7" },
                        "BorderWidth" => new[] { "0", "-1", "8193", "32767" },
                        "FillStyle" => new[] { "-1", "8" },
                        _ => new[] { "0", "17" },
                    })
                        rows.Add(name, late, refused, changed, 380);
                    rows.Add(name, late, "32768", changed, 6);
                }
                rows.Add(name, late, "\"x\"", changed, 13);
            }

            rows.Add("BackStyle", late, "0.5", 0, 0);
            rows.Add("BackStyle", late, "Empty", 0, 0);
            rows.Add("BorderStyle", late, "\"3\"", 3, 0);
            rows.Add("BorderWidth", late, "2.5", 2, 0);
            rows.Add("FillStyle", late, "1.5", 2, 0);
            rows.Add("DrawMode", late, "1", 1, 0);
            rows.Add("DrawMode", late, "16", 16, 0);
            rows.Add("FillStyle", late, "7", 7, 0);
            rows.Add("BorderStyle", late, "0", 0, 0);
        }
        return rows;
    }

    [AvaloniaTheory]
    [InlineData("Form1.Shape1", 94)]
    [InlineData("c", 13)]
    public void Null_uses_the_receivers_binding_and_leaves_FillStyle_alone(string receiver, int error)
    {
        var (log, errors) = ControlsAddTests.Run($"""
            Dim c As Object
            Set c = Shape1
            On Error Resume Next
            {receiver}.FillStyle = Null
            Debug.Print Err.Number & ":" & {receiver}.FillStyle
            """, "", Form(Shape()));
        errors.Should().BeEmpty();
        log.Should().Equal($"{error}:1");
    }

    [AvaloniaTheory]
    [InlineData(8193)]
    [InlineData(32767)]
    public async Task The_Shape_width_limit_does_not_apply_to_Line(int width)
    {
        var log = await Run($"Line1.BorderWidth = {width}\nDebug.Print Line1.BorderWidth",
            "Begin VB.Line Line1\nEnd");
        log.Should().ContainSingle().Which.Value.Should().Be(width);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Assignments))]
    public async Task Stores_convert_before_validation_and_refusal_keeps_the_old_value(
        string member, bool late, string input, long expected, int error)
    {
        var changed = Members.Single(p => p.Name == member).Changed;
        var receiver = late ? "c" : "Shape1";
        var log = await Run($"""
            {(late ? "Dim c As Object : Set c = Shape1" : "")}
            {receiver}.{member} = {changed}
            On Error Resume Next
            {receiver}.{member} = {input}
            Debug.Print Err.Number
            Debug.Print {receiver}.{member}
            """);

        log.Select(v => Convert.ToInt64(v.Value)).Should().Equal(error, expected);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_member_reads_its_typed_default_and_a_store_leaves_the_other_seven_alone(bool late)
    {
        var receiver = late ? "c" : "Shape1";
        var prefix = late ? "Dim c As Object : Set c = Shape1\n" : "";
        var reads = string.Join("\n", Members.Select(p => $"Debug.Print {receiver}.{p.Name}"));
        var types = string.Join("\n", Members.Select(p => $"Debug.Print TypeName({receiver}.{p.Name})"));
        var defaults = await Run(prefix + reads + "\n" + types);
        defaults.Take(8).Select(v => Convert.ToInt64(v.Value)).Should().Equal(Members.Select(p => p.Default));
        defaults.Skip(8).Select(v => (string)v.Value!).Should().Equal(Members.Select(p => p.Type));

        // Alone, and again with the other seven already changed, since a store that puts one back to its default hides in the first.
        var changeAll = string.Concat(Members.Select(p => $"{receiver}.{p.Name} = {p.Changed}\n"));
        foreach (var member in Members)
        {
            var log = await Run(prefix + $"{receiver}.{member.Name} = {member.Changed}\n" + reads);
            log.Select(v => Convert.ToInt64(v.Value))
                .Should().Equal(Members.Select(p => p == member ? p.Changed : p.Default));
            log = await Run(prefix + changeAll + $"{receiver}.{member.Name} = 2\n".Replace("BackStyle = 2", "BackStyle = 0") + reads);
            log.Select(v => Convert.ToInt64(v.Value))
                .Should().Equal(Members.Select(p => p != member ? p.Changed : p.Name == "BackStyle" ? 0 : 2));
        }
    }

    [AvaloniaFact]
    public void Locals_lists_the_live_members_with_their_VB_types()
    {
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Form(Shape()));
        var shape = ContainerRuntimeHarness.Child(canvas, "Shape1");
        var rows = AvaloniaInteroperability.ReadProperties(shape);
        foreach (var member in Members)
        {
            var row = rows.Should().ContainSingle(r => r.Name == member.Name).Which;
            row.Error.Should().BeNull();
            row.Value.Type.Should().Be(member.Type == "Long" ? Vb6Value.ValueType.Long : Vb6Value.ValueType.Integer);
            Convert.ToInt64(row.Value.Value).Should().Be(member.Default);
        }
    }

    [AvaloniaFact]
    public void For_Each_can_recolour_a_Shape_found_by_TypeOf()
    {
        var (log, errors) = ControlsAddTests.Run("""
            Dim c As Control
            For Each c In Controls
                If TypeOf c Is Shape Then c.FillColor = vbRed
            Next
            Debug.Print Shape1.FillColor
            """, "", Form(Shape()));
        errors.Should().BeEmpty();
        log.Select(line => line.Trim()).Should().Equal("255");
    }

    [AvaloniaFact]
    public async Task An_indexed_Shape_can_be_recoloured_on_its_own()
    {
        var log = await Run("""
            Dim i As Integer
            i = 1
            Shape1(i).FillColor = vbRed
            Debug.Print Shape1(0).FillColor
            Debug.Print Shape1(i).FillColor
            """, Shape("   Index = 0") + "\n" + Shape("   Index = 1"));
        log.Select(v => v.Value).Should().Equal(0L, 255L);
    }

    [AvaloniaFact]
    public async Task A_Shape_inside_a_Frame_can_be_recoloured()
    {
        var log = await Run("Shape1.FillColor = vbRed\nDebug.Print Shape1.FillColor",
            "Begin VB.Frame Frame1\n   Width = 1200\n   Height = 1200\n" + Shape() + "\nEnd");
        log.Should().ContainSingle().Which.Value.Should().Be(255L);
    }

    [AvaloniaFact]
    public void A_Shape_inside_a_UserControl_can_be_recoloured_by_its_owner()
    {
        using var run = new UserControlKeyTests.Run(Shape(), controlCode: """
            Private Sub UserControl_Initialize()
                Shape1.FillColor = vbRed
                Debug.Print Shape1.FillColor
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Should().ContainSingle().Which.Value.Should().Be(255L);
    }

    // The BorderColor VbGet and VbLet rows in docs/vb6-fidelity-oracle/callbyname.md.
    [AvaloniaFact]
    public async Task CallByName_reads_and_writes_BorderColor()
    {
        var log = await Run("""
            Debug.Print CallByName(Shape1, "BorderColor", VbGet)
            CallByName Shape1, "BorderColor", VbLet, 255
            Debug.Print CallByName(Shape1, "BorderColor", VbGet)
            """);
        log.Select(v => v.Value).Should().Equal(-2147483640L, 255L);
    }

    // All eight appearance names are in row 1 of the #7569 oracle's "Every name on every intrinsic control".
    [AvaloniaTheory]
    [InlineData("BackColor")]
    [InlineData("BackStyle")]
    [InlineData("BorderColor")]
    [InlineData("BorderStyle")]
    [InlineData("BorderWidth")]
    [InlineData("FillColor")]
    [InlineData("FillStyle")]
    [InlineData("DrawMode")]
    public async Task CallByName_uses_the_measured_get_and_let_for_the_appearance_members(string name)
    {
        var member = Members.Single(p => p.Name == name);
        var log = await Run($"""
            Debug.Print TypeName(CallByName(Shape1, "{name}", VbGet))
            Debug.Print CallByName(Shape1, "{name}", VbGet)
            CallByName Shape1, "{name}", VbLet, {member.Changed}
            Debug.Print CallByName(Shape1, "{name}", 3)
            Debug.Print Shape1.{name}
            """);
        log[0].Value.Should().Be(member.Type);
        log.Skip(1).Select(v => Convert.ToInt64(v.Value)).Should().Equal(member.Default, member.Changed, member.Changed);
    }

    [AvaloniaFact]
    public void CallByName_refuses_the_measured_wrong_calls_on_a_plain_Shape_property()
    {
        var (log, errors) = ControlsAddTests.Run("""
            On Error Resume Next
            CallByName Shape1, "FillStyle", VbGet, 1
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", VbLet
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", VbLet, 1, 1
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", VbLet, Form1
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", VbSet, 1
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", VbMethod
            Debug.Print Err.Number
            CallByName Shape1, "FillStyle", 16
            Debug.Print Err.Number
            """, "", Form(Shape()));
        errors.Should().BeEmpty();
        log.Select(line => line.Trim()).Should().Equal("385", "446", "385", "13", "438", "438", "438");
    }

    // docs/vb6-fidelity-oracle/the-line-control.md, "DrawMode's comments are one name behind the value".
    [AvaloniaTheory]
    [InlineData("   DrawMode = 7  'Invert", 7)]
    [InlineData("   DrawMode = 7\n   drawmode = 16", 16)]   // the last line is the one VB6 keeps
    [InlineData("   DrawMode = 16  'Merge\n   DrawMode = 13", 13)]
    public async Task DrawMode_reads_the_number_in_the_file(string lines, int expected)
    {
        var log = await Run("Debug.Print Shape1.DrawMode", Shape(lines));
        log.Should().ContainSingle().Which.Value.Should().Be(expected);
    }

    // An Integer property takes no decimal point, and what VB6 does with such a line in a Shape wasn't measured, so it isn't guessed.
    [AvaloniaTheory]
    [InlineData("7.0")]
    [InlineData("7 garbage")]
    [InlineData("17")]
    public void DrawMode_isnt_guessed_from_a_line_that_isnt_one(string saved)
    {
        var (log, errors) = ControlsAddTests.Run("Debug.Print Shape1.DrawMode", "", Form(Shape("   DrawMode = " + saved)));
        log.Should().BeEmpty();
        errors.Should().NotBeEmpty();
    }

    // Load copies what the first element holds now, not what its file said.
    [AvaloniaFact]
    public async Task A_loaded_element_has_the_first_ones_live_values()
    {
        var set = string.Concat(Members.Select(p => $"Shape1(0).{p.Name} = {p.Changed}\n"));
        var log = await Run(set + "Load Shape1(1)\n" + string.Join("\n", Members.Select(p => $"Debug.Print Shape1(1).{p.Name}")),
            Shape("   Index = 0"));
        log.Select(v => Convert.ToInt64(v.Value)).Should().Equal(Members.Select(p => p.Changed));
    }

    [AvaloniaFact]
    public async Task With_uses_the_Shape_members()
    {
        var log = await Run("""
            With Shape1
                .FillColor = vbRed
                Debug.Print .FillColor
            End With
            """);
        log.Should().ContainSingle().Which.Value.Should().Be(255L);
    }

    private static async Task<List<Vb6Value>> Run(string code, string? controls = null)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form(controls ?? Shape()));
        return await ContainerRuntimeHarness.Run(ctx, env, code + "\n");
    }
}
