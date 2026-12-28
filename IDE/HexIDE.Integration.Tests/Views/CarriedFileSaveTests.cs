using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.ProjectElements;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests.Views;

public class CarriedFileSaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-carried-save-" + Guid.NewGuid().ToString("N"));

    public CarriedFileSaveTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    private readonly IWindowManager _windowManager = Substitute.For<IWindowManager>();
    private readonly ILocalizationService _localization = Substitute.For<ILocalizationService>();

    private RelatedDocumentEditorViewModel Open(byte[] bytes)
    {
        var path = Path.Combine(_dir, "carried.dsr");
        File.WriteAllBytes(path, bytes);
        // Every case here is about how the editor writes, not where it may, so each lets every write through (#6015).
        return new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), _windowManager, _localization, Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "carried.dsr", path))
            .WritingAnywhere();
    }

    private sealed class CapturedLog : ILogEventSink, IDisposable
    {
        private readonly ILogger previous = Log.Logger;
        public List<LogEvent> Events { get; } = [];

        public CapturedLog()
        {
            Log.Logger = new LoggerConfiguration().WriteTo.Sink(this).CreateLogger();
        }

        public void Emit(LogEvent logEvent)
        {
            // Another test's leaked task, whenever a GC collects it (#8135).
            if (logEvent.MessageTemplate.Text == LoggingSetup.UnobservedTaskMessage) return;
            Events.Add(logEvent);
        }

        public void Dispose()
        {
            Log.Logger = previous;
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InvalidUtf8BytesSurviveSaving(bool bom, bool edit)
    {
        byte[] original = bom ? [0xEF, 0xBB, 0xBF, 0x63, 0xE9, 0x0D, 0x0A] : [0x63, 0xE9, 0x0D, 0x0A];
        using var vm = Open(original);
        if (edit) vm.Document.Replace(0, 1, "d");

        await vm.SaveAsync();

        var expected = (byte[])original.Clone();
        if (edit) expected[bom ? 3 : 0] = 0x64;
        File.ReadAllBytes(vm.RelatedDocument!.AbsolutePath!).Should().Equal(expected);
        vm.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task SavingRetainsPreviousDiskBytesForRecovery()
    {
        using var vm = Open([0x63, 0xE9]);
        var path = vm.RelatedDocument!.AbsolutePath!;
        vm.Document.Text = "edited";
        await vm.SaveAsync();
        var recovery = Directory.GetFiles(_dir, "carried.dsr.*.recovery").Should().ContainSingle().Subject;
        File.ReadAllBytes(recovery).Should().Equal(0x63, 0xE9);
        File.ReadAllText(path).Should().Be("edited");
        vm.Document.Text = "again";
        await vm.SaveAsync();
        Directory.GetFiles(_dir, "carried.dsr.*.recovery").Should().HaveCount(2);
        File.ReadAllBytes(recovery).Should().Equal(0x63, 0xE9);
    }

    [AvaloniaFact]
    public async Task PartialWriteFailurePreservesBytesAndDirtyStateUntilRetry()
    {
        using var vm = Open([0x63]);
        var path = vm.RelatedDocument!.AbsolutePath!;
        vm.Document.Text = "edited";
        var previous = AtomicFileWriter.OpenStream.Value;
        bool injected = false;
        AtomicFileWriter.OpenStream.Value = temporary =>
        {
            injected = true;
            return new PartialFailureStream(temporary);
        };
        try
        {
            Func<Task> save = () => vm.SaveAsync();
            await save.Should().ThrowAsync<IOException>().WithMessage("Disk full");
            injected.Should().BeTrue();
            File.ReadAllBytes(path).Should().Equal(0x63);
            Directory.GetFiles(_dir, "*.tmp").Should().BeEmpty();
            vm.IsDirty.Should().BeTrue();
        }
        finally { AtomicFileWriter.OpenStream.Value = previous; }

        await vm.SaveAsync();
        File.ReadAllText(path).Should().Be("edited");
        vm.IsDirty.Should().BeFalse();
    }

    private sealed class PartialFailureStream(string path) : FileStream(path, FileMode.CreateNew, FileAccess.Write)
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer[..Math.Min(1, buffer.Length)]);
            throw new IOException("Disk full");
        }
    }

    [AvaloniaFact]
    public async Task SavingPreservesFileAtOldStagingName()
    {
        using var vm = Open([0x63]);
        var path = vm.RelatedDocument!.AbsolutePath!;
        File.WriteAllText(path + ".hexide-tmp", "user file");
        vm.Document.Text = "edited";

        await vm.SaveAsync();

        File.ReadAllText(path).Should().Be("edited");
        File.ReadAllText(path + ".hexide-tmp").Should().Be("user file");
        vm.IsDirty.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task SavingTextRestoredToItsOriginalValueDoesNotWrite()
    {
        using var vm = Open([0x63]);
        var path = vm.RelatedDocument!.AbsolutePath!;
        var timestamp = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, timestamp);
        vm.Document.Text = "edited";
        vm.Document.Text = "c";

        await vm.SaveAsync();

        File.GetLastWriteTimeUtc(path).Should().Be(timestamp);
    }

    [AvaloniaFact]
    public async Task AnEditLatin1CannotRepresentLeavesTheOriginalBytesIntact()
    {
        byte[] original = [0x63, 0xE9];
        using var vm = Open(original);
        _localization.GetString("Str.Dialog.SourceEncoding.NothingWritten")
            .Returns("{0}|{1}|{2}|{3}|{4}");
        vm.Document.Text += "✓";

        using var log = new CapturedLog();
        var saveTask = vm.SaveAsync();
        var save = () => saveTask;
        await save.Should().ThrowAsync<SourceEncodingRefusal>();
        saveTask.IsCanceled.Should().BeTrue("a refusal must not reach ListenErrors as a fault");
        log.Events.Should().ContainSingle(e => e.Level == LogEventLevel.Warning
            && e.RenderMessage().Contains("carried.dsr"));
        log.Events.Should().NotContain(e => e.Level >= LogEventLevel.Error);

        await _windowManager.Received(1).MessageBox(
            "carried.dsr|28591|✓|U+2713|cé✓", "HexIDE", MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        File.Exists(vm.RelatedDocument!.AbsolutePath! + ".hexide-tmp").Should().BeFalse();
        File.ReadAllBytes(vm.RelatedDocument!.AbsolutePath!).Should().Equal(original);
        vm.IsDirty.Should().BeTrue();
    }

    // Undo emptied a file that was only opened, and was lit in the menu and the toolbar from the start.
    [AvaloniaFact]
    public void Undo_never_takes_back_the_load()
    {
        using var vm = Open("one\ntwo\n"u8.ToArray());
        vm.Document.UndoStack.CanUndo.Should().BeFalse("nothing is typed yet");

        vm.Document.Insert(0, "x");
        while (vm.Document.UndoStack.CanUndo) vm.Document.UndoStack.Undo();

        vm.Document.Text.Should().Be("one\ntwo\n");
        vm.IsDirty.Should().BeFalse();
    }
}
