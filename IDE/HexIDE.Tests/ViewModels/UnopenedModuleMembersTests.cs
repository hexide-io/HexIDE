using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.Components;
using HexIDE.Tests.Projects;
using HexIDE.Tools.ObjectBrowser;
using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// Declaration-list contracts from hexide-io/HexIDE#4401, matching the bundled server.
/// The theory runs on the stand-in format to check that the browser passes the format's prefix and the code to the reader,
/// with VB6's prefix and declarations covered in <c>HexIDE.Runtime.Tests</c>.
/// </summary>
public class UnopenedModuleMembersTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void BrowserUsesTextWhenNoSymbolsAreAvailable(bool running, bool registered)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var format = new StandInFormat();
        project.Format = format;
        var module = new ModuleDefinition(project, "Module2", ModuleKind.StandardModule);
        module.UpdateCode("Public counter As Long\nSub Bump()\nEnd Sub\nFunction Twice&()\nEnd Function\nProperty Get Value() As Long\nEnd Property\nEnum Choices\nOne\nEnd Enum\nType Record\nvalue As Long\nEnd Type");
        project.AddModule(module);
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var client = Substitute.For<ILspClient>();
        client.IsRunning.Returns(running);
        client.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());
        var editor = Substitute.For<IEditorService>();
        var languageEditing = new AddinLanguageEditingService();
        if (registered)
        {
            var editing = new LanguageEditing([DocumentLanguage.Vb6])
            {
                Declarations = new StandInDeclarationReader(format.CodePrefix(module) + module.Code),
            };
            languageEditing.Register(editing, new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true });
        }
        var browser = new ObjectBrowserToolViewModel(projects, client, editor,
            Substitute.For<IComponentRegistry>(), Substitute.For<ITypeLibraryService>(),
            Substitute.For<IFocusedProjectUtil>(), Substitute.For<ILocalizationService>(), Substitute.For<ILanguageConnectionRegistry>())
        {
            LanguageEditing = languageEditing,
        };
        browser.SelectedLibrary = browser.Libraries.Single(l => l.Name == "Project1");
        browser.SelectedClass = browser.SelectedLibrary.Classes.Single(c => c.Name == "Module2");
        // With nothing registered for vb6, a module no server describes lists no members (#5403).
        if (!registered)
        {
            browser.FilteredMembers.Should().BeEmpty();
            return;
        }
        browser.FilteredMembers.Select(m => m.Name).Should().Equal("Bump", "Twice", "Value (Get)", "Choices", "Record");
        browser.FilteredMembers.Select(m => m.Kind).Should().Equal(OBMemberKind.Method, OBMemberKind.Method,
            OBMemberKind.Property, OBMemberKind.Constant, OBMemberKind.Constant);
        browser.SelectedMember = browser.FilteredMembers[0];
        browser.GoToDefinitionCommand.Execute(null);
        editor.Received(1).NavigateTo(DocumentWireName.For(module), 3, 5);
        if (running) _ = client.Received(1).RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private sealed class StandInDeclarationReader(string expectedSource) : IDeclarationReader
    {
        public IReadOnlyList<DocumentSymbol> Declarations(string source)
        {
            if (source.ReplaceLineEndings("\n") != expectedSource.ReplaceLineEndings("\n")) return [];

            // These are the declarations the provider reads from the module's whole-file text (VbFamilyDeclarationCollectorTests).
            return
            [
                Symbol("Bump", SymbolKind.Method, 2, 4, 4),
                Symbol("Twice", SymbolKind.Function, 4, 9, 5),
                Symbol("Value (Get)", SymbolKind.Property, 6, 13, 5),
                Symbol("Choices", SymbolKind.Enum, 8, 5, 7),
                Symbol("Record", SymbolKind.Struct, 11, 5, 6),
            ];
        }

        private static DocumentSymbol Symbol(string name, SymbolKind kind, int line, int column, int nameLength)
        {
            var selection = new LspRange(new Position(line, column), new Position(line, column + nameLength));
            return new DocumentSymbol(name, kind, selection, selection);
        }
    }
}
