using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using HexIDE.Runtime.BuiltinControls;
using Avalonia.LogicalTree;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

using HexIDE.Integration.Tests.Views;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #1631 part B, vb6.exe SP6 native and p-code, real input: issuecomment-6425849231.
public partial class UserControlKeyTests
{
    internal sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    internal sealed class Library : IBasicStandardLibrary
    {
        internal readonly List<Vb6Value> Printed = [];
        internal Action? BeforePrint;
        public void DebugPrint(Vb6Value value)
        {
            BeforePrint?.Invoke();
            Printed.Add(value);
        }
        public Task<HexIDE.IDE.MessageBoxResult> MsgBox(string text, string? caption, HexIDE.IDE.MessageBoxButtons buttons, HexIDE.IDE.MessageBoxIcon icon) => throw new NotImplementedException();
        public Task<string?> InputBox(string prompt, string? title, string defaultText) => throw new NotImplementedException();
        internal HexIDE.IDE.VbFileDialogAnswer? FileAnswer;
        // A dialog that stays up until the test answers it.
        internal TaskCompletionSource<HexIDE.IDE.VbFileDialogAnswer?>? FileDialog;
        public Task<HexIDE.IDE.VbFileDialogAnswer?> ShowFileDialog(HexIDE.IDE.VbFileDialogRequest request) => FileDialog?.Task ?? Task.FromResult(FileAnswer);
    }

    internal sealed class RunWindow : Window, IModuleExecutionRoot, IFormView
    {
        internal VBWindowContext? Context;
        VBWindowContext IFormView.Context => Context!;
        public void SetContent(Control content) => Content = content;
        public void ShowForm() => Show();
        public bool IsShown => IsVisible;
        public (Avalonia.Size Size, WindowState State) Extent => (ClientSize, WindowState);
        public IFormView? HeldBy { get; set; }
        public void ActivateForm() => Activate();
        public void HideForm() => Hide();
        public void CloseForm() => Close();
        public Task<bool> UnloadAsync(int mode) => Context!.UnloadAsync(mode);
        public EventPump? Events => Context?.Events;
        public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null) => Context?.ExecuteSub(name, args);
        public void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed) =>
            Context!.ExecuteKeyboardEvent(name, args, writable, completed);
    }

    internal sealed class Run : IDisposable
    {
        internal readonly RunWindow Window = new() { Width = 500, Height = 400 };
        internal readonly Library Lib = new();
        internal readonly VBWindowContext Context;
        // What the run reported, as the IDE hears it: a fault (a refusal) or a run-time error (#4266).
        internal readonly List<Exception> Faults = [];
        internal readonly List<VBCompileErrorException> CompileErrors = [];
        internal readonly List<VBRunTimeException> RunTimeErrors = [];
        internal Control Named(string name) => Window.GetLogicalDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name);
        internal Run(string settings, string formCode = "", string controlCode = "", string child = "", bool plain = false, string? blocks = null, bool activate = false, string formSettings = "", IReadOnlyDictionary<int, byte[]>? frxBlobs = null, string controlName = "Dial", string? innerCode = null, string formType = "VB.Form", string? outerSettings = null, string outerCode = "")
            : this(BuildForm(settings, formCode, controlCode, child, plain, blocks, formSettings, frxBlobs, controlName, innerCode, formType, outerSettings, outerCode), activate)
        {
        }

        internal static FormDefinition BuildForm(string settings, string formCode, string controlCode, string child, bool plain,
            string? blocks, string formSettings, IReadOnlyDictionary<int, byte[]>? frxBlobs, string controlName, string? innerCode, string formType, string? outerSettings = null, string outerCode = "")
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var registry = new Dictionary<string, ComponentBaseClass>();
            void AddControl(string name, string settings, string code)
            {
                var source = $"Attribute VB_Name = \"{name}\"\n{code}";
                var definition = new FormDeserializer().Deserialize(project,
                    $"VERSION 5.00\nBegin VB.UserControl {name}\nClientWidth = 1200\n{settings}\nEnd\n{source}",
                    new Sink(), extraComponents: registry)!;
                var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
                module.UpdateCode(source);
                module.UpdateFormPart(definition);
                project.AddModule(module);
                registry[$"P.{name}"] = UserControlComponentClass.ForModule($"P.{name}", definition, registry);
            }
            if (innerCode is not null)
                AddControl("Inner", "", innerCode);
            AddControl(controlName, settings, controlCode);
            if (outerSettings is not null)
                AddControl("Outer", outerSettings, outerCode);
            if (plain)
                AddControl("Plain", "", controlCode);
            var form = new FormDeserializer().Deserialize(project,
                $"VERSION 5.00\nBegin {formType} Form1\nClientWidth = 6000\nClientHeight = 4000\n"
                + formSettings + (blocks ?? (Block("VB.TextBox", "Text1", 0) + Block($"P.{controlName}", "uc1", 1, child)
                + (plain ? Block("P.Plain", "ucPlain", 4) : "")
                + Block("VB.CommandButton", "Command1", 2) + Block("VB.Label", "Label1", 3, extra: "Caption = \"&T\"")))
                + "End\nAttribute VB_Name = \"Form1\"\n" + formCode, new Sink(), frxBlobs: frxBlobs, extraComponents: registry)!;
            project.AddForm(form);
            return form;
        }

        internal Run(FormDefinition form, bool activate = false, double? renderScaling = null)
        {
            if (renderScaling is { } scaling)
                Window.SetRenderScaling(scaling);
            Context = new VBWindowContext(Lib) { Window = Window };
            var root = VBLoader.FormComponentOf(form);
            AttachedProperties.SetBackColor(Window, root.GetPropertyOrDefault(VBProperties.BackColorProperty));
            AttachedProperties.SetForeColor(Window, root.GetPropertyOrDefault(VBProperties.ForeColorProperty));
            AttachedProperties.SetFont(Window, root.GetPropertyOrDefault(VBProperties.FontProperty));
            Window.Context = Context;
            VBLoader.PrepareForm(form, Context, content => Window.Content = content, null);
            VBWindowContext.Faulted += OnFaulted;
            VBWindowContext.CompileError += OnCompileError;
            VBWindowContext.RunTimeError += OnRunTimeError;
            ContainerRuntimeHarness.MergeAppResources(Window);
            var started = Context.StartAsync().GetAwaiter().GetResult();
            if (Faults.Count == 0)
                started.Should().BeTrue();
            if (activate)
                Window.Activated += (_, _) => Context.Program!.Activated(Context);
            Window.Show();
            if (activate)
            {
                Window.Activate();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
            Context.ShowControls();
        }
        internal void Key(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            Window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
            Window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
        }
        internal async Task Code(string code)
        {
            foreach (var line in code.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
                await new StatementExecutor(Context.Interpreter!, Context.InstanceEnv, Context.FormInstance!.ClassDef)
                    .Visit(Context.Interpreter!.TryParseStatement(line)!);
        }
        private void OnCompileError(VBWindowContext context, VBCompileErrorException e)
        {
            if (IsOurs(context))
                CompileErrors.Add(e);
        }
        private void OnFaulted(VBWindowContext context, Exception e)
        {
            if (IsOurs(context))
                Faults.Add(e);
        }
        private void OnRunTimeError(VBWindowContext context, VBRunTimeException e)
        {
            if (IsOurs(context))
                RunTimeErrors.Add(e);
        }
        // The form's, and each UserControl's on it.
        private bool IsOurs(VBWindowContext context) => ReferenceEquals(context, Context) || context.Program is { } program && ReferenceEquals(program, Context.Program);
        public void Dispose()
        {
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.CompileError -= OnCompileError;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            Context.Program?.Abandon();
            Window.Close();
        }
    }

    internal static string Block(string type, string name, int tab, string child = "", string extra = "") =>
        $"Begin {type} {name}\nHeight = 375\nWidth = 1200\nTop = {tab * 600}\nLeft = 120\nTabIndex = {tab}\n{extra}\n{child}\nEnd\n";

    internal static string ArrayBlock => Block("P.Dial", "uc1", 1, extra: "Index = 0\nValue = 42");

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", "uc1")]
    [InlineData("Windowless = -1", "uc1")]
    [InlineData("CanGetFocus = 0", "Command1")]
    [InlineData("ForwardFocus = -1", "Command1")]
    [InlineData("InvisibleAtRuntime = -1", "Command1")]
    public void Tab_stops_only_on_controls_that_can_receive_it(string settings, string next)
    {
        using var run = new Run(settings);
        run.Named("Text1").Focus();
        run.Key(Avalonia.Input.Key.Tab);
        run.Named(next).IsFocused.Should().BeTrue();
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaFact]
    public void A_child_inside_a_ControlContainer_is_a_separate_tab_stop()
    {
        using var run = new Run("ControlContainer = -1", child: Block("VB.TextBox", "Inner", 2));
        run.Named("uc1").Focus().Should().BeTrue();
        run.Key(Avalonia.Input.Key.Tab);
        run.Named("Inner").IsFocused.Should().BeTrue();
        run.Key(Avalonia.Input.Key.Tab);
        run.Named("Command1").IsFocused.Should().BeTrue();
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaFact]
    public void A_control_without_TabIndex_leaves_a_hole_that_an_out_of_range_index_takes()
    {
        using var run = new Run("CanGetFocus = 0", plain: true, blocks:
            Block("VB.TextBox", "Text1", 0) + Block("P.Plain", "ucPlain", 1)
            + Block("VB.CommandButton", "Command1", 2) + Block("P.Dial", "uc1", 3)
            + Block("VB.CommandButton", "cmdOut", 17) + Block("VB.Label", "Label1", 4));
        KeyboardNavigation.GetTabIndex(run.Named("cmdOut")).Should().Be(3);
        KeyboardNavigation.GetTabIndex(run.Named("Label1")).Should().Be(4);
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("AccessKeys = \"q\"", Avalonia.Input.Key.Q, "uc1", "113")]
    [InlineData("ForwardFocus = -1\nAccessKeys = \"w\"", Avalonia.Input.Key.W, "Command1", "")]
    [InlineData("CanGetFocus = 0\nAccessKeys = \"z\"", Avalonia.Input.Key.Z, "Text1", "")]
    public void Access_keys_require_Alt_and_forward_as_measured(string settings, Key key, string target, string printed)
    {
        using var run = new Run(settings, controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print CStr(KeyAscii)\nEnd Sub\n");
        var start = target == "Command1" ? "Text1" : "Command1";
        run.Named(start).Focus();
        if (target == "uc1")
            run.Lib.BeforePrint = () => run.Named("uc1").IsFocused.Should().BeFalse("AccessKeyPress precedes focus");
        run.Key(key);
        run.Named(start).IsFocused.Should().BeTrue();
        run.Key(key, KeyModifiers.Alt);
        run.Named(target).IsFocused.Should().BeTrue();
        run.Lib.Printed.Select(v => v.Value?.ToString()).Should().Equal(printed.Length == 0 ? [] : new[] { printed });
    }

    // These are HexIDE's existing results, not claimed VB6 measurements. Part B must leave them alone.
    // #6555 measured TypeName separately (oracle PR #6559). New remains unmeasured.
    [AvaloniaFact]
    public async Task Unmeasured_New_behaviour_is_preserved()
    {
        using var run = new Run("");
        var act = () => run.Context.Interpreter!.NewObject("Dial");
        await act.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*User-defined type not defined*");
    }

    // Validate is asked before a move, and a control that is refused gets no event (measured, #7947). That its AccessKeyPress is one of
    // those is reasoned: no UserControl's access key was among the measured moves.
    [AvaloniaTheory]
    [InlineData("False", "Validate", "113")]
    [InlineData("True", "Validate")]
    public void Validate_is_asked_before_a_controls_AccessKeyPress(string cancel, params string[] printed)
    {
        using var run = new Run("AccessKeys = \"q\"", controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print CStr(KeyAscii)\nEnd Sub\n",
            formCode: $"Private Sub Text1_Validate(Cancel As Boolean)\nDebug.Print \"Validate\"\nCancel = {cancel}\nEnd Sub\n");
        run.Named("Text1").Focus();
        run.Key(Avalonia.Input.Key.Q, KeyModifiers.Alt);
        run.Lib.Printed.Select(v => v.Value?.ToString()).Should().Equal(printed);
        run.Named("uc1").IsFocused.Should().Be(cancel == "False");
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaFact]
    public void AccessKeys_can_be_read_and_changed_in_the_controls_own_code()
    {
        using var run = new Run("AccessKeys = \"q\"", controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print UserControl.AccessKeys\nUserControl.AccessKeys = \"z\"\nEnd Sub\n");
        run.Named("Text1").Focus();
        run.Key(Avalonia.Input.Key.Q, KeyModifiers.Alt);
        run.Lib.Printed.Should().Equal(new Vb6Value("q"));
        run.Key(Avalonia.Input.Key.Q, KeyModifiers.Alt);
        run.Lib.Printed.Should().Equal(new Vb6Value("q"));
        run.Key(Avalonia.Input.Key.Z, KeyModifiers.Alt);
        run.Lib.Printed.Should().Equal(new Vb6Value("q"), new Vb6Value("z"));
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("CanGetFocus = 0\nAccessKeys = \"z\"", Avalonia.Input.Key.Z, 122, "Text1.TabIndex = 12\n")]
    [InlineData("", Avalonia.Input.Key.T, 116, "ucPlain.TabIndex = 4\n")]
    public async Task A_forwarded_key_is_raised_on_the_UserControl_that_receives_focus(string settings, Key key, int ascii, string order)
    {
        using var run = new Run(settings, plain: true, controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print KeyAscii\nEnd Sub\n");
        await run.Code(order);
        run.Named("Command1").Focus();
        run.Key(key, KeyModifiers.Alt);
        run.Named("ucPlain").IsFocused.Should().BeTrue();
        run.Lib.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(ascii));
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData(Avalonia.Input.Key.Enter, 13)]
    [InlineData(Avalonia.Input.Key.Escape, 27)]
    public async Task Default_and_Cancel_deliver_AccessKeyPress_instead_of_TextBox_KeyPress(Key key, int ascii)
    {
        using var run = new Run("DefaultCancel = -1", formCode:
            "Private Sub Text1_KeyPress(KeyAscii As Integer)\nDebug.Print \"textbox\"\nEnd Sub\n", controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print KeyAscii\nEnd Sub\n");
        await run.Code("uc1.Default = True\nuc1.Cancel = True\n");
        run.Named("Text1").Focus();
        run.Key(key);
        run.Lib.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(ascii));
    }

    // VB6 SP6 native/p-code: #1631, issuecomment-6425849231.
    [AvaloniaFact]
    public async Task DisplayAsDefault_changes_with_CommandButton_focus_and_Enter_clicks_that_button()
    {
        using var run = new Run("DefaultCancel = -1", formCode:
            "Private Sub Command1_Click()\nDebug.Print \"click\"\nEnd Sub\n", controlCode:
            "Private Sub UserControl_AmbientChanged(PropertyName As String)\nIf PropertyName = \"DisplayAsDefault\" Then Debug.Print Ambient.DisplayAsDefault\nEnd Sub\n");
        run.Named("Text1").Focus();
        await run.Code("uc1.Default = True\n");
        run.Lib.Printed.Should().ContainSingle().Which.Should().Be(new Vb6Value(true));
        run.Named("Command1").Focus();
        run.Key(Avalonia.Input.Key.Enter);
        run.Lib.Printed.Should().Equal(new Vb6Value(true), new Vb6Value(false), new Vb6Value("click"));
    }
}
