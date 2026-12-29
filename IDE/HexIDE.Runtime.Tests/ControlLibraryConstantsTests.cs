using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Every named constant of every control library HexIDE knows (#9017), against what its type library declares: corpus/inbox-controls/typelib.
/// VB6 was asked for each of them too: docs/vb6-fidelity-oracle/the-named-constants-of-the-control-libraries.md.
/// </summary>
public class ControlLibraryConstantsTests
{
    public static TheoryData<string> Libraries => new(ControlLibraries.All.Select(library => library.Name));

    /// <summary>A library added without its constants fails here: it has no file to compare with, or not all that the file has.</summary>
    [Theory]
    [MemberData(nameof(Libraries))]
    public void A_library_has_every_constant_of_its_type_library_and_no_other(string name)
    {
        var library = ControlLibraries.All.Single(l => l.Name == name);
        var file = Path.Join(RepoTree.Root(), "corpus", "inbox-controls", "typelib", Path.GetFileNameWithoutExtension(library.File) + "-constants.jsonl");
        var rows = File.ReadAllLines(file).Where(line => line.Length > 0).Select(line => JsonDocument.Parse(line).RootElement).ToList();
        rows[0].GetProperty("library").GetString().Should().Be(name);
        var declared = rows.Skip(1).Select(row => (Enum: row.GetProperty("container").GetString()!, Name: row.GetProperty("name").GetString()!,
            Value: long.Parse(row.GetProperty("value").GetString()!, CultureInfo.InvariantCulture))).ToList();
        declared.Should().NotBeEmpty();

        foreach (var constant in declared)
        {
            library.TryBare(constant.Name, out var bare).Should().BeTrue($"{name} has {constant.Name}");
            library.TryInContainer(constant.Enum, constant.Name, out var inEnum).Should().BeTrue($"{constant.Enum} has {constant.Name}");
            bare.Should().Be(new Vb6Value(constant.Value));
            inEnum.Should().Be(new Vb6Value(constant.Value));
            library.ContainerName(constant.Enum.ToUpperInvariant()).Should().Be(constant.Enum);
        }
        library.ConstantCount.Should().Be(declared.Count);
    }

    // Each as VB6 reads it, by all three spellings, and as a Long.
    [Theory]
    [InlineData("MSFlexGridLib", "AlignmentSettings", "flexAlignRightCenter", 7L)]
    [InlineData("MSFlexGridLib", "SortSettings", "flexSortGenericAscending", 1L)]
    [InlineData("RichTextLib", "SelAlignmentConstants", "rtfCenter", 2L)]
    [InlineData("RichTextLib", "FindConstants", "rtfWholeWord", 2L)]
    [InlineData("MSComCtl2", "DayConstants", "mvwMonday", 2L)]
    [InlineData("MSComCtl2", "FormatConstants", "dtpShortDate", 1L)]
    [InlineData("TabDlg", "MousePointerConstants", "ssHourglass", 11L)]
    public async Task A_program_reads_it_by_all_three_names(string library, string container, string name, long value) =>
        (await Run($"Debug.Print {name}, {library}.{name}, {library}.{container}.{name}, TypeName({name})", library))
            .Should().Equal($"{value}", $"{value}", $"{value}", "Long");

    // Measured: a local, a Public Const and a Function of the program's own come before the library's, which its own name still reaches.
    [Theory]
    [InlineData("Dim flexSortNone As Integer\nflexSortNone = 77\nDebug.Print flexSortNone, MSFlexGridLib.flexSortNone", "77", "0")]
    [InlineData("Debug.Print flexSortNone, MSFlexGridLib.flexSortNone\nEnd Sub\nPublic Const flexSortNone = 78\nSub Other()", "78", "0")]
    [InlineData("Debug.Print flexSortNone, MSFlexGridLib.flexSortNone\nEnd Sub\nFunction flexSortNone() As Integer\nflexSortNone = 79\nEnd Function\nSub Other()", "79", "0")]
    public async Task The_programs_own_name_wins(string body, string own, string librarys)
    {
        // A constant stands before the first procedure.
        var constant = body.Contains("Public Const") ? "Public Const flexSortNone = 78\n" : "";
        (await Run($"{constant}Sub Main()\n{body.Replace("Public Const flexSortNone = 78\n", "")}\nEnd Sub", "MSFlexGridLib", start: "Main")).Should().Equal(own, librarys);
    }

    // Measured with the seven libraries in two orders. An enum's own name is VBRUN's, or else the first library's that has one, and has only that
    // one's members.
    [Theory]
    [InlineData("ErrorConstants.cdlCancel", "32755", "MSComDlg", "MSFlexGridLib")]
    [InlineData("ErrorConstants.cdlCancel", null, "MSFlexGridLib", "MSComDlg")]
    [InlineData("MSComDlg.ErrorConstants.cdlCancel", "32755", "MSFlexGridLib", "MSComDlg")]
    [InlineData("OLEDropConstants.vbOLEDropManual", "1", "MSFlexGridLib")]
    [InlineData("OLEDropConstants.flexOLEDropManual", null, "MSFlexGridLib")]
    [InlineData("FormatConstants.dtpShortDate", "1", "MSComCtl2", "MSMask")]
    [InlineData("FormatConstants.dtpShortDate", null, "MSMask", "MSComCtl2")]
    public async Task An_enums_name_is_the_first_librarys_that_has_it(string expression, string? value, params string[] libraries)
    {
        var run = () => Run($"Debug.Print {expression}", libraries);
        if (value is null)
            await run.Should().ThrowAsync<VBMethodOrDataMemberNotFoundException>();
        else
            (await run()).Should().Equal(value);
    }

    private static Task<List<string?>> Run(string code, string library, string? start = null) => Run(code, [library], start);

    private static async Task<List<string?>> Run(string code, string[] libraries, string? start = null)
    {
        var log = new List<string?>();
        var vb = new BasicInterpreter(new Printed(log), new ModuleExecutionContext(), new ExecutionEnvironment(), "Option Explicit\r\n" + code.ReplaceLineEndings("\r\n"));
        vb.SetAppInfo(new AppInfo(ControlLibraries: [.. libraries.Select(name => ControlLibraries.All.Single(l => l.Name == name))]));
        await vb.Execute();
        if (start is not null)
            await vb.ExecuteSub(start);
        return log;
    }

    private sealed class Printed(List<string?> log) : IBasicStandardLibrary
    {
        public Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon) => Task.FromResult(MessageBoxResult.Ok);
        public Task<string?> InputBox(string prompt, string? title, string text) => Task.FromResult<string?>("");
        public void DebugPrint(Vb6Value value) => log.Add(value.Value?.ToString());
    }
}
