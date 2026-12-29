using System.Runtime.InteropServices;
using HexIDE.Startup;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The app's own HarfBuzz is loaded before the system's can be. What that's for, a start with an empty font cache, needs a process of its own and a screen:
/// <c>scripts/check-first-start-linux.sh</c> does it, here in CI and by hand before a release.
/// </summary>
public class OwnHarfBuzzTests
{
    private const string FileName = "libHarfBuzzSharp.so";

    [Theory]
    [InlineData("/a/:/b/:/c/", "/app/", "/b/,/c/,/app/", "/b/")]
    [InlineData("/a/:", "/app/", "/app/", "/app/")]
    [InlineData("", "/app/", "/app/", "/app/")]
    [InlineData(null, "/app/", "/app/", "/app/")]
    [InlineData("/a/:/b/", "/app/", "", null)]
    public void It_is_the_first_one_that_NET_would_find(string? searched, string beside, string has, string? expected)
    {
        var there = has.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(folder => Path.Join(folder, FileName)).ToHashSet();
        OwnHarfBuzz.Find(searched, beside, there.Contains).Should().Be(expected is null ? null : Path.Join(expected, FileName));
    }

    // A second copy would leave the one that's used as it was.
    [Fact]
    public void It_is_the_very_file_that_NET_loads()
    {
        if (!OperatingSystem.IsLinux()) return;
        var path = OwnHarfBuzz.Find(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string, AppContext.BaseDirectory, File.Exists);
        path.Should().NotBeNull();
        var handle = OwnHarfBuzz.Load(path!, out var error);
        error.Should().BeNull();
        handle.Should().NotBe(0).And.Be(NativeLibrary.Load("libHarfBuzzSharp", typeof(HarfBuzzSharp.Blob).Assembly, null));
        File.ReadAllLines("/proc/self/maps").Where(line => line.Contains(FileName)).Select(line => line[line.IndexOf('/')..]).Distinct().Should().ContainSingle();
    }

    [Fact]
    public void A_start_with_the_file_in_place_writes_nothing() => Written(log => OwnHarfBuzz.LoadFirst(log)).Should().BeEmpty();

    [Theory]
    [InlineData(false, "wasn't found")]
    [InlineData(true, "didn't load first")]
    public void Without_it_or_with_one_that_does_not_load_the_start_goes_on_and_the_log_says_so(bool there, string expected)
    {
        if (!OperatingSystem.IsLinux()) return;
        var folder = Directory.CreateTempSubdirectory("hexide-harfbuzz-").FullName;
        try
        {
            if (there) File.WriteAllText(Path.Join(folder, FileName), "no library");
            Written(log => OwnHarfBuzz.LoadFirst(log, null, folder)).Should().ContainSingle().Which.Should().Contain(expected);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static List<string> Written(Action<ILogger> start)
    {
        var sink = new Sink();
        using var log = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        start(log);
        return sink.Messages;
    }

    private sealed class Sink : ILogEventSink
    {
        public List<string> Messages { get; } = [];
        public void Emit(LogEvent logEvent) => Messages.Add(logEvent.RenderMessage());
    }
}
