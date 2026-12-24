using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

public class SSTabDesignerSaveTests : WindowTestFixture
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    // VB6 SP6 IDE, "The record round-trips" in docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md (#7566).
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public void UntouchedSaveKeepsBothPictureRecordsAndOffsets(int showing)
    {
        var first = SavedPictureRecord(16);
        var second = SavedPictureRecord(24);
        byte[] companion = [.. first, .. second];
        var source = SavedForm(showing, new Dictionary<int, int> { [1] = 0, [2] = first.Length });
        using var vm = OpenSavedForm(source, companion);

        vm.FlushComponentsToModel();
        var (text, savedCompanion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");

        savedCompanion.Should().Equal(companion);
        Encoding.ASCII.GetBytes(text).Should().Equal(Encoding.ASCII.GetBytes(source));
    }

    // VB6 adds one when the SSTab is selected ("The saved files" in docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md).
    // Selecting a control doesn't change a form in HexIDE, so here it takes showing another tab (#7937).
    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Command1")]
    [InlineData("SSTab1")]
    public void ALoadedTabWithNoPictureGainsNoneByBeingOpenedOrSelected(string selection)
    {
        var source = SavedForm(showing: 2, new Dictionary<int, int>());
        using var vm = OpenSavedForm(source);
        if (selection != "Form1")
            SelectControl(vm, selection);

        vm.FlushComponentsToModel();
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");

        companion.Should().BeNull();
        Encoding.ASCII.GetBytes(text).Should().Equal(Encoding.ASCII.GetBytes(source));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShowingAnotherTabGivesBothTabsAnEmptyPicture(bool byProperty)
    {
        using var vm = OpenSavedForm(SavedForm(showing: 2, new Dictionary<int, int>()));
        var tab = vm.AllComponents.Single(c => c.Name == "SSTab1");
        if (byProperty)
            DesignerClassCalls.ShowPage(tab.Instance, 1, []);
        else
            SelectControl(vm, "SSTab1", then: new Point(tab.Width / 2, 8));

        vm.FlushComponentsToModel();
        var (text, companion) = new FormSerializer().Serialize(vm.FormDefinition!, "Form1.frm");

        text.Should().Contain("TabPicture(1)").And.Contain("TabPicture(2)").And.NotContain("TabPicture(0)");
        companion.Should().HaveCount(56);
    }

    private static FormEditViewModel OpenSavedForm(string source, byte[]? companion = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"), source,
            new Sink(), companion is null ? null : FrxDeserializer.Read(companion, source))!;
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), null!, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        vm.IsReadOnly.Should().BeFalse();
        return vm;
    }

    private static void SelectControl(FormEditViewModel vm, string name, Point? then = null)
    {
        vm.ToolsBoxToolViewModel.SelectedComponent = vm.ToolsBoxToolViewModel.Arrow;
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var canvas = view.FindControl<ControlsContainer>("ControlsContainer")!;
            var control = vm.AllComponents.Single(c => c.Name == name);
            var center = new Point(control.Left + control.Width / 2, control.Top + control.Height / 2);
            var point = canvas.TranslatePoint(center, window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            vm.SelectedComponent.Should().BeSameAs(control);
            if (then is { } inside)
                vm.SwitchDesignerPage(inside).Should().BeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    private static string SavedForm(int showing, IReadOnlyDictionary<int, int> offsets)
    {
        var path = Path.Combine(RepoTree.Root(), "corpus", "inbox-controls", "pending", "sstab", "Form1.frm");
        var corpus = File.ReadAllText(path).ReplaceLineEndings("\r\n");
        var lines = new List<string>();
        if (showing != 0)
            lines.Add($"      Tab             =   {showing}");
        lines.Add("      TabHeight       =   520");
        for (var page = 0; page < 3; page++)
        {
            lines.Add($"      TabCaption({page})   =   \"Tab {page}\"");
            if (offsets.TryGetValue(page, out var offset))
                lines.Add($"      TabPicture({page})   =   \"Form1.frx\":{offset:X4}");
            lines.Add($"      Tab({page}).ControlEnabled=   " + (page == showing ? "-1  'True" : "0   'False"));
            lines.Add($"      Tab({page}).ControlCount=   0");
        }
        lines.Add("   End");
        lines.AddRange([
            "   Begin VB.CommandButton Command1 ",
            "      Caption         =   \"Command1\"",
            "      Height          =   465",
            "      Left            =   120",
            "      TabIndex        =   1",
            "      Top             =   3600",
            "      Width           =   1515",
            "   End",
            ""]);
        return corpus[..corpus.IndexOf("      Tab             =", StringComparison.Ordinal)]
            + string.Join("\r\n", lines) + corpus[(corpus.IndexOf("\r\nEnd\r\n", StringComparison.Ordinal) + 2)..];
    }

    private static byte[] SavedPictureRecord(int size)
    {
        // The probe's 24-bit BMPs have no scanline padding at either measured width.
        var length = 54 + size * size * 3;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(24 + length);
        writer.Write(Convert.FromHexString("0452E30B918FCE119DE300AA004BB8516C740000"));
        writer.Write(length);
        writer.Write((ushort)0x4d42);
        writer.Write(length);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(size);
        writer.Write(size);
        writer.Write((ushort)1);
        writer.Write((ushort)24);
        writer.Write(new byte[24]);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var topLeft = x == 0 && y == size - 1;
                var edge = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                writer.Write((byte)(topLeft ? 0 : 255));
                writer.Write((byte)(topLeft ? 255 : 0));
                writer.Write((byte)(edge ? 0 : 255));
            }
        }
        return stream.ToArray();
    }
}
