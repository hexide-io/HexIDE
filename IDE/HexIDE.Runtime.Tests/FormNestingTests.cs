using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// HexIDE's safety policy, not a VB6 limit: https://github.com/hexide-io/HexIDE/issues/5937.
public class FormNestingTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        internal List<(string Key, string Fallback, object[] Arguments)> Errors { get; } = [];
        public void LogError(string error) => throw new InvalidOperationException(error);
        public void LogError(string key, string fallback, params object[] arguments) => Errors.Add((key, fallback, arguments));
    }

    [Fact]
    public void Depth_100_loads_saves_and_reloads_on_a_one_MB_stack()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var sink = new Sink();
                var project = new ProjectDefinition(VBProjectType.EXE, "P");
                var reader = new FormDeserializer();
                var form = reader.Deserialize(project, NestedPictureBoxForm.Source(100), sink);
                form.Should().NotBeNull();
                form!.Components.Should().HaveCount(100);
                form.CanSaveFaithfully.Should().BeTrue();
                var (text, frx) = new FormSerializer().Serialize(form, "Form1.frm");
                frx.Should().BeNull();
                var reloaded = reader.Deserialize(project, text, sink);
                reloaded.Should().NotBeNull();
                reloaded!.Components.Should().HaveCount(100);
                sink.Errors.Should().BeEmpty();
            }
            catch (Exception ex) { error = ex; }
        }, 1024 * 1024);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void Depth_101_is_refused_before_recursive_loading() => AssertRefused(101);

    [Fact]
    public void Depth_10000_is_refused_before_recursive_loading() => AssertRefused(10_000);

    private static void AssertRefused(int depth)
    {
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            NestedPictureBoxForm.Source(depth), sink);
        form.Should().BeNull();
        var error = sink.Errors.Should().ContainSingle().Subject;
        error.Key.Should().Be("Str.ProjectLoad.NestingTooDeep");
        error.Fallback.Should().Be("Control {0} is nested {1} levels deep. HexIDE loads forms nested at most {2} levels deep.");
        error.Arguments.Should().Equal("Picture101", 101, 100);
    }
}
