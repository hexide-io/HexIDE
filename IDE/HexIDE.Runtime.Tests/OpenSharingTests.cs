using HexIDE.IDE;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A file this program and another one use (#8723). The rows are vb6.exe's answers, SP6, native code and p-code alike
/// (docs/vb6-fidelity-oracle/open-and-a-file-another-program-has-open.md). A handle of this test's stands for the other program:
/// Windows decides between two handles, whoever holds them.
/// </summary>
public sealed class OpenSharingTests : IDisposable
{
    // The clause; the error while another handle reads, writes or does both, sharing everything, then while one that reads shares
    // reading alone or writing alone, one that writes shares the same, and one that does both shares nothing or everything; and
    // whether another program may read and write the file once this one has it.
    private const string Measured = """
        For Input                                |  0  0  0  0 70  0 70 70  0 | yes yes
        For Input Shared                         |  0  0  0  0 70  0 70 70  0 | yes yes
        For Input Lock Read                      | 70  0 70 70 70  0 70 70 70 | no  yes
        For Input Lock Write                     |  0 70 70  0 70 70 70 70 70 | yes no
        For Input Lock Read Write                | 70 70 70 70 70 70 70 70 70 | no  no
        For Output                               |  0  0  0 70  0 70  0 70  0 | yes yes
        For Output Shared                        |  0  0  0 70  0 70  0 70  0 | yes yes
        For Output Lock Read                     | 70  0 70 70 70 70  0 70 70 | no  yes
        For Output Lock Write                    |  0 70 70 70  0 70 70 70 70 | yes no
        For Output Lock Read Write               | 70 70 70 70 70 70 70 70 70 | no  no
        For Append                               |  0  0  0 70  0 70  0 70  0 | yes yes
        For Append Shared                        |  0  0  0 70  0 70  0 70  0 | yes yes
        For Append Lock Read                     | 70  0 70 70 70 70  0 70 70 | no  yes
        For Append Lock Write                    |  0 70 70 70  0 70 70 70 70 | yes no
        For Append Lock Read Write               | 70 70 70 70 70 70 70 70 70 | no  no
        For Binary                               |  0  0  0  0  0  0  0 70  0 | yes yes
        For Binary Shared                        |  0  0  0  0  0  0  0 70  0 | yes yes
        For Binary Lock Read                     | 70  0 70 70 70  0  0 70 70 | no  yes
        For Binary Lock Write                    |  0 70 70  0  0 70 70 70 70 | yes no
        For Binary Lock Read Write               | 70 70 70 70 70 70 70 70 70 | no  no
        For Random                               |  0  0  0  0  0  0  0 70  0 | yes yes
        For Random Shared                        |  0  0  0  0  0  0  0 70  0 | yes yes
        For Random Lock Read                     | 70  0 70 70 70  0  0 70 70 | no  yes
        For Random Lock Write                    |  0 70 70  0  0 70 70 70 70 | yes no
        For Random Lock Read Write               | 70 70 70 70 70 70 70 70 70 | no  no
        For Binary Access Read                   |  0  0  0  0 70  0 70 70  0 | yes yes
        For Binary Access Read Shared            |  0  0  0  0 70  0 70 70  0 | yes yes
        For Binary Access Read Lock Read Write   | 70 70 70 70 70 70 70 70 70 | no  no
        For Binary Access Write                  |  0  0  0 70  0 70  0 70  0 | yes yes
        For Binary Access Write Shared           |  0  0  0 70  0 70  0 70  0 | yes yes
        For Binary Access Write Lock Read Write  | 70 70 70 70 70 70 70 70 70 | no  no
        For Random Access Read                   |  0  0  0  0 70  0 70 70  0 | yes yes
        For Random Access Read Shared            |  0  0  0  0 70  0 70 70  0 | yes yes
        For Random Access Read Lock Read Write   | 70 70 70 70 70 70 70 70 70 | no  no
        For Random Access Write                  |  0  0  0 70  0 70  0 70  0 | yes yes
        For Random Access Write Shared           |  0  0  0 70  0 70  0 70  0 | yes yes
        For Random Access Write Lock Read Write  | 70 70 70 70 70 70 70 70 70 | no  no
        """;

    private const FileShare All = FileShare.ReadWrite | FileShare.Delete;

    private static readonly (FileAccess Access, FileShare Share)[] Others =
    [
        (FileAccess.Read, All), (FileAccess.Write, All), (FileAccess.ReadWrite, All),
        (FileAccess.Read, FileShare.Read), (FileAccess.Read, FileShare.Write),
        (FileAccess.Write, FileShare.Read), (FileAccess.Write, FileShare.Write),
        (FileAccess.ReadWrite, FileShare.None), (FileAccess.ReadWrite, FileShare.ReadWrite),
    ];

    private readonly string path = Path.Combine(Path.GetTempPath(), $"hexide-sharing-{Guid.NewGuid():N}.txt");

    public void Dispose() => File.Delete(path);

    private static List<(string Clause, string[] Errors, string[] May)> Rows() =>
        [.. Measured.Split('\n').Select(line => line.TrimEnd('\r').Split('|')).Select(cells => (cells[0].Trim(),
            cells[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), cells[2].Split(' ', StringSplitOptions.RemoveEmptyEntries)))];

    [WindowsOnlyTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task An_Open_fails_where_another_programs_use_forbids_it(int other)
    {
        File.WriteAllText(path, "0123456789");
        using var held = new FileStream(path, FileMode.Open, Others[other].Access, Others[other].Share);
        List<string> errors = [];

        await Run("On Error Resume Next\n" + string.Concat(Rows().Select(row =>
            $"Err.Clear\nOpen \"{path}\" {row.Clause} As #1\nDebug.Print Err.Number\nClose #1\n")), value => errors.Add($"{value.Value}"));

        errors.Zip(Rows(), (error, row) => $"{row.Clause}: {error}")
            .Should().Equal(Rows().Select(row => $"{row.Clause}: {row.Errors[other]}"));
    }

    [WindowsOnlyFact]
    public async Task Another_program_may_do_what_the_lock_clause_leaves()
    {
        File.WriteAllText(path, "0123456789");
        List<string> found = [];

        await Run(string.Concat(Rows().Select(row => $"Open \"{path}\" {row.Clause} As #1\nDebug.Print 1\nClose #1\n")),
            _ => found.Add($"{May(FileAccess.Read)} {May(FileAccess.Write)}"));

        found.Zip(Rows(), (may, row) => $"{row.Clause}: {may}")
            .Should().Equal(Rows().Select(row => $"{row.Clause}: {string.Join(' ', row.May)}"));
    }

    // Everywhere: .NET's own locks stand between two programs that both use them, so two of HexIDE's programs respect each other's.
    [Fact]
    public async Task Lock_Read_Write_keeps_a_second_program_of_ours_out()
    {
        File.WriteAllText(path, "0123456789");
        List<string> errors = [];
        var second = $"On Error Resume Next\nOpen \"{path}\" For Input As #1\nDebug.Print Err.Number\nClose #1";

        await Run($"Open \"{path}\" For Input Lock Read Write As #1\nDebug.Print 1\nClose #1",
            _ => Run(second, value => errors.Add($"{value.Value}")).GetAwaiter().GetResult());
        await Run(second, value => errors.Add($"{value.Value}"));

        errors.Should().Equal("70", "0");
    }

    private string May(FileAccess access)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, access, All);
            return "yes";
        }
        catch (IOException)
        {
            return "no";
        }
    }

    private static Task Run(string code, Action<Vb6Value> printed) =>
        new BasicInterpreter(new Printing(printed), new ModuleExecutionContext(), new ExecutionEnvironment(), code).Execute();

    private sealed class Printing(Action<Vb6Value> printed) : IBasicStandardLibrary
    {
        public Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon) =>
            Task.FromResult(MessageBoxResult.Ok);
        public Task<string?> InputBox(string prompt, string? title, string text) => Task.FromResult<string?>("");
        public void DebugPrint(Vb6Value value) => printed(value);
    }
}
