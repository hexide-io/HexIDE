using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Runtime.Interpreter;
using NSubstitute;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// An event with an argument that comes back, such as the Cancel of a MonthView's SelChange or the CancelDisplay of a Winsock's Error, gives
/// what the handler wrote wherever the control is: in a UserControl, or on a form in another window's client area (#6394).
/// </summary>
public class ByRefEventRootTests
{
    private const string Handler = "Private Sub Cal_SelChange(First As Long, Last As Long, Cancel As Boolean)\nCancel = False\nEnd Sub\n";

    [AvaloniaFact]
    public void In_a_UserControl()
    {
        using var run = new UserControlKeyTests.Run("", controlCode: Handler);
        CameBack((IModuleExecutionRoot)run.Named("uc1")).Should().Be(false);
        run.Faults.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void On_a_hosted_form()
    {
        var host = Substitute.For<IHostedForm>();
        host.Window.Returns(new ContentControl());
        var root = new HostedFormRoot(host, Substitute.For<IBasicStandardLibrary>());
        root.Context.SetCode(Handler);
        CameBack(root).Should().Be(false);
    }

    private static object? CameBack(IModuleExecutionRoot root)
    {
        object? came = null;
        List<Vb6Value> given = [new(1L), new(2L), new(true)];
        root.ExecuteEventByRef("Cal_SelChange", given, 2, value => came = value.Value);
        return came;
    }
}
