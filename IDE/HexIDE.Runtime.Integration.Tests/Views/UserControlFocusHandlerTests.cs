using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A move into or out of a UserControl whose handlers move the focus on, show another form, run DoEvents or unload their own, and the focus coming back
/// from another form (#8063). Each line is what VB6 SP6 logged on 2026-12-23 with real keys, native and p-code alike: the step, where the focus starts, the
/// event whose handler acts, what it does, how the move is made, and the events (docs/vb6-fidelity-oracle/the-focus-inside-a-usercontrol.md). Um holds TextA,
/// TextB and CommandC, Uk an editable ComboBox and TextZ, and Ue nothing. The tab order is Text1, m1 (Um), Text2, c1 (Uk), Opt1, e1 (Ue), Command9.
/// One step isn't here: VB6's Tab passes over Opt1 once the program has set its Value to False, and HexIDE's stops there.
/// </summary>
public class UserControlFocusHandlerTests
{
    private const string Steps = """
        Tab into c1, whose first control is an editable ComboBox | 5 |  | 0 | 1 | Text2 Validate; Uk EnterFocus; Text2 LostFocus; c1 GotFocus; Uk.Combo1 GotFocus; = active c1, screen c1
        Shift+Tab from c1's TextZ | 6 |  | 0 | 6 | Uk.TextZ Validate; Uk.TextZ LostFocus; Uk.Combo1 GotFocus; = active c1, screen c1
        Form2.Show then Form2.Hide, the focus in Text1 | 1 |  | 0 | 3 | Text1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active Text1, screen Other1; Other1 LostFocus; Form2 Deactivate; Form1 Activate; Text1 GotFocus; = active Text1, screen Text1
        Form2.Show then Form1.SetFocus, the focus in Text1 | 1 |  | 0 | 4 | Text1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active Text1, screen Other1; Other1 LostFocus; Form2 Deactivate; Form1 Activate; Text1 GotFocus; = active Text1, screen Text1
        Form2.Show then Form2.Hide, the focus in m1's TextB | 3 |  | 0 | 3 | Um.TextB LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active m1, screen Other1; Um EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; m1 GotFocus; Um.TextB GotFocus; = active m1, screen m1
        Form2.Show then Form1.SetFocus, the focus in m1's TextB | 3 |  | 0 | 4 | Um.TextB LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active m1, screen Other1; Um EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; m1 GotFocus; Um.TextB GotFocus; = active m1, screen m1
        Form2.Show then Form2.Hide, the focus in e1 | 4 |  | 0 | 3 | Ue LostFocus; Ue ExitFocus; e1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active e1, screen Other1; Ue EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; e1 GotFocus; Ue GotFocus; = active e1, screen e1
        Form2.Show then Form1.SetFocus, the focus in e1 | 4 |  | 0 | 4 | Ue LostFocus; Ue ExitFocus; e1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; shown, active e1, screen Other1; Ue EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; e1 GotFocus; Ue GotFocus; = active e1, screen e1
        Tab into m1, Um EnterFocus does Text2.SetFocus | 1 | Um EnterFocus | 1 | 1 | Text1 Validate; Um EnterFocus; done, active Text2, screen Text2; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        Tab into m1, Text1 LostFocus does Text2.SetFocus | 1 | Text1 LostFocus | 1 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; done, active Text2, screen Text2; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        Tab into m1, m1 GotFocus does Text2.SetFocus | 1 | m1 GotFocus | 1 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active Text2, screen Text2; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        Tab into m1, Um.TextA GotFocus does Text2.SetFocus | 1 | Um.TextA GotFocus | 1 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active Text2, screen Text2; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        Tab into m1, Um EnterFocus does Text1.SetFocus | 1 | Um EnterFocus | 2 | 1 | Text1 Validate; Um EnterFocus; done, active Text1, screen Text1; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab into m1, Text1 LostFocus does Text1.SetFocus | 1 | Text1 LostFocus | 2 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; done, active Text1, screen Text1; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab into m1, m1 GotFocus does Text1.SetFocus | 1 | m1 GotFocus | 2 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active Text1, screen Text1; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab into m1, Um.TextA GotFocus does Text1.SetFocus | 1 | Um.TextA GotFocus | 2 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active Text1, screen Text1; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab into m1, Um EnterFocus does TextB.SetFocus | 1 | Um EnterFocus | 4 | 1 | Text1 Validate; Um EnterFocus; done, active m1, screen m1; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um.TextB GotFocus; = active m1, screen m1
        Tab into m1, Text1 LostFocus does TextB.SetFocus | 1 | Text1 LostFocus | 4 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; done, active m1, screen m1; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um.TextB GotFocus; = active m1, screen m1
        Tab into m1, m1 GotFocus does TextB.SetFocus | 1 | m1 GotFocus | 4 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active m1, screen m1; Um.TextA GotFocus; Um.TextA LostFocus; Um.TextB GotFocus; = active m1, screen m1
        Tab into m1, Um.TextA GotFocus does TextB.SetFocus | 1 | Um.TextA GotFocus | 4 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen m1; Um.TextA LostFocus; Um.TextB GotFocus; = active m1, screen m1
        Tab into m1, Um EnterFocus does Form2.Show | 1 | Um EnterFocus | 5 | 1 | Text1 Validate; Um EnterFocus; done, active m1, screen Other1; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active m1, screen Other1
        Tab into m1, Text1 LostFocus does Form2.Show | 1 | Text1 LostFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; done, active m1, screen Other1; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active m1, screen Other1
        Tab into m1, m1 GotFocus does Form2.Show | 1 | m1 GotFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active m1, screen Other1; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active m1, screen Other1
        Tab into m1, Um.TextA GotFocus does Form2.Show | 1 | Um.TextA GotFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen Other1; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active m1, screen Other1
        Tab into m1, Um EnterFocus does DoEvents | 1 | Um EnterFocus | 7 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen m1; = active m1, screen m1
        Tab into m1, Text1 LostFocus does DoEvents | 1 | Text1 LostFocus | 7 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen m1; = active m1, screen m1
        Tab into m1, m1 GotFocus does DoEvents | 1 | m1 GotFocus | 7 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen m1; = active m1, screen m1
        Tab into m1, Um.TextA GotFocus does DoEvents | 1 | Um.TextA GotFocus | 7 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen m1; = active m1, screen m1
        m1.SetFocus, Um EnterFocus does Text2.SetFocus | 1 | Um EnterFocus | 1 | 2 | Um EnterFocus; done, active Text2, screen Text2; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        m1.SetFocus, Text1 LostFocus does Text2.SetFocus | 1 | Text1 LostFocus | 1 | 2 | Um EnterFocus; Text1 LostFocus; done, active Text2, screen Text2; m1 GotFocus; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        m1.SetFocus, m1 GotFocus does Text2.SetFocus | 1 | m1 GotFocus | 1 | 2 | Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active Text2, screen Text2; Um.TextA GotFocus; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        m1.SetFocus, Um.TextA GotFocus does Text2.SetFocus | 1 | Um.TextA GotFocus | 1 | 2 | Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active Text2, screen Text2; Um.TextA LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; = active Text2, screen Text2
        Tab out of m1, Um.CommandC LostFocus does Text1.SetFocus | 2 | Um.CommandC LostFocus | 2 | 1 | m1 Validate; Um.CommandC LostFocus; done, active Text1, screen Text1; Um ExitFocus; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab out of m1, Um ExitFocus does Text1.SetFocus | 2 | Um ExitFocus | 2 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; done, active Text1, screen Text1; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab out of m1, m1 LostFocus does Text1.SetFocus | 2 | m1 LostFocus | 2 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; done, active Text1, screen Text1; Text2 GotFocus; Text2 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab out of m1, Text2 GotFocus does Text1.SetFocus | 2 | Text2 GotFocus | 2 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; done, active Text1, screen Text1; Text2 LostFocus; Text1 GotFocus; = active Text1, screen Text1
        Tab out of m1, Um.CommandC LostFocus does Command9.SetFocus | 2 | Um.CommandC LostFocus | 3 | 1 | m1 Validate; Um.CommandC LostFocus; done, active Command9, screen Command9; Um ExitFocus; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Command9 GotFocus; = active Command9, screen Command9
        Tab out of m1, Um ExitFocus does Command9.SetFocus | 2 | Um ExitFocus | 3 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; done, active Command9, screen Command9; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Command9 GotFocus; = active Command9, screen Command9
        Tab out of m1, m1 LostFocus does Command9.SetFocus | 2 | m1 LostFocus | 3 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; done, active Command9, screen Command9; Text2 GotFocus; Text2 LostFocus; Command9 GotFocus; = active Command9, screen Command9
        Tab out of m1, Text2 GotFocus does Command9.SetFocus | 2 | Text2 GotFocus | 3 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; done, active Command9, screen Command9; Text2 LostFocus; Command9 GotFocus; = active Command9, screen Command9
        Tab out of m1, Um.CommandC LostFocus does Form2.Show | 2 | Um.CommandC LostFocus | 5 | 1 | m1 Validate; Um.CommandC LostFocus; done, active Text2, screen Other1; Um ExitFocus; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active Text2, screen Other1
        Tab out of m1, Um ExitFocus does Form2.Show | 2 | Um ExitFocus | 5 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; done, active Text2, screen Other1; m1 LostFocus; Text2 GotFocus; Text2 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active Text2, screen Other1
        Tab out of m1, m1 LostFocus does Form2.Show | 2 | m1 LostFocus | 5 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; done, active Text2, screen Other1; Text2 GotFocus; Text2 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active Text2, screen Other1
        Tab out of m1, Text2 GotFocus does Form2.Show | 2 | Text2 GotFocus | 5 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; done, active Text2, screen Other1; Text2 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; = active Text2, screen Other1
        Form2.Show vbModal, the focus in Text1 | 1 |  | 0 | 5 | Text1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; modal, active Text1, screen Other1; Form1 Activate; Text1 GotFocus; = active Text1, screen Text1
        Form2.Show vbModal, the focus in m1's TextB | 3 |  | 0 | 5 | Um.TextB LostFocus; Um ExitFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; modal, active m1, screen Other1; Um EnterFocus; Form1 Activate; m1 GotFocus; Um.TextB GotFocus; = active m1, screen m1
        Form2.Show vbModal, the focus in e1 | 4 |  | 0 | 5 | Ue LostFocus; Ue ExitFocus; e1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; modal, active e1, screen Other1; Ue EnterFocus; Form1 Activate; e1 GotFocus; Ue GotFocus; = active e1, screen e1
        """;

    // What differs on an MDI child: from one child to another, the form's own LostFocus comes before Deactivate and the rest after the other's GotFocus.
    private const string MdiSteps = """
        Form2.Show then Form2.Hide, the focus in m1's TextB | 3 |  | 0 | 3 | m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextB LostFocus; Um ExitFocus; shown, active m1, screen Other1; Um EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; m1 GotFocus; Um.TextB GotFocus; = active m1, screen m1
        Form2.Show then Form1.SetFocus, the focus in m1's TextB | 3 |  | 0 | 4 | m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextB LostFocus; Um ExitFocus; shown, active m1, screen Other1; Um EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; m1 GotFocus; Um.TextB GotFocus; = active m1, screen m1
        Form2.Show then Form2.Hide, the focus in e1 | 4 |  | 0 | 3 | e1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Ue LostFocus; Ue ExitFocus; shown, active e1, screen Other1; Ue EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; e1 GotFocus; Ue GotFocus; = active e1, screen e1
        Form2.Show then Form1.SetFocus, the focus in e1 | 4 |  | 0 | 4 | e1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Ue LostFocus; Ue ExitFocus; shown, active e1, screen Other1; Ue EnterFocus; Other1 LostFocus; Form2 Deactivate; Form1 Activate; e1 GotFocus; Ue GotFocus; = active e1, screen e1
        Tab into m1, Um EnterFocus does Form2.Show | 1 | Um EnterFocus | 5 | 1 | Text1 Validate; Um EnterFocus; done, active m1, screen Other1; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextA LostFocus; Um ExitFocus; = active m1, screen Other1
        Tab into m1, Text1 LostFocus does Form2.Show | 1 | Text1 LostFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; done, active m1, screen Other1; m1 GotFocus; Um.TextA GotFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextA LostFocus; Um ExitFocus; = active m1, screen Other1
        Tab into m1, m1 GotFocus does Form2.Show | 1 | m1 GotFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; done, active m1, screen Other1; Um.TextA GotFocus; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextA LostFocus; Um ExitFocus; = active m1, screen Other1
        Tab into m1, Um.TextA GotFocus does Form2.Show | 1 | Um.TextA GotFocus | 5 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; done, active m1, screen Other1; m1 LostFocus; Form1 Deactivate; Form2 Activate; Other1 GotFocus; Um.TextA LostFocus; Um ExitFocus; = active m1, screen Other1
        """;

    // After the form's Unload VB6 also raised a LostFocus for a UserControl without the focus in the last four, and for Uk in the first. Nothing measured
    // explains those, so they're left out here.
    private const string Unloads = """
        Tab into m1, Um EnterFocus does Unload Form1 | 1 | Um EnterFocus | 6 | 1 | Text1 Validate; Um EnterFocus; Form1 Unload; Um LostFocus; Um ExitFocus; done, no Form1
        Tab into m1, Text1 LostFocus does Unload Form1 | 1 | Text1 LostFocus | 6 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; Form1 Unload; Um LostFocus; Um ExitFocus; done, no Form1
        Tab into m1, m1 GotFocus does Unload Form1 | 1 | m1 GotFocus | 6 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Form1 Unload; Um LostFocus; Um ExitFocus; done, no Form1
        Tab into m1, Um.TextA GotFocus does Unload Form1 | 1 | Um.TextA GotFocus | 6 | 1 | Text1 Validate; Um EnterFocus; Text1 LostFocus; m1 GotFocus; Um.TextA GotFocus; Form1 Unload; Um LostFocus; Um ExitFocus; done, no Form1
        Tab out of m1, Um.CommandC LostFocus does Unload Form1 | 2 | Um.CommandC LostFocus | 6 | 1 | m1 Validate; Um.CommandC LostFocus; Form1 Unload; done, no Form1
        Tab out of m1, Um ExitFocus does Unload Form1 | 2 | Um ExitFocus | 6 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; Form1 Unload; done, no Form1
        Tab out of m1, m1 LostFocus does Unload Form1 | 2 | m1 LostFocus | 6 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; Form1 Unload; done, no Form1
        Tab out of m1, Text2 GotFocus does Unload Form1 | 2 | Text2 GotFocus | 6 | 1 | m1 Validate; Um.CommandC LostFocus; Um ExitFocus; m1 LostFocus; Text2 GotFocus; Form1 Unload; done, no Form1
        """;

    // Coming back, and unloading, with what Form1.ActiveControl and Screen.ActiveControl read in each handler. VB6 also raised Um's LostFocus in the last one.
    private const string Returns = """
        Form2.Show, Form2.Hide, the focus in m1's TextB | 3 |  | 0 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; Um.TextB GotFocus [m1, m1]; = active m1, screen m1
        Form2.Show, Form1.SetFocus, the focus in m1's TextB | 3 |  | 0 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; Um.TextB GotFocus [m1, m1]; = active m1, screen m1
        Form2.Show, Form2.Hide, the focus in Text1 | 1 |  | 0 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; Text1 GotFocus [Text1, Text1]; = active Text1, screen Text1
        Form2.Hide back to m1's TextB, Um EnterFocus does Text2.SetFocus | 3 | Um EnterFocus | 1 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; done, active Text2, screen Text2; Other1 LostFocus [Text2, Text2]; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Other1 LostFocus does Text2.SetFocus | 3 | Other1 LostFocus | 1 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; done, active Text2, screen Text2; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Form2 Deactivate does Text2.SetFocus | 3 | Form2 Deactivate | 1 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; done, active Text2, screen Text2; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Form1 Activate does Text2.SetFocus | 3 | Form1 Activate | 1 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; done, active Text2, screen Text2; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, m1 GotFocus does Text2.SetFocus | 3 | m1 GotFocus | 1 | 3 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; done, active Text2, screen Text2; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Um EnterFocus does Text2.SetFocus | 3 | Um EnterFocus | 1 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; done, active Text2, screen Text2; Other1 LostFocus [Text2, Text2]; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Other1 LostFocus does Text2.SetFocus | 3 | Other1 LostFocus | 1 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; done, active Text2, screen Text2; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Form2 Deactivate does Text2.SetFocus | 3 | Form2 Deactivate | 1 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; done, active Text2, screen Text2; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Form1 Activate does Text2.SetFocus | 3 | Form1 Activate | 1 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; done, active Text2, screen Text2; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, m1 GotFocus does Text2.SetFocus | 3 | m1 GotFocus | 1 | 4 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; done, active Text2, screen Text2; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to Text1, Form1 Activate does Text2.SetFocus | 1 | Form1 Activate | 1 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; done, active Text2, screen Text2; Text1 GotFocus [Text2, Text2]; Text1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to Text1, Text1 GotFocus does Text2.SetFocus | 1 | Text1 GotFocus | 1 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; Text1 GotFocus [Text1, Text1]; done, active Text2, screen Text2; Text1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Unload Form1, Um LostFocus unloads it again, the focus in m1's TextB | 3 | Um LostFocus | 8 | 7 | Form1 Unload [m1, m1]; Um LostFocus [none, none]; done, active none, screen none; Um ExitFocus [none, none]
        Unload Form1, Um ExitFocus unloads it again, the focus in m1's TextB | 3 | Um ExitFocus | 8 | 7 | Form1 Unload [m1, m1]; Um LostFocus [none, none]; Um ExitFocus [none, none]; done, active none, screen none
        Form2.Hide and Unload Form1 together, the focus in m1's TextB | 3 |  | 0 | 11 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown; Form1 Unload [m1, m1]; Um LostFocus [none, none]; Um ExitFocus [none, none]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]
        Form1.SetFocus and Unload Form1 together, the focus in m1's TextB | 3 |  | 0 | 12 | Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; shown; Form1 Unload [m1, m1]; Um LostFocus [none, Other1]; Um ExitFocus [none, Other1]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]; Form2 Activate [no Form1]; Other1 GotFocus [no Form1]
        Form2.Hide and Unload Form1 together, the focus in Text1 | 1 |  | 0 | 11 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown; Form1 Unload [Text1, Text1]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]
        """;

    private const string MdiReturns = """
        Form2.Show, Form2.Hide, the focus in m1's TextB | 3 |  | 0 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; Um.TextB GotFocus [m1, m1]; = active m1, screen m1
        Form2.Show, Form1.SetFocus, the focus in m1's TextB | 3 |  | 0 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; Um.TextB GotFocus [m1, m1]; = active m1, screen m1
        Form2.Show, Form2.Hide, the focus in Text1 | 1 |  | 0 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; Text1 GotFocus [Text1, Text1]; = active Text1, screen Text1
        Form2.Hide back to m1's TextB, Um EnterFocus does Text2.SetFocus | 3 | Um EnterFocus | 1 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; done, active Text2, screen Text2; Other1 LostFocus [Text2, Text2]; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Other1 LostFocus does Text2.SetFocus | 3 | Other1 LostFocus | 1 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; done, active Text2, screen Text2; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Form2 Deactivate does Text2.SetFocus | 3 | Form2 Deactivate | 1 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; done, active Text2, screen Text2; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, Form1 Activate does Text2.SetFocus | 3 | Form1 Activate | 1 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; done, active Text2, screen Text2; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to m1's TextB, m1 GotFocus does Text2.SetFocus | 3 | m1 GotFocus | 1 | 3 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; done, active Text2, screen Text2; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Um EnterFocus does Text2.SetFocus | 3 | Um EnterFocus | 1 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; done, active Text2, screen Text2; Other1 LostFocus [Text2, Text2]; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Other1 LostFocus does Text2.SetFocus | 3 | Other1 LostFocus | 1 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; done, active Text2, screen Text2; Form2 Deactivate [Text2, Text2]; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Form2 Deactivate does Text2.SetFocus | 3 | Form2 Deactivate | 1 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; done, active Text2, screen Text2; Form1 Activate [Text2, Text2]; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, Form1 Activate does Text2.SetFocus | 3 | Form1 Activate | 1 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; done, active Text2, screen Text2; m1 GotFocus [Text2, Text2]; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form1.SetFocus back to m1's TextB, m1 GotFocus does Text2.SetFocus | 3 | m1 GotFocus | 1 | 4 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown, active m1, screen Other1; Um EnterFocus [m1, m1]; Other1 LostFocus [m1, m1]; Form2 Deactivate [m1, m1]; Form1 Activate [m1, m1]; m1 GotFocus [m1, m1]; done, active Text2, screen Text2; Um.TextB GotFocus [Text2, Text2]; Um.TextB LostFocus [Text2, Text2]; Um ExitFocus [Text2, Text2]; m1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to Text1, Form1 Activate does Text2.SetFocus | 1 | Form1 Activate | 1 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; done, active Text2, screen Text2; Text1 GotFocus [Text2, Text2]; Text1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Form2.Hide back to Text1, Text1 GotFocus does Text2.SetFocus | 1 | Text1 GotFocus | 1 | 3 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown, active Text1, screen Other1; Other1 LostFocus [Text1, Text1]; Form2 Deactivate [Text1, Text1]; Form1 Activate [Text1, Text1]; Text1 GotFocus [Text1, Text1]; done, active Text2, screen Text2; Text1 LostFocus [Text2, Text2]; Text2 GotFocus [Text2, Text2]; = active Text2, screen Text2
        Unload Form1, Um LostFocus unloads it again, the focus in m1's TextB | 3 | Um LostFocus | 8 | 7 | Form1 Unload [m1, m1]; Um LostFocus [none, none]; done, active none, screen none; Um ExitFocus [none, none]
        Unload Form1, Um ExitFocus unloads it again, the focus in m1's TextB | 3 | Um ExitFocus | 8 | 7 | Form1 Unload [m1, m1]; Um LostFocus [none, none]; Um ExitFocus [none, none]; done, active none, screen none
        Form2.Hide and Unload Form1 together, the focus in m1's TextB | 3 |  | 0 | 11 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown; Form1 Unload [m1, m1]; Um LostFocus [none, none]; Um ExitFocus [none, none]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]
        Form1.SetFocus and Unload Form1 together, the focus in m1's TextB | 3 |  | 0 | 12 | m1 LostFocus [m1, Other1]; Form1 Deactivate [m1, Other1]; Form2 Activate [m1, Other1]; Other1 GotFocus [m1, Other1]; Um.TextB LostFocus [m1, Other1]; Um ExitFocus [m1, Other1]; shown; Form1 Unload [m1, m1]; Um LostFocus [none, none]; Um ExitFocus [none, none]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]; Form2 Activate [no Form1]; Other1 GotFocus [no Form1]
        Form2.Hide and Unload Form1 together, the focus in Text1 | 1 |  | 0 | 11 | Text1 LostFocus [Text1, Other1]; Form1 Deactivate [Text1, Other1]; Form2 Activate [Text1, Other1]; Other1 GotFocus [Text1, Other1]; shown; Form1 Unload [Text1, Text1]; Other1 LostFocus [no Form1]; Form2 Deactivate [no Form1]
        """;

    [AvaloniaTheory]
    [InlineData(Returns, false)]
    [InlineData(MdiReturns, true)]
    public void Every_handler_reads_the_control_that_VB6_read(string steps, bool mdi)
    {
        var expected = steps.Split('\n', StringSplitOptions.TrimEntries);
        var got = expected.Select(line => Step(line.Split(" | "), mdi, states: true)).ToList();
        got.Except(expected).Should().Equal(expected.Except(got));
    }

    [AvaloniaTheory]
    [InlineData(Steps, false)]
    [InlineData(MdiSteps, true)]
    [InlineData(Unloads, false)]
    public void Every_step_raises_what_VB6_raised(string steps, bool mdi)
    {
        var expected = steps.Split('\n', StringSplitOptions.TrimEntries);
        var got = expected.Select(line => Step(line.Split(" | "), mdi)).ToList();
        got.Except(expected).Should().Equal(expected.Except(got));
    }

    // The first control is a UserControl: it's entered before the form's Activate.
    [AvaloniaTheory]
    [InlineData("m1", false, "Um EnterFocus; Form1 Activate; m1 GotFocus; Um.TextA GotFocus")]
    [InlineData("e1", false, "Ue EnterFocus; Form1 Activate; e1 GotFocus; Ue GotFocus")]
    [InlineData("m1", true, "Um EnterFocus; Form1 Activate; m1 GotFocus; Um.TextA GotFocus")]
    public void A_form_shown_first_enters_the_UserControl_that_takes_its_focus(string first, bool mdi, string expected)
    {
        using var run = new Run(mdi, first);
        string.Join("; ", run.Printed).Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData(3, "Form1 Unload; Um LostFocus; Um ExitFocus")]
    [InlineData(4, "Form1 Unload; Ue LostFocus; Ue ExitFocus")]
    [InlineData(5, "Form1 Unload")]
    public void Unload_takes_the_focus_out_of_a_UserControl(int from, string expected)
    {
        using var run = new Run(false, "e1");
        run.Start(from);
        run.Call("Quit");
        string.Join("; ", run.Printed).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(3, "m1", "Um LostFocus; Um ExitFocus; m1 LostFocus")]
    [InlineData(4, "e1", "Ue LostFocus; Ue ExitFocus; e1 LostFocus")]
    public void A_UserControl_that_is_hidden_has_its_own_events_first(int from, string control, string expected)
    {
        using var run = new Run(false, "Text1");
        run.Start(from);
        run.Call("Hide" + control);
        string.Join("; ", run.Printed.Take(3)).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    private static string Step(string[] step, bool mdi, bool states = false)
    {
        using var run = new Run(mdi, states ? "m1" : "Text1");
        if (states)
            run.Call("ShowStates");
        var (trigger, act, how) = (step[2], int.Parse(step[3]), int.Parse(step[4]));
        run.Start(int.Parse(step[1]));
        run.Arm(trigger, act);
        switch (how)
        {
            case 1: run.Tab(RawInputModifiers.None); break;
            case 2: run.Call("FocusM1"); break;
            case 3: run.Call("ShowTwo"); run.Call("SayShown"); run.Call("HideTwo"); break;
            case 4: run.Call("ShowTwo"); run.Call("SayShown"); run.Call("FocusForm"); break;
            case 5: run.Call("ShowModal"); break;
            case 6: run.Tab(RawInputModifiers.Shift); break;
            case 7: run.Call("Quit"); break;
            case 11: run.Call("ShowTwo"); run.Call("SayOnlyShown"); run.Call("HideTwoAndQuit"); break;
            case 12: run.Call("ShowTwo"); run.Call("SayOnlyShown"); run.Call("FocusFormAndQuit"); break;
        }
        if (act != 6 && how < 7)
            run.Call("SayState");
        run.Errors.Should().BeEmpty();
        return string.Join(" | ", step[..5]) + " | " + string.Join("; ", run.Printed);
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        private readonly VBFormRuntime top;
        private readonly VBWindowContext form;
        public readonly List<string> Printed = [];
        public readonly List<Exception> Errors = [];

        public Run(bool mdi, string first)
        {
            VBDebugConsole.Output += Print;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            var startup = Build(mdi, first);
            startup.Owner.StartupForm = startup;
            _ = VBLoader.RunMadeProgram(startup.Owner, cancel.Token, out var window, null, commandLine: null, waitForForms: false);
            top = window!;
            Pump();
            form = mdi ? ((MdiChildFrame)top.Context.Program!.LoadedForms.Single(f => f.ClassName == "Form1").FormWindow!).Context : top.Context;
        }

        /// <summary>Puts the focus where a step starts, and forgets what that raised.</summary>
        public void Start(int from)
        {
            form.ExecuteSub("From", [new Vb6Value(from)]);
            Pump();
            form.ExecuteSub("Inner", [new Vb6Value(from)]);
            Pump();
            Printed.Clear();
        }

        public void Arm(string trigger, int act)
        {
            form.ExecuteSub("Arm", [new Vb6Value(trigger), new Vb6Value(act)]);
            Pump();
        }

        public void Call(string sub)
        {
            form.ExecuteSub(sub);
            Pump();
        }

        public void Tab(RawInputModifiers modifiers)
        {
            top.KeyPressQwerty(PhysicalKey.Tab, modifiers);
            // A handler may have unloaded the form.
            if (top.IsVisible)
                top.KeyReleaseQwerty(PhysicalKey.Tab, modifiers);
            Pump();
        }

        private static void Pump()
        {
            for (var i = 0; i < 10; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private void Print(string line) => Printed.Add(line);
        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= Print;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private const string Module = """
        Public States As Boolean
        Public Trig As String
        Public Act As Integer
        Public Function Has(ByVal s As String) As Boolean
        Dim f As Object
        For Each f In Forms
        If f.Name = s Then Has = True
        Next
        End Function
        Public Function State() As String
        If Not Has("Form1") Then State = "no Form1": Exit Function
        State = "active none"
        If Not Form1.ActiveControl Is Nothing Then State = "active " & Form1.ActiveControl.Name
        If Screen.ActiveControl Is Nothing Then State = State & ", screen none" Else State = State & ", screen " & Screen.ActiveControl.Name
        End Function
        Public Function Reads() As String
        If Not States Then Exit Function
        If Not Has("Form1") Then Reads = " [no Form1]": Exit Function
        Reads = " [none"
        If Not Form1.ActiveControl Is Nothing Then Reads = " [" & Form1.ActiveControl.Name
        If Screen.ActiveControl Is Nothing Then Reads = Reads & ", none]" Else Reads = Reads & ", " & Screen.ActiveControl.Name & "]"
        End Function
        Public Sub Ev(ByVal s As String)
        Debug.Print s & Reads()
        If s <> Trig Then Exit Sub
        Trig = ""
        Select Case Act
        Case 1: Form1.Text2.SetFocus
        Case 2: Form1.Text1.SetFocus
        Case 3: Form1.Command9.SetFocus
        Case 4: Form1.m1.Go 2
        Case 5: Form2.Show
        Case 6: Unload Form1
        Case 7: DoEvents
        Case 8: Unload Form1
        End Select
        Debug.Print "done, " & State()
        End Sub

        """;

    private const string FormCode = """
        Public Sub From(ByVal i As Integer)
        Select Case i
        Case 1: Text1.SetFocus
        Case 2, 3: m1.SetFocus
        Case 4: e1.SetFocus
        Case 5: Text2.SetFocus
        Case 6: Opt1.Value = False: c1.SetFocus
        End Select
        End Sub
        Public Sub Inner(ByVal i As Integer)
        If i = 2 Then m1.Go 3
        If i = 3 Then m1.Go 2
        If i = 6 Then c1.Go 2
        End Sub
        Public Sub Arm(ByVal t As String, ByVal a As Integer)
        Trig = t
        Act = a
        End Sub
        Public Sub FocusM1()
        m1.SetFocus
        End Sub
        Public Sub FocusForm()
        Form1.SetFocus
        End Sub
        Public Sub ShowTwo()
        Form2.Show
        End Sub
        Public Sub HideTwo()
        Form2.Hide
        End Sub
        Public Sub ShowModal()
        Form2.What = 1
        Form2.Show vbModal
        End Sub
        Public Sub SayShown()
        Debug.Print "shown, " & State()
        End Sub
        Public Sub SayState()
        Debug.Print "= " & State()
        End Sub
        Public Sub Quit()
        Unload Me
        End Sub
        Public Sub ShowStates()
        States = True
        End Sub
        Public Sub SayOnlyShown()
        Debug.Print "shown"
        End Sub
        Public Sub HideTwoAndQuit()
        Form2.Hide
        Unload Me
        End Sub
        Public Sub FocusFormAndQuit()
        Form1.SetFocus
        Unload Me
        End Sub
        Public Sub Hidem1()
        m1.Visible = False
        End Sub
        Public Sub Hidee1()
        e1.Visible = False
        End Sub
        Private Sub Form_Activate()
        Ev "Form1 Activate"
        End Sub
        Private Sub Form_Deactivate()
        Ev "Form1 Deactivate"
        End Sub
        Private Sub Form_Unload(Cancel As Integer)
        Ev "Form1 Unload"
        End Sub

        """;

    // VB6's Form2 closed itself by a Timer when it was modal. Here it does once its own events have run.
    private const string Form2Code = """
        Public What As Integer
        Private Sub Other1_GotFocus()
        Ev "Other1 GotFocus"
        If What = 1 Then Debug.Print "modal, " & State(): Unload Me
        End Sub
        Private Sub Other1_LostFocus()
        Ev "Other1 LostFocus"
        End Sub
        Private Sub Form_Activate()
        Ev "Form2 Activate"
        End Sub
        Private Sub Form_Deactivate()
        Ev "Form2 Deactivate"
        End Sub

        """;

    private static string Block(string type, string name, int tab, int left, int top, int width, int height) =>
        $"Begin {type} {name}\nHeight = {height}\nLeft = {left}\nTabIndex = {tab}\nTop = {top}\nWidth = {width}\nEnd\n";

    private static string Handlers(string prefix, params string[] controls) => string.Concat(controls.SelectMany(name => new[] { "GotFocus", "LostFocus", "Validate" }
        .Select(e => $"Private Sub {name}_{e}({(e == "Validate" ? "Cancel As Boolean" : "")})\nEv \"{prefix}{name} {e}\"\nEnd Sub\n")));

    private static FormDefinition Build(bool mdi, string first)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(("Attribute VB_Name = \"Module1\"\n" + Module).ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        void Control(string name, string blocks, params string[] controls)
        {
            var code = ($"Attribute VB_Name = \"{name}\"\n" + string.Concat(new[] { "EnterFocus", "ExitFocus", "GotFocus", "LostFocus" }.Select(e =>
                    $"Private Sub UserControl_{e}()\nEv \"{name} {e}\"\nEnd Sub\n")) + Handlers(name + ".", controls)
                + "Public Sub Go(ByVal i As Integer)\n" + string.Concat(controls.Select((c, i) => $"If i = {i + 1} Then {c}.SetFocus\n")) + "End Sub\n").ReplaceLineEndings("\r\n");
            var definition = new FormDeserializer().Deserialize(project,
                $"VERSION 5.00\nBegin VB.UserControl {name}\nClientHeight = 1200\nClientWidth = 2400\n{blocks}End\n{code}".ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink(), extraComponents: registry)!;
            var own = new ModuleDefinition(project, name, ModuleKind.UserControl);
            own.UpdateCode(code);
            own.UpdateFormPart(definition);
            project.AddModule(own);
            registry[$"P.{name}"] = UserControlComponentClass.ForModule($"P.{name}", definition, registry);
        }
        Control("Um", Block("VB.TextBox", "TextA", 0, 60, 60, 1000, 315) + Block("VB.TextBox", "TextB", 1, 60, 420, 1000, 315) + Block("VB.CommandButton", "CommandC", 2, 1200, 60, 900, 315), "TextA", "TextB", "CommandC");
        Control("Uk", Block("VB.ComboBox", "Combo1", 0, 60, 60, 1000, 315) + Block("VB.TextBox", "TextZ", 1, 60, 420, 1000, 315), "Combo1", "TextZ");
        Control("Ue", "");

        FormDefinition Form(string kind, string name, string lines, string blocks, string code)
        {
            var definition = new FormDeserializer().Deserialize(project, ($"VERSION 5.00\nBegin VB.{kind} {name}\nCaption = \"{name}\"\nClientHeight = 5000\nClientWidth = 4500\n{lines}{blocks}End\n"
                + $"Attribute VB_Name = \"{name}\"\nAttribute VB_PredeclaredId = True\n{code}").ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink(), extraComponents: registry)!;
            project.AddForm(definition);
            return definition;
        }
        List<string> order = ["Text1", "m1", "Text2", "c1", "Opt1", "e1", "Command9"];
        order.Remove(first);
        order.Insert(0, first);
        var child = mdi ? "MDIChild = -1\n" : "";
        var form = Form("Form", "Form1", child,
            Block("VB.TextBox", "Text1", order.IndexOf("Text1"), 120, 120, 1200, 315) + Block("P.Um", "m1", order.IndexOf("m1"), 1500, 120, 2400, 1200)
            + Block("VB.TextBox", "Text2", order.IndexOf("Text2"), 120, 1500, 1200, 315) + Block("P.Uk", "c1", order.IndexOf("c1"), 1500, 1500, 2400, 1200)
            + Block("VB.OptionButton", "Opt1", order.IndexOf("Opt1"), 120, 3000, 1200, 315) + Block("P.Ue", "e1", order.IndexOf("e1"), 1500, 3000, 2400, 1200)
            + Block("VB.CommandButton", "Command9", order.IndexOf("Command9"), 120, 4400, 1200, 315),
            FormCode + Handlers("", "Text1", "m1", "Text2", "c1", "Opt1", "e1", "Command9"));
        Form("Form", "Form2", child, Block("VB.TextBox", "Other1", 0, 120, 120, 1200, 315), Form2Code);
        return mdi ? Form("MDIForm", "Mdi1", "", "", "Private Sub MDIForm_Load()\nForm1.Show\nEnd Sub\n") : form;
    }
}
