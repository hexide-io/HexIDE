using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HexIDE.Dap;

/// <summary>DAP byte-stream framing. DAP envelopes are not JSON-RPC messages.</summary>
internal sealed class DapFraming(Stream input, DapConnectionOptions options, DapCapture? capture = null)
{
    private readonly byte[] _buffer = new byte[4096];
    private int _position;
    private int _count;

    private async ValueTask<int> ReadByteAsync(CancellationToken token)
    {
        if (_position == _count)
        {
            _count = await input.ReadAsync(_buffer, token).ConfigureAwait(false);
            _position = 0;
            if (_count == 0) return -1;
        }
        return _buffer[_position++];
    }

    public async Task<(JsonElement Message, byte[] Bytes)> ReadAsync(CancellationToken token)
    {
        var header = new List<byte>();
        var endOfOutput = false;
        while (true)
        {
            var value = await ReadByteAsync(token).ConfigureAwait(false);
            if (value < 0)
            {
                endOfOutput = true;
                break;
            }
            if (value > 127) throw new InvalidDataException("DAP headers must be ASCII.");
            header.Add((byte)value);
            if (header.Count > options.MaximumHeaderBytes)
                throw new InvalidDataException("DAP header exceeds the configured limit.");
            if (header.Count >= 4 && header[^4] == 13 && header[^3] == 10 && header[^2] == 13 && header[^1] == 10)
                break;
        }

        var bytes = new byte[ReadHeader(header, endOfOutput)];
        var copied = Math.Min(_count - _position, bytes.Length);
        _buffer.AsSpan(_position, copied).CopyTo(bytes);
        _position += copied;
        try
        {
            await input.ReadExactlyAsync(bytes.AsMemory(copied), token).ConfigureAwait(false);
            using var json = JsonDocument.Parse(bytes);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
            {
                capture?.InvalidFrame(bytes, "DAP body is not an object.");
                throw new InvalidDataException("A DAP message must be a JSON object.");
            }
            return (json.RootElement.Clone(), bytes);
        }
        catch (JsonException ex)
        {
            capture?.InvalidFrame(bytes);
            throw new InvalidDataException("Invalid DAP JSON message.", ex);
        }
    }

    private int ReadHeader(List<byte> header, bool endOfOutput)
    {
        if (endOfOutput && header.Count != 0 && header[^1] != 10)
            throw new EndOfStreamException("Debug adapter closed its output inside a DAP header.");

        var remaining = Encoding.ASCII.GetString(header.ToArray()).AsSpan();
        if (!endOfOutput) remaining = remaining[..^2]; // Remove the terminating empty CRLF line.
        int? length = null;
        var invalidLength = false;
        StringBuilder? skipped = null;
        while (!remaining.IsEmpty)
        {
            var newline = remaining.IndexOf('\n');
            var rawLine = remaining[..(newline + 1)];
            var line = rawLine[..newline];
            if (line.EndsWith("\r")) line = line[..^1];
            remaining = remaining[(newline + 1)..];

            var colon = line.IndexOf(':');
            if (colon < 0 || !line[..colon].Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                if (capture is not null) (skipped ??= new()).Append(rawLine);
                continue;
            }
            if (endOfOutput) throw new EndOfStreamException("Debug adapter closed its output inside a DAP header.");
            if (length is not null || !int.TryParse(line[(colon + 1)..].Trim(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var parsed) || parsed <= 0 || parsed > options.MaximumMessageBytes)
                invalidLength = true;
            else
                length = parsed;
        }

        if (skipped is not null) capture!.SkippedText(Encoding.ASCII.GetBytes(skipped.ToString()));
        if (endOfOutput) throw new EndOfStreamException("Debug adapter closed its output.");
        if (invalidLength) throw new InvalidDataException("DAP Content-Length is duplicate, invalid, or exceeds the configured limit.");
        return length ?? throw new InvalidDataException("DAP Content-Length is missing.");
    }

    public static byte[] Serialize(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) write(writer);
        return buffer.ToArray();
    }

    public static async Task WriteAsync(Stream output, byte[] body, CancellationToken token)
    {
        var header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\n\r\n");
        await output.WriteAsync(header, token).ConfigureAwait(false);
        await output.WriteAsync(body, token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
    }
}
