using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class FormPositionTests
{
    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "File"
           End
        """;

    // VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md.
    [AvaloniaTheory]
    [InlineData(60, 345, 4044, 4050, "")]
    [InlineData(48, 276, 4056, 4065, "")]
    [InlineData(64, 352, 3007, 3015, "")]
    [InlineData(68, 353, 3008, 3000, "")]
    [InlineData(60, 345, 4000, 4005, "")]
    [InlineData(60, 345, 2000, 1995, "")]
    [InlineData(64, 352, 3007, 3015, "   StartUpPosition = 0")]
    [InlineData(68, 353, 3008, 3000, "   StartUpPosition = 0")]
    [InlineData(64, 352, 3007, 3015, "   StartUpPosition = 2")]
    [InlineData(68, 353, 3008, 3000, "   StartUpPosition = 2")]
    [InlineData(64, 352, 3007, 3015, "   StartUpPosition = 3")]
    [InlineData(68, 353, 3008, 3000, "   StartUpPosition = 3")]
    [InlineData(64, 352, 3007, 3015, "   BorderStyle = 1")]
    [InlineData(68, 353, 3008, 3000, "   BorderStyle = 3")]
    [InlineData(64, 352, 3007, 3015, "   BorderStyle = 0")]
    [InlineData(68, 353, 3008, 3000, "   BorderStyle = 0")]
    [InlineData(64, 352, 3007, 3015, Menu)]
    [InlineData(68, 353, 3008, 3000, Menu)]
    [InlineData(null, null, 4056, 4050, "")]
    [InlineData(null, null, 3008, 3015, "")]
    [InlineData(48, 276, 4056, 271, "   ScaleMode = 3")]
    public void Saved_client_edges_give_the_scale_size_on_Load_and_after_Show(int? left, int? top, int extent,
        int scaleSize, string extra)
    {
        var sizes = ReadOnLoadAndAfterShow(left, top, extent, extra, "Me.ScaleWidth", "Me.ScaleHeight");
        sizes.Should().Equal($"{scaleSize} {scaleSize}", $"{scaleSize} {scaleSize}");
    }

    // Rows e and f on the same oracle page, with the default frame.
    [AvaloniaTheory]
    [InlineData(64, 352, 3007, -60, -120)]
    [InlineData(68, 353, 3008, -45, -105)]
    public void Manual_position_uses_the_saved_client_corner_rounded_to_pixels(int left, int top, int extent,
        int outerLeft, int outerTop)
    {
        var positions = ReadOnLoadAndAfterShow(left, top, extent, "   StartUpPosition = 0", "Me.Left", "Me.Top");
        positions.Should().Equal($"{outerLeft} {outerTop}", $"{outerLeft} {outerTop}");
    }

    [AvaloniaFact]
    public void A_saved_client_size_keeps_its_whole_layout_pixels_when_shown_at_150_percent()
    {
        var sizes = ReadOnLoadAndAfterShow(48, 276, 4056, "", "Me.ScaleWidth", "Me.ScaleHeight", scaling: 1.5);
        sizes.Should().Equal("4065 4065", "4065 4065");
    }

    [AvaloniaFact]
    public async Task The_engine_requests_the_rectangle_of_the_rounded_client_edges()
    {
        // Case b, docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md.
        var project = SavedFormProject(48, 276, 4056, "");
        var hosted = Substitute.For<IHostedForm>();
        hosted.Window.Returns(new ContentControl());
        var closed = new TaskCompletionSource();
        hosted.Show(true).Returns(closed.Task);
        hosted.When(h => h.Close()).Do(_ => closed.TrySetResult());
        var host = Substitute.For<IProgramHost>();
        host.CreateForm(Arg.Any<HostedFormRequest>()).Returns(hosted);
        var services = new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(),
            rdcoreWin64OnlySetOnWindows: () => false, singleView: () => true);
        using var engine = new InterpreterRunEngine(services);
        var icon = VBLoader.DefaultFormIcon;
        try
        {
            var start = engine.Prepare(project);
            start.Failure.Should().BeNull();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.Received(1).CreateForm(new HostedFormRequest("Saved client rectangle", 271, 271, 3, 18));
            }
            finally
            {
                start.Run!.End();
                Dispatcher.UIThread.RunJobs();
                (await start.Run.RunToEndAsync().WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken))
                    .Should().BeNull();
            }
        }
        finally { VBLoader.DefaultFormIcon = icon; }
    }

    private static ProjectDefinition SavedFormProject(int? left, int? top, int extent, string extra, string code = "")
    {
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Saved client rectangle"
               ClientWidth = {extent}
               ClientHeight = {extent}
            {(left is { } x ? $"   ClientLeft = {x}" : "")}
            {(top is { } y ? $"   ClientTop = {y}" : "")}
            {extra}
            End
            Attribute VB_Name = "Form1"
            {code}
            """;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        project.AddForm(form);
        return project;
    }

    private static List<string> ReadOnLoadAndAfterShow(int? left, int? top, int extent, string extra,
        string across, string down, double scaling = 1)
    {
        var project = SavedFormProject(left, top, extent, extra, $"""
            Private Sub Form_Load()
                Probe
            End Sub
            Public Sub Probe()
                Debug.Print CStr({across}) & " " & CStr({down})
            End Sub
            """);
        using var setScaling = Window.TitleProperty.Changed.AddClassHandler<VBFormRuntime>((window, _) =>
        {
            if (window.Title == "Saved client rectangle")
                window.SetRenderScaling(scaling);
        });
        var systemMenu = FormNativeMenu.UseSystemMenuBar;
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        FormNativeMenu.UseSystemMenuBar = false;
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, TestContext.Current.CancellationToken, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.IsVisible.Should().BeTrue();
                window.RenderScaling.Should().Be(scaling);
                if (extra == Menu)
                    window.Height.Should().Be(window.Width + VBLoader.MenuBarHeight);
                window.ExecuteSub("Probe");
                Dispatcher.UIThread.RunJobs();
                return printed;
            }
            finally { window.Close(); }
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = systemMenu;
            VBDebugConsole.Output -= printed.Add;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Manual_position_is_the_outer_origin_before_and_after_Show(bool pixels)
    {
        var instance = new ComponentInstance(FormComponentClass.Instance, "Form1");
        instance.SetProperty(VBProperties.LeftProperty, 133d);
        instance.SetProperty(VBProperties.TopProperty, 100d);
        var form = FormComponentClass.Instance.InstantiateWindow(instance);
        try
        {
            if (pixels) VBProps.SetScaleMode(form, Runtime.BuiltinTypes.VBScaleMode.Pixel);
            Read(form, VBProperties.LeftProperty).Should().Be(1875f);
            Read(form, VBProperties.TopProperty).Should().Be(1035f);
            form.ShowForm();
            Read(form, VBProperties.LeftProperty).Should().Be(1875f);
            Read(form, VBProperties.TopProperty).Should().Be(1035f);
        }
        finally { form.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1200, 900)]
    [InlineData(1207, 900)]
    [InlineData(600, 900)]
    [InlineData(300, 450)]
    [InlineData(-3000, 900)]
    public void Assigned_twips_move_the_window_and_read_back_exactly(int left, int top)
    {
        var form = new VBFormRuntime();
        try
        {
            VBProps.SetScaleMode(form, Runtime.BuiltinTypes.VBScaleMode.Pixel);
            AvaloniaInteroperability.TrySet(form, VBProperties.LeftProperty, new Runtime.Interpreter.Vb6Value(left)).Should().BeTrue();
            AvaloniaInteroperability.TrySet(form, VBProperties.TopProperty, new Runtime.Interpreter.Vb6Value(top)).Should().BeTrue();
            form.Position.Should().Be(new PixelPoint((int)System.Math.Round(left / 15d), (int)System.Math.Round(top / 15d)));
            Read(form, VBProperties.LeftProperty).Should().Be(left);
            Read(form, VBProperties.TopProperty).Should().Be(top);
        }
        finally { form.Close(); }
    }

    [AvaloniaFact]
    public void CenterScreen_keeps_the_Manual_origin_until_Show()
    {
        var instance = new ComponentInstance(FormComponentClass.Instance, "Form1");
        instance.SetProperty(VBProperties.LeftProperty, 133d);
        instance.SetProperty(VBProperties.TopProperty, 100d);
        instance.SetProperty(VBProperties.WidthProperty, 300d);
        instance.SetProperty(VBProperties.HeightProperty, 200d);
        instance.SetProperty(VBProperties.StartUpPositionProperty, Runtime.BuiltinTypes.VBStartupPosition.StartUpScreen);
        var form = FormComponentClass.Instance.InstantiateWindow(instance);
        try
        {
            Read(form, VBProperties.LeftProperty).Should().Be(1875f);
            Read(form, VBProperties.TopProperty).Should().Be(1035f);
            form.ShowForm();
            var screen = form.Screens.Primary!.Bounds;
            Read(form, VBProperties.LeftProperty).Should().Be((float)((screen.X + System.Math.Floor((screen.Width - 316d) / 2)) * 15));
            Read(form, VBProperties.TopProperty).Should().Be((float)((screen.Y + System.Math.Floor((screen.Height - 239d) / 2)) * 15));
        }
        finally { form.Close(); }
    }

    // A window's Position is in the screen's pixels, and a twip is a fifteenth of a device-independent pixel, so at
    // 150% Left = 1200 is 80 device-independent pixels and 120 of the screen's. The headless platform scales by 1, where
    // the two units agree, so the conversions are checked here at the scalings a desktop has.
    [Theory]
    [InlineData(80d, 1d, 80)]
    [InlineData(80d, 1.5d, 120)]
    [InlineData(200d, 1.25d, 250)]
    [InlineData(-200d, 1.5d, -300)]
    public void A_position_goes_to_the_screen_pixel_its_scaling_gives(double pixels, double scaling, int screenPixel)
    {
        FormPosition.ScreenPixel(pixels, scaling).Should().Be(screenPixel);
        FormPosition.Twips(screenPixel, scaling).Should().Be(pixels * 15);
    }

    [Theory]
    [InlineData(1024, 1d, 4740d, 5310d)]
    [InlineData(768, 1d, 3585d, 3960d)]
    [InlineData(1920, 1.5d, 4740d, 7230d)]
    [InlineData(1080, 1.5d, 3585d, 3600d)]
    public void CenterScreen_centres_in_the_units_Screen_reports(int screenExtent, double scaling, double outerTwips, double twips)
    {
        // 5310 and 3960 are vb6.exe's on a 1024 x 768 console (#852). At 150%, Screen.Width is 1920 / 1.5 * 15 = 19200
        // twips, and (19200 - 4740) / 2 is 7230.
        (FormPosition.Centred(0, screenExtent, outerTwips, scaling) * 15).Should().Be(twips);
    }

    private static float Read(Window form, PropertyClass property)
    {
        AvaloniaInteroperability.TryGet(form, property, out var value).Should().BeTrue();
        value.Value.Should().BeOfType<float>();
        return (float)value.Value!;
    }
}
