using System.Globalization;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Utils;

namespace HexIDE.Integration.Tests.Views;

public class IconDispatcherTests
{
    [AvaloniaFact]
    public void ThemedIcon_OwnedByCallingDispatcher() =>
        CheckOnBothThreads(() => IconFactory.Themed("Geo.Form"));

    [AvaloniaFact]
    public void ObjectBrowserClassIcon_OwnedByCallingDispatcher() =>
        CheckOnBothThreads(() => OBClassViewModel.IconFor(OBClassKind.Form));

    [AvaloniaFact]
    public void ObjectBrowserMemberIcon_OwnedByCallingDispatcher() =>
        CheckOnBothThreads(() => OBMemberViewModel.IconFor(OBMemberKind.Method));

    [AvaloniaFact]
    public void FolderIcon_OwnedByCallingDispatcher() =>
        CheckOnBothThreads(() => FileEntryIconConverter.Instance.Convert([true], typeof(IImage), null,
            CultureInfo.InvariantCulture));

    [AvaloniaFact]
    public void AddinProjectTemplateIcon_OwnedByCallingDispatcher()
    {
        var template = Substitute.For<IAddinProjectTemplate>();
        template.Name.Returns("Add-in project");
        CheckOnBothThreads(() => new ProjectTemplateViewModel(template).Icon);
    }

    [AvaloniaFact]
    public void BuiltInProjectTemplateIcon_OwnedByCallingDispatcher() =>
        CheckOnBothThreads(() => Vb6ProjectType.StandardExe.Icon);

    [AvaloniaFact]
    public void BuiltInProjectTemplateViewModelIcon_OwnedByCallingDispatcher()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.ProjectType.StandardEXE").Returns("Standard EXE");
        CheckOnBothThreads(() => new ProjectTemplateViewModel(Vb6ProjectType.StandardExe, localization).Icon);
    }

    private static void CheckOnBothThreads(Func<object?> getIcon)
    {
        var uiFailure = Record.Exception(() => CheckOwnership(getIcon()));
        Exception? workerFailure = null;
        var worker = new Thread(() => workerFailure = Record.Exception(() => CheckOwnership(getIcon())));
        worker.Start();
        worker.Join();

        if (uiFailure is not null)
            ExceptionDispatchInfo.Throw(uiFailure);
        if (workerFailure is not null)
            ExceptionDispatchInfo.Throw(workerFailure);
    }

    private static void CheckOwnership(object? icon)
    {
        var image = icon.Should().BeOfType<DrawingImage>().Subject;
        image.Dispatcher.CheckAccess().Should().BeTrue("the image must belong to the requesting dispatcher");
        var drawing = image.Drawing.Should().BeOfType<GeometryDrawing>().Subject;
        drawing.Dispatcher.CheckAccess().Should().BeTrue("the drawing must belong to the requesting dispatcher");
        var brush = drawing.Brush.Should().BeAssignableTo<AvaloniaObject>().Subject;
        brush.Dispatcher.CheckAccess().Should().BeTrue("the brush must belong to the requesting dispatcher");
    }
}
