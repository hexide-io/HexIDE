using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests;

/// <summary>
/// The headless dispatcher, where these tests run programs, has the IDE's UI-thread stack (#6034). Avalonia.Headless runs it
/// on the thread pool, whose stack the runtime sized at 1.5 MiB on Windows until <c>IDE/Directory.Build.props</c> set it,
/// against the IDE's 64 MiB, so a program's deep recursion raised Error 28 in a Windows test and nowhere else.
/// </summary>
public class HeadlessDispatcherStackTests
{
    [AvaloniaFact]
    public void The_headless_dispatcher_has_the_IDE_s_UI_thread_stack() =>
        TestThreadStack.UsableBytes().Should().BeGreaterThanOrEqualTo(TestThreadStack.ProductBytes,
            "programs in the IDE run on a {0}-byte stack, and these tests run them on the dispatcher", UiThread.StackBytes);
}
