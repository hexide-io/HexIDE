using System.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A Shape takes no mouse events: what's under it does (#7979). Every expected value is what VB6 SP6 logged for the same input on 2026-12-23, native and
/// p-code alike, but for the focus events: docs/vb6-fidelity-oracle/a-click-on-a-shape-or-a-line.md.
/// </summary>
public class ShapeMouseTests
{
    public static TheoryData<string, string> Rows => new()
    {
        // A filled Shape, move.
        { "move 420,420", "form MouseMove 0 420,420" },
        // A filled Shape, left click.
        { "click 420,420 Left 1", "form MouseDown 1 420,420; form MouseUp 1 420,420; form Click; form MouseMove 0 420,420" },
        // A filled Shape, double click.
        { "click 420,420 Left 2", "form MouseDown 1 420,420; form MouseUp 1 420,420; form Click; form MouseMove 0 420,420; form DblClick; form MouseUp 1 420,420" },
        // A filled Shape, press on the form and release here.
        { "drag 8400,4900 420,420", "form MouseDown 1 8400,4905; form MouseMove 1 420,420; form MouseUp 1 420,420; form Click; form MouseMove 0 420,420" },
        // A filled Shape, press here and release on the form.
        { "drag 420,420 8400,4900", "form MouseDown 1 420,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A hollow Shape's middle, move.
        { "move 1260,420", "form MouseMove 0 1260,420" },
        // A hollow Shape's middle, left click.
        { "click 1260,420 Left 1", "form MouseDown 1 1260,420; form MouseUp 1 1260,420; form Click; form MouseMove 0 1260,420" },
        // A hollow Shape's middle, double click.
        { "click 1260,420 Left 2", "form MouseDown 1 1260,420; form MouseUp 1 1260,420; form Click; form MouseMove 0 1260,420; form DblClick; form MouseUp 1 1260,420" },
        // A hollow Shape's middle, press on the form and release here.
        { "drag 8400,4900 1260,420", "form MouseDown 1 8400,4905; form MouseMove 1 1260,420; form MouseUp 1 1260,420; form Click; form MouseMove 0 1260,420" },
        // A hollow Shape's middle, press here and release on the form.
        { "drag 1260,420 8400,4900", "form MouseDown 1 1260,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A hollow Shape's border, move.
        { "move 960,420", "form MouseMove 0 960,420" },
        // A hollow Shape's border, left click.
        { "click 960,420 Left 1", "form MouseDown 1 960,420; form MouseUp 1 960,420; form Click; form MouseMove 0 960,420" },
        // A hollow Shape's border, double click.
        { "click 960,420 Left 2", "form MouseDown 1 960,420; form MouseUp 1 960,420; form Click; form MouseMove 0 960,420; form DblClick; form MouseUp 1 960,420" },
        // A hollow Shape's border, press on the form and release here.
        { "drag 8400,4900 960,420", "form MouseDown 1 8400,4905; form MouseMove 1 960,420; form MouseUp 1 960,420; form Click; form MouseMove 0 960,420" },
        // A hollow Shape's border, press here and release on the form.
        { "drag 960,420 8400,4900", "form MouseDown 1 960,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A Shape with BackStyle 1, move.
        { "move 2100,420", "form MouseMove 0 2100,420" },
        // A Shape with BackStyle 1, left click.
        { "click 2100,420 Left 1", "form MouseDown 1 2100,420; form MouseUp 1 2100,420; form Click; form MouseMove 0 2100,420" },
        // A Shape with BackStyle 1, double click.
        { "click 2100,420 Left 2", "form MouseDown 1 2100,420; form MouseUp 1 2100,420; form Click; form MouseMove 0 2100,420; form DblClick; form MouseUp 1 2100,420" },
        // A Shape with BackStyle 1, press on the form and release here.
        { "drag 8400,4900 2100,420", "form MouseDown 1 8400,4905; form MouseMove 1 2100,420; form MouseUp 1 2100,420; form Click; form MouseMove 0 2100,420" },
        // A Shape with BackStyle 1, press here and release on the form.
        { "drag 2100,420 8400,4900", "form MouseDown 1 2100,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A filled circle, move.
        { "move 2940,420", "form MouseMove 0 2940,420" },
        // A filled circle, left click.
        { "click 2940,420 Left 1", "form MouseDown 1 2940,420; form MouseUp 1 2940,420; form Click; form MouseMove 0 2940,420" },
        // A filled circle, double click.
        { "click 2940,420 Left 2", "form MouseDown 1 2940,420; form MouseUp 1 2940,420; form Click; form MouseMove 0 2940,420; form DblClick; form MouseUp 1 2940,420" },
        // A filled circle, press on the form and release here.
        { "drag 8400,4900 2940,420", "form MouseDown 1 8400,4905; form MouseMove 1 2940,420; form MouseUp 1 2940,420; form Click; form MouseMove 0 2940,420" },
        // A filled circle, press here and release on the form.
        { "drag 2940,420 8400,4900", "form MouseDown 1 2940,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A filled circle's corner, move.
        { "move 2655,135", "form MouseMove 0 2655,135" },
        // A filled circle's corner, left click.
        { "click 2655,135 Left 1", "form MouseDown 1 2655,135; form MouseUp 1 2655,135; form Click; form MouseMove 0 2655,135" },
        // A filled circle's corner, double click.
        { "click 2655,135 Left 2", "form MouseDown 1 2655,135; form MouseUp 1 2655,135; form Click; form MouseMove 0 2655,135; form DblClick; form MouseUp 1 2655,135" },
        // A filled circle's corner, press on the form and release here.
        { "drag 8400,4900 2655,135", "form MouseDown 1 8400,4905; form MouseMove 1 2655,135; form MouseUp 1 2655,135; form Click; form MouseMove 0 2655,135" },
        // A filled circle's corner, press here and release on the form.
        { "drag 2655,135 8400,4900", "form MouseDown 1 2655,135; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // Shape5 and Label1, the Shape first in the file, move.
        { "move 3780,420", "Label1 MouseMove 0 300,300" },
        // Shape5 and Label1, the Shape first in the file, left click.
        { "click 3780,420 Left 1", "Label1 MouseDown 1 300,300; Label1 MouseUp 1 300,300; Label1 Click; Label1 MouseMove 0 300,300" },
        // Shape5 and Label1, the Shape first in the file, double click.
        { "click 3780,420 Left 2", "Label1 MouseDown 1 300,300; Label1 MouseUp 1 300,300; Label1 Click; Label1 MouseMove 0 300,300; Label1 DblClick; Label1 MouseUp 1 300,300" },
        // Shape5 and Label1, the Shape first in the file, press on the form and release here.
        { "drag 8400,4900 3780,420", "form MouseDown 1 8400,4905; form MouseMove 1 3780,420; form MouseUp 1 3780,420; Label1 MouseMove 0 300,300" },
        // Shape5 and Label1, the Shape first in the file, press here and release on the form.
        { "drag 3780,420 8400,4900", "Label1 MouseDown 1 300,300; Label1 MouseMove 1 4920,4785; Label1 MouseUp 1 4920,4785; form MouseMove 0 8400,4905" },
        // Label2 and Shape6, the Label first in the file, move.
        { "move 4620,420", "Label2 MouseMove 0 300,300" },
        // Label2 and Shape6, the Label first in the file, left click.
        { "click 4620,420 Left 1", "Label2 MouseDown 1 300,300; Label2 MouseUp 1 300,300; Label2 Click; Label2 MouseMove 0 300,300" },
        // Label2 and Shape6, the Label first in the file, double click.
        { "click 4620,420 Left 2", "Label2 MouseDown 1 300,300; Label2 MouseUp 1 300,300; Label2 Click; Label2 MouseMove 0 300,300; Label2 DblClick; Label2 MouseUp 1 300,300" },
        // Label2 and Shape6, the Label first in the file, press on the form and release here.
        { "drag 8400,4900 4620,420", "form MouseDown 1 8400,4905; form MouseMove 1 4620,420; form MouseUp 1 4620,420; Label2 MouseMove 0 300,300" },
        // Label2 and Shape6, the Label first in the file, press here and release on the form.
        { "drag 4620,420 8400,4900", "Label2 MouseDown 1 300,300; Label2 MouseMove 1 4080,4785; Label2 MouseUp 1 4080,4785; form MouseMove 0 8400,4905" },
        // A disabled Label, move.
        { "move 5460,420", "form MouseMove 0 5460,420" },
        // A disabled Label, left click.
        { "click 5460,420 Left 1", "form MouseDown 1 5460,420; form MouseUp 1 5460,420; form Click; form MouseMove 0 5460,420" },
        // A disabled Label, double click.
        { "click 5460,420 Left 2", "form MouseDown 1 5460,420; form MouseUp 1 5460,420; form Click; form MouseMove 0 5460,420; form DblClick; form MouseUp 1 5460,420" },
        // A disabled Label, press on the form and release here.
        { "drag 8400,4900 5460,420", "form MouseDown 1 8400,4905; form MouseMove 1 5460,420; form MouseUp 1 5460,420; form Click; form MouseMove 0 5460,420" },
        // A disabled Label, press here and release on the form.
        { "drag 5460,420 8400,4900", "form MouseDown 1 5460,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A Line, move.
        { "move 6300,420", "form MouseMove 0 6300,420" },
        // A Line, left click.
        { "click 6300,420 Left 1", "form MouseDown 1 6300,420; form MouseUp 1 6300,420; form Click; form MouseMove 0 6300,420" },
        // A Line, double click.
        { "click 6300,420 Left 2", "form MouseDown 1 6300,420; form MouseUp 1 6300,420; form Click; form MouseMove 0 6300,420; form DblClick; form MouseUp 1 6300,420" },
        // A Line, press on the form and release here.
        { "drag 8400,4900 6300,420", "form MouseDown 1 8400,4905; form MouseMove 1 6300,420; form MouseUp 1 6300,420; form Click; form MouseMove 0 6300,420" },
        // A Line, press here and release on the form.
        { "drag 6300,420 8400,4900", "form MouseDown 1 6300,420; form MouseMove 1 8400,4905; form MouseUp 1 8400,4905; form Click; form MouseMove 0 8400,4905" },
        // A filled Shape in a PictureBox, move.
        { "move 540,1620", "Picture1 MouseMove 0 390,390" },
        // A filled Shape in a PictureBox, left click.
        { "click 540,1620 Left 1", "Picture1 MouseDown 1 390,390; Picture1 MouseUp 1 390,390; Picture1 Click; Picture1 MouseMove 0 390,390" },
        // A filled Shape in a PictureBox, double click.
        { "click 540,1620 Left 2", "Picture1 MouseDown 1 390,390; Picture1 MouseUp 1 390,390; Picture1 Click; Picture1 MouseMove 0 390,390; Picture1 DblClick; Picture1 MouseUp 1 390,390" },
        // A filled Shape in a PictureBox, press on the form and release here.
        { "drag 8400,4900 540,1620", "form MouseDown 1 8400,4905; form MouseMove 1 540,1620; form MouseUp 1 540,1620; Picture1 MouseMove 0 390,390" },
        // A filled Shape in a PictureBox, press here and release on the form.
        { "drag 540,1620 8400,4900", "Picture1 MouseDown 1 390,390; Picture1 MouseMove 1 8250,3675; Picture1 MouseUp 1 8250,3675; form MouseMove 0 8400,4905" },
        // A filled Shape in a Frame, move.
        { "move 2820,1800", "Frame1 MouseMove 0 420,600" },
        // A filled Shape in a Frame, left click.
        { "click 2820,1800 Left 1", "Frame1 MouseDown 1 420,600; Frame1 MouseUp 1 420,600; Frame1 Click; Frame1 MouseMove 0 420,600" },
        // A filled Shape in a Frame, double click.
        { "click 2820,1800 Left 2", "Frame1 MouseDown 1 420,600; Frame1 MouseUp 1 420,600; Frame1 Click; Frame1 MouseMove 0 420,600; Frame1 DblClick; Frame1 MouseUp 1 420,600" },
        // A filled Shape in a Frame, press on the form and release here.
        { "drag 8400,4900 2820,1800", "form MouseDown 1 8400,4905; form MouseMove 1 2820,1800; form MouseUp 1 2820,1800; Frame1 MouseMove 0 420,600" },
        // A filled Shape in a Frame, press here and release on the form.
        { "drag 2820,1800 8400,4900", "Frame1 MouseDown 1 420,600; Frame1 MouseMove 1 6000,3705; Frame1 MouseUp 1 6000,3705; form MouseMove 0 8400,4905" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Rows))]
    public void What_is_under_a_Shape_has_its_mouse_events(string input, string expected)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var filled = "FillColor = &H000000FF&\nFillStyle = 0\n";
        string Block(string type, string name, int left, string more = "", int top = 120, int width = 600, int height = 600) =>
            $"Begin VB.{type} {name}\nHeight = {height}\nLeft = {left}\nTop = {top}\nWidth = {width}\n{more}End\n";
        var form = new FormDeserializer().Deserialize(project, "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 9000\nClientHeight = 6000\n"
            + Block("TextBox", "Text2", 5400, top: 4800, width: 900, height: 300) + Block("Shape", "Shape1", 120, filled) + Block("Shape", "Shape2", 960)
            + Block("Shape", "Shape3", 1800, "BackColor = &H0000FF00&\nBackStyle = 1\n") + Block("Shape", "Shape4", 2640, "Shape = 3\n" + filled)
            + Block("Shape", "Shape5", 3480, filled) + Block("Label", "Label1", 3480, "Caption = \"under\"\n")
            + Block("Label", "Label2", 4320, "Caption = \"over\"\n") + Block("Shape", "Shape6", 4320, filled)
            + Block("Label", "Label3", 5160, "Caption = \"off\"\nEnabled = 0\n") + "Begin VB.Line Line1\nBorderWidth = 20\nX1 = 6000\nX2 = 6600\nY1 = 420\nY2 = 420\nEnd\n"
            + Block("PictureBox", "Picture1", 120, Block("Shape", "Shape7", 120, filled), 1200, 1800, 1200)
            + Block("Frame", "Frame1", 2400, "Caption = \"f\"\n" + Block("Shape", "Shape8", 120, filled, top: 300), 1200, 1800, 1200)
            + "End\nAttribute VB_Name = \"Form1\"\n" + UserControlMouseTests.Mouse("Form", "form")
            + string.Concat(new[] { "Label1", "Label2", "Label3", "Picture1", "Frame1" }.Select(name => UserControlMouseTests.Mouse(name, name))),
            new UserControlKeyTests.Sink())!;
        project.AddForm(form);
        using var run = new UserControlKeyTests.Run(form, activate: true);
        run.Window.Width = 600;
        run.Window.Height = 400;
        Dispatcher.UIThread.RunJobs();

        UserControlMouseTests.Drive(run, input);

        string.Join("; ", run.Lib.Printed.Select(v => v.Value)).Should().Be(expected);
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
    }
}
