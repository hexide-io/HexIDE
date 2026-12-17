using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// VB6's document replacement rules for a whole file or code alone (hexide-io/HexIDE#273 and #7264).
/// </summary>
public class Vb6DocumentContentTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    // Lines 1-7 the designer block, 8-9 the attribute run: the header is 9 lines, and the code starts at 10.
    private const string Frm =
        "VERSION 5.00\r\n" +
        "Begin VB.Form frmOrders \r\n" +
        "   Caption         =   \"Orders\"\r\n" +
        "   Begin VB.CommandButton Command1 \r\n" +
        "      Caption         =   \"OK\"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"frmOrders\"\r\n" +
        "Attribute VB_PredeclaredId = True\r\n" +
        "Option Explicit\r\n" +
        "\r\n" +
        "Private Sub Command1_Click()\r\n" +
        "    Command1.Enabled = False\r\n" +
        "End Sub\r\n";

    private const string ClassCode =
        "Option Explicit\r\n" +
        "\r\n" +
        "Public Function Total() As Currency\r\n" +
        "    Total = 0\r\n" +
        "End Function\r\n";

    private static ProjectDefinition NewProject() =>
        new(VBProjectType.EXE, "P") { Format = new Vb6ProjectFileFormat() };

    private static FormDefinition NewForm()
    {
        var project = NewProject();
        return ProjectFormats.Of(project).ReadForm(project, Frm, null, NullSink.Instance)!;
    }

    private static string PrefixOf(DocumentIdentity document)
    {
        var format = ProjectFormats.Of(document.Project);
        return document.Module is { } module ? format.CodePrefix(module) : format.CodePrefix(document.Form!);
    }

    private static string Read(DocumentIdentity document) => PrefixOf(document) + (document.Module?.Code ?? document.Form!.Code);

    // Compose and apply a replacement as DocumentContent.Write does for a closed document.
    private static ContentReplacement Write(DocumentIdentity document, string incoming)
    {
        var project = document.Project;
        var prefix = PrefixOf(document);
        var whole = prefix + (document.Module?.Code ?? document.Form!.Code);
        var result = ContentReplacementRules.Replace(whole, prefix, incoming,
            ProjectFormats.ReaderOf(project), ProjectFormats.RulesOf(project));
        Action<string> update = document.Module is { } module ? module.UpdateCode : document.Form!.UpdateCode;
        if (result.NewText is { } text)
            update(text.StartsWith(prefix, StringComparison.Ordinal) ? text[prefix.Length..] : text);
        return result;
    }

    private static ModuleDefinition NewModule(ModuleKind kind)
    {
        var module = TestHelpers.CreateModule(NewProject(), name: kind == ModuleKind.ClassModule ? "Order" : "Helpers", kind: kind);
        module.UpdateCode(ClassCode);
        return module;
    }

    // ── What the write accepts and refuses ─────────────────────────────────────────────────────────────

    [Fact]
    public void AWholeFormWithItsDesignerBlockUnchangedIsAccepted()
    {
        // New with this task: the tool used to refuse a whole .frm before the guard saw it (#338).
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        var designer = form.DesignerText;

        var result = Write(document, Frm.Replace("Enabled = False", "Enabled = True"));

        result.Refusal.Should().BeNull();
        form.Code.Should().Contain("Command1.Enabled = True").And.StartWith("Attribute VB_Name");
        form.DesignerText.Should().Be(designer);
    }

    [Theory]
    [InlineData("\"Orders\"", "\"Sales\"")]
    [InlineData("Begin VB.Form frmOrders", "Begin VB.Form frmInvoices")]
    [InlineData("Attribute VB_PredeclaredId = True", "Attribute VB_PredeclaredId = False")]
    [InlineData("\"OK\"", "\"Go\"")]
    public void AWholeFormWithADifferentHeaderIsRefusedAndNothingChanges(string from, string to)
    {
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        var (code, designer) = (form.Code, form.DesignerText);

        var result = Write(document, Frm.Replace(from, to));

        result.Refusal.Should().Contain("header");
        form.Code.Should().Be(code);
        form.DesignerText.Should().Be(designer);
    }

    [Fact]
    public void AClosedModulesMemberAttributeLinesAreTheGuardsWithNoWindowOpen()
    {
        // The model's composition is held to the same rule as an open buffer (#273 task 4.5b): a changed run is
        // refused naming its member, and nothing reaches the model; a rename that carries the run is written.
        var module = TestHelpers.CreateModule(NewProject(), name: "Order", kind: ModuleKind.ClassModule);
        module.UpdateCode(ClassCode.Replace("Currency\r\n", "Currency\r\nAttribute Total.VB_Description = \"The order total\"\r\n"));
        var document = DocumentIdentity.For(module);
        var code = module.Code;

        var changed = Write(document, code.Replace("The order total", "The total"));

        changed.Refusal.Should().Contain("the Attribute lines describing Total are changed");
        module.Code.Should().Be(code);

        Write(document, code.Replace("Total", "Amount")).Refusal.Should().BeNull();
        module.Code.Should().Be(code.Replace("Total", "Amount"));
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("added")]
    [InlineData("removed")]
    public void AWholeReplacementReportsTheHeaderAndMemberFindingsTogether(string change)
    {
        var module = NewModule(ModuleKind.ClassModule);
        const string attribute = "Attribute Total.VB_Description = \"The order total\"\r\n";
        if (change != "added")
            module.UpdateCode(ClassCode.Replace("Currency\r\n", "Currency\r\n" + attribute));
        var document = DocumentIdentity.For(module);
        var before = Read(document);
        var incoming = before.Replace("Attribute VB_Name", "Attribute VB_Description");
        incoming = change switch
        {
            "changed" => incoming.Replace("The order total", "The total"),
            "added" => incoming.Replace("Currency\r\n", "Currency\r\n" + attribute),
            _ => incoming.Replace(attribute, ""),
        };

        var result = Write(document, incoming);

        result.Refusal.Should().Contain("header").And.Contain("Attribute lines describing Total")
            .And.Contain($"are {change}");
        result.Refusal!.IndexOf("header", StringComparison.Ordinal).Should().BeLessThan(
            result.Refusal.IndexOf("Attribute lines describing Total", StringComparison.Ordinal));
        result.NewText.Should().BeNull();
        result.HeaderKept.Should().BeFalse();
        Read(document).Should().Be(before);
    }

    [Fact]
    public void TheCodeAloneIsAcceptedAndTheHeaderKept()
    {
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        const string body = "Option Explicit\r\nPrivate Sub Form_Load()\r\nEnd Sub\r\n";

        Write(document, body).Refusal.Should().BeNull();

        Read(document).Should().EndWith(
            "Attribute VB_PredeclaredId = True\r\n" + body, "the form's Attribute lines are kept in front of the code");
    }

    [Fact]
    public void AModulesCodeAloneIsAcceptedAndItsWholeFileToo()
    {
        var document = DocumentIdentity.For(NewModule(ModuleKind.ClassModule));
        var whole = Read(document);

        Write(document, "Option Explicit\r\n").Refusal.Should().BeNull();
        document.Module!.Code.Should().Be("Option Explicit\r\n");

        Write(document, whole).Refusal.Should().BeNull();
        Read(document).Should().Be(whole);
    }
}
