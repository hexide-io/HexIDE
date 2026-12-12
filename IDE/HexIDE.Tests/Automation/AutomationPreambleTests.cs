using System.Text;
using HexIDE.Automation;

namespace HexIDE.Tests.Automation;

/// <summary>The automation pipe's preamble (#6843): what the IDE accepts as a client's first line, and how it reads it.</summary>
public class AutomationPreambleTests
{
    private static byte[] Line(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void A_request_round_trips()
    {
        var line = AutomationPreamble.Format(new AutomationPreamble.Request(AutomationPreamble.PreambleKind.Health, "docs-pass"));

        line[^1].Should().Be((byte)'\n');
        AutomationPreamble.ParseRequest(line.AsSpan(0, line.Length - 1)).Should()
            .Be(new AutomationPreamble.Request(AutomationPreamble.PreambleKind.Health, "docs-pass"));
    }

    [Fact]
    public void A_reply_round_trips_with_and_without_a_refusal()
    {
        foreach (var reply in new[]
                 {
                     new AutomationPreamble.Reply(4242, "default", true, null),
                     new AutomationPreamble.Reply(7, "a", false, "The automation add-in isn't installed or isn't serving in this IDE."),
                 })
        {
            var line = AutomationPreamble.Format(reply);
            AutomationPreamble.ParseReply(line.AsSpan(0, line.Length - 1)).Should().Be(reply);
        }
    }

    [Theory]
    [InlineData("""{"protocol":"hexide-automation/2","kind":"connect","session":"default"}""")]
    [InlineData("""{"protocol":"hexide-automation/1","kind":"shutdown","session":"default"}""")]
    [InlineData("""{"protocol":"hexide-automation/1","kind":"connect","session":"Default"}""")]
    [InlineData("""{"protocol":"hexide-automation/1","kind":"connect","session":"default","extra":1}""")]
    [InlineData("""{"protocol":"hexide-automation/1","kind":"connect"}""")]
    [InlineData("""["hexide-automation/1","connect","default"]""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""")]
    [InlineData("not json")]
    [InlineData("")]
    public void Anything_but_a_known_request_is_refused(string text) =>
        AutomationPreamble.ParseRequest(Line(text)).Should().BeNull();

    [Fact]
    public void A_request_longer_than_the_bound_is_refused_even_if_valid() =>
        AutomationPreamble.ParseRequest(Line(
            """{"protocol":"hexide-automation/1","kind":"connect","session":"default"}""" + new string(' ', AutomationPreamble.MaxBytes)))
            .Should().BeNull();

    [Fact]
    public async Task Reading_stops_at_the_newline_and_leaves_what_follows()
    {
        using var stream = new MemoryStream(Line("first\n{\"jsonrpc\":\"2.0\"}\n"));

        var line = await AutomationPreamble.ReadLineAsync(stream, TestContext.Current.CancellationToken);

        Encoding.UTF8.GetString(line!).Should().Be("first");
        new StreamReader(stream).ReadToEnd().Should().Be("{\"jsonrpc\":\"2.0\"}\n");
    }

    [Fact]
    public async Task Reading_gives_up_on_a_line_past_the_bound()
    {
        using var stream = new MemoryStream(Line(new string('x', 600) + "\n"));

        (await AutomationPreamble.ReadLineAsync(stream, TestContext.Current.CancellationToken)).Should().BeNull();
        stream.Position.Should().Be(AutomationPreamble.MaxBytes + 1, "it stops reading as soon as the bound is passed");
    }

    [Fact]
    public async Task Reading_gives_up_when_the_line_doesnt_arrive_in_time()
    {
        using var stalled = new StalledStream(Line("{\"protocol\""));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        (await AutomationPreamble.ReadLineAsync(stalled, TestContext.Current.CancellationToken, timeout: TimeSpan.FromMilliseconds(300)))
            .Should().BeNull();
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>Yields its bytes, then waits for ever, as a client that stops halfway does.</summary>
    private sealed class StalledStream(byte[] bytes) : Stream
    {
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (position < bytes.Length)
            {
                buffer.Span[0] = bytes[position++];
                return 1;
            }
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
