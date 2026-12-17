using HexIDE.Language;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// VB6's prefix, name rule and header agree between the format and reader and Runtime's direct calls (#3731).
/// </summary>
public class CodePrefixEquivalenceTests
{
    public static TheoryData<string> Kinds => new()
    {
        "form", "new form", "class", "split bas", "unsplit bas", "ctl", "pag", "all header"
    };

    private static DocumentIdentity Document(string kind)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = new Vb6ProjectFileFormat() };
        const string attributes = "Attribute VB_Name = \"Item\"\r\n";
        const string body = "Option Explicit\r\n";
        if (kind is "form" or "new form")
        {
            var form = new FormDefinition(project, FormComponentClass.Instance, "Item");
            if (kind == "form") form.RecordDesignerText("VERSION 5.00\r\nBegin VB.Form Item\r\nEnd\r\n");
            form.UpdateCode(attributes + body);
            return DocumentIdentity.For(form);
        }
        var moduleKind = kind switch
        {
            "class" => ModuleKind.ClassModule,
            "ctl" => ModuleKind.UserControl,
            "pag" => ModuleKind.PropertyPage,
            _ => ModuleKind.StandardModule,
        };
        var module = new ModuleDefinition(project, "Item", moduleKind);
        if (kind is "ctl" or "pag")
        {
            var part = new FormDefinition(project, FormComponentClass.Instance, "Item");
            part.RecordDesignerText($"VERSION 5.00\r\nBegin VB.{(kind == "ctl" ? "UserControl" : "PropertyPage")} Item\r\nEnd\r\n");
            module.UpdateFormPart(part);
            module.UpdateCode(attributes + body);
        }
        else
        {
            var header = kind == "class" ? "VERSION 1.0 CLASS\r\nBEGIN\r\nEND\r\n" + attributes : attributes;
            module.RecordOriginalHeader(kind is "unsplit bas" or "all header" ? "" : header);
            module.UpdateCode(kind == "all header" ? attributes.TrimEnd('\r', '\n')
                : kind == "unsplit bas" ? header + body : body);
        }
        return DocumentIdentity.For(module);
    }

    [Fact]
    public void A_standard_module_with_no_header_split_off_has_an_empty_prefix()
    {
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format };
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        // #7295: an empty recorded header means the body already holds the whole file.
        module.RecordOriginalHeader("");
        module.UpdateCode("after");

        format.CodePrefix(module).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_leading_region_has_the_existing_header_count_and_end(string kind)
    {
        var document = Document(kind);
        var prefix = FormCodeText.Prefix(document);
        var format = new Vb6ProjectFileFormat();
        (document.Module is { } module ? format.CodePrefix(module) : format.CodePrefix(document.Form!))
            .Should().Be(prefix);
        if (document.Module is { } named)
            format.PrefixCarriesName(named).Should().Be(ModuleFileFormat.HandlesHeader(named.Kind));
        var text = prefix + (document.Module?.Code ?? document.Form!.Code);
        var leading = new Vb6ReadOnlyRegionReader().Regions(text, prefix.Length)
            .Where(region => region.Start == 0 && region.Anchor is null).Cast<TextRegion?>().SingleOrDefault();
        var end = leading?.End ?? 0;
        var lines = text[..end].Count(c => c == '\n');
        if (end > 0 && text[end - 1] != '\n') lines++;

        var window = new CodeWindowText(text, prefix.Length, new Vb6ReadOnlyRegionReader().Regions(text, prefix.Length));
        window.HeaderLineCount.Should().Be(lines);
        (window.LeadingRegion?.End ?? 0).Should().Be(end);
        end.Should().Be(ReadOnlyRegions.HeaderEnd(text, prefix.Length));
        lines.Should().Be(ReadOnlyRegions.HeaderLineCount(text, prefix.Length));
    }

    /// <summary>
    /// The provider answers read by the IDE's <c>DocumentContent.LeftOutLeadingRegion</c> rule (#7167).
    /// </summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_answers_the_left_out_attribute_note_reads(string kind)
    {
        var document = Document(kind);
        var prefix = FormCodeText.Prefix(document);
        var text = prefix + (document.Module?.Code ?? document.Form!.Code);
        var reader = new Vb6ReadOnlyRegionReader();
        var leading = new CodeWindowText(text, prefix.Length, reader.Regions(text, prefix.Length)).LeadingRegion;

        const string codeOnly = "Option Explicit\r\n";
        new CodeWindowText(codeOnly, 0, reader.Regions(codeOnly, 0)).LeadingRegion.Should().BeNull();
        if (kind is "form" or "new form" or "ctl" or "pag")
        {
            leading.Should().NotBeNull();
            (leading?.End ?? 0).Should().BeGreaterThan(prefix.Length);
            new CodeWindowText(text, 0, reader.Regions(text, 0)).LeadingRegion.Should().NotBeNull();
            const string attributeLedCode = "Attribute VB_Name = \"Item\"\r\n" + codeOnly;
            new CodeWindowText(attributeLedCode, 0, reader.Regions(attributeLedCode, 0)).LeadingRegion.Should().NotBeNull();
        }
        if (document.Module is { } module)
            new Vb6ProjectFileFormat().PrefixCarriesName(module)
                .Should().Be(kind is "class" or "split bas" or "unsplit bas" or "all header");
    }
}
