using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia.Input;
using Avalonia.Input.Platform;
using HexIDE.Utils;

namespace HexIDE.Tests.Utils;

public class ClipboardCopyTests
{
    // What comes back on Windows about a second after the click, when another program holds the clipboard (seen on Windows 10).
    private static readonly COMException Held = new("OpenClipboard Failed (0x800401D0 (CLIPBRD_E_CANT_OPEN))", unchecked((int)0x800401D0));

    [Fact]
    public async Task A_held_clipboard_is_said_and_does_not_escape()
    {
        var clipboard = Substitute.For<IClipboard>();
        clipboard.SetDataAsync(Arg.Any<IAsyncDataTransfer>()).Returns(Task.FromException(Held));
        var said = 0;

        await ClipboardCopy.CopyAsync(clipboard, "Total", () => said++);

        said.Should().Be(1);
    }

    [Fact]
    public async Task A_clipboard_that_throws_at_once_is_said_too()
    {
        var clipboard = Substitute.For<IClipboard>();
        clipboard.SetDataAsync(Arg.Any<IAsyncDataTransfer>()).Returns(_ => throw Held);
        var said = 0;

        await ClipboardCopy.CopyAsync(clipboard, "Total", () => said++);

        said.Should().Be(1);
    }

    [Fact]
    public async Task A_copy_that_works_says_nothing()
    {
        var clipboard = Substitute.For<IClipboard>();
        var said = 0;

        await ClipboardCopy.CopyAsync(clipboard, "Total", () => said++);

        await clipboard.Received(1).SetDataAsync(Arg.Any<IAsyncDataTransfer>());
        said.Should().Be(0);
    }

    [Fact]
    public async Task No_clipboard_is_no_copy()
    {
        var said = 0;

        await ClipboardCopy.CopyAsync(null, "Total", () => said++);

        said.Should().Be(0);
    }

    /// <summary>An awaited copy in an <c>async void</c> handler ends the IDE when it fails, so a view's Copy goes through the helper.</summary>
    [Fact]
    public void No_view_awaits_the_clipboard_itself()
    {
        var ide = Path.Join(RepoTree.Root(), "IDE", "HexIDE");
        var views = Directory.EnumerateFiles(ide, "*.axaml.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(ide, file).Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            .ToArray();

        views.Should().Contain(file => file.EndsWith("ObjectBrowserToolView.axaml.cs"));
        views.Where(file => Regex.IsMatch(File.ReadAllText(file), @"await[^;]*\bSetTextAsync\("))
            .Select(Path.GetFileName).Should().BeEmpty("they call ClipboardCopy.CopyAsync instead (#8566)");
    }
}
