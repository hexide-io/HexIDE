using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class UserControlAmbientTests
{
    // vb6.exe SP6, design/F5/EXE measurements: https://github.com/hexide-io/HexIDE/issues/4149.
    [AvaloniaTheory]
    [InlineData("BackColor", "12648447")]
    [InlineData("ForeColor", "255")]
    [InlineData("Font.Name", "Arial")]
    [InlineData("Font.Size", "12")]
    [InlineData("Font.Bold", "True")]
    [InlineData("Font.Italic", "False")]
    [InlineData("DisplayName", "uc1")]
    [InlineData("LocaleID", "1033")]
    [InlineData("TextAlign", "0")]
    [InlineData("ScaleUnits", "Twip")]
    [InlineData("ShowGrabHandles", "False")]
    [InlineData("ShowHatching", "False")]
    [InlineData("SupportsMnemonics", "True")]
    [InlineData("RightToLeft", "False")]
    [InlineData("MessageReflect", "True")]
    [InlineData("DisplayAsDefault", "False")]
    [InlineData("UIDead", "False")]
    [InlineData("UserMode", "True")]
    public void Ambient_reads_the_measured_form_values_in_ReadProperties(string member, string expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-US"));
        using var languages = WindowsLanguages.Use(new(1033, 1033, 1033));
        using var run = new Run("", controlCode:
            $"Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print CStr(Ambient.{member})\nEnd Sub\n",
            formSettings: "BackColor = &H00C0FFFF&\nForeColor = &H000000FF&\nBeginProperty Font\nName = \"Arial\"\nSize = 12\nWeight = 700\nItalic = 0\nEndProperty\n");
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }
    // vb6.exe SP6, a built EXE: a control-array element's DisplayName is its name with its index (oracle PR #4271).
    [AvaloniaFact]
    public void Ambient_DisplayName_of_a_control_array_element_carries_its_index()
    {
        using var run = new Run("", controlCode:
            "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print Ambient.DisplayName\nEnd Sub\n",
            blocks: Block("P.Dial", "uc1", 0, extra: "Index = 0"));
        run.Lib.Printed.Should().Equal(new Vb6Value("uc1(0)"));
    }

    // A refusal or an error in a UserControl's Initialize, ReadProperties or Resize, which run while the form loads,
    // used to escape the start, and the IDE ended the run with nothing said (#4266).
    [AvaloniaTheory]
    [InlineData("Initialize")]
    [InlineData("ReadProperties(PropBag As PropertyBag)")]
    [InlineData("Resize")]
    public void A_refusal_while_the_form_loads_its_controls_is_reported(string handler)
    {
        using var run = new Run("", controlCode: $"Private Sub UserControl_{handler}\nDebug.Print Ambient.RightToLeft\nEnd Sub\n",
            formSettings: "RightToLeft = -1\n");
        run.Faults.Should().ContainSingle().Which.Message.Should().Match("Ambient.RightToLeft*");
    }

    // That the start goes on after it is HexIDE's rule for any event's run-time error (debugger-vb6-divergences D23),
    // not a VB6 measurement.
    [AvaloniaFact]
    public void A_run_time_error_in_ReadProperties_is_reported_and_the_form_still_loads()
    {
        using var run = new Run("", controlCode: "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nErr.Raise 5\nEnd Sub\n",
            formCode: "Private Sub Form_Load()\nDebug.Print \"loaded\"\nEnd Sub\n");
        run.RunTimeErrors.Should().ContainSingle().Which.Error.ErrNo.Should().Be(5);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("loaded"));
    }

    // vb6.exe SP6, a built EXE: LocaleID read 1033 under en-GB and de-DE user locales, on a Windows whose system locale
    // and interface languages were US English (oracle PR #4271).
    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("de-DE")]
    public void Ambient_LocaleID_is_1033_whatever_the_user_locale(string culture)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo(culture));
        using var languages = WindowsLanguages.Use(new(1033, 1033, 1033));
        using var run = new Run("", controlCode:
            "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print CStr(Ambient.LocaleID)\nEnd Sub\n");
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value("1033"));
    }

    // Which of the three LocaleID follows is unmeasured, so any of them otherwise, or a host off Windows, refuses.
    [AvaloniaTheory]
    [InlineData(1031, 1033, 1033)]
    [InlineData(1033, 1031, 1033)]
    [InlineData(1033, 1033, 2057)]
    [InlineData(0, 0, 0)]
    public void Ambient_LocaleID_refuses_where_it_has_not_been_measured(int systemLocale, int systemInterface, int userInterface)
    {
        using var languages = WindowsLanguages.Use(systemLocale == 0 ? null : new(systemLocale, systemInterface, userInterface));
        using var run = new Run("", controlCode:
            "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print Ambient.LocaleID\nEnd Sub\n");
        run.Faults.Should().ContainSingle().Which.Message.Should().Match("Ambient.LocaleID*#7699*");
    }

    // These are explicit HexIDE refusals, not invented VB6 results (#4732, left from #4149).
    [AvaloniaTheory]
    [InlineData("RightToLeft", "en-US", "RightToLeft = -1\n", false)]
    public void Ambient_refuses_unmeasured_cases(string member, string culture, string settings, bool frame)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo(culture));
        using var run = new Run("", controlCode:
            $"Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print Ambient.{member}\nEnd Sub\n",
            formSettings: settings, blocks: frame ? Block("VB.Frame", "Frame1", 0, Block("P.Dial", "uc1", 1)) : null);
        // Reported as the run's fault, as a refusal anywhere else is, not thrown past the start (#4266).
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Match($"Ambient.{member}*#7589*");
    }
    // vb6.exe SP6 native and p-code: https://github.com/hexide-io/HexIDE/issues/4448 (oracle PR #4630).
    [AvaloniaTheory]
    [InlineData("Me.BackColor = 255", "BackColor", "255")]
    [InlineData("Me.BackColor = &H8000000F&", "BackColor", "-2147483633")]
    [InlineData("Me.BackColor = Me.BackColor", "", "")]
    [InlineData("Me.ForeColor = 65280", "ForeColor", "65280")]
    [InlineData("Me.ForeColor = Me.ForeColor", "", "")]
    [InlineData("Me.FontName = \"Tahoma\"", "Font", "Tahoma:12:False:False")]
    [InlineData("Me.FontName = Me.FontName", "Font", "Arial:12:False:False")]
    [InlineData("Me.FontSize = 9", "Font", "Arial:9:False:False")]
    [InlineData("Me.FontSize = Me.FontSize", "Font", "Arial:12:False:False")]
    [InlineData("Me.FontItalic = True", "Font", "Arial:12:True:False")]
    [InlineData("Me.FontItalic = Me.FontItalic", "Font", "Arial:12:False:False")]
    [InlineData("Me.Font.Bold = True", "Font", "Arial:12:False:True")]
    [InlineData("Set Me.Font = Picture1.Font", "Font", "Tahoma:9:False:False")]
    [InlineData("Set Font = Picture1.Font", "Font", "Tahoma:9:False:False")]
    [InlineData("Me.Caption = \"x\"", "", "")]
    [InlineData("Picture1.BackColor = 255", "", "")]
    [InlineData("Picture1.FontName = \"Arial\"", "", "")]
    public async System.Threading.Tasks.Task Form_ambient_changes_are_synchronous_and_in_file_order(string statement, string property, string value)
    {
        using var run = AmbientRun("Private Sub Form_Click()\n" + statement + "\nDebug.Print \"after\"\nEnd Sub\n");
        await run.Context.Events.Run("Form_Click", async () =>
        {
            await run.Context.ExecuteControlEventAsync("Form_Click", []);
            return true;
        });
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(property.Length == 0
            ? [new Vb6Value("after")]
            : new[] { new Vb6Value("UC2:" + property + ":" + value), new Vb6Value("UC11:" + property + ":" + value), new Vb6Value("after") });
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task Shared_font_mutation_notifies_the_form()
    {
        using var run = AmbientRun("Private Sub Form_Click()\nDim f As Object\nSet f = Picture1.Font\nSet Me.Font = f\nf.Bold = True\nDebug.Print \"after\"\nEnd Sub\n");
        await run.Context.Events.Run("Form_Click", async () =>
        {
            await run.Context.ExecuteControlEventAsync("Form_Click", []);
            return true;
        });
        run.Lib.Printed.Should().Equal(new[] { "UC2:Font:Tahoma:9:False:False", "UC11:Font:Tahoma:9:False:False", "UC2:Font:Tahoma:9:False:True", "UC11:Font:Tahoma:9:False:True", "after" }.Select(s => new Vb6Value(s)));
    }

    [AvaloniaTheory]
    [InlineData("Me.BackColor = 255", "UC2:BackColor:255")]
    [InlineData("Me.FontName = \"Tahoma\"", "UC2:Font:Tahoma:12:False:False")]
    [InlineData("Picture1.BackColor = 255", "")]
    [InlineData("Picture1.FontName = \"Arial\"", "")]
    public async System.Threading.Tasks.Task A_Frames_UserControl_is_notified_of_the_forms_changes_and_not_the_Frames(string statement, string first)
    {
        // The container is named Picture1 by AmbientRun whatever its type; here it is a Frame.
        using var run = AmbientRun("Private Sub Form_Click()\n" + statement + "\nDebug.Print \"after\"\nEnd Sub\n", container: "VB.Frame");
        await run.Context.Events.Run("Form_Click", async () =>
        {
            await run.Context.ExecuteControlEventAsync("Form_Click", []);
            return true;
        });
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(first.Length == 0
            ? [new Vb6Value("after")]
            : new[] { new Vb6Value(first), new Vb6Value(first.Replace("UC2:", "UC11:")), new Vb6Value("after") });
    }

    [AvaloniaFact]
    public void Form_Load_changes_notify_before_the_form_is_shown()
    {
        using var run = AmbientRun("Private Sub Form_Load()\nMe.BackColor = 255\nDebug.Print \"after\"\nEnd Sub\n");
        run.Lib.Printed.Should().Equal(new[] { "UC2:BackColor:255", "UC11:BackColor:255", "after" }.Select(s => new Vb6Value(s)));
    }

    // A Frame was measured with the PictureBox (#4448): its UserControl reads the form's ambients too.
    [AvaloniaTheory]
    [InlineData("BackColor", "VB.PictureBox")]
    [InlineData("ForeColor", "VB.PictureBox")]
    [InlineData("Font.Name", "VB.PictureBox")]
    [InlineData("Font.Size", "VB.PictureBox")]
    [InlineData("BackColor", "VB.Frame")]
    [InlineData("ForeColor", "VB.Frame")]
    [InlineData("Font.Name", "VB.Frame")]
    [InlineData("Font.Size", "VB.Frame")]
    public void A_PictureBox_or_Frame_child_reads_the_forms_ambient(string member, string container)
    {
        using var run = AmbientRun(readMember: member, container: container);
        var expected = new Vb6Value(member == "Font.Name" ? "Arial" : member == "Font.Size" ? "12" : member == "BackColor" ? "12648447" : "255");
        run.Lib.Printed.Should().Equal(expected, expected);
    }

    // VB6 SP6 native and p-code: https://github.com/hexide-io/HexIDE/issues/7581 (oracle PR #7682).
    [AvaloniaTheory]
    [InlineData("UserControl", "65280", "16711680", "Tahoma", "9", "True", "True")]
    [InlineData("TabDlg.SSTab", "12648447", "255", "Arial", "12", "False", "False")]
    [InlineData("MSComctlLib.Toolbar", "12648447", "255", "Arial", "12", "False", "False")]
    [InlineData("Nested Frame", "65280", "16711680", "Tahoma", "9", "True", "True")]
    public void Ambient_reads_the_nearest_UserControls_or_forms_values(string host, string backColor, string foreColor,
        string fontName, string fontSize, string bold, string italic)
    {
        using var languages = WindowsLanguages.Use(new(1033, 1033, 1033));
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-US"));
        using var run = RunInAmbientHost(host, """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print CStr(Ambient.BackColor), CStr(Ambient.ForeColor)
                Debug.Print Ambient.Font.Name, CStr(Ambient.Font.Size), CStr(Ambient.Font.Bold), CStr(Ambient.Font.Italic)
                Debug.Print Ambient.DisplayName, CStr(Ambient.UserMode), Ambient.ScaleUnits, CStr(Ambient.TextAlign)
                Debug.Print CStr(Ambient.LocaleID), CStr(Ambient.MessageReflect)
                Debug.Print CStr(Ambient.ShowGrabHandles), CStr(Ambient.ShowHatching), CStr(Ambient.SupportsMnemonics)
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal(backColor, foreColor, fontName, fontSize, bold, italic,
            "Probe1", "True", "Twip", "0", "1033", "True", "False", "False", "True");
    }

    // #7581 also measured DisplayAsDefault on these hosts, which HexIDE already reads.
    [AvaloniaTheory]
    [InlineData("UserControl")]
    [InlineData("TabDlg.SSTab")]
    [InlineData("MSComctlLib.Toolbar")]
    public void Ambient_DisplayAsDefault_reads_false_on_the_measured_hosts(string host)
    {
        using var run = RunInAmbientHost(host, """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print Ambient.DisplayAsDefault
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(false));
    }

    [AvaloniaTheory]
    [InlineData("Form")]
    [InlineData("UserControl")]
    [InlineData("TabDlg.SSTab")]
    [InlineData("MSComctlLib.Toolbar")]
    public void Ambient_Palette_is_a_Picture_with_a_zero_handle(string host)
    {
        using var run = RunInAmbientHost(host, """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim p As Object
                Set p = Ambient.Palette
                Debug.Print TypeName(p), p Is Nothing, CStr(p.Handle)
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(value => value.Value).Should().Equal("Picture", false, "0");
    }

    // #7699, VB6 SP6 native and p-code (oracle PRs #7716 and #7721): Palette as a value, twice, and its members.
    [AvaloniaTheory]
    [InlineData("TypeOf p Is Picture", true)]
    [InlineData("TypeOf p Is StdPicture", true)]
    [InlineData("TypeOf p Is IPictureDisp", true)]
    [InlineData("TypeOf p Is Object", true)]
    [InlineData("VarType(p) = 3", true)]
    [InlineData("VarType(Ambient.Palette) = 3", true)]
    [InlineData("IsNumeric(p)", true)]
    [InlineData("IsObject(p)", true)]
    [InlineData("p + 1 = 1", true)]
    [InlineData("p.Type = 0", true)]
    [InlineData("p Is p", true)]
    [InlineData("p Is Ambient.Palette", false)]
    [InlineData("Ambient.Palette Is Ambient.Palette", false)]
    public void Ambient_Palette_reads_as_measured(string expression, bool expected)
    {
        using var run = RunInAmbientHost("Form", $"""
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim p As Object
                Set p = Ambient.Palette
                Debug.Print {expression}
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    [AvaloniaTheory]
    [InlineData("v = p.KeepOriginalFormat")]
    [InlineData("p.KeepOriginalFormat = True")]
    [InlineData("v = p.Attributes")]
    [InlineData("v = p.CurDC")]
    public void Ambient_Palette_lacks_these_members(string statement)
    {
        using var run = RunInAmbientHost("Form", $"""
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim p As Object, v As Variant
                Set p = Ambient.Palette
                On Error Resume Next
                {statement}
                Debug.Print Err.Number
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(438L));
    }

    [AvaloniaTheory]
    [InlineData("Debug.Print p.hPal", "Ambient.Palette.hPal is not implemented (#7699)")]
    [InlineData("Dim q As Object: Set q = Ambient: Debug.Print q.Palette.hPal", "Ambient.Palette.hPal is not implemented (#7699)")]
    [InlineData("Dim q: Set q = Ambient: Debug.Print q.Palette.hPal", "Ambient.Palette.hPal is not implemented (#7699)")]
    [InlineData("Ambient.Palette.hPal = 0", "Ambient.Palette.hPal is not implemented (#7699)")]
    [InlineData("p.Render 0, 0, 0, 1, 1, 0, 0, 1, 1, 0", "Ambient.Palette.Render is not implemented (#7699)")]
    [InlineData("Debug.Print TypeOf p Is Font", "TypeOf Ambient.Palette Is Font is not implemented (#7699)")]
    public void Ambient_Palette_refuses_what_is_unmeasured(string statement, string message)
    {
        using var run = RunInAmbientHost("Form", $"""
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim p As Object
                Set p = Ambient.Palette
                {statement}
            End Sub
            """);
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>().Which.Message.Should().Be(message);
    }

    [AvaloniaTheory]
    [InlineData("UserControl", "UIDead")]
    [InlineData("TabDlg.SSTab", "UIDead")]
    [InlineData("UserControl", "RightToLeft")]
    [InlineData("TabDlg.SSTab", "RightToLeft")]
    [InlineData("MSComctlLib.Toolbar", "RightToLeft")]
    public void Ambient_reads_outside_the_measured_members_still_refuse(string host, string member)
    {
        using var run = RunInAmbientHost(host,
            $"Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print Ambient.{member}\nEnd Sub\n");
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Be($"Ambient.{member} is not implemented (#7699)");
    }

    // VB6 SP6 native and p-code: https://github.com/hexide-io/HexIDE/issues/7699 (oracle PR #7716).
    [AvaloniaTheory]
    [MemberData(nameof(MeasuredAmbientReads))]
    public void Ambient_reads_the_measured_placement_values(string host, string expression, string expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-US"));
        using var run = RunInAmbientHost(host, $"""
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print {expression}
            End Sub
            """, measuredForm: true);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    public static IEnumerable<TheoryDataRow<string, string, string>> MeasuredAmbientReads()
    {
        foreach (var host in new[] { "MDI Toolbar", "ControlContainer", "MSComctlLib.Toolbar" })
        {
            var mdi = host == "MDI Toolbar";
            yield return new(host, "CStr(Ambient.BackColor)", mdi ? "65280" : "65535");
            yield return new(host, "CStr(Ambient.ForeColor)", mdi ? "-2147483640" : "255");
            yield return new(host, "Ambient.Font.Name", mdi ? "MS Sans Serif" : "Arial");
            yield return new(host, "CStr(Ambient.Font.Size)", mdi ? "8.25" : "14.25");
            yield return new(host, "Ambient.DisplayName", "Probe1");
            yield return new(host, "CStr(Ambient.UserMode)", "True");
            yield return new(host, "Ambient.ScaleUnits", "Twip");
            yield return new(host, "CStr(Ambient.TextAlign)", "0");
            yield return new(host, "CStr(Ambient.UIDead)", "False");
            yield return new(host, "TypeName(Ambient.Palette)", "Picture");
            yield return new(host, "CStr(Ambient.Palette.Type)", "0");
            yield return new(host, "CStr(Ambient.Palette.Handle)", "0");
        }
    }

    // Main already returns False here (#7699).
    [AvaloniaFact]
    public void Ambient_DisplayAsDefault_still_reads_false_in_an_MDI_Toolbar()
    {
        using var run = RunInAmbientHost("MDI Toolbar", """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print Ambient.DisplayAsDefault
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(false));
    }

    // #7699: these members were left unread on both new hosts, even on US English Windows.
    [AvaloniaTheory]
    [MemberData(nameof(UnmeasuredAmbientReads))]
    public void Ambient_refuses_unmeasured_members_on_the_new_hosts(string host, string member)
    {
        using var languages = WindowsLanguages.Use(new(1033, 1033, 1033));
        using var run = RunInAmbientHost(host,
            $"Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print Ambient.{member}\nEnd Sub\n");
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Match($"Ambient.{member}* is not implemented (#7699)");
    }

    public static IEnumerable<TheoryDataRow<string, string>> UnmeasuredAmbientReads()
    {
        foreach (var host in new[] { "MDI Toolbar", "ControlContainer" })
        foreach (var member in new[] { "LocaleID", "MessageReflect", "SupportsMnemonics", "ShowGrabHandles", "ShowHatching", "RightToLeft" })
            yield return new(host, member);
    }

    // #7699: the Toolbar on an MDIForm and the child saved in the .frm were outside the #7581 probe.
    [AvaloniaTheory]
    [InlineData("ControlContainer", "DisplayAsDefault")]
    [InlineData("Frame in ControlContainer", "BackColor")]
    [InlineData("ControlContainer in Frame", "BackColor")]
    [InlineData("ControlContainer in .ctl", "BackColor")]
    [InlineData("UserControl without ControlContainer", "BackColor")]
    public void Ambient_refuses_unmeasured_placements(string host, string member)
    {
        using var run = RunInAmbientHost(host,
            $"Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print TypeName(Ambient.{member})\nEnd Sub\n");
        run.Faults.Should().ContainSingle().Which.Should().BeOfType<System.NotImplementedException>()
            .Which.Message.Should().Match($"Ambient.{member} * is not implemented (#7699)");
    }

    // #7699, oracle PR #7721: this is the direct read, with the number and description visible to the program.
    [AvaloniaFact]
    public void Ambient_Palette_hPal_direct_read_raises_the_measured_error()
    {
        using var run = RunInAmbientHost("Form", """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim v As Variant
                On Error Resume Next
                v = Ambient.Palette.hPal
                Debug.Print Err.Number, Err.Description
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(-2147467259L), new Vb6Value("Method '~' of object '~' failed"));
    }

    // #7699, oracle PR #7721: the empty LoadPicture reads its zero handle for these two intrinsics.
    [AvaloniaTheory]
    [InlineData("VarType(q)", "3")]
    [InlineData("IsNumeric(q)", "True")]
    public void Empty_LoadPicture_reads_as_its_handle_for_inspection(string expression, string expected)
    {
        using var run = RunInAmbientHost("Form", $"""
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Dim q As Object
                Set q = LoadPicture()
                Debug.Print CStr({expression})
            End Sub
            """);
        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Should().Equal(new Vb6Value(expected));
    }

    private static Run RunInAmbientHost(string host, string probeCode, bool measuredForm = false)
    {
        const string formSettings = "BackColor = &H00C0FFFF&\nForeColor = &H000000FF&\nBeginProperty Font\nName = \"Arial\"\nSize = 12\nWeight = 400\nItalic = 0\nEndProperty\n";
        const string measuredFormSettings = "BackColor = &H0000FFFF&\nForeColor = &H000000FF&\nBeginProperty Font\nName = \"Arial\"\nSize = 14.25\nWeight = 400\nItalic = 0\nEndProperty\n";
        const string hostSettings = "BackColor = &H0000FF00&\nForeColor = &H00FF0000&\nBeginProperty Font\nName = \"Tahoma\"\nSize = 9\nWeight = 700\nItalic = -1\nEndProperty\n";
        var settings = host == "MDI Toolbar" ? "BackColor = &H0000FF00&\n"
            : measuredForm ? measuredFormSettings : formSettings;
        var probe = Block("P.Inner", "Probe1", 1);
        if (host is "UserControl" or "Nested Frame")
        {
            var contents = host == "UserControl" ? probe : Block("VB.Frame", "Frame1", 0, probe);
            return new Run(hostSettings + contents, controlName: "UCHost", innerCode: probeCode, formSettings: formSettings,
                blocks: Block("P.UCHost", "UCHost1", 0));
        }
        if (host is "ControlContainer" or "Frame in ControlContainer" or "ControlContainer in Frame" or "ControlContainer in .ctl"
            or "UserControl without ControlContainer")
        {
            var holder = Block("P.UCHost", "UCHost1", 0,
                host == "Frame in ControlContainer" ? Block("VB.Frame", "Frame1", 0, probe) : probe);
            var placement = host switch
            {
                "ControlContainer in Frame" => Block("VB.Frame", "Frame1", 0, holder),
                "ControlContainer in .ctl" => Block("P.Outer", "Outer1", 0),
                _ => holder,
            };
            var holderSettings = host == "UserControl without ControlContainer" ? hostSettings : "ControlContainer = -1\n" + hostSettings;
            return new Run(holderSettings, controlName: "UCHost", innerCode: probeCode,
                formSettings: settings, blocks: placement, outerSettings: host == "ControlContainer in .ctl" ? holder : null);
        }

        var blocks = host switch
        {
            "TabDlg.SSTab" => Block(host, "Tab1", 0, probe, hostSettings + "Tab(0).Control(0) = \"Probe1\"\nTab(0).ControlCount = 1"),
            "MSComctlLib.Toolbar" or "MDI Toolbar" => Block("MSComctlLib.Toolbar", "Toolbar1", 0, probe, "Align = 1"),
            _ => probe,
        };
        return new Run("", controlName: "Inner", controlCode: probeCode, formSettings: settings, blocks: blocks,
            formType: host == "MDI Toolbar" ? "VB.MDIForm" : "VB.Form");
    }

    private static Run AmbientRun(string formCode = "", string? readMember = null, string container = "VB.PictureBox") => new("", formCode: formCode,
        formSettings: "BackColor = &H00C0FFFF&\nForeColor = &H000000FF&\nBeginProperty Font\nName = \"Arial\"\nSize = 12\nWeight = 400\nItalic = 0\nEndProperty\n",
        blocks: Block(container, "Picture1", 0, Block("P.Dial", "UC2", 1),
            "BackColor = &H00000000&\nForeColor = &H00000000&\nBeginProperty Font\nName = \"Tahoma\"\nSize = 9\nWeight = 400\nItalic = 0\nEndProperty") + Block("P.Dial", "UC11", 2),
        controlCode: """
            Private Sub UserControl_AmbientChanged(PropertyName As String)
                If PropertyName = "Font" Then
                    Debug.Print Ambient.DisplayName & ":" & PropertyName & ":" & Ambient.Font.Name & ":" & CStr(Ambient.Font.Size) & ":" & CStr(Ambient.Font.Italic) & ":" & CStr(Ambient.Font.Bold)
                ElseIf PropertyName = "BackColor" Then
                    Debug.Print Ambient.DisplayName & ":" & PropertyName & ":" & CStr(Ambient.BackColor)
                ElseIf PropertyName = "ForeColor" Then
                    Debug.Print Ambient.DisplayName & ":" & PropertyName & ":" & CStr(Ambient.ForeColor)
                End If
            End Sub
            Private Sub UserControl_Paint()
                Debug.Print "unexpected Paint"
            End Sub
            """ + (readMember is null ? "" : "\nPrivate Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print CStr(Ambient." + readMember + ")\nEnd Sub\n"));

}
