using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Platform.Storage;
using HexIDE.Localization;
using HexIDE.Pdf;
using HexIDE.Printing;
using HexIDE.Tests.Pdf;
using HexIDE.Tools;
using SkiaSharp;

namespace HexIDE.Tests.Printing;

public class PrintCodeTests : IDisposable
{
    private const string Font = "HexIDE Print Test";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IPdfFontSource fonts = Substitute.For<IPdfFontSource>();
    private readonly IEditorService editors = Substitute.For<IEditorService>();

    public PrintCodeTests()
    {
        settings.EditorFontFamily.Returns(Font);
        settings.EditorFontSize.Returns(16);
        settings.TabWidth.Returns(4);
        var strings = new LocalizationService();
        localization.GetString(Arg.Any<string>()).Returns(call => strings.GetStringFrom("en", call.Arg<string>()));
        fonts.Family(Font).Returns(_ => PrintFontFixtures.Candidate());
    }

    public void Dispose() => folder.Delete(recursive: true);

    [Theory]
    [InlineData("en-US", (int)PrintPaper.Letter)]
    [InlineData("fr-CA", (int)PrintPaper.Letter)]
    [InlineData("en-GB", (int)PrintPaper.A4)]
    [InlineData("", (int)PrintPaper.A4)]
    public void Setup_defaults_use_the_host_region_and_the_editor_font_in_points(string region, int paper)
    {
        var setup = PrintPageSetup.Defaults(CultureInfo.GetCultureInfo(region), Font, 16);
        setup.Paper.Should().Be((PrintPaper)paper);
        setup.Landscape.Should().BeFalse();
        setup.Margins.Should().Be(new PrintMargins(36, 36, 36, 36));
        setup.FontFamily.Should().Be(Font);
        setup.FontSize.Should().Be(12);
        setup.LineNumbers.Should().BeFalse();
    }

    [Theory]
    [InlineData("0", "12.7")]
    [InlineData("NaN", "12.7")]
    [InlineData("12", "-1")]
    [InlineData("12", "300")]
    [InlineData("800", "12.7")]
    public async Task Setup_refuses_invalid_values_without_committing(string size, string margin)
    {
        var service = Service();
        windows.ShowDialog(Arg.Any<PrintSetupViewModel>()).Returns(call =>
        {
            var setup = call.Arg<PrintSetupViewModel>();
            setup.FontSize = size;
            setup.LeftMargin = margin;
            setup.AcceptCommand.Execute(null);
            setup.HasValidationMessage.Should().BeTrue();
            setup.Accepted.Should().BeNull();
            return false;
        });

        await service.ShowSetup();

        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
        folder.EnumerateFileSystemInfos().Should().BeEmpty();
    }

    [Fact]
    public async Task Setup_accepts_for_the_session_cancel_discards_edits_and_a_new_session_resets()
    {
        var service = Service("fr-FR");
        windows.ShowDialog(Arg.Any<PrintSetupViewModel>()).Returns(call =>
        {
            var setup = call.Arg<PrintSetupViewModel>();
            setup.LeftMargin.Should().Be("12,7");
            setup.LeftMargin = "23,5";
            setup.PaperIndex = (int)PrintPaper.Letter;
            setup.OrientationIndex = 1;
            setup.LineNumbers = true;
            setup.AcceptCommand.Execute(null);
            setup.Accepted.Should().NotBeNull();
            return true;
        }, call =>
        {
            var setup = call.Arg<PrintSetupViewModel>();
            setup.LeftMargin.Should().Be("23,5");
            setup.PaperIndex.Should().Be((int)PrintPaper.Letter);
            setup.OrientationIndex.Should().Be(1);
            setup.LineNumbers.Should().BeTrue();
            setup.LeftMargin = "1";
            setup.CancelCommand.Execute(null);
            return false;
        }, call =>
        {
            call.Arg<PrintSetupViewModel>().LeftMargin.Should().Be("23,5");
            return false;
        }, call =>
        {
            var setup = call.Arg<PrintSetupViewModel>();
            setup.LeftMargin.Should().Be("12,7");
            setup.PaperIndex.Should().Be((int)PrintPaper.A4);
            setup.OrientationIndex.Should().Be(0);
            setup.LineNumbers.Should().BeFalse();
            return false;
        });

        await service.ShowSetup();
        await service.ShowSetup();
        await service.ShowSetup();
        await Service("fr-FR").ShowSetup();

        await windows.Received(4).ShowDialog(Arg.Any<PrintSetupViewModel>());
        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
        await windows.DidNotReceive().ShowPrintDialog();
        folder.EnumerateFileSystemInfos().Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task Explorer_command_writes_only_the_selected_projects_two_modules_with_setup_geometry()
    {
        var first = TestHelpers.CreateProject("First");
        AddModule(first, "Outside");
        var selected = TestHelpers.CreateProject("Selected");
        AddModule(selected, "Two");
        AddModule(selected, "One");
        selected.AddRelatedDocument(new RelatedDocumentDefinition(selected, "Notes.txt", null));
        var group = new ProjectGroupDefinition("Group") { AbsolutePath = Path.Combine(folder.FullName, "Group.vbg") };
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(new[] { first, selected });
        projects.CurrentGroup.Returns(group);
        projects.StartupProject.Returns(first);
        var tree = new ProjectToolViewModel(new HexIDE.Debugging.RunScope(), projects, Substitute.For<IEventBus>(),
            Substitute.For<IProjectService>(), editors, localization);
        tree.ConnectPrinting(Service(), () => null);
        var command = tree.PrintCommand!;
        command.CanExecute(null).Should().BeFalse();
        tree.SelectedProject = tree.LoadedProjects[1];
        command.CanExecute(null).Should().BeTrue();
        var pdf = Path.Combine(folder.FullName, "Selected.pdf");
        File.WriteAllText(pdf, "previous output");
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(async call =>
        {
            var scope = call.Arg<PrintScopeViewModel>();
            scope.CanSelect.Should().BeFalse();
            scope.CanPrintModule.Should().BeFalse();
            scope.UseProject.Should().BeTrue();
            scope.SetupCommand.Execute(null);
            await scope.SetupCommand.ExecutionTask!;
            scope.LineNumbers.Should().BeTrue();
            return true;
        });
        windows.ShowDialog(Arg.Any<PrintSetupViewModel>()).Returns(call =>
        {
            var setup = call.Arg<PrintSetupViewModel>();
            setup.PaperIndex = (int)PrintPaper.Letter;
            setup.OrientationIndex = 1;
            setup.LineNumbers = true;
            setup.AcceptCommand.Execute(null);
            return true;
        });
        windows.SaveFilePickerAsync(Arg.Is<FilePickerSaveOptions>(options => options.SuggestedFileName == "Selected.pdf"))
            .Returns(pdf);

        await Execute(command);

        var contents = Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
        Regex.Matches(contents, @"/Type /Page\b").Should().HaveCount(2);
        Regex.Matches(contents, @"/MediaBox \[0 0 792 612\]").Should().HaveCount(2);
        contents.Should().StartWith("%PDF-").And.Contain("%%EOF");
        folder.EnumerateFiles().Select(file => file.Name).Should().Equal("Selected.pdf");
        group.Name.Should().Be("Group");
        projects.LoadedProjects.Should().Equal(first, selected);
        projects.StartupProject.Should().BeSameAs(first);
        projects.ReceivedCalls().Should().OnlyContain(call => call.GetMethodInfo().IsSpecialName);
    }

    [Vb6Format]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_at_scope_or_save_picker_creates_no_files(bool reachPicker)
    {
        var module = AddModule(TestHelpers.CreateProject(), "Module");
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(reachPicker);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);

        await Execute(Service().CreatePrintCommand(() => ModuleContext(module)));

        await windows.Received(reachPicker ? 1 : 0).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
        await windows.DidNotReceive().MessageBox(Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
        folder.EnumerateFileSystemInfos().Should().BeEmpty();
    }

    [Vb6Format]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restricted_font_substitution_is_shown_before_the_picker_and_can_be_cancelled(bool proceed)
    {
        var module = AddModule(TestHelpers.CreateProject(), "Module");
        settings.EditorFontFamily.Returns("Restricted, " + Font);
        fonts.Family("Restricted").Returns(_ => new PdfFontCandidate(SKData.CreateCopy(PrintFontFixtures.WithEmbeddingBits(2)), 0));
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(true);
        var noticed = false;
        windows.MessageBox(Arg.Any<string>(), "Print", MessageBoxButtons.OkCancel, MessageBoxIcon.Information)
            .Returns(call =>
            {
                call.ArgAt<string>(0).Should().Be($"“Restricted” will be replaced with “{Font}” in the PDF. "
                    + "Reason: the font license restricts embedding");
                noticed = true;
                folder.EnumerateFileSystemInfos().Should().BeEmpty();
                return proceed ? MessageBoxResult.Ok : MessageBoxResult.Cancel;
            });
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(_ =>
        {
            noticed.Should().BeTrue();
            return Path.Combine(folder.FullName, "Module.pdf");
        });

        await Execute(Service().CreatePrintCommand(() => ModuleContext(module)));

        noticed.Should().BeTrue();
        File.Exists(Path.Combine(folder.FullName, "Module.pdf")).Should().Be(proceed);
    }

    [Vb6Format]
    [Fact]
    public async Task Glyph_fallback_notice_applies_only_to_missing_characters()
    {
        const string primary = "HexIDE ASCII Test";
        var module = AddModule(TestHelpers.CreateProject(), "Module");
        module.UpdateCode("' aΩ");
        settings.EditorFontFamily.Returns(primary);
        fonts.Family(primary).Returns(_ => new PdfFontCandidate(SKData.CreateCopy(PrintFontFixtures.AsciiOnly()), 0));
        fonts.ForCharacter(primary, 'Ω').Returns(_ => PrintFontFixtures.Candidate());
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(true);
        windows.MessageBox(Arg.Any<string>(), "Print", MessageBoxButtons.OkCancel, MessageBoxIcon.Information)
            .Returns(MessageBoxResult.Cancel);

        await Execute(Service().CreatePrintCommand(() => ModuleContext(module)));

        await windows.Received(1).MessageBox($"Characters missing from “{primary}” will use “{Font}” in the PDF.",
            "Print", MessageBoxButtons.OkCancel, MessageBoxIcon.Information);
        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
    }

    [Vb6Format]
    [Fact]
    public async Task No_eligible_font_explains_the_refusal_without_opening_the_picker()
    {
        var module = AddModule(TestHelpers.CreateProject(), "Module");
        fonts.Family(Font).Returns((PdfFontCandidate?)null);
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(true);
        await Execute(Service().CreatePrintCommand(() => ModuleContext(module)));

        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains(Font) && message.Contains("unavailable")),
            "Print", icon: MessageBoxIcon.Error);
        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
        folder.EnumerateFileSystemInfos().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_interrupted_pdf_write_discards_temporary_bytes_and_keeps_the_destination(bool exists)
    {
        var path = Path.Combine(folder.FullName, "existing.pdf");
        if (exists)
            File.WriteAllText(path, "original");

        var command = () => PrintCodeService.WritePdf(path, stream =>
        {
            stream.Write("partial"u8);
            var temporary = folder.EnumerateFiles("*.tmp").Should().ContainSingle().Subject;
            if (!OperatingSystem.IsWindows())
                File.GetUnixFileMode(temporary.FullName).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            throw new IOException("interrupted");
        });

        command.Should().Throw<IOException>().WithMessage("interrupted");
        File.Exists(path).Should().Be(exists);
        if (exists)
            File.ReadAllText(path).Should().Be("original");
        folder.EnumerateFiles("*.tmp").Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task Pdf_picker_cannot_overwrite_a_source_file()
    {
        var module = AddModule(TestHelpers.CreateProject(), "Module");
        var source = Path.Combine(folder.FullName, "Module.bas");
        File.WriteAllText(source, module.Code);
        windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(true);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(source);

        await Execute(Service().CreatePrintCommand(() => ModuleContext(module)));

        File.ReadAllText(source).Should().Be(module.Code);
        folder.EnumerateFiles().Select(file => file.Name).Should().Equal("Module.bas");
        await windows.Received().MessageBox(Arg.Is<string>(message => message.Contains(source)),
            "Print", icon: MessageBoxIcon.Error);
    }

    private PrintCodeService Service(string region = "en-US") =>
        new(windows, editors, settings, localization, CultureInfo.GetCultureInfo(region), fonts);

    private static PrintContext ModuleContext(ModuleDefinition module) =>
        new(DocumentIdentity.For(module), module.Owner, null);

    private static ModuleDefinition AddModule(ProjectDefinition project, string name)
    {
        var module = TestHelpers.CreateModule(project, name);
        module.RecordOriginalHeader("");
        module.UpdateCode("' code");
        project.AddModule(module);
        return module;
    }

    private static async Task Execute(DelegateCommand command)
    {
        command.CanExecute(null).Should().BeTrue();
        command.Execute(null);
        await command.ExecutionTask!;
    }
}
