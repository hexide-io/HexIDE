using HexIDE.AddinPacker;
using HexIDE.AddinPacker.Interactive;
using HexIDE.PackageFormat;

namespace HexIDE.Tests.Addins;

/// <summary>
/// The ids a package may carry (#7823; the package format's A5), and that the packer signs no other. A signed id can't change
/// without breaking whoever installed the add-in.
/// </summary>
public sealed class PackageIdTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("package-id-").FullName;

    public void Dispose() => Directory.Delete(_work, true);

    private static string Letters(int count) => new('a', count);

    [Fact]
    public void An_id_at_every_limit_is_allowed()
    {
        // The ids this repository packs, then one part, digits and hyphens, a part of 40 characters, and 100 in all.
        foreach (var id in new[] { "com.hexide.aichat", "com.hexide.testaddin", "hexide.basic", "a", "a1.b-2.c--d", Letters(40),
                     $"{Letters(40)}.{Letters(40)}.{Letters(16)}.a", "console.com10", "a.b.c.d" })
            PackageId.Problem(id).Should().BeNull(id);
        PackageId.IsValid($"{Letters(40)}.{Letters(40)}.{Letters(16)}.a").Should().BeTrue("that one is 100 characters long");
    }

    public static TheoryData<string, string> Refused => new()
    {
        { "", "it's empty" },
        { $"{Letters(40)}.{Letters(40)}.{Letters(17)}.a", "it's 101 characters long, and the most is 100" },
        { "a.b.c.d.e", "it has 5 parts separated by dots, and the most is 4" },
        { ".com", "part 1 is empty" },
        { "com..acme", "part 2 is empty" },
        { "com.acme.", "part 3 is empty" },
        { "com.acme/tools", "part 2 holds '/', U+002F, and only a to z, 0 to 9 and - are allowed" },
        { "com.Acme", "part 2 holds 'A', U+0041, and only a to z, 0 to 9 and - are allowed" },
        { "com.acme_tools", "part 2 holds '_', U+005F, and only a to z, 0 to 9 and - are allowed" },
        { "com.acme tools", "part 2 holds U+0020, and only a to z, 0 to 9 and - are allowed" },
        { "com.acme\n", "part 2 holds U+000A, and only a to z, 0 to 9 and - are allowed" },
        // A Cyrillic a, which looks like the Latin one, and one outside the basic plane.
        { "com.\u0430cme", "part 2 holds U+0430, and only a to z, 0 to 9 and - are allowed" },
        { "com.\U0001F600", "part 2 holds U+1F600, and only a to z, 0 to 9 and - are allowed" },
        { "com.1acme", "part 2 starts with '1', and it must start with a letter" },
        { "com.-acme", "part 2 starts with '-', and it must start with a letter" },
        { $"com.{Letters(41)}", "part 2 is 41 characters long, and the most is 40" },
        { "com.con", "part 2 is 'con', which Windows keeps for a device" },
        { "com1.acme", "part 1 is 'com1', which Windows keeps for a device" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Any_other_is_refused_with_the_part_that_is_wrong(string id, string problem)
    {
        PackageId.Problem(id).Should().Be(problem);
        PackageId.IsValid(id).Should().BeFalse();
    }

    // The trust folder isn't there, so a check that came later would complain of that instead.
    [Fact]
    public void Pack_refuses_one_before_it_looks_at_a_key_or_writes_anything()
    {
        var pack = () => PackageSigner.Pack(new PackRequest
        {
            SrcDir = Path.Combine(_work, "src"), OutDir = Path.Combine(_work, "out"), TrustDir = Path.Combine(_work, "trust"),
            Id = "com.acme/tools", Title = "Tools", Version = "1.0.0", Entry = "tools.dll",
        });

        pack.Should().Throw<ArgumentException>().WithMessage("'com.acme/tools' can't be an add-in's id: part 2 holds '/', U+002F,*Nothing was packed.");
        Directory.EnumerateFileSystemEntries(_work).Should().BeEmpty();
    }

    [Fact]
    public void Hexide_pack_checks_the_answer_by_the_same_rule()
    {
        var id = PackerCommands.All.Single(command => command.Name == "pack").Options.Single(option => option.Name == "id");

        AnswerChecks.Check(id, "com.acme.tools", _ => null).Should().BeNull();
        AnswerChecks.Check(id, "com.acme/tools", _ => null).Should().StartWith("part 2 holds '/', U+002F, and only");
    }
}
