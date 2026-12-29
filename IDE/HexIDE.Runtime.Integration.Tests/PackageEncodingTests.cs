using System.Linq;
using System;
using System.IO;
using System.Reflection;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.Making;

namespace HexIDE.Runtime.Integration.Tests;

public sealed class PackageEncodingTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-package-" + Guid.NewGuid().ToString("N"));

    public PackageEncodingTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    [Theory]
    [InlineData(1252, "Café € “text”")]
    [InlineData(932, "日本語")]
    public async Task Package_sources_declare_utf8_independently_of_the_source_code_page(int codePage, string text)
    {
        var encoding = new Vb6TextEncoding(codePage, codePage == 65001);
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllBytes(vbp, Vb6TextFile.Encode($"Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nName=\"Test\"\r\nDescription=\"{text}\"\r\n", encoding));
        File.WriteAllBytes(Path.Join(dir, "Form1.frm"), Vb6TextFile.Encode(
            $"VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"{text}\"\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n", encoding));
        File.WriteAllBytes(Path.Join(dir, "Module1.bas"), Vb6TextFile.Encode(
            $"Attribute VB_Name = \"Module1\"\r\n' {text}\r\n", encoding));
        var project = (await new ProjectLoader { HostAnsi = encoding }.LoadAsync(vbp, new Sink())).Project;
        var originals = Directory.GetFiles(dir);
        var expected = originals.ToDictionary(path => path, path => Vb6TextFile.Decode(File.ReadAllBytes(path), encoding));

        var companion = Path.Join(dir, "Form1.frx");
        File.WriteAllBytes(companion, [0xE9, 0xFF, 0x00]);

        Vb6ProjectMaker.EncodePackageSources(project, project.AbsolutePath!);

        foreach (var path in originals)
        {
            File.ReadAllBytes(path).Take(3).Should().Equal([0xEF, 0xBB, 0xBF]);
            File.ReadAllText(path).ReplaceLineEndings().Should().Be(expected[path].ReplaceLineEndings());
        }
        File.ReadAllBytes(companion).Should().Equal([0xE9, 0xFF, 0x00]);
        project.Forms.Single().TextEncoding.Should().Be(encoding);
        project.Modules.Single().TextEncoding.Should().Be(encoding);
        project.TextEncoding.Should().Be(encoding);
    }

    // VB6 puts a long caption, and a text with a line break in it, in the companion as bytes of the code page. The package's form beside it is UTF-8, and those texts were gone from the
    // program (#9127). "Ã¤" is bytes that would be right as UTF-8 too, and must not be read so.
    [Theory]
    [InlineData(1252, "Café € “text” ")]
    [InlineData(1252, "Ã¤Ã¶Ã¼")]
    [InlineData(1251, "Привет, мир ")]
    [InlineData(932, "日本語、")]
    public async Task A_made_program_reads_the_texts_in_the_companions(int codePage, string text)
    {
        var encoding = new Vb6TextEncoding(codePage);
        var bytes = encoding.GetEncoding().GetBytes(string.Concat(Enumerable.Repeat(text, 12)));
        var expected = encoding.GetEncoding().GetString(bytes);
        var lines = encoding.GetEncoding().GetBytes(text + "\r\n" + text);
        byte[] picture = [0x6C, 0x74, 0, 0, 5, 0, 0, 0, 0xE4, 0xC3, 0xA4, 0xFF, 0];
        var item = encoding.GetEncoding().GetBytes(text);
        byte[] items = [2, 0, (byte)item.Length, 0, (byte)item.Length, 0, .. item, 1, 0, (byte)'b'];
        byte[] companion = [.. BitConverter.GetBytes(bytes.Length), .. bytes, (byte)lines.Length, .. lines, .. BitConverter.GetBytes(picture.Length), .. picture, .. items];
        var (textAt, pictureAt) = (4 + bytes.Length, 5 + bytes.Length + lines.Length);
        var listAt = pictureAt + 4 + picture.Length;
        string Designer(string root, string name, string file) =>
            $"VERSION 5.00\r\nBegin {root} {name} \r\n   Begin VB.Label Label1 \r\n      Caption         =   $\"{file}\":0000\r\n      Tag             =   $\"{file}\":0000\r\n      ToolTipText     =   $\"{file}\":0000\r\n   End\r\n"
            + $"   Begin VB.TextBox Text1 \r\n      MultiLine       =   -1  'True\r\n      Text            =   \"{file}\":{textAt:X4}\r\n   End\r\n"
            + $"   Begin VB.ListBox List1 \r\n      List            =   \"{file}\":{listAt:X4}\r\n   End\r\n"
            + $"   Begin VB.PictureBox Picture1 \r\n      Picture         =   \"{file}\":{pictureAt:X4}\r\n   End\r\nEnd\r\nAttribute VB_Name = \"{name}\"\r\n";
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllBytes(vbp, Vb6TextFile.Encode("Type=Exe\r\nForm=Form1.frm\r\nUserControl=Dial.ctl\r\nPropertyPage=Page.pag\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n", encoding));
        foreach (var (root, name, extension, beside) in new[] { ("VB.Form", "Form1", ".frm", "Form1.frx"), ("VB.UserControl", "Dial", ".ctl", "Dial.ctx"), ("VB.PropertyPage", "Page", ".pag", "Page.pgx") })
        {
            File.WriteAllBytes(Path.Join(dir, name + extension), Vb6TextFile.Encode(Designer(root, name, beside), encoding));
            File.WriteAllBytes(Path.Join(dir, beside), companion);
        }
        var project = (await new ProjectLoader { HostAnsi = encoding }.LoadAsync(vbp, new Sink())).Project;
        Texts(project).Should().Equal(Enumerable.Repeat<(string?, string?, string?, string?, string)>((expected, expected, expected, text + "\r\n" + text, text + "|b"), 3));

        Vb6ProjectMaker.EncodePackageSources(project, vbp);
        PackagedProjectFile.Write(project, dir, vbp, null);

        // The program runs anywhere: here, on a machine of another code page.
        var made = (await new ProjectLoader { HostAnsi = new Vb6TextEncoding(1253), IsForRun = true }.LoadAsync(vbp, new Sink())).Project;
        Texts(made).Should().Equal(Texts(project));
        foreach (var beside in new[] { "Form1.frx", "Dial.ctx", "Page.pgx" })
            File.ReadAllBytes(Path.Join(dir, beside)).Should().Equal(companion);

        static (string?, string?, string?, string?, string)[] Texts(ProjectDefinition project) =>
            [.. project.Forms.Concat(project.Modules.Select(module => module.FormPart!)).Select(form =>
            {
                ComponentInstance Named(string name) => form.Components.Single(control => control.GetPropertyOrDefault(VBProperties.NameProperty) == name);
                var label = Named("Label1");
                return (label.GetPropertyOrDefault(VBProperties.CaptionProperty), label.GetPropertyOrDefault(VBProperties.TagProperty)?.ToString(), label.GetPropertyOrDefault(VBProperties.ToolTipTextProperty),
                    Named("Text1").GetPropertyOrDefault(VBProperties.TextProperty), string.Join("|", ListItemState.ReadSavedItems(Named("List1")).Items!));
            })];
    }

    // A Toolbar is kept as it stands in the file, and read when the program makes the form.
    [Fact]
    public async Task And_the_text_of_a_control_on_a_toolbar()
    {
        var encoding = new Vb6TextEncoding(1251);
        var caption = string.Concat(Enumerable.Repeat("Привет, мир ", 12));
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllBytes(vbp, Vb6TextFile.Encode("Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n", encoding));
        File.WriteAllBytes(Path.Join(dir, "Form1.frm"), Vb6TextFile.Encode(
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Begin MSComctlLib.Toolbar Toolbar1 \r\n      Height          =   660\r\n      Width           =   6000\r\n      Begin VB.CommandButton Command1 \r\n"
            + "         Caption         =   $\"Form1.frx\":0000\r\n         Height          =   300\r\n         Width           =   3000\r\n      End\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n", encoding));
        File.WriteAllBytes(Path.Join(dir, "Form1.frx"), [.. BitConverter.GetBytes(caption.Length), .. encoding.GetEncoding().GetBytes(caption)]);
        var project = (await new ProjectLoader { HostAnsi = encoding }.LoadAsync(vbp, new Sink())).Project;
        Caption(project).Should().Be(caption);

        Vb6ProjectMaker.EncodePackageSources(project, vbp);
        PackagedProjectFile.Write(project, dir, vbp, null);

        Caption((await new ProjectLoader { HostAnsi = new Vb6TextEncoding(1253), IsForRun = true }.LoadAsync(vbp, new Sink())).Project).Should().Be(caption);

        static string? Caption(ProjectDefinition project)
        {
            var form = project.Forms.Single();
            var bar = ToolbarComponentClass.ReadForRuntime(form.Components[0].PreservedChildSubtrees.Single(), form)!;
            return bar.Components.Single(control => control.VBTypeName == "VB.CommandButton").GetPropertyOrDefault(VBProperties.CaptionProperty);
        }
    }

    // A line that names no code page says nothing, and neither does one for another file.
    [Theory]
    [InlineData("Companion Form1.frm=1251", 1251)]
    [InlineData("companion FORM1.FRM=932", 932)]
    [InlineData("Companion Form1.frm=", null)]
    [InlineData("Companion Form1.frm=-1", null)]
    [InlineData("Companion Form1.frm=99999", null)]
    [InlineData("Companion Form1.frm=70000000000", null)]
    [InlineData("Companion Form2.frm=1251", null)]
    [InlineData("Companion =1251", null)]
    [InlineData("Form1.frm=1251", null)]
    public void What_a_package_says_of_a_companion(string line, int? codePage) =>
        (ProjectEncodingRecords.ReadCompanion("[HexIDE]\r\n" + line + "\r\n", "Form1.frm")?.CodePage).Should().Be(codePage);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Check_reads_source_project_and_form_in_the_IDEs_encoding(bool form)
    {
        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllBytes(vbp, Vb6TextFile.Encode(
            $"Type=Exe\r\nForm={(form ? "Form1" : "Café")}.frm\r\nName=\"{(form ? "Test" : "Café")}\"\r\n", new(1252)));
        File.WriteAllBytes(Path.Join(dir, form ? "Form1.frm" : "Café.frm"), Vb6TextFile.Encode(
            $"VERSION 5.00\r\nBegin VB.Form Form1\r\n{(form ? "Begin VB.Café Thing\r\nEnd\r\n" : "")}End\r\n", new(1252)));
        var method = typeof(HexIDE.Standalone.Program).GetMethod("RunCheck", BindingFlags.NonPublic | BindingFlags.Static)!;
        using var output = new StringWriter();
        var previous = Console.Out;
        try
        {
            Console.SetOut(output);
            method.Invoke(null, [vbp]).Should().Be(form ? 1 : 0);
            output.ToString().Should().Contain(form ? "VB.Café" : "Project: Café").And.NotContain("�");
        }
        finally { Console.SetOut(previous); }
    }
}
