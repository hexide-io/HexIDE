using System.Globalization;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// vb6.exe SP6 measurements: https://github.com/hexide-io/HexIDE/issues/4096#issuecomment-6915523429
public class DamagedFormPropertyTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = new();
        public void LogError(string error) => Errors.Add(error);
    }

    private static FormDefinition Load(string properties, bool button = false, Sink? sink = null) => LoadSource(
        "VERSION 5.00\r\nBegin VB.Form Form1\r\n" +
        (button ? "   Begin VB.CommandButton Command1\r\n" + properties + "   End\r\n" : properties) +
        "End\r\nAttribute VB_Name = \"Form1\"\r\n", sink);

    private static FormDefinition LoadSource(string source, Sink? sink = null) => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"), source, sink ?? new Sink())!;

    private static void Stable(FormDefinition form, string name, string winningValue, int expectedLines = 1)
    {
        var first = Stable(form);
        var lines = first.ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.TrimStart().StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)).ToArray();
        lines.Should().HaveCount(expectedLines);
        var value = lines[0].Split('=')[1].Trim();
        if (!value.StartsWith("\"")) value = value.Split('\'')[0].TrimEnd();
        if (double.TryParse(winningValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            double.Parse(value, CultureInfo.InvariantCulture).Should().Be(number);
        else
            value.Should().Be(winningValue);
    }

    private static string Stable(FormDefinition form)
    {
        form.CanSaveFaithfully.Should().BeTrue();
        var first = new FormSerializer().Serialize(form, "Form1.frm").frmText;
        var second = new FormSerializer().Serialize(LoadSource(first), "Form1.frm").frmText;
        second.Should().Be(first);
        return first;
    }

    [Theory]
    [InlineData("ClientHeight")]
    [InlineData("ClientHeigHt")]
    public void ReadableDuplicate_LastWins(string firstName)
    {
        var form = Load($"ClientWidth = 4800\r\n{firstName} = 3000\r\nClientHeight = 4000\r\n");
        form.Components[0].GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(4000d / 15);
        Stable(form, "ClientHeight", "4000");
    }

    // #4988 / oracle PR #4987: a decimal colour after a readable line is accepted.
    [Fact]
    public void ReadableDuplicate_BackColor_LastWins()
    {
        var form = Load("BackColor = &H8000000F&\r\nBackColor = 255\r\n", true);
        form.Components[1].GetPropertyOrDefault(VBProperties.BackColorProperty).Should().Be(VBColor.FromOle(255));
        form.UnfaithfulSaveCauses.Should().NotHaveFlag(UnfaithfulSaveCause.UnreadableDuplicateProperty);
        Stable(form, "BackColor", "&H000000FF&");
    }

    [Theory]
    [InlineData("Caption")]
    [InlineData("caption")]
    public void CaptionDuplicate_LastWins(string firstName)
    {
        var form = Load($"{firstName} = \"First\"\r\nCaption = \"Second\"\r\n", true);
        form.Components[1].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("Second");
        Stable(form, "Caption", "\"Second\"");
    }

    // #4317's latest brief: IDE recovery measured in #4096; refused texts measured in oracle PR #4987.
    [Theory]
    [InlineData("ClientHeight = 2000\r\nClientHeight = abc\r\n", 2000)]
    [InlineData("clientheight = 2000\r\nClientHeight = abc\r\nClientHeight = 3000\r\n", 3000)]
    public void UnreadableDuplicate_KeepsReadableValueAndRequiresSaveAs(string properties, int expected)
    {
        var sink = new Sink();
        var form = Load("ClientWidth = 4800\r\n" + properties, sink: sink);
        sink.Errors.Should().Contain("Property ClientHeight in Form1 had an invalid value.");
        form.Components[0].GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(expected / 15d);
        form.LoadedWithErrors.Should().BeTrue();
        form.UnfaithfulSaveCauses.Should().NotHaveFlag(UnfaithfulSaveCause.UnreadableDuplicateProperty);
        Stable(form, "ClientHeight", expected.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("CommandButton", "Height", "375", "abc")]
    [InlineData("CommandButton", "Height", "375", "\"500\"")]
    [InlineData("CommandButton", "Height", "375", "&H10")]
    [InlineData("CommandButton", "Height", "375", "&H10&")]
    [InlineData("CommandButton", "Height", "375", "&O17")]
    [InlineData("CommandButton", "Height", "375", "&H8000000F&")]
    [InlineData("CommandButton", "TabIndex", "1", "abc")]
    [InlineData("CommandButton", "TabIndex", "1", "\"3\"")]
    [InlineData("Label", "Alignment", "0", "abc")]
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "abc")]
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "\"255\"")]
    // VB6 SP6 refused these words by property type (oracle PR #6135).
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "True")]
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "False")]
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "Infinity")]
    [InlineData("CommandButton", "BackColor", "&H8000000F&", "NaN")]
    [InlineData("CommandButton", "Height", "375", "True")]
    [InlineData("CommandButton", "Height", "375", "False")]
    [InlineData("CommandButton", "Height", "375", "true")]
    [InlineData("CommandButton", "Style", "1", "True")]
    [InlineData("CommandButton", "Style", "1", "False")]
    public void RefusedDuplicate_OnControl_KeepsReadableValueAndRequiresSaveAs(
        string type, string name, string readable, string refused)
    {
        // Keep TabIndex 1 in range so tab-order normalisation does not change the value under test (#4843).
        var sibling = name == "TabIndex" ? "Begin VB.CommandButton Command2\r\nTabIndex = 0\r\nEnd\r\n" : "";
        var sink = new Sink();
        var form = LoadSource($"VERSION 5.00\r\nBegin VB.Form Form1\r\nBegin VB.{type} Command1\r\n" +
            $"{name} = {readable}\r\n{name.ToLowerInvariant()} = {refused}\r\nEnd\r\n" + sibling +
            "End\r\nAttribute VB_Name = \"Form1\"\r\n", sink);
        sink.Errors.Should().Equal($"Property {name.ToLowerInvariant()} in Command1 had an invalid value.");
        var control = form.Components[1];
        if (name == "Height") control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(375d / 15);
        else if (name == "TabIndex") control.GetPropertyOrDefault(VBProperties.TabIndexProperty).Should().Be(1);
        else if (name == "Alignment") control.GetPropertyOrDefault(VBProperties.AlignmentProperty).Should().Be((VBTextAlignment)0);
        else if (name == "Style") control.GetPropertyOrDefault(CommandButtonProperties.ButtonStyleProperty).Should().Be(VBButtonStyle.Graphical);
        else control.GetPropertyOrDefault(VBProperties.BackColorProperty).Should().Be(VBColor.FromSystemColor(VbSystemColor.Btnface));
        form.LoadedWithErrors.Should().BeTrue();
        form.UnfaithfulSaveCauses.Should().NotHaveFlag(UnfaithfulSaveCause.UnreadableDuplicateProperty);
        Stable(form, name, readable, name == "TabIndex" ? 2 : 1);
    }

    // VB6 SP6 IDE load and Save As measurements in oracle PRs #6135 and #6145.
    [Theory]
    [InlineData("ClientHeight", "2000", false)]
    [InlineData("Height", "600", true)]
    public void UnreadableDuplicate_BeforeReadableLine_RequiresSaveAs(string name, string readable, bool button)
    {
        var sink = new Sink();
        var form = Load((button ? "" : "ClientWidth = 4800\r\n") + $"{name.ToLowerInvariant()} = abc\r\n{name} = {readable}\r\n", button, sink);
        var component = form.Components[button ? 1 : 0];
        var componentName = button ? "Command1" : "Form1";
        sink.Errors.Should().Equal($"Property {name.ToLowerInvariant()} in {componentName} had an invalid value.");
        component.GetPropertyOrDefault(VBProperties.HeightProperty).Should()
            .Be(double.Parse(readable, CultureInfo.InvariantCulture) / 15);
        form.LoadedWithErrors.Should().BeTrue();
        form.UnfaithfulSaveCauses.Should().NotHaveFlag(UnfaithfulSaveCause.UnreadableDuplicateProperty);
        Stable(form, name, readable);
    }

    // VB6 SP6 loaded these two sizes with its own defaults (oracle PRs #6135 and #6145, #6147 and #6152).
    [Theory]
    [InlineData("ClientHeight = abc\r\nclientheight = xyz\r\n", false)]
    [InlineData("Height = abc\r\nheight = xyz\r\n", true)]
    public void TwoUnreadableSizeLines_LoadDefaultsAndRequireSaveAs(string properties, bool button)
    {
        var sink = new Sink();
        var client = "ClientLeft = 60\r\nClientTop = 345\r\nClientWidth = 4800\r\n";
        var form = LoadSource("VERSION 5.00\r\nBegin VB.Form Form1\r\n" + client +
            (button ? "ClientHeight = 2010\r\nBegin VB.CommandButton Command1\r\nWidth = 1215\r\n" + properties + "End\r\n" : properties) +
            "End\r\nAttribute VB_Name = \"Form1\"\r\n", sink);
        var component = form.Components[button ? 1 : 0];
        var componentName = button ? "Command1" : "Form1";
        var name = button ? "Height" : "ClientHeight";
        var lowerName = name.ToLowerInvariant();
        var height = button ? 480 : 3015;
        form.LoadedWithErrors.Should().BeTrue();
        form.UnfaithfulSaveCauses.Should().Be(UnfaithfulSaveCause.None);
        sink.Errors.Should().Equal($"Property {name} in {componentName} had an invalid value.",
            $"Property {lowerName} in {componentName} had an invalid value.");
        component.UnknownRawProperties.Should().NotContain(property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        component.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(height / 15d);
        Stable(form, name, height.ToString(CultureInfo.InvariantCulture));
        if (button)
            Stable(form, "Width", "1215");
        else
        {
            component.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(8);
            component.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(31);
            component.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(304);
            Stable(form, "ClientLeft", "120");
            Stable(form, "ClientTop", "465");
            Stable(form, "ClientWidth", "4560");
        }
    }

    // #4317 keeps the hold for other properties, including unmeasured TabIndex and BackColor.
    [Theory]
    [InlineData("TabIndex = True\r\nTabIndex = False\r\n", true)]
    [InlineData("BackColor = NaN\r\nBackColor = Infinity\r\n", true)]
    [InlineData("Height = abc\r\nHeight = xyz\r\nHeight = def\r\n", true)]
    [InlineData("ClientHeight = abc\r\nClientHeight = xyz\r\nClientHeight = def\r\n", false)]
    [InlineData("Width = abc\r\nWidth = xyz\r\n", true)]
    [InlineData("ClientWidth = abc\r\nClientWidth = xyz\r\n", false)]
    public void UnreadableDuplicate_WithoutReadableLine_RefusesSave(string properties, bool button)
    {
        var sink = new Sink();
        var form = Load(properties, button, sink);
        Held(form);
        form.LoadedWithErrors.Should().BeFalse();
        var lines = properties.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var component = form.Components[button ? 1 : 0];
        var componentName = button ? "Command1" : "Form1";
        component.UnknownRawProperties.SelectMany(property => property.Lines).Should().ContainInOrder(lines);
        sink.Errors.Should().Equal(lines.Select(line =>
            $"Property {line.Split('=')[0].TrimEnd()} in {componentName} had an invalid value."));
    }

    [Theory]
    [InlineData("TabIndex = 1\r\nTabIndex = NaN\r\n", "TabIndex = 1\r\n")]
    public void RefusedDuplicate_TabIndex_JoinsTabOrderOnlyThroughAReadableLine(string damaged, string clean)
    {
        // The oracle measured the refused words on MousePointer as an Integer (#6135).
        FormDefinition WithSibling(string properties) =>
            LoadSource("VERSION 5.00\r\nBegin VB.Form Form1\r\nBegin VB.CommandButton Command1\r\n" + properties +
                "End\r\nBegin VB.CommandButton Command2\r\nTabIndex = 2\r\nEnd\r\nEnd\r\n");

        var form = WithSibling(damaged);
        var expected = WithSibling(clean);
        form.LoadedWithErrors.Should().BeTrue();
        Stable(form).Should().Be(Stable(expected));
    }

    // These preserve today's hold; VB6 recovery is unmeasured or the text is accepted by VB6 (#4317).
    [Theory]
    [InlineData("BackColor", "&H8000000F&", "&H80000019&")]
    [InlineData("Height", "375", "--5")]
    [InlineData("Height", "375", "1.5.2")]
    [InlineData("TabIndex", "1", "5abc")]
    [InlineData("TabIndex", "1", "1D2")]
    public void OtherUnreadableDuplicates_RefuseSave(string name, string readable, string unreadable)
    {
        Held(Load($"{name} = {readable}\r\n{name} = {unreadable}\r\n", true));
    }

    [Fact]
    public void Recovery_DoesNotClearAnEarlierUnreadableHold()
    {
        Held(Load("ClientHeight = --5\r\nClientHeight = 2000\r\nClientHeight = abc\r\n"));
    }

    private static void Held(FormDefinition form)
    {
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreadableDuplicateProperty);
        form.CanSaveFaithfully.Should().BeFalse();
    }

    [Fact]
    public void LargestMeasuredHeight_LoadsAndSavesStably()
    {
        var form = Load("Height = 2147483520\r\n", true);
        form.Components[1].GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(2147483520d / 15);
        Stable(form, "Height", "2147483520");
    }

    [Theory]
    [InlineData("Left", "2147483648", true)]
    [InlineData("ClientHeight", "3.7E+18", false)]
    // A negative Height on a form's control recovers as zero with Save As (#4179): NegativeSizeLoadTests.
    public void RefusedMeasurement_LeavesPropertyAbsentAndRefusesSave(string name, string value, bool button)
    {
        var form = Load($"{name} = {value}\r\n", button);
        var index = button ? 1 : 0;
        var property = name == "Left" ? VBProperties.LeftProperty : VBProperties.HeightProperty;
        form.Components[index].GetPropertyOrDefault(property).Should().Be(0);
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.RefusedMeasurement);
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveReason.Should().Contain(name).And.Contain(value);
    }
}
