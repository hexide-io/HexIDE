using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

public class LayoutSaveRedirectTests
{
    // A background save still holding its temporary file open made Dispose's recursive delete throw on Windows (#6619).
    [Fact]
    public async Task Dispose_waits_for_a_save_in_progress_and_refuses_later_ones()
    {
        var cancel = TestContext.Current.CancellationToken;
        var redirect = new LayoutSaveRedirect();
        var service = redirect.Service();
        using var open = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var save = Task.Run(() =>
        {
            AtomicFileWriter.OpenStream.Value = path => new HeldStream(path, open, release);
            service.SaveLayoutManifestJson("{}");
        }, cancel);
        Task dispose;
        try
        {
            open.Wait(TimeSpan.FromSeconds(30), cancel).Should().BeTrue();
            dispose = Task.Run(redirect.Dispose, cancel);
            await Task.WhenAny(dispose, Task.Delay(500, cancel));
            dispose.IsCompleted.Should().BeFalse("the save still has its temporary file open");
        }
        finally
        {
            release.Set();
            await save;
        }
        await dispose;
        Directory.Exists(redirect.Folder.FullName).Should().BeFalse();

        service.SaveLayoutManifestJson("{}");
        Directory.Exists(redirect.Folder.FullName).Should().BeFalse("a save after Dispose must not recreate the folder");
    }

    private sealed class HeldStream(string path, ManualResetEventSlim open, ManualResetEventSlim release)
        : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
    {
        public override void Flush(bool flushToDisk)
        {
            base.Flush(flushToDisk);
            open.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        }
    }
}
