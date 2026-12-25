using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.AIChat.Views;

namespace HexIDE.Integration.Tests;

/// <summary>A question AI Chat asks is in view, however long the reply above it (hexide-io/HexIDE#8342).</summary>
public class ChatQuestionInViewTests
{
    [AvaloniaTheory]
    [InlineData(1, 280)]
    [InlineData(1.25, 281)]
    [InlineData(1.5, 283)]
    [InlineData(1.75, 285)]
    public void ApplysQuestion_IsInView_BelowALongReply(double scaling, double width)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        var window = new Window { Width = width, Height = 201 };
        window.Resources["Str.AIChat.Approve"] = "Approve";
        try
        {
            var host = Substitute.For<IHexIdeHost>();
            var file = new AddinDocument("Form1", "Form1.frm", "text", AddinDocumentKind.Form);
            host.Editor.GetActiveDocument().Returns(file);
            var view = new ChatView(host, directory);
            window.Content = view;
            window.Show();
            window.SetRenderScaling(scaling);
            var chat = (ChatViewModel)view.DataContext!;
            // As a reply arrives: a line at a time, each one drawn, and then set out in its finished form.
            var reply = new ChatMessageViewModel("assistant") { IsStreaming = true };
            chat.Messages.Add(reply);
            for (var i = 1; i <= 40; i++)
            {
                reply.AppendContent($"Line {i} of a long reply\n");
                Dispatcher.UIThread.RunJobs();
            }
            reply.IsStreaming = false;
            Dispatcher.UIThread.RunJobs();
            var scroller = view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "Scroller");
            scroller.Extent.Height.Should().BeGreaterThan(scroller.Viewport.Height * 2, "the reply has to be longer than the panel");

            _ = chat.ApplyToActiveFileAsync("block");
            Dispatcher.UIThread.RunJobs();

            var approve = view.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Content?.ToString() == "Approve" && b.IsEffectivelyVisible);
            var place = new Rect(approve.Bounds.Size).TransformToAABB(approve.TransformToVisual(scroller)!.Value);
            place.Top.Should().BeGreaterThanOrEqualTo(0);
            place.Bottom.Should().BeLessThanOrEqualTo(scroller.Bounds.Height);
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, true);
        }
    }
}
