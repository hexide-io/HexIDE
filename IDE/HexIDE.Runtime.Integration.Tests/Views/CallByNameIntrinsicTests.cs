using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code, docs/vb6-fidelity-oracle/callbyname.md (#7569 and oracle PR #7721).
public sealed class CallByNameIntrinsicTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-callbyname-").FullName;
    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    [AvaloniaTheory]
    [InlineData("", "v = CallByName(Command1, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|Cmd")]
    [InlineData("", "CallByName Command1, \"Caption\", VbLet, \"new\"\nv = Command1.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(Command1, \"Style\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "CallByName Command1, \"Style\", VbLet, 0\nDebug.Print Err.Number & \"|\" & Err.Description & \"|\" & Command1.Style", "382|Set not supported at runtime|1")]
    [InlineData("", "v = CallByName(Command1, \"Value\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Command1, \"Value\", VbLet, 1\nv = Command1.Value\nDebug.Print TypeName(v) & \"|\" & v & \"|\" & Clicks", "Boolean|False|1")]
    [InlineData("", "v = CallByName(Command1, \"Cancel\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Command1, \"Cancel\", VbLet, True\nv = Command1.Cancel\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "v = CallByName(Command1, \"Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Command1, \"Default\", VbLet, True\nv = Command1.Default\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "v = CallByName(Command1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "v = CallByName(Command1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Command1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Clicks", "0|1")]
    [InlineData("", "v = CallByName(Command1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Check1, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|Chk")]
    [InlineData("", "CallByName Check1, \"Caption\", VbLet, \"new\"\nv = Check1.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(Check1, \"Value\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("Check1.Value = 0", "CallByName Check1, \"Value\", VbLet, 1\nv = Check1.Value\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "v = CallByName(Check1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "v = CallByName(Check1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("Check1.Value = 0", "CallByName Check1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Check1.Value", "0|1")]
    [InlineData("", "v = CallByName(Check1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Option1, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|Opt")]
    [InlineData("", "CallByName Option1, \"Caption\", VbLet, \"new\"\nv = Option1.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(Option1, \"Value\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Option1, \"Value\", VbLet, 1\nv = Option1.Value\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("Option1.Value = True", "v = CallByName(Option1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("Option1.Value = True", "v = CallByName(Option1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("Option1.Value = False", "CallByName Option1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Option1.Value", "0|True")]
    [InlineData("", "v = CallByName(Option1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Label1, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|Lab")]
    [InlineData("", "CallByName Label1, \"Caption\", VbLet, \"new\"\nv = Label1.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(Label1, \"AutoSize\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Label1, \"AutoSize\", VbLet, True\nv = Label1.AutoSize\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "v = CallByName(Label1, \"BorderStyle\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|0")]
    [InlineData("", "CallByName Label1, \"BorderStyle\", VbLet, 1\nv = Label1.BorderStyle\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("Label1.Caption = \"new\"", "v = CallByName(Label1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("Label1.Caption = \"new\"", "v = CallByName(Label1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("Label1.Caption = \"new\"", "CallByName Label1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Label1.Caption", "0|1")]
    [InlineData("", "v = CallByName(Label1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Frame1, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|Fra")]
    [InlineData("", "CallByName Frame1, \"Caption\", VbLet, \"new\"\nv = Frame1.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(Frame1, \"BorderStyle\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "CallByName Frame1, \"BorderStyle\", VbLet, 1\nv = Frame1.BorderStyle\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("Frame1.Caption = \"new\"", "v = CallByName(Frame1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("Frame1.Caption = \"new\"", "v = CallByName(Frame1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("Frame1.Caption = \"new\"", "CallByName Frame1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Frame1.Caption", "0|1")]
    [InlineData("", "v = CallByName(Frame1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(HScroll1, \"Value\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|7")]
    [InlineData("", "CallByName HScroll1, \"Value\", VbLet, 1\nv = HScroll1.Value\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("HScroll1.Value = 1", "v = CallByName(HScroll1, \"Min\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|0")]
    [InlineData("HScroll1.Value = 1", "CallByName HScroll1, \"Min\", VbLet, 2\nv = HScroll1.Min\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("", "v = CallByName(HScroll1, \"Max\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|100")]
    [InlineData("", "CallByName HScroll1, \"Max\", VbLet, 50\nv = HScroll1.Max\nDebug.Print TypeName(v) & \"|\" & v", "Integer|50")]
    [InlineData("", "v = CallByName(HScroll1, \"SmallChange\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "CallByName HScroll1, \"SmallChange\", VbLet, 3\nv = HScroll1.SmallChange\nDebug.Print TypeName(v) & \"|\" & v", "Integer|3")]
    [InlineData("HScroll1.Value = 1\nHScroll1.Min = 2", "v = CallByName(HScroll1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("HScroll1.Value = 1\nHScroll1.Min = 2", "v = CallByName(HScroll1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("HScroll1.Value = 1\nHScroll1.Min = 2", "CallByName HScroll1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("", "v = CallByName(HScroll1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(VScroll1, \"Value\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|8")]
    [InlineData("", "CallByName VScroll1, \"Value\", VbLet, 1\nv = VScroll1.Value\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "v = CallByName(VScroll1, \"LargeChange\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "CallByName VScroll1, \"LargeChange\", VbLet, 4\nv = VScroll1.LargeChange\nDebug.Print TypeName(v) & \"|\" & v", "Integer|4")]
    [InlineData("VScroll1.Value = 1", "v = CallByName(VScroll1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("VScroll1.Value = 1", "v = CallByName(VScroll1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("VScroll1.Value = 2", "CallByName VScroll1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & VScroll1.Value", "0|1")]
    [InlineData("", "v = CallByName(VScroll1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Timer1, \"Interval\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Long|300")]
    [InlineData("", "CallByName Timer1, \"Interval\", VbLet, 500\nv = Timer1.Interval\nDebug.Print TypeName(v) & \"|\" & v", "Long|500")]
    [InlineData("", "v = CallByName(Timer1, \"Enabled\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "CallByName Timer1, \"Enabled\", VbLet, False\nv = Timer1.Enabled\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("Timer1.Enabled = False", "v = CallByName(Timer1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("Timer1.Enabled = False", "v = CallByName(Timer1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("Timer1.Enabled = False", "CallByName Timer1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Timer1.Enabled", "0|True")]
    [InlineData("", "v = CallByName(Timer1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Image1, \"Stretch\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName Image1, \"Stretch\", VbLet, True\nv = Image1.Stretch\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "v = CallByName(Image1, \"BorderStyle\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|0")]
    [InlineData("", "CallByName Image1, \"BorderStyle\", VbLet, 1\nv = Image1.BorderStyle\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "v = CallByName(Image1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Long|0")]
    [InlineData("", "v = CallByName(Image1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Long|0")]
    [InlineData("", "CallByName Image1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("", "v = CallByName(Image1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Shape1, \"Shape\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|0")]
    [InlineData("", "CallByName Shape1, \"Shape\", VbLet, 2\nv = Shape1.Shape\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("", "v = CallByName(Shape1, \"BorderColor\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Long|-2147483640")]
    [InlineData("", "CallByName Shape1, \"BorderColor\", VbLet, 255\nv = Shape1.BorderColor\nDebug.Print TypeName(v) & \"|\" & v", "Long|255")]
    [InlineData("Shape1.Shape = 2", "v = CallByName(Shape1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("Shape1.Shape = 2", "v = CallByName(Shape1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("Shape1.Shape = 2", "CallByName Shape1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Shape1.Shape", "0|1")]
    [InlineData("", "v = CallByName(Shape1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Line1, \"X1\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Single|2100")]
    [InlineData("", "CallByName Line1, \"X1\", VbLet, 2200\nv = Line1.X1\nDebug.Print TypeName(v) & \"|\" & v", "Single|2200")]
    [InlineData("", "v = CallByName(Line1, \"BorderWidth\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("", "CallByName Line1, \"BorderWidth\", VbLet, 2\nv = Line1.BorderWidth\nDebug.Print TypeName(v) & \"|\" & v", "Integer|2")]
    [InlineData("", "v = CallByName(Line1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("", "v = CallByName(Line1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("Line1.Visible = False", "CallByName Line1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & Line1.Visible", "0|True")]
    [InlineData("", "v = CallByName(Line1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Drive1, \"Drive\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|c:")]
    [InlineData("Drive1.Drive = \"d:\"", "CallByName Drive1, \"Drive\", VbLet, \"c:\"\nv = Drive1.Drive\nDebug.Print TypeName(v) & \"|\" & v", "String|c:")]
    [InlineData("", "v = CallByName(Drive1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|c:")]
    [InlineData("", "v = CallByName(Drive1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|c:")]
    [InlineData("", "CallByName Drive1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number)", "68")]
    [InlineData("", "v = CallByName(Drive1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Dir1, \"Path\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|{folder}")]
    [InlineData("Dir1.Path = \"{sub}\"", "CallByName Dir1, \"Path\", VbLet, App.Path\nv = Dir1.Path\nDebug.Print TypeName(v) & \"|\" & v", "String|{folder}")]
    [InlineData("", "v = CallByName(Dir1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|{folder}")]
    [InlineData("", "v = CallByName(Dir1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|{folder}")]
    [InlineData("", "CallByName Dir1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number)", "76")]
    [InlineData("", "v = CallByName(Dir1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(File1, \"Pattern\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|*.*")]
    [InlineData("", "CallByName File1, \"Pattern\", VbLet, \"*.bmp\"\nv = File1.Pattern\nDebug.Print TypeName(v) & \"|\" & v", "String|*.bmp")]
    [InlineData("File1.Pattern = \"*.bmp\"", "v = CallByName(File1, \"ListCount\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Integer|1")]
    [InlineData("File1.Pattern = \"*.bmp\"", "CallByName File1, \"ListCount\", VbLet, 3\nDebug.Print CStr(Err.Number)", "383")]
    [InlineData("", "v = CallByName(File1, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|")]
    [InlineData("", "v = CallByName(File1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|")]
    [InlineData("", "CallByName File1, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number)", "53")]
    [InlineData("", "v = CallByName(File1, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(mnuA, \"Caption\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "String|A")]
    [InlineData("", "CallByName mnuA, \"Caption\", VbLet, \"new\"\nv = mnuA.Caption\nDebug.Print TypeName(v) & \"|\" & v", "String|new")]
    [InlineData("", "v = CallByName(mnuA, \"Checked\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("", "CallByName mnuA, \"Checked\", VbLet, True\nv = mnuA.Checked\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("mnuA.Checked = True", "v = CallByName(mnuA, \"\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("mnuA.Checked = True", "v = CallByName(mnuA, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|True")]
    [InlineData("mnuA.Enabled = False", "CallByName mnuA, \"_Default\", VbLet, 1\nDebug.Print CStr(Err.Number) & \"|\" & mnuA.Enabled", "0|True")]
    [InlineData("", "v = CallByName(mnuA, \"Nope\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    // menus-at-run-time-and-the-menu-bar.md and #790 distinguish Enabled from Checked.
    [InlineData("mnuA.Checked = True\nmnuA.Enabled = False", "v = CallByName(mnuA, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Boolean|False")]
    [InlineData("mnuA.Checked = True", "CallByName mnuA, \"_Default\", VbLet, False\nDebug.Print mnuA.Enabled & \"|\" & mnuA.Checked", "False|True")]
    // a-control-where-a-value-is-wanted-is-its-default-member.md, #790: an empty PictureBox reads Long zero.
    [InlineData("", "v = CallByName(Picture1, \"_Default\", VbGet)\nDebug.Print TypeName(v) & \"|\" & v", "Long|0")]
    public async Task Intrinsic_properties_and_defaults(string setup, string code, string expected) =>
        (await Run(setup, code)).Should().Equal(expected.Replace("{folder}", folder));

    // These members have no runtime model. Item 5 of #7569 keeps the direct access refusal.
    [AvaloniaTheory]
    [InlineData("v = CallByName(Frame1, \"ClipControls\", VbGet)", "Frame.ClipControls")]
    [InlineData("CallByName Frame1, \"ClipControls\", VbLet, 1", "Frame.ClipControls")]
    public async Task Unmodeled_properties_keep_the_direct_refusal(string code, string member)
    {
        var run = () => Run("", code);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage(member + " is not implemented (#7123)");
    }

    [AvaloniaTheory]
    [InlineData("CallByName Command1, \"Move\", VbMethod, 50, 60\nDebug.Print Command1.Left & \",\" & Command1.Top", "50,60")]
    [InlineData("Arr(0).SetFocus\nCallByName Command1, \"SetFocus\", VbMethod\nDebug.Print ActiveControl Is Command1", "True")]
    [InlineData("v = CallByName(Command1, \"SetFocus\", VbMethod)\nDebug.Print TypeName(v)", "Empty")]
    [InlineData("CallByName Label1, \"Refresh\", VbMethod, 1\nDebug.Print CStr(Err.Number)", "450")]
    [InlineData("v = CallByName(Command1, \"Caption\", VbMethod)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("v = CallByName(Command1, \"Refresh\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("v = CallByName(Command1, \"Caption\", 3)\nDebug.Print TypeName(v) & \"|\" & v", "String|Cmd")]
    [InlineData("v = CallByName(Command1, \"Caption\", 0)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("v = CallByName(Command1, \"Caption\", VbGet, 1)\nDebug.Print CStr(Err.Number)", "385")]
    [InlineData("CallByName Command1, \"Caption\", VbLet\nDebug.Print CStr(Err.Number)", "446")]
    [InlineData("CallByName Command1, \"Caption\", VbSet, \"x\"\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("CallByName Command1, \"Name\", VbLet, \"x\"\nDebug.Print CStr(Err.Number)", "382")]
    [InlineData("CallByName HScroll1, \"Value\", VbLet, 9999\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName HScroll1, \"Value\", VbLet, \"abc\"\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("Set o = CallByName(Command1, \"Font\", VbGet)\nDebug.Print TypeName(o) & \" \" & (o Is Command1.Font)", "Font True")]
    [InlineData("Set o = CallByName(Command1, \"Parent\", VbGet)\nDebug.Print o Is Me", "True")]
    [InlineData("Set o = CallByName(Command1, \"Container\", VbGet)\nDebug.Print o Is Me", "True")]
    [InlineData("CallByName Command1, \"Move\", 3, 50, 60\nDebug.Print Command1.Left & \",\" & Command1.Top", "50,60")]
    [InlineData("CallByName TextArr(0), \"Move\", 3, 50, 60\nDebug.Print TextArr(0).Left & \",\" & TextArr(0).Top", "50,60")]
    [InlineData("v = CallByName(Command1, \"Refresh\", 3)\nDebug.Print TypeName(v)", "Empty")]
    [InlineData("v = CallByName(Arr(0), \"Caption\", VbGet)\nDebug.Print v", "Cmd")]
    [InlineData("CallByName Arr(0), \"Caption\", VbLet, \"new\"\nDebug.Print Arr(0).Caption", "new")]
    [InlineData("CallByName Arr(0), \"Move\", VbMethod, 50, 60\nDebug.Print Arr(0).Left & \",\" & Arr(0).Top", "50,60")]
    [InlineData("Debug.Print CStr(CallByName(Arr(0), \"Index\", VbGet))", "0")]
    [InlineData("Debug.Print CStr(CallByName(TextArr(0), \"Index\", VbGet))", "0")]
    [InlineData("Set o = CallByName(Me, \"Arr\", VbGet)\nDebug.Print TypeName(o)", "Object")]
    [InlineData("Set o = CallByName(Me, \"Arr\", VbGet, 0)\nDebug.Print o Is Arr(0)", "True")]
    [InlineData("Debug.Print CStr(CallByName(Me, \"Two\", VbGet, 1, 2))", "12")]
    [InlineData("Debug.Print CStr(CallByName(Me, \"Two\", VbGet, 1))", "17")]
    [InlineData("CallByName Timer1, \"AddItem\", VbMethod, \"x\"\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("CallByName Timer1, \"RemoveItem\", VbMethod, 0\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("CallByName Timer1, \"Clear\", VbMethod\nDebug.Print CStr(Err.Number)", "438")]
    public async Task Call_types_methods_and_arguments(string code, string expected) =>
        (await Run("", code)).Should().Equal(expected);

    // docs/vb6-fidelity-oracle/what-a-timer-has-at-run-time.md, #801 and #7568.
    [AvaloniaTheory]
    [InlineData("v = CallByName(Timer1, \"Index\", VbGet)", "343|Application-defined or object-defined error")]
    [InlineData("v = CallByName(Timer1, \"Left\", VbGet)", "393|Get not supported at runtime")]
    [InlineData("CallByName Timer1, \"Left\", VbLet, 50", "382|Set not supported at runtime")]
    [InlineData("CallByName Timer1, \"Refresh\", VbMethod", "438|Object doesn't support this property or method")]
    public async Task Timer_dispatch_preserves_measured_errors(string code, string expected) =>
        (await Run("", code + "\nDebug.Print Err.Number & \"|\" & Err.Description")).Should().Equal(expected);

    [AvaloniaTheory]
    [InlineData("CallByName Image1, \"Picture\", VbSet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"Picture\", VbLet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"Picture\", VbSet, p\nCallByName Image1, \"Picture\", VbSet, Nothing\nDebug.Print CStr(Image1.Picture.Type)", "0")]
    [InlineData("CallByName Picture1, \"Picture\", VbSet, p\nDebug.Print CStr(Picture1.Picture.Type)", "1")]
    [InlineData("CallByName Picture1, \"Picture\", VbLet, p\nDebug.Print CStr(Picture1.Picture.Type)", "1")]
    [InlineData("CallByName Picture1, \"Picture\", VbSet, p\nCallByName Picture1, \"Picture\", VbSet, Nothing\nDebug.Print CStr(Picture1.Picture.Type)", "0")]
    // #790 measured assigning a loaded icon through PictureBox._Default. The OS handle remains unimplemented.
    [InlineData("Set Me.Icon = LoadPicture(\"x.ico\")\nCallByName Picture1, \"_Default\", VbSet, Me.Icon\nDebug.Print CStr(Picture1.Picture.Type)", "3")]
    [InlineData("CallByName Command1, \"Picture\", VbSet, p\nDebug.Print CStr(Command1.Picture.Type)", "1")]
    [InlineData("CallByName Command1, \"Picture\", VbLet, p\nDebug.Print CStr(Command1.Picture.Type)", "1")]
    [InlineData("CallByName Command1, \"Picture\", VbSet, p\nCallByName Command1, \"Picture\", VbSet, Nothing\nDebug.Print CStr(Command1.Picture.Type)", "0")]
    [InlineData("CallByName Command1, \"DragIcon\", VbSet, p\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName Command1, \"DragIcon\", VbLet, p\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName Command1, \"DragIcon\", VbSet, Nothing\nDebug.Print CStr(Command1.DragIcon.Type)", "0")]
    [InlineData("Set o = LoadPicture(\"x.ico\")\nCallByName TextArr(0), \"DragIcon\", VbSet, o\nDebug.Print CStr(TextArr(0).DragIcon.Type)\nCallByName TextArr(0), \"DragIcon\", VbSet, Nothing\nDebug.Print CStr(TextArr(0).DragIcon.Type)", "3", "0")]
    [InlineData("CallByName Command1, \"MouseIcon\", VbSet, p\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName Command1, \"MouseIcon\", VbLet, p\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName Command1, \"MouseIcon\", VbSet, Nothing\nDebug.Print CStr(Command1.MouseIcon.Type)", "0")]
    [InlineData("CallByName Image1, \"_Default\", VbSet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"_Default\", VbLet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"Picture\", VbSet, p\nCallByName Image1, \"_Default\", VbSet, Nothing\nDebug.Print CStr(Image1.Picture.Type)", "0")]
    [InlineData("CallByName Image1, \"\", VbSet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"\", VbLet, p\nDebug.Print CStr(Image1.Picture.Type)", "1")]
    [InlineData("CallByName Image1, \"Picture\", VbSet, p\nCallByName Image1, \"\", VbSet, Nothing\nDebug.Print CStr(Image1.Picture.Type)", "0")]
    // Fresh StdFont Size 14 reads as Arial 14.25 (a-controls-font-object.md, #4926).
    [InlineData("f.Size = 14\nCallByName Command1, \"Font\", VbSet, f\nDebug.Print Command1.Font.Name & \" \" & (Command1.Font.Size = 14.25)", "Arial True")]
    [InlineData("f.Name = \"Courier New\"\nCallByName Command1, \"Font\", VbLet, f\nDebug.Print Command1.Font.Name", "Courier New")]
    [InlineData("CallByName Command1, \"Font\", VbSet, Nothing\nDebug.Print CStr(Err.Number)", "380")]
    [InlineData("CallByName Command1, \"Font\", VbSet, p\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Font\", VbSet, \"Arial\"\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Font\", VbSet, 1\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Font\", VbSet, Text1\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Font\", VbSet, Null\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Font\", VbLet, Nothing\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("CallByName Command1, \"Container\", VbSet, Frame1\nDebug.Print Command1.Container Is Frame1", "True")]
    [InlineData("CallByName Command1, \"Parent\", VbSet, Form2\nDebug.Print CStr(Err.Number)", "383")]
    public async Task Object_properties(string code, params string[] expected) =>
        (await Run("Set p = LoadPicture(\"x24.bmp\")", code)).Should().Equal(expected);

    [AvaloniaTheory]
    [InlineData("Pub = \"pub\"", "v = CallByName(Me, \"Pub\", VbGet)\nDebug.Print TypeName(v) & \" \" & v", "String pub")]
    [InlineData("", "CallByName Me, \"Pub\", VbLet, 5\nDebug.Print CStr(Pub)", "5")]
    [InlineData("", "CallByName Me, \"Pub\", VbSet, Form2\nDebug.Print TypeName(Pub)", "Form2")]
    [InlineData("", "CallByName Me, \"PubObj\", VbSet, Form2\nDebug.Print TypeName(PubObj)", "Form2")]
    [InlineData("Set PubObj = Form2", "CallByName Me, \"PubObj\", VbLet, Form2\nDebug.Print CStr(Err.Number)", "450")]
    [InlineData("", "CallByName Me, \"PubObj\", VbLet, Form2\nDebug.Print CStr(Err.Number)", "91")]
    [InlineData("", "CallByName Me, \"Pub\", VbMethod\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Me, \"Priv\", VbGet)\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "v = CallByName(Me, \"Fn\", VbMethod, 3)\nDebug.Print TypeName(v) & \" \" & v", "String Fn3")]
    [InlineData("", "v = CallByName(Me, \"Fn\", VbGet, 3)\nDebug.Print CStr(Err.Number)", "450")]
    [InlineData("", "v = CallByName(Me, \"Fn\", VbMethod)\nDebug.Print CStr(Err.Number)", "449")]
    [InlineData("", "CallByName Me, \"Sb\", VbMethod, 4", "Sb4")]
    [InlineData("", "v = CallByName(Me, \"Sb\", VbMethod, 4)\nDebug.Print TypeName(v)", "Sb4", "Empty")]
    [InlineData("", "CallByName Me, \"Prop\", VbLet, 6", "Let6")]
    [InlineData("Stored = \"Let6\"", "v = CallByName(Me, \"Prop\", VbGet)\nDebug.Print TypeName(v) & \" \" & v", "String Let6")]
    [InlineData("", "CallByName Me, \"Prop\", VbSet, Form2", "SetForm2")]
    [InlineData("", "CallByName Me, \"Hidden\", VbMethod\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "Set o = CallByName(Me, \"\", VbGet)\nDebug.Print CStr(Err.Number)", "450")]
    [InlineData("", "Set o = CallByName(Me, \"_Default\", VbGet)\nDebug.Print CStr(Err.Number)", "450")]
    [InlineData("", "Set o = CallByName(Me, \"_Default\", VbGet, \"Command1\")\nDebug.Print TypeName(o)", "CommandButton")]
    [InlineData("", "Set o = CallByName(Me, \"Command1\", VbGet)\nDebug.Print TypeName(o)", "CommandButton")]
    [InlineData("", "CallByName Me, \"Command1\", VbSet, Nothing\nDebug.Print CStr(Err.Number)", "438")]
    [InlineData("", "CallByName Me, \"Command1\", VbLet, \"x\"\nDebug.Print CStr(Err.Number)", "13")]
    [InlineData("", "CallByName Me, \"Command1_Click\", VbMethod\nDebug.Print CStr(Err.Number)", "438")]
    public async Task Form_members(string setup, string code, params string[] expected) =>
        (await Run(setup, code)).Should().Equal(expected);

    // controls-add-and-controls-remove.md, #1556. The removal error precedes member and call-type dispatch.
    [AvaloniaTheory]
    [InlineData("v = CallByName(o, \"Caption\", VbGet)")]
    [InlineData("CallByName o, \"Caption\", VbLet, \"new\"")]
    [InlineData("CallByName o, \"Nope\", 0")]
    public async Task Removed_control_raises_735(string code) =>
        (await Run("""
            Set o = Controls.Add("VB.Label", "extra")
            Controls.Remove "extra"
            """, code + "\nDebug.Print CStr(Err.Number)")).Should().Equal("735");


    // VB6 SP6, native and p-code, #7569: what a String property holds after True, and the error for Null, by how the control or
    // form is reached. A reference typed as the control's or form's own class is early-bound; everything else is late-bound.
    [AvaloniaTheory]
    [InlineData("", "Command1.{0} = {1}", "True", "94")]
    [InlineData("", "Me.Command1.{0} = {1}", "True", "94")]
    [InlineData("Dim b As CommandButton\nSet b = Command1", "b.{0} = {1}", "True", "94")]
    [InlineData("Set o = Command1", "o.{0} = {1}", "-1", "13")]
    [InlineData("Set v = Command1", "v.{0} = {1}", "-1", "13")]
    [InlineData("Dim fr As Form\nSet fr = Me", "fr.Command1.{0} = {1}", "-1", "13")]
    [InlineData("Dim c As Control\nSet c = Command1", "c.{0} = {1}", "-1", "13")]
    [InlineData("", "Controls(\"Command1\").{0} = {1}", "-1", "13")]
    [InlineData("Set o = Command1", "With o\n.{0} = {1}\nEnd With", "-1", "13")]
    [InlineData("", "CallByName Command1, \"{0}\", VbLet, {1}", "-1", "13")]
    public async Task A_late_bound_String_property_takes_True_as_minus_1(string setup, string assign, string stored, string nullError)
    {
        string Assign(string property, string value) => string.Format(assign, property, value);
        (await Run(setup, $"""
            {Assign("Caption", "True")}
            Debug.Print Command1.Caption & " " & CStr(Err.Number)
            {Assign("Tag", "True")}
            Debug.Print Command1.Tag & " " & CStr(Err.Number)
            {Assign("Tag", "\"True\"")}
            Debug.Print Command1.Tag & " " & CStr(Err.Number)
            {Assign("Tag", "Null")}
            Debug.Print Command1.Tag & " " & CStr(Err.Number)
            Err.Clear
            {Assign("ToolTipText", "Null")}
            Debug.Print Command1.ToolTipText & " " & CStr(Err.Number)
            Err.Clear
            {Assign("Left", "True")}
            Debug.Print Command1.Left & " " & CStr(Err.Number)
            {Assign("Left", "Null")}
            Debug.Print Command1.Left & " " & CStr(Err.Number)
            """)).Should().Equal($"{stored} 0", $"{stored} 0", "True 0", $"True {nullError}", $" {nullError}", "-1 0", $"-1 {nullError}");
    }

    [AvaloniaTheory]
    [InlineData("", "Me.Caption = {0}", "True", "94")]
    [InlineData("Dim f1 As Form1\nSet f1 = Me", "f1.Caption = {0}", "True", "94")]
    [InlineData("Dim fr As Form\nSet fr = Me", "fr.Caption = {0}", "True", "94")]
    [InlineData("Set o = Me", "o.Caption = {0}", "-1", "13")]
    public async Task A_late_bound_forms_Caption_takes_True_as_minus_1(string setup, string assign, string stored, string nullError) =>
        (await Run(setup, $"""
            {string.Format(assign, "True")}
            Debug.Print Me.Caption & " " & CStr(Err.Number)
            {string.Format(assign, "Null")}
            Debug.Print Me.Caption & " " & CStr(Err.Number)
            """)).Should().Equal($"{stored} 0", $"{stored} {nullError}");

    private async Task<List<string>> Run(string setup, string code)
    {
        setup = setup.Replace("{sub}", Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName);
        File.WriteAllBytes(Path.Combine(folder, "x24.bmp"), SavePictureTests.Fixture("x24.bmp"));
        File.WriteAllBytes(Path.Combine(folder, "x.ico"), SavePictureTests.Fixture("x.ico"));
        Write("Probe.vbp", """
            Type=Exe
            Form=Form1.frm
            Form=Form2.frm
            Module=Module1; Module1.bas
            Startup="Sub Main"
            Name="Probe"
            """);
        Write("Module1.bas", """
            Attribute VB_Name = "Module1"
            Sub Main()
                Form1.Show
                Form1.Probe
                Unload Form1
            End Sub
            """);
        Write("Form1.frm", Form + "\n" + FormMembers + $$"""

            Public Sub Probe()
                Dim v As Variant, o As Object, p As Object, f As New StdFont
                {{setup}}
                On Error Resume Next
                {{code}}
            End Sub
            """);
        Write("Form2.frm", """
            VERSION 5.00
            Begin VB.Form Form2
               Caption = "Form2"
            End
            Attribute VB_Name = "Form2"
            """);
        var project = (await new ProjectLoader().LoadAsync(Path.Combine(folder, "Probe.vbp"), new NullSink())).Project;
        var printed = new List<string>();
        var faults = new List<Exception>();
        void OnFault(VBWindowContext _, Exception error) => faults.Add(error);
        using var cancel = new CancellationTokenSource();
        var owner = new Window();
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFault;
        VBWindowContext.CompileError += OnFault;
        VBWindowContext.RunTimeError += OnFault;
        try
        {
            var program = new VBProgram(project, new VBWindowContext(new StandaloneStandardLib(owner, "")), null, VBLoader.OpenWindow);
            program.Interpreter.BuiltIns.Files.ReadFileSystemDrives = () => [new('C', folder), new('D', folder)];
            var run = VBLoader.RunSubMain(program, cancel.Token);
            Dispatcher.UIThread.RunJobs();
            await run;
            if (faults.Count > 0)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(faults[0]);
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFault;
            VBWindowContext.CompileError -= OnFault;
            VBWindowContext.RunTimeError -= OnFault;
            cancel.Cancel();
            owner.Close();
        }
    }

    private void Write(string name, string source) =>
        File.WriteAllText(Path.Combine(folder, name), source.ReplaceLineEndings("\r\n"), Encoding.ASCII);

    private const string FormMembers = """

        Public Pub As Variant
        Public PubObj As Object
        Private Priv As Variant
        Private Stored As String
        Private Clicks As Integer

        Public Function Fn(ByVal a As Long) As String
            Fn = "Fn" & a
        End Function

        Public Sub Sb(ByVal a As Long)
            Debug.Print "Sb" & a
        End Sub

        Public Property Get Prop() As Variant
            Prop = Stored
        End Property

        Public Property Let Prop(ByVal v As Variant)
            Stored = "Let" & v
            Debug.Print Stored
        End Property

        Public Property Set Prop(ByVal o As Object)
            Stored = "Set" & TypeName(o)
            Debug.Print Stored
        End Property

        Public Property Get Two(ByVal a As Long, Optional ByVal b As Long = 7) As Long
            Two = 10 * a + b
        End Property

        Private Sub Hidden()
        End Sub

        Private Sub Command1_Click()
            Clicks = Clicks + 1
        End Sub

        """;

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 4500
           ClientWidth = 7200
           Begin VB.CommandButton Command1
              Caption = "Cmd"
              Style = 1
              Width = 900
              Height = 375
           End
           Begin VB.CommandButton Arr
              Caption = "Cmd"
              Index = 0
              Top = 480
              Width = 900
              Height = 375
           End
           Begin VB.TextBox TextArr
              Index = 0
              Left = 900
              Top = 480
              Width = 900
              Height = 315
           End
           Begin VB.CheckBox Check1
              Caption = "Chk"
              Value = 1
              Top = 900
           End
           Begin VB.OptionButton Option1
              Caption = "Opt"
              Top = 1260
           End
           Begin VB.Label Label1
              Caption = "Lab"
              Top = 1620
           End
           Begin VB.Frame Frame1
              Caption = "Fra"
              Left = 1800
              Width = 1500
              Height = 1200
           End
           Begin VB.HScrollBar HScroll1
              Value = 7
              Max = 100
              Width = 1200
              Height = 255
              Top = 2000
           End
           Begin VB.VScrollBar VScroll1
              Value = 8
              Max = 100
              Width = 255
              Height = 1200
              Left = 3500
           End
           Begin VB.Timer Timer1
              Interval = 300
           End
           Begin VB.Image Image1
              Top = 2700
              Width = 600
              Height = 600
           End
           Begin VB.PictureBox Picture1
              Top = 2700
              Left = 660
              Width = 600
              Height = 600
           End
           Begin VB.Shape Shape1
              Top = 2700
              Left = 1320
              Width = 600
              Height = 600
              BorderColor = &H80000008&
           End
           Begin VB.Line Line1
              X1 = 2100
              X2 = 2400
              Y1 = 1600
              Y2 = 1800
           End
           Begin VB.DriveListBox Drive1
              Left = 3900
              Width = 3000
              Height = 315
           End
           Begin VB.DirListBox Dir1
              Left = 3900
              Top = 360
              Width = 1500
              Height = 1600
           End
           Begin VB.FileListBox File1
              Left = 5500
              Top = 360
              Width = 1500
              Height = 1600
           End
           Begin VB.Menu mnuRoot
              Caption = "Menu"
              Begin VB.Menu mnuA
                 Caption = "A"
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;
}
