using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Recovery;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

public sealed class CompanionTextReadTests : IDisposable
{
    private const string FormFile = "Form1.frm";
    private const string FormCompanion = "Form1.frx";
    private const string ControlFile = "Control1.ctl";
    private const string ControlCompanion = "Control1.ctx";
    private const string OutsideAscii = "its text is outside ASCII (#6771)";
    private static readonly Vb6TextEncoding Japanese = new(932);

    // #6832 reuses the Label caption measured in VB6 SP6 in oracle PR #6794 (#6771).
    private static readonly string Caption = new string('あ', 65) + "A";
    private static readonly byte[] Record =
        [0x83, 0, 0, 0, .. Convert.FromHexString(string.Concat(Enumerable.Repeat("82A0", 65))), (byte)'A'];

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("hexide-companion-read-");

    public void Dispose() => directory.Delete(recursive: true);

    private static string Source(string root, string name, string caption) =>
        $"VERSION 5.00\r\nBegin VB.{root} {name}\r\n"
        + $"   Begin VB.Label Label1\r\n      Caption = {caption}\r\n   End\r\n"
        + $"End\r\nAttribute VB_Name = \"{name}\"\r\n";

    private static string Citation(string companion) => $"$\"{companion}\":0000";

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

    private static ComponentInstance Label(FormDefinition form) =>
        form.Components.Single(component => component.GetPropertyOrDefault(VBProperties.NameProperty) == "Label1");

    [Fact]
    public async Task Add_file_decodes_a_932_forms_companion_caption()
    {
        var (service, project) = await Open();
        var path = WriteDesigner(FormFile, FormCompanion, Source("Form", "Form1", Citation(FormCompanion)), Japanese);

        var form = (await service.AddExistingForm(project, path)).Document!;

        form.TextEncoding.Should().Be(Japanese);
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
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

        (await service.ReloadFormFromDisk(form)).Should().BeTrue();

        form.Code.Should().Contain("' 外部の編集");
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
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

        (await service.ReloadModuleFromDisk(module)).Should().BeTrue();

        module.FormPart.Should().BeSameAs(part);
        Label(part).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);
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
    }

    [Fact]
    public async Task Recovery_still_refuses_non_ASCII_companion_text()
    {
        var source = Source("Form", "Form1", Citation(FormCompanion));
        WriteDesigner(FormFile, FormCompanion, source, Japanese);
        var (service, project) = await Open("Form=Form1.frm\r\n");
        var form = project.Forms.Single();
        Label(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(Caption);

        // UnsavedFile doesn't record whether the source was read byte for byte. The form's code page alone
        // cannot establish that it's safe to decode the record (#6832).
        service.ApplyRecovered(form, new UnsavedFile(FormFile, source, FormCompanion, Record)).Should().BeTrue();

        CheckRefusal(form);
    }

    private static void CheckRefusal(FormDefinition form) =>
        FormDeserializer.UnreadableCompanionProperties(Label(form))
            .Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Caption", OutsideAscii));
}
