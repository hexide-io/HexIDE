using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Recovery;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

public sealed class CompanionTextReadTests : IDisposable
{
    internal const string FormFile = "Form1.frm";
    internal const string FormCompanion = "Form1.frx";
    private const string ControlFile = "Control1.ctl";
    private const string ControlCompanion = "Control1.ctx";
    private const string OutsideAscii = "its text is outside ASCII (#6771)";
    internal static readonly Vb6TextEncoding Japanese = new(932);

    // #6832 reuses the Label caption measured in VB6 SP6 in oracle PR #6794 (#6771).
    internal static readonly string Caption = new string('あ', 65) + "A";
    internal static readonly byte[] Record =
        [0x83, 0, 0, 0, .. Convert.FromHexString(string.Concat(Enumerable.Repeat("82A0", 65))), (byte)'A'];

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("hexide-companion-read-");

    public void Dispose() => directory.Delete(recursive: true);

    internal static string Source(string root, string name, string caption) =>
        $"VERSION 5.00\r\nBegin VB.{root} {name}\r\n"
        + $"   Begin VB.Label Label1\r\n      Caption = {caption}\r\n   End\r\n"
        + $"End\r\nAttribute VB_Name = \"{name}\"\r\n";

    internal static string Citation(string companion) => $"$\"{companion}\":0000";

    private string WriteDesigner(string file, string companion, string source, Vb6TextEncoding encoding)
    {
        var path = Path.Join(directory.FullName, file);
        File.WriteAllBytes(path, Vb6TextFile.Encode(source, encoding));
        File.WriteAllBytes(Path.Join(directory.FullName, companion), Record);
        return path;
    }

    private async Task<(ProjectService Service, ProjectDefinition Project)> Open(string members = "")
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var (service, manager, _) = CreateService(Substitute.For<IWindowManager>(), localization, new EventBus());
        service.HostAnsi = Japanese;
        var path = Path.Join(directory.FullName, "P.vbp");
        File.WriteAllText(path, $"Type=Exe\r\n{members}Name=\"P\"\r\n");
        await service.OpenProject(path);
        return (service, manager.LoadedProjects.Single());
    }

    internal static ComponentInstance Label(FormDefinition form) =>
        form.Components.Single(component => component.GetPropertyOrDefault(VBProperties.NameProperty) == "Label1");

    [Fact]
    public async Task Add_file_decodes_a_932_forms_companion_caption()
    {
        var (service, project) = await Open();
        var path = WriteDesigner(FormFile, FormCompanion, Source("Form", "Form1", Citation(FormCompanion)), Japanese);

        var form = (await service.AddExistingForm(project, path)).Document!;

        form.TextEncoding.Should().Be(Japanese);
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        form.ReadByteForByte.Should().BeFalse();
    }

    [Fact]
    public async Task Reload_keeps_the_caption_that_opening_a_932_form_decoded()
    {
        var source = Source("Form", "Form1", Citation(FormCompanion));
        var path = WriteDesigner(FormFile, FormCompanion, source, Japanese);
        var (service, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        // The reload must use the form's last read code page, even when the host's is different.
        service.HostAnsi = new Vb6TextEncoding(1252);
        File.WriteAllBytes(path, Vb6TextFile.Encode(source + "' 外部の編集\r\n", Japanese));
        form.ReadByteForByte = null;

        (await service.ReloadFormFromDisk(form)).Should().BeTrue();

        form.Code.Should().Contain("' 外部の編集");
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        form.ReadByteForByte.Should().BeFalse();
    }

    // The .ctx fixture moves the measured Label record into a UserControl to exercise the shared reader.
    [Fact]
    public async Task Add_file_decodes_a_932_user_controls_companion_caption()
    {
        var (service, project) = await Open();
        var path = WriteDesigner(ControlFile, ControlCompanion,
            Source("UserControl", "Control1", Citation(ControlCompanion)), Japanese);

        var module = (await service.AddExistingModule(project, path, ModuleKind.UserControl)).Document!;

        module.TextEncoding.Should().Be(Japanese);
        Label(module.FormPart!).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        module.ReadByteForByte.Should().BeFalse();
        module.FormPart!.ReadByteForByte.Should().BeFalse();
    }

    [Fact]
    public async Task Reload_decodes_a_932_user_controls_companion_caption()
    {
        var source = Source("UserControl", "Control1", "\"Before\"");
        WriteDesigner(ControlFile, ControlCompanion, source, Japanese);
        var (service, project) = await Open("UserControl=Control1.ctl\r\n");
        var module = project.Modules.Single();
        var part = module.FormPart!;
        Label(part).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("Before");
        WriteDesigner(ControlFile, ControlCompanion, Source("UserControl", "Control1", Citation(ControlCompanion)), Japanese);
        part.ReadByteForByte = null;
        module.ReadByteForByte.Should().BeNull();

        (await service.ReloadModuleFromDisk(module)).Should().BeTrue();

        module.FormPart.Should().BeSameAs(part);
        Label(part).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        part.ReadByteForByte.Should().BeFalse();
    }

    // A reload whose designer the reader refuses takes nothing (#8558), so what the earlier read vouched for still stands (#6953).
    [Fact]
    public async Task A_designer_reload_the_reader_refuses_leaves_the_member_and_its_read_outcome_alone()
    {
        WriteDesigner(ControlFile, ControlCompanion, Source("UserControl", "Control1", Citation(ControlCompanion)), Japanese);
        var (service, project) = await Open("UserControl=Control1.ctl\r\n");
        var module = project.Modules.Single();
        var part = module.FormPart!;
        module.ReadByteForByte.Should().BeFalse();
        WriteDesigner(ControlFile, ControlCompanion, Source("Label", "Control1", "\"Replaced\""), new Vb6TextEncoding(1252));

        var (code, encoding) = (module.Code, module.TextEncoding);

        (await service.ReloadModuleFromDisk(module)).Should().BeFalse();

        module.FormPart.Should().BeSameAs(part);
        Label(part).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption, "the reader refused the new designer");
        module.ReadByteForByte.Should().BeFalse();
        (module.Code, module.TextEncoding).Should().Be((code, encoding));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Add_file_still_refuses_non_ASCII_companion_text_without_an_ANSI_code_page(bool utf8)
    {
        var (service, project) = await Open();
        var encoding = utf8 ? Vb6TextEncoding.Utf8WithBom : Vb6TextEncoding.Latin1;
        var source = Source("Form", "Form1", Citation(FormCompanion));
        if (!utf8)
            source += "'\u0081\r\n"; // An incomplete 932 pair sends the form through the byte-for-byte fallback.
        var path = WriteDesigner(FormFile, FormCompanion, source, encoding);

        var added = await service.AddExistingForm(project, path);

        added.Document!.TextEncoding.Should().Be(encoding);
        added.UnreadableInCodePage.Should().Be(utf8 ? null : Japanese.CodePage);
        CheckRefusal(added.Document);
        added.Document.ReadByteForByte.Should().Be(!utf8);
    }

    [Fact]
    public async Task Recovery_still_refuses_non_ASCII_companion_text()
    {
        var source = Source("Form", "Form1", Citation(FormCompanion));
        WriteDesigner(FormFile, FormCompanion, source, Japanese);
        var (service, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);

        // UnsavedFile doesn't record whether the source was read byte for byte, so this overload means "not known".
        // The form's code page alone cannot establish that it's safe to decode the record (#6832, #6953).
        service.ApplyRecovered(form, new UnsavedFile(FormFile, source, FormCompanion, Record)).Should().BeTrue();

        CheckRefusal(form);
    }

    [Fact]
    public async Task Recovery_decodes_companion_text_the_snapshot_read_in_its_code_page()
    {
        var source = Source("Form", "Form1", Citation(FormCompanion));
        WriteDesigner(FormFile, FormCompanion, source, Japanese);
        var (service, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);

        form.TextEncoding = new Vb6TextEncoding(1252);
        form.ReadByteForByte = true;
        service.ApplyRecovered(form, FormBackup(source, false)).Should().BeTrue();

        CheckCaption(form);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public async Task Recovery_ignores_the_live_form_flag(bool? readByteForByte)
    {
        var source = Source("Form", "Form1", Citation(FormCompanion));
        WriteDesigner(FormFile, FormCompanion, source, Japanese);
        var (service, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();
        form.ReadByteForByte.Should().BeFalse();
        // A code page other than the backup's, so the assertion below can tell whose the member keeps.
        var western = new Vb6TextEncoding(1252);
        form.TextEncoding = western;

        service.ApplyRecovered(form, FormBackup(source, readByteForByte)).Should().BeTrue();

        CheckRefusal(form);
        form.ReadByteForByte.Should().Be(readByteForByte);
        form.TextEncoding.Should().Be(western, "only a backup whose companion is decoded in its code page hands that code page on");
    }

    [Fact]
    public async Task Opening_a_form_read_byte_for_byte_records_the_fallback()
    {
        var source = Source("Form", "Form1", Citation(FormCompanion)) + "'\u0081\r\n";
        WriteDesigner(FormFile, FormCompanion, source, Vb6TextEncoding.Latin1);
        var (_, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();

        CheckRefusal(form);
        form.ReadByteForByte.Should().BeTrue();
    }

    // Only HexIDE's own VB6 format records an outcome: a form format of a project's own, even VB6's, and a whole-project
    // format of another kind both leave it unknown, as opening a contributed project does (#7554).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_project_with_its_own_form_reader_keeps_the_read_outcome_unknown(bool ownFormFormat)
    {
        var (service, _) = await Open();
        var project = ownFormFormat
            ? new ProjectDefinition(VBProjectType.EXE, "Template") { FormFormat = new Vb6ProjectFileFormat() }
            : new ProjectDefinition(VBProjectType.EXE, "Template") { Format = new StandInFormat() };
        var path = WriteDesigner(FormFile, FormCompanion, Source("Form", "Form1", Citation(FormCompanion)), Japanese);

        var form = (await service.AddExistingForm(project, path)).Document!;

        if (ownFormFormat)
            Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        form.ReadByteForByte.Should().BeNull();
        (await service.ReloadFormFromDisk(form)).Should().BeTrue();
        form.ReadByteForByte.Should().BeNull();
    }

    [Theory]
    [InlineData("UserControl", "ctl", "ctx", ModuleKind.UserControl)]
    [InlineData("PropertyPage", "pag", "pgx", ModuleKind.PropertyPage)]
    public async Task Recovery_decodes_a_designer_modules_companion_and_updates_its_existing_half(
        string kindName, string extension, string companionExtension, ModuleKind kind)
    {
        const string name = "Designer1";
        var file = $"{name}.{extension}";
        var companion = $"{name}.{companionExtension}";
        WriteDesigner(file, companion, Source(kindName, name, "\"On disk\""), Japanese);
        var (service, project) = await Open($"{kindName}={file}\r\n");
        var module = project.Modules.Single();
        var part = module.FormPart!;
        module.ReadByteForByte.Should().BeFalse();
        part.ReadByteForByte = true;
        module.ReadByteForByte.Should().BeTrue();

        var content = new UnsavedFile(file, Source(kindName, name, Citation(companion)), companion, Record);
        var backup = new UnsavedDocument(name, kind.ToString(), module.AbsolutePath, Japanese, content, ReadByteForByte: false);
        service.ApplyRecovered(module, backup).Should().BeTrue();

        module.FormPart.Should().BeSameAs(part);
        CheckCaption(part);
    }

    // The designer half is read by its own branch, so the allowlist is checked there too: a module opened in 932 holds
    // false, and a backup recording no outcome, or a byte-for-byte one, still refuses.
    [Theory]
    [InlineData("UserControl", "ctl", "ctx", ModuleKind.UserControl, null)]
    [InlineData("UserControl", "ctl", "ctx", ModuleKind.UserControl, true)]
    [InlineData("PropertyPage", "pag", "pgx", ModuleKind.PropertyPage, null)]
    [InlineData("PropertyPage", "pag", "pgx", ModuleKind.PropertyPage, true)]
    public async Task Recovery_ignores_the_live_designer_module_flag(
        string kindName, string extension, string companionExtension, ModuleKind kind, bool? readByteForByte)
    {
        const string name = "Designer1";
        var file = $"{name}.{extension}";
        var companion = $"{name}.{companionExtension}";
        WriteDesigner(file, companion, Source(kindName, name, "\"On disk\""), Japanese);
        var (service, project) = await Open($"{kindName}={file}\r\n");
        var module = project.Modules.Single();
        var part = module.FormPart!;
        module.ReadByteForByte.Should().BeFalse();
        var western = new Vb6TextEncoding(1252);
        module.TextEncoding = western;

        var content = new UnsavedFile(file, Source(kindName, name, Citation(companion)), companion, Record);
        var backup = new UnsavedDocument(name, kind.ToString(), module.AbsolutePath, Japanese, content, ReadByteForByte: readByteForByte);
        service.ApplyRecovered(module, backup).Should().BeTrue();

        module.FormPart.Should().BeSameAs(part);
        CheckRefusal(part);
        module.ReadByteForByte.Should().Be(readByteForByte);
        module.TextEncoding.Should().Be(western);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task Readding_a_recovered_form_uses_the_snapshot_read_outcome(bool? readByteForByte)
    {
        var (service, project) = await Open();
        var source = Source("Form", "Form1", Citation(FormCompanion));

        var form = service.AddRecovered(project, FormBackup(source, readByteForByte)).Should().BeOfType<FormDefinition>().Subject;

        CheckRestoredCaption(form, readByteForByte);
        form.AbsolutePath.Should().BeNull();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(null, false)]
    [InlineData(false, true)]
    [InlineData(null, true)]
    public async Task Restoring_an_unsaved_project_uses_the_snapshot_read_outcome(bool? readByteForByte, bool hasFile)
    {
        var (service, _) = await Open();
        var source = Source("Form", "Form1", Citation(FormCompanion));
        var projectText = "Type=Exe\r\nForm=Form1.frm\r\nName=\"Scratch\"\r\n";
        var renderedAt = Path.Join(directory.FullName, "Scratch", "Scratch.vbp");
        // A caption of its own on disk, so a restore that skipped the backup would show it.
        var formPath = hasFile ? WriteDesigner(FormFile, FormCompanion, Source("Form", "Form1", "\"On disk\""), Japanese) : null;
        if (hasFile)
            projectText = projectText.Replace("Form=Form1.frm", @"Form=..\Form1.frm");
        var backup = new UnsavedProject("Scratch", null, null, Japanese, new UnsavedFile("Scratch.vbp", projectText),
            [FormBackup(source, readByteForByte) with { Path = formPath }], renderedAt);

        var restored = await service.RestoreUnsavedProject(backup, []);

        var form = restored!.Forms.Single();
        CheckRestoredCaption(form, readByteForByte);
        var restoredPath = form.AbsolutePath is { } path ? Path.GetFullPath(path) : null;
        restoredPath.Should().Be(formPath);
        restored.AbsolutePath.Should().BeNull();
    }

    private static UnsavedDocument FormBackup(string source, bool? readByteForByte) =>
        new("Form1", "Form", null, Japanese, new UnsavedFile(FormFile, source, FormCompanion, Record), ReadByteForByte: readByteForByte);

    private static void CheckRestoredCaption(FormDefinition form, bool? readByteForByte)
    {
        if (readByteForByte == false)
            CheckCaption(form);
        else
            CheckRefusal(form);
        form.ReadByteForByte.Should().Be(readByteForByte);
        form.TextEncoding.Should().Be(Japanese);
    }

    internal static void CheckCaption(FormDefinition form)
    {
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
        FormDeserializer.UnreadableCompanionProperties(Label(form)).Should().BeEmpty();
        form.ReadByteForByte.Should().BeFalse();
        form.TextEncoding.Should().Be(Japanese);
    }

    internal static void CheckRefusal(FormDefinition form) =>
        FormDeserializer.UnreadableCompanionProperties(Label(form))
            .Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Caption", OutsideAscii));
}
