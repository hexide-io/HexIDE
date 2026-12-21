using System.ComponentModel;
using System.Reflection;
using System.Text.RegularExpressions;
using HexIDE.Desktop.Server;
using ModelContextProtocol.Server;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Guards the parser every tool-description guard reads (hexide-io/HexIDE#549). A declaration it cannot read
/// must fail here rather than drop silently out of all of them.
/// </summary>
/// <remarks>
/// The counts are taken from the source by a plain search that knows nothing about the parser's patterns, so a
/// declaration written in a shape the parser does not expect makes the two disagree. Before this, a tool whose
/// attribute carried any other property was never found, and its <c>[DescribesEnum]</c> fell into the previous
/// tool's block after that tool's method, where nothing read it.
/// </remarks>
[ToolDescription]
public class ToolSourceTests
{
    private static int Count(string pattern) =>
        Regex.Matches(ToolSource.WithoutComments(ToolSource.Source), pattern).Count;

    [Fact]
    public void Nothing_in_the_tool_source_went_unread()
    {
        ToolSource.Unparsed.Should().BeEmpty();
    }

    [Fact]
    public void Every_tool_attribute_in_the_source_is_a_parsed_tool()
    {
        var declared = Count(@"\bMcpServerTool(?:Attribute)?\b");
        declared.Should().BeGreaterThan(40, "the count this is compared against has to be real");
        ToolSource.Tools.Should().HaveCount(declared,
            "a tool the parser cannot read is otherwise skipped by every guard built on it");
    }

    [Fact]
    public void Every_describes_enum_attribute_is_credited_to_a_tool()
    {
        ToolSource.Tools.Sum(t => t.Enums.Count).Should().Be(Count(@"\bDescribesEnum(?:Attribute)?\b"),
            "an attribute the parser cannot credit to its tool is one no guard checks");
    }

    [Fact]
    public void Every_description_attribute_is_credited_to_a_tool_or_a_parameter()
    {
        // A parameter's description travels in the input schema, and is where text too long for the tool's own
        // description goes (#638), so one the parser cannot read would escape every guard on what a caller reads.
        var credited = ToolSource.Tools.Count + ToolSource.Tools.Sum(t => t.Parameters.Count(p => p.Description.Length > 0));
        credited.Should().Be(Count(@"\[\s*(?:[\w.]+\.)?Description(?:Attribute)?\s*\("),
            "a description the parser cannot credit is one no guard checks");
    }

    [Fact]
    public void The_parsed_tools_match_the_tools_as_compiled()
    {
        var compiledTools = typeof(HexIdeTools)
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
            .Select(method => (Method: method, Attribute: method.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(tool => tool.Attribute is not null)
            .OrderBy(tool => tool.Attribute!.Name, StringComparer.Ordinal)
            .ToArray();
        var parsedTools = ToolSource.Tools.OrderBy(tool => tool.Name, StringComparer.Ordinal).ToArray();

        var compiledNames = compiledTools.Select(tool => tool.Attribute!.Name).ToArray();
        compiledNames.Should().OnlyHaveUniqueItems("each compiled tool should have its own name");
        parsedTools.Select(tool => tool.Name).Should().Equal(compiledNames,
            "the parsed tool names should match the compiled tool names exactly once each");

        foreach (var (parsed, compiled) in parsedTools.Zip(compiledTools))
        {
            var method = compiled.Method;
            parsed.Description.Should().Be(method.GetCustomAttribute<DescriptionAttribute>()?.Description,
                $"{parsed.Name}.Description should match the compiled tool");

            var parameters = method.GetParameters()
                .Where(parameter => parameter.ParameterType != typeof(CancellationToken)).ToArray();
            parsed.Parameters.Should().HaveCount(parameters.Length,
                $"{parsed.Name}.Parameters should match the compiled tool");
            for (var i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                var parsedParameter = parsed.Parameters[i];
                var field = $"{parsed.Name}.Parameters[{i}] ({parameter.Name})";
                parsedParameter.Name.Should().Be(parameter.Name, $"{field}.Name should match the compiled tool");
                parsedParameter.Optional.Should().Be(parameter.HasDefaultValue,
                    $"{field}.Optional should match the compiled tool");
                parsedParameter.Description.Should().Be(parameter.GetCustomAttribute<DescriptionAttribute>()?.Description ?? "",
                    $"{field}.Description should match the compiled tool");
                // Parameter.Type keeps C# spelling such as string?, which reflection renders differently.
            }

            var enums = method.GetCustomAttributes<DescribesEnumAttribute>().ToArray();
            parsed.Enums.Should().HaveCount(enums.Length, $"{parsed.Name}.Enums should match the compiled tool");
            for (var i = 0; i < enums.Length; i++)
            {
                parsed.Enums[i].Enum.Should().Be(enums[i].EnumType.Name,
                    $"{parsed.Name}.Enums[{i}].Enum should match the compiled tool");
                parsed.Enums[i].NotRendered.Should().Equal(enums[i].NotRendered,
                    $"{parsed.Name}.Enums[{i}].NotRendered should match the compiled tool");
            }

            parsed.ReplyType.Should().Be(ReplyTypeName(method.ReturnType),
                $"{parsed.Name}.ReplyType should match the compiled tool");
        }
    }

    private static string ReplyTypeName(Type type)
    {
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (definition == typeof(Task<>) || definition == typeof(ValueTask<>))
                type = type.GetGenericArguments()[0];
        }
        return type.Name.Split('`')[0];
    }

    [Fact]
    public void Every_tool_replies_with_a_record_the_parser_can_read()
    {
        ToolSource.Tools.Where(t => ToolSource.FieldsOf(t.ReplyType) is null)
            .Select(t => $"{t.Name} replies with {t.ReplyType}")
            .Should().BeEmpty("a reply the guards cannot read is one whose fields nothing checks");
    }

    [Fact]
    public void A_comment_inside_a_record_is_not_a_field()
    {
        // LspMessagesResult's parameter list is interleaved with comments. Their last words, 'total' and
        // 'remove' among them, used to be read as fields.
        ToolSource.FieldsOf("LspMessagesResult")!.Select(f => f.Name)
            .Should().Equal("messages", "matched", "truncated", "framesDropped", "note", "latestSequence", "rowsNote");
    }

    [Fact]
    public void A_field_is_named_as_the_wire_names_it()
    {
        ToolSource.FieldOf("string VBTypeName")!.Name.Should().Be("vbTypeName",
            "System.Text.Json lower-cases a whole leading acronym, not just its first letter");
        ToolSource.FieldOf("""[property: JsonPropertyName("custom_name")] int Other""")!.Name.Should().Be("custom_name");
        ToolSource.FieldOf("[property: System.Text.Json.Serialization.JsonIgnore] FormDefinition? Form = null")
            .Should().BeNull("an ignored property never reaches a caller");
        ToolSource.FieldsOf("AddControlResult")!.Select(f => f.Name).Should().NotContain("form");
        ToolSource.FieldOf("[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Detail")!.Name
            .Should().Be("detail", "an ignore that never applies writes the property every time, null included");
        ToolSource.FieldsOf("LspCaptureServerRow")!.Select(f => f.Name).Should().Contain("detail");
    }
}
