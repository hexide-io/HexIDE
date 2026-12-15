using System.Reflection.PortableExecutable;

namespace HexIDE.Tests.Infrastructure;

public class TestHostAddressSpaceTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact(Skip = "This checks the Windows test host's PE header.", SkipUnless = nameof(IsWindows))]
    public void The_running_test_host_is_large_address_aware()
    {
        using var image = new PEReader(File.OpenRead(Environment.ProcessPath!));
        image.PEHeaders.CoffHeader.Characteristics.Should().HaveFlag(Characteristics.LargeAddressAware,
            "the Windows test host {0} needs the flag to mitigate #7023 on x86 (#7071)", Environment.ProcessPath);
    }
}
