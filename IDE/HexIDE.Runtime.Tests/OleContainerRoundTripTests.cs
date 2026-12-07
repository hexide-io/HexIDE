using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 IDE saves from oracle PR #6449, including the corrected whole empty capture.
public class OleContainerRoundTripTests
{
    private const string EmptyHash = "2abefec58a5735294908f6e42ef1f7bbdb3a7ee93b1d2049e401a92d296b0b73";
    private const string EmbeddedHash = "e53969881813883872b7f5dc06e45459a8f47488c32dcf4ef9c2255f1bfe8e24";
    private const string CompanionHash = "2fa2445c71cb8115debec46e3d0540771ab43d2746a75e8fd1f9d51fffcbf142";

    [Fact]
    public void Empty_save_loads_as_a_control_and_round_trips_without_a_companion()
    {
        var bytes = Capture("Empty", "Form1.frm", EmptyHash);
        var source = Encoding.ASCII.GetString(bytes);
        var sink = new ErrorSink();
        var form = Deserialize(source, sink);

        sink.Errors.Should().BeEmpty();
        form.Components.Should().ContainSingle(c => c.BaseClass.VBTypeName == "VB.OLE").Which
            .GetPropertyOrDefault(VBProperties.NameProperty).Should().Be("OLE1");
        form.CanSaveFaithfully.Should().BeTrue();

        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        Encoding.ASCII.GetBytes(text).Should().Equal(bytes);
        companion.Should().BeNull();
    }

    [Fact]
    public void The_embedded_capture_opens_editable_with_its_only_record()
    {
        // Main already kept the full record alongside the unmodelled block.
        var source = Encoding.ASCII.GetString(Capture("Embedded", "Form1.frm", EmbeddedHash));
        var record = Capture("Embedded", "Form1.frx", CompanionHash);
        var form = Deserialize(source, new ErrorSink(), FrxDeserializer.Read(record, source));

        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        form.CitedCompanionBlobCount.Should().Be(1);
        form.LoadedCompanionBlobCount.Should().Be(1);
    }

    [Fact]
    public void Embedded_save_loads_editable_and_round_trips_the_record_as_read()
    {
        var bytes = Capture("Embedded", "Form1.frm", EmbeddedHash);
        var record = Capture("Embedded", "Form1.frx", CompanionHash);
        var source = Encoding.ASCII.GetString(bytes);
        var sink = new ErrorSink();
        var form = Deserialize(source, sink, FrxDeserializer.Read(record, source));

        sink.Errors.Should().BeEmpty();
        form.Components.Should().ContainSingle(c => c.BaseClass.VBTypeName == "VB.OLE").Which
            .GetPropertyOrDefault(VBProperties.OleObjectBlobProperty).Should().Equal(record);

        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        const string blob = "      OleObjectBlob   =   \"Form1.frx\":0000\r\n";
        const string allowed = "      OLETypeAllowed  =   1  'Embedded\r\n";
        source.Should().Contain(blob + allowed);
        // The current writer sorts ordinally. The capture puts these two lines in case-insensitive order.
        Encoding.ASCII.GetBytes(text).Should().Equal(Encoding.ASCII.GetBytes(source.Replace(blob + allowed, allowed + blob)));
        companion.Should().Equal(record);
    }

    [Theory]
    [InlineData("AutoActivate", 2)]
    [InlineData("DisplayType", 0)]
    [InlineData("OLETypeAllowed", 2)]
    [InlineData("SizeMode", 0)]
    public void The_writer_uses_bare_numbers_outside_the_captured_enum_comments(string member, int measuredDefault)
    {
        // #858 limits the writer to the four comments in oracle PR #6449. These defaults were measured in #856.
        var bytes = Capture("Empty", "Form1.frm", EmptyHash);
        var source = Encoding.ASCII.GetString(bytes);
        var field = member.PadRight(16);
        var original = Array.Find(source.Split("\r\n"), line => line.StartsWith("      " + field, StringComparison.Ordinal))!;
        var bare = FormattableString.Invariant($"      {field}=   {measuredDefault}");
        var form = Deserialize(source, new ErrorSink());
        var control = form.Components.Should().ContainSingle(c => c.BaseClass.VBTypeName == "VB.OLE").Which;
        var property = control.BaseClass.PropertiesByName[member];
        control.SetUntypedProperty(property, Enum.ToObject(property.PropertyType, measuredDefault));

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(source.Replace(original, bare));
    }

    [Theory]
    [InlineData("DragIcon")]
    [InlineData("MouseIcon")]
    public void A_cited_icon_record_reaches_the_model_and_saves_opaquely(string member)
    {
        // Synthetic citation and opaque bytes exercise HexIDE's companion path. VB6's saved OLE icons are unmeasured.
        var bytes = Capture("Embedded", "Form1.frm", EmbeddedHash);
        var source = Encoding.ASCII.GetString(bytes).Replace("OleObjectBlob   ", member.PadRight(16));
        byte[] record = [1, 2, 3, 4];
        var form = Deserialize(source, new ErrorSink(), FrxDeserializer.Read(record, source));

        form.CanSaveFaithfully.Should().BeTrue();
        var property = member == "DragIcon" ? VBProperties.DragIconProperty : VBProperties.MouseIconProperty;
        form.Components.Should().ContainSingle(c => c.BaseClass.VBTypeName == "VB.OLE").Which
            .GetPropertyOrDefault(property).Should().Equal(record);
        new FormSerializer().Serialize(form, "Form1.frm").frxContent.Should().Equal(record);
    }

    private static byte[] Capture(string folder, string file, string sha256)
    {
        var bytes = File.ReadAllBytes(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "OleContainer", folder, file));
        Convert.ToHexStringLower(SHA256.HashData(bytes)).Should().Be(sha256);
        return bytes;
    }

    private static FormDefinition Deserialize(string source, ErrorSink sink, IReadOnlyDictionary<int, byte[]>? records = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source, sink, records)!;

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }
}
