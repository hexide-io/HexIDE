using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class ImageListTests : BaseVBTestFixture
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    internal static string Corpus(string name)
    {
        var root = RepoTree.Root();
        var basePath = Path.Join(root, "corpus", "inbox-controls");
        var saved = Path.Join(basePath, "saved", "imagelist");
        return Path.Join(Directory.Exists(saved) ? saved : Path.Join(basePath, "pending", "imagelist"), name, "Form1.frm");
    }

    // #7588, VB6 SP6 native and p-code, 2026-12-22: ImageWidth, ImageHeight and the colour drawn after ListImages.Add of
    // a form icon holding these images, in this order (a-forms-window-icon-no-icon-line.md).
    [Theory]
    [InlineData(32, 16, 32, 48)]
    [InlineData(16, 16, 48)]
    [InlineData(48, 48, 16)]
    [InlineData(16, 16)]
    [InlineData(48, 48)]
    [InlineData(32, 48, 32, 16)]
    public void A_form_icon_supplies_its_first_32_by_32_image_or_its_first(int taken, params int[] sizes)
    {
        var file = new byte[6 + 16 * sizes.Length + sizes.Length];
        file[2] = 1;
        file[4] = (byte)sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            var entry = 6 + 16 * i;
            var data = 6 + 16 * sizes.Length + i;
            file[entry] = file[entry + 1] = (byte)sizes[i];
            file[entry + 8] = 1;
            file[entry + 12] = (byte)data;
            file[data] = (byte)sizes[i]; // stands for the image, to show which one was kept
        }

        var picture = ImageListPictureObject.FromIcon(new PanelPicture(file))!;

        (picture.PixelWidth, picture.PixelHeight).Should().Be((taken, taken));
        picture.Payload.Should().HaveCount(23);
        picture.Payload[^1].Should().Be((byte)taken);
    }

    [Fact]
    public void An_icon_from_a_resource_is_unmeasured() =>
        ImageListPictureObject.FromIcon(new PanelPicture([0, 0, 1, 0, 1, 0, 16, 16], resourceIcon: true)).Should().BeNull();

    // #1083, issuecomment-6427015606 and its empty-Key follow-up: these are VB6's own saves.
    [Theory]
    [InlineData("three")]
    [InlineData("custom")]
    [InlineData("empty-key")]
    public void Vb6_saved_images_load_and_round_trip_verbatim(string name)
    {
        var path = Corpus(name);
        var source = Vb6TextFile.ReadAllText(path);
        var bytes = File.ReadAllBytes(Path.ChangeExtension(path, ".frx"));
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(),
            FrxDeserializer.Read(bytes, source))!;
        form.Components.Should().Contain(c => c.BaseClass.VBTypeName == "MSComctlLib.ImageList");
        var output = new FormSerializer().Serialize(form, "Form1.frm");
        output.frmText.ReplaceLineEndings().Should().Be(source.ReplaceLineEndings());
        output.frxContent.Should().Equal(bytes);
    }

    private Avalonia.Controls.Control Loaded(string name = "three")
    {
        var path = Corpus(name);
        var source = Vb6TextFile.ReadAllText(path);
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(),
            FrxDeserializer.Read(File.ReadAllBytes(Path.ChangeExtension(path, ".frx")), source))!;
        var component = form.Components.Single(c => c.BaseClass.VBTypeName == "MSComctlLib.ImageList");
        var control = ((HexIDE.Runtime.Components.ComponentBaseClass)component.BaseClass).Instantiate(component);
        context.AllocVariable(rootEnv, "il", new Vb6Value((Avalonia.Controls.Control)control));
        return control;
    }

    // #2265, oracle/in-box-classes-a-bare-name-binds-to-the-first-library.md.
    [Theory]
    [InlineData("ImageList", "il", "ImageList")]
    [InlineData("ListImages", "il.ListImages", "IImages")]
    [InlineData("ListImage", "il.ListImages(1)", "IImage")]
    public async Task Library_typed_image_slots_preserve_their_class(string name, string expression, string typeName)
    {
        Loaded();
        var interpreter = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, $"""
            Dim x As {name}, q As MSComctlLib.{name}, original As Object
            Debug.Print TypeName(x), TypeName(q)
            Set original = {expression}
            Set x = original
            Set q = original
            Debug.Print TypeName(x), TypeName(q), x Is q
            Debug.Print TypeOf x Is {name}, TypeOf q Is MSComctlLib.{name}
            On Error Resume Next
            Set x = New Collection
            Debug.Print Err.Number, x Is original
            Err.Clear
            Set q = New Collection
            Debug.Print Err.Number, q Is original
            """);
        interpreter.SetAppInfo(new AppInfo(ControlLibraries: [Components.InBox.ControlLibraries.MSComctlLib]));
        await interpreter.Execute();
        debug.Select(v => v.Value?.ToString()).Should().Equal("Nothing", "Nothing", typeName, typeName,
            "True", "True", "True", "13", "True", "13", "True");
    }

    // #1083 issuecomment-6427015606: interface names, picture types/sizes, keys/tags and For Each order.
    [Fact]
    public async Task Saved_images_are_available_to_the_interpreter()
    {
        Loaded();
        await Run("Debug.Print TypeName(il)\nDebug.Print TypeOf il Is MSComctlLib.ImageList\nDebug.Print TypeName(il.ListImages)\n" +
            "For Each li In il.ListImages\nDebug.Print TypeName(li), CStr(li.Index), li.Key, li.Tag, CStr(li.Picture.Type), CStr(li.Picture.Width)\nNext\n" +
            "Debug.Print CStr(il.ListImages!red.Index)\nDim images\nSet images = il.ListImages\nDebug.Print images(2).Key\n");
        AssertDebugLog(["ImageList", true, "IImages", "IImage", "1", "red", "t1", "1", "423",
            "IImage", "2", "blue", "", "1", "423", "IImage", "3", "ico", "t3", "3", "423", "1", "blue"]);
    }

    // The Tag is one more that holds it, until it's given something else.
    [Theory]
    [InlineData("Set u = New Collection\nu.Add 42\nSet il.ListImages(1).Tag = u", "Debug.Print il.ListImages(1).Tag.Count", "1")]
    [InlineData("Dim c As New Collection\nc.Add 42\nSet il.ListImages(1).Tag = c", "Debug.Print il.ListImages(1).Tag.Count", "1")]
    [InlineData("Set il.ListImages(1).Tag = New K", "Debug.Print \"held\"\nSet il.ListImages(1).Tag = New K\nDebug.Print \"next\"\nil.ListImages(1).Tag = 5\nDebug.Print il.ListImages(1).Tag", "held gone next gone 5")]
    public async Task A_Tag_holds_the_object_it_is_given(string give, string then, string expected)
    {
        Loaded();
        await RunClasses($"Sub Give()\n{give}\nEnd Sub\nGive\n{then}", ("K", "Private Sub Class_Terminate()\nDebug.Print \"gone\"\nEnd Sub"));

        string.Join(' ', debug.Select(line => line.Value?.ToString())).Should().Be(expected);
    }

    // #1083 issuecomment-6427015606: a String is always a key; Empty, Null, bounds and half-even indices.
    [Theory]
    [InlineData("\"missing\"", 35601)]
    [InlineData("\"1\"", 35601)]
    [InlineData("Empty", 35601)]
    [InlineData("\"\"", 35603)]
    [InlineData("Null", 35603)]
    [InlineData("0", 35600)]
    [InlineData("-1", 35600)]
    [InlineData("99", 35600)]
    [InlineData("True", 35600)]
    public async Task Lookup_and_remove_raise_the_measured_errors(string index, int error)
    {
        Loaded();
        await Run($"On Error Resume Next\nSet li = il.ListImages({index})\nDebug.Print Err.Number\nErr.Clear\nil.ListImages.Remove {index}\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value((long)error), new Vb6Value((long)error)]);
    }

    // #7588, oracle PR #7682: VB6 SP6 native and p-code agree on case-sensitive lookup and insertion.
    [Theory]
    [InlineData("key1")]
    [InlineData("KEY1")]
    public async Task Lookup_requires_the_exact_key_case(string key)
    {
        Loaded();
        await Run($"""
            Set p = il.ListImages(1).Picture
            il.ListImages.Clear
            il.ListImages.Add , "Key1", p
            On Error Resume Next
            Set li = il.ListImages("{key}")
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(35601L)]);
    }

    [Fact]
    public async Task Add_accepts_a_key_with_different_case()
    {
        Loaded();
        await Run("""
            Set p = il.ListImages(1).Picture
            il.ListImages.Clear
            il.ListImages.Add , "Key1", p
            il.ListImages.Add , "KEY1", p
            Debug.Print il.ListImages.Count
            """);
        AssertDebugLog([2]);
    }

    // #1083 issuecomment-6427015606: insertion, rounding, renumbering and Clear's size reset.
    [Fact]
    public async Task Add_remove_and_clear_update_indices_and_dimensions()
    {
        Loaded();
        await Run("Set p = il.ListImages(1).Picture\nil.ListImages.Clear\nDebug.Print il.ImageWidth, il.ImageHeight\n" +
            "Set li = il.ListImages.Add(, \"r\", p)\nSet li = il.ListImages.Add(, \"b\", p)\n" +
            "Set li = il.ListImages.Add(1, \"first\", p)\nDebug.Print il.ImageWidth, il.ImageHeight, CStr(li.Index)\n" +
            "Debug.Print il.ListImages(1.5).Key, il.ListImages(2.5).Key\nil.ListImages.Remove \"first\"\n" +
            "Debug.Print il.ListImages(1).Key, CStr(il.ListImages(2).Index)\nil.ListImages.Remove 1\nDebug.Print il.ListImages(1).Key\n");
        AssertDebugLog([0, 0, 16, 16, "1", "r", "r", "r", "2", "b"]);
    }

    // VB6 SP6, native and p-code, 2026-12-25: a 32 by 32 icon added to an empty list set to 16 by 16 leaves ImageWidth at 16.
    [Fact]
    public async Task A_size_set_before_the_first_picture_stays()
    {
        Loaded();
        await Run("Set p = il.ListImages(1).Picture\nil.ListImages.Clear\nil.ImageWidth = 8: il.ImageHeight = 8\n" +
            "Set li = il.ListImages.Add(, \"r\", p)\nDebug.Print il.ImageWidth, il.ImageHeight\n" +
            "il.ListImages.Clear\nSet li = il.ListImages.Add(, \"r\", p)\nDebug.Print il.ImageWidth, il.ImageHeight\n");
        AssertDebugLog([8, 8, 16, 16]);
    }

    // #1083 issuecomment-6427015606: duplicate/numeric keys, missing/invalid pictures, read-only members and circular Tag.
    [Theory]
    [InlineData("il.ListImages.Add , \"red\", p", 35602)]
    [InlineData("il.ListImages.Add , \"5\", p", 35603)]
    [InlineData("il.ListImages.Add , 7, p", 35603)]
    [InlineData("il.ListImages.Add 0, , p", 35600)]
    [InlineData("il.ListImages.Add 99, , p", 35600)]
    [InlineData("il.ListImages.Add , \"nopic\"", 35607)]
    [InlineData("il.ListImages.Add , , Nothing", 481)]
    [InlineData("il.ListImages.Add , , \"abc\"", 13)]
    [InlineData("li.Index = 1", 383)]
    [InlineData("Set li.Picture = Nothing", 383)]
    [InlineData("li.Key = \"blue\"", 35602)]
    [InlineData("Set li.Tag = il", 35700)]
    [InlineData("Set il.ListImages = Nothing", 383)]
    [InlineData("il.ListImages.Count = 3", 383)]
    [InlineData("il.ImageWidth = 32", 35611)]
    [InlineData("il.ListImages.Clear\nil.ImageWidth = -1", 380)]
    [InlineData("il.ListImages.Clear\nil.ImageWidth = 40000", 6)]
    public async Task Mutations_raise_the_measured_errors(string statement, int error)
    {
        Loaded();
        await Run("Set li = il.ListImages(1)\nSet p = li.Picture\nOn Error Resume Next\n" + statement + "\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value((long)error)]);
    }

    // Supervisor decisions on #1083: these members exist but refuse rather than fabricate a handle or picture.
    [Theory]
    [InlineData("Debug.Print il.hImageList")]
    [InlineData("Set p = il.Overlay(1, 2)")]
    [InlineData("Set p = il.ListImages(1).ExtractIcon")]
    public async Task Deferred_members_refuse_even_under_resume_next(string statement)
    {
        Loaded();
        await ((Func<Task>)(() => Run("On Error Resume Next\n" + statement + "\n"))).Should().ThrowAsync<NotImplementedException>();
    }

    [Fact]
    public async Task AboutBox_refuses_by_design()
    {
        Loaded();
        var act = () => Run("On Error Resume Next\nil.AboutBox");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage("*ImageList.AboutBox*Microsoft*");
    }

    // #7588, oracle PR #7682: VB6 SP6 native and p-code stores into the empty list.
    [Theory]
    [InlineData("ImageWidth", "\"16\"", 0, 16)]
    [InlineData("ImageWidth", "16.6", 0, 17)]
    [InlineData("ImageWidth", "True", 380, 24)]
    [InlineData("ImageWidth", "CCur(20)", 0, 20)]
    [InlineData("ImageHeight", "\"16\"", 0, 16)]
    [InlineData("ImageHeight", "16.6", 0, 17)]
    [InlineData("ImageHeight", "True", 380, 24)]
    [InlineData("ImageHeight", "CCur(20)", 0, 20)]
    public async Task Measured_dimension_conversions(string member, string expression, int error, int expected)
    {
        Loaded();
        await Run($"""
            il.ListImages.Clear
            il.{member} = 24
            On Error Resume Next
            il.{member} = {expression}
            Debug.Print Err.Number, il.{member}, TypeName(il.{member})
            """);
        AssertDebugLog([new Vb6Value((long)error), expected, "Integer"]);
    }

    [Theory]
    [InlineData("MaskColor", "\"255\"", 0, 255L)]
    [InlineData("MaskColor", "255.5", 0, 256L)]
    [InlineData("MaskColor", "True", 0, -1L)]
    [InlineData("BackColor", "\"&HFF&\"", 13, 65280L)]
    public async Task Measured_color_conversions(string member, string expression, int error, long expected)
    {
        Loaded();
        await Run($"""
            il.ListImages.Clear
            il.BackColor = vbGreen
            On Error Resume Next
            il.{member} = {expression}
            Debug.Print Err.Number, il.{member}, TypeName(il.{member})
            """);
        AssertDebugLog([new Vb6Value((long)error), new Vb6Value(expected), "Long"]);
    }

    // Measured in #8913.
    [Theory]
    [InlineData("il.BackColor", "\"255\"", 0, "255")]
    [InlineData("il.BackColor", "\"-1\"", 380, "-2147483643")]
    [InlineData("il.BackColor", "True", 380, "-2147483643")]
    [InlineData("il.BackColor", "Null", 94, "-2147483643")]
    [InlineData("il.BackColor", "Empty", 0, "0")]
    [InlineData("il.MaskColor", "True", 0, "-1")]
    [InlineData("il.MaskColor", "1E+20", 6, "12632256")]
    [InlineData("il.MaskColor", "2.5", 0, "2")]
    [InlineData("il.UseMaskColor", "0.1", 0, "True")]
    [InlineData("il.UseMaskColor", "Empty", 0, "False")]
    [InlineData("il.ListImages(1).Key", "True", 0, "True")]
    [InlineData("il.ListImages(1).Key", "2.5", 35603, "red")]
    [InlineData("il.ListImages(1).Key", "Null", 94, "red")]
    [InlineData("il.ListImages(1).Tag", "2.5", 0, "2.5")]
    public async Task Values_are_converted_as_measured(string member, string value, int error, string read)
    {
        Loaded();
        await Run($"""
            On Error Resume Next
            il.ListImages(1).Key = "red"
            {member} = {value}
            Debug.Print Err.Number, CStr({member})
            """);
        AssertDebugLog([new Vb6Value((long)error), read]);
    }

    [Theory]
    [InlineData("Empty", 35601)]
    [InlineData("Null", 35603)]
    [InlineData("\"\"", 35603)]
    [InlineData("\"1\"", 35601)]
    [InlineData("0", 35600)]
    [InlineData("1.4", 0)]
    public async Task An_index_is_read_as_measured(string index, int error)
    {
        Loaded();
        await Run($"On Error Resume Next\nSet li = il.ListImages({index})\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value((long)error)]);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("\"True\"")]
    [InlineData("\"1\"")]
    [InlineData("0.5")]
    public async Task Measured_UseMaskColor_conversions(string expression)
    {
        Loaded();
        await Run($"""
            il.ListImages.Clear
            il.UseMaskColor = False
            il.UseMaskColor = {expression}
            Debug.Print il.UseMaskColor
            """);
        AssertDebugLog([true]);
    }

    // #4849: zero is known to name no drawing surface, even without a window.
    [Fact]
    public async Task Draw_zero_is_a_noop()
    {
        Loaded();
        await Run("il.ListImages(1).Draw 0\nDebug.Print \"survived\"\n");
        AssertDebugLog(["survived"]);
    }

    // #1083 issuecomment-6427015606: defaults, writable mask/color properties, Variant tags and no default member.
    [Fact]
    public async Task Properties_tags_and_the_invisible_extender_match_the_probe()
    {
        Loaded();
        await Run("Debug.Print il.MaskColor, il.BackColor, il.UseMaskColor, TypeName(il.ListImages.Count)\n" +
            "il.MaskColor = &HFF00FF\nil.BackColor = vbRed\nil.UseMaskColor = False\n" +
            "Debug.Print il.MaskColor, il.BackColor, il.UseMaskColor\nSet li = il.ListImages(1)\n" +
            "li.Tag = 42\nli.Key = \"r2\"\nDebug.Print li.Tag, li.Key\nli.Key = \"\"\nDebug.Print li.Key\n" +
            "On Error Resume Next\nv = li\nDebug.Print Err.Number\nErr.Clear\n" +
            "Debug.Print il.Left\nDebug.Print Err.Number\nErr.Clear\nDebug.Print il.Index\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(12632256L), new Vb6Value(-2147483643L), true, "Integer",
            new Vb6Value(16711935L), new Vb6Value(255L), false, 42, "r2", "", new Vb6Value(438L), new Vb6Value(393L), new Vb6Value(343L)]);

        debug.Clear();
        Loaded("custom");
        await Run("Debug.Print il.ImageWidth, il.ImageHeight, il.UseMaskColor\n" +
            "Debug.Print CStr(il.ListImages(1).Picture.Width), CStr(il.ListImages(1).Picture.Height)\n");
        AssertDebugLog([24, 20, false, "847", "847"]);

        debug.Clear();
        context = new ModuleExecutionContext();
        rootEnv = new ExecutionEnvironment();
        Loaded();
        // Measured in #9011.
        await Run("On Error Resume Next\nil.Left = 1\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(382L)]);
    }
}
