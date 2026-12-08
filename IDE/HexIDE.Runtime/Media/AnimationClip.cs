using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HexIDE.Runtime.Media;

// MSCOMCT2 Animation formats measured in #1096. Frames are top-down opaque BGRA.
//
// A clip is decoded a frame at a time, as it's shown, never all at Open (#6471). Before, Open decoded every frame up front
// and kept them all, and each frame chunk, even an empty one of 8 bytes, cost a full frame of memory. VB6 SP6 opens and
// plays a clip of a million frames, or of 46000 by 46000 pixels, in a few milliseconds and with no growth in memory
// (measured, in-box-controls-the-animation.md), so it can't be decoding up front either.
internal sealed class AnimationClip
{
    /// <summary>
    /// HexIDE's own limit on a frame: 2^28 pixels, 1 GB decoded. A playing clip holds up to three frames (the one
    /// decoded, the start of a repeating range, and the bitmap drawn), so this keeps it under the 4 GB that a running
    /// program may decode one picture to (#5461). VB6 has no such limit: it plays a 46000 by 46000 clip.
    /// </summary>
    internal const long MaxFramePixels = 1L << 28;

    internal int Width { get; }
    internal int Height { get; }
    internal TimeSpan FrameDuration { get; }
    internal int FrameCount { get; }

    /// <summary>Frame 0's top-left pixel, the colour a transparent Animation leaves out.</summary>
    internal (byte Blue, byte Green, byte Red) BackgroundKey { get; }

    private readonly byte[] data;
    private readonly uint[] colours;
    private readonly int depth, compression, stride;

    // Only the chunks that hold data, in order: the frame each belongs to and where its data starts. An empty chunk leaves
    // its frame as the one before, so it's only counted. Two ints a chunk of at least 10 bytes keeps the table smaller
    // than the file it indexes.
    private readonly int[] chunkFrames, chunkOffsets;

    // The decoder's state: current holds frame currentFrame, and nextChunk is the first chunk not yet applied to it.
    private readonly byte[] current;
    private int currentFrame = -1, nextChunk;

    // A copy of one frame, where a repeating Play range starts, so going back to it costs a copy rather than a decode
    // from frame 0.
    private byte[]? mark;
    private int markFrame = -1, markNextChunk;

    private AnimationClip(byte[] data, int width, int height, TimeSpan frameDuration, int frameCount, int depth,
        int compression, byte[] palette, List<int> frames, List<int> offsets)
    {
        this.data = data;
        Width = width;
        Height = height;
        FrameDuration = frameDuration;
        FrameCount = frameCount;
        this.depth = depth;
        this.compression = compression;
        stride = (width * depth + 31) / 32 * 4;
        colours = new uint[palette.Length / 4];
        for (int i = 0; i < colours.Length; i++)
            colours[i] = palette[i * 4] | (uint)palette[i * 4 + 1] << 8 | (uint)palette[i * 4 + 2] << 16 | 0xFF000000;
        chunkFrames = [.. frames];
        chunkOffsets = [.. offsets];
        current = new byte[width * height * 4];
        Reset();
        var first = Frame(0);
        BackgroundKey = (first[0], first[1], first[2]);
    }

    internal static AnimationClip Read(byte[] data) => new Reader(data).Read();

    /// <summary>
    /// A frame's pixels, top-down BGRA, good until the next call. A later frame is decoded forward from the one held;
    /// an earlier one from frame 0, or from the mark when it's at or before it.
    /// </summary>
    internal ReadOnlySpan<byte> Frame(int index, CancellationToken cancel = default)
    {
        if (index < 0 || index >= FrameCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (index < currentFrame)
        {
            if (mark is not null && markFrame <= index)
            {
                mark.CopyTo(current, 0);
                currentFrame = markFrame;
                nextChunk = markNextChunk;
            }
            else Reset();
        }
        while (nextChunk < chunkFrames.Length && chunkFrames[nextChunk] <= index)
        {
            Decode(chunkOffsets[nextChunk]);
            currentFrame = chunkFrames[nextChunk];
            nextChunk++;
            cancel.ThrowIfCancellationRequested();
        }
        currentFrame = index;
        return current;
    }

    /// <summary>Keeps a copy of a frame, so a seek back to it is a copy: the start of a repeating Play range.</summary>
    internal void Mark(int index, CancellationToken cancel = default)
    {
        if (index == 0)
        {
            // Frame 0 is a reset away already.
            mark = null;
            markFrame = -1;
            return;
        }
        Frame(index, cancel);
        mark ??= new byte[current.Length];
        current.CopyTo(mark, 0);
        markFrame = index;
        markNextChunk = nextChunk;
    }

    private void Reset()
    {
        // Before any chunk, an RLE clip is palette entry 0 throughout, and an uncompressed one is zeros.
        var pixels = MemoryMarshal.Cast<byte, uint>(current.AsSpan());
        pixels.Fill(compression == 1 && colours.Length > 0 ? colours[0] : 0);
        currentFrame = -1;
        nextChunk = 0;
    }

    private void Decode(int offset)
    {
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset - 4, 4));
        if (compression == 1) DecodeRle(offset, length);
        else DecodeRgb(offset, length);
    }

    // A chunk that would write outside the frame, or names a colour the palette lacks, ends its frame's decode where it
    // goes wrong, keeping what it wrote before: it never throws, since it runs as the clip plays. VB6 opens and plays such
    // a clip with no error (measured); what it draws is unmeasured.
    private void DecodeRgb(int offset, int length)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(current.AsSpan());
        for (int y = 0; y < Height; y++)
        {
            int source = offset + y * stride;
            if ((long)y * stride + stride > length) return;
            var row = pixels.Slice((Height - 1 - y) * Width, Width);
            for (int x = 0; x < Width; x++)
            {
                if (depth <= 8)
                {
                    int index = depth == 8 ? data[source + x] : (data[source + x / 2] >> (x % 2 == 0 ? 4 : 0)) & 15;
                    if (index >= colours.Length) return;
                    row[x] = colours[index];
                }
                else if (depth == 16)
                {
                    int pixel = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(source + x * 2, 2));
                    row[x] = Expand(pixel & 31) | (uint)Expand((pixel >> 5) & 31) << 8 | (uint)Expand((pixel >> 10) & 31) << 16
                        | 0xFF000000;
                }
                else
                {
                    int at = source + x * (depth / 8);
                    row[x] = data[at] | (uint)data[at + 1] << 8 | (uint)data[at + 2] << 16 | 0xFF000000;
                }
            }
        }
    }

    private static byte Expand(int value) => (byte)((value << 3) | (value >> 2));

    private void DecodeRle(int offset, int length)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(current.AsSpan());
        int x = 0, y = 0, p = offset, end = offset + length;
        while (end - p >= 2)
        {
            int count = data[p++], value = data[p++];
            if (count != 0)
            {
                // A run: count pixels of one colour, which mustn't go past the row's end.
                if (value >= colours.Length || y >= Height) return;
                int fits = Math.Min(count, Width - x);
                pixels.Slice((Height - 1 - y) * Width + x, fits).Fill(colours[value]);
                x += fits;
                if (fits < count) return;
            }
            else if (value == 0) { x = 0; y++; }
            else if (value == 1) return;
            else if (value == 2)
            {
                if (end - p < 2) return;
                x += data[p++];
                y += data[p++];
                if (x > Width || y >= Height) return;
            }
            else
            {
                // A literal: value pixels, each its own colour, padded to a whole word.
                if (end - p < value + (value & 1) || y >= Height) return;
                for (int i = 0; i < value; i++)
                {
                    int index = data[p++];
                    if (x >= Width || index >= colours.Length) return;
                    pixels[(Height - 1 - y) * Width + x++] = colours[index];
                }
                p += value & 1;
            }
        }
    }

    private sealed class Reader(byte[] data)
    {
        private int width, height, depth, compression, videoStream = -1, frameCount;
        private uint scale, rate;
        private byte[] palette = [];
        private readonly List<int> chunkFrames = [], chunkOffsets = [];
        private bool indexed;

        internal AnimationClip Read()
        {
            try
            {
                if (data.Length < 12 || Id(0) != "RIFF" || Id(8) != "AVI ") throw Invalid();
                int end = checked(8 + (int)U32(4));
                if (end > data.Length) throw Invalid();
                Walk(12, end, false);
                if (videoStream < 0 || width <= 0 || height <= 0 || rate == 0 || scale == 0 || frameCount == 0) throw Invalid();
                if (!indexed) throw new AnimationClipException(unchecked((int)0x80010108));
                if ((long)width * height > MaxFramePixels) throw Invalid();
                return new AnimationClip(data, width, height, TimeSpan.FromSeconds((double)scale / rate), frameCount, depth,
                    compression, palette, chunkFrames, chunkOffsets);
            }
            catch (Exception e) when (e is OverflowException or ArgumentOutOfRangeException or IndexOutOfRangeException)
            {
                throw Invalid();
            }
        }

        private void Walk(int start, int end, bool movie, int nesting = 0)
        {
            if (nesting > 64) throw Invalid();
            int stream = -1;
            for (int p = start; p < end;)
            {
                if (end - p < 8) throw Invalid();
                // Compared as bytes: a clip can hold millions of chunks, and a string for each was most of what Open
                // allocated (#6471).
                var id = data.AsSpan(p, 4);
                int size = checked((int)U32(p + 4)), body = p + 8, next = checked(body + size);
                if (next > end) throw Invalid();
                if (id.SequenceEqual("LIST"u8))
                {
                    if (size < 4) throw Invalid();
                    string kind = Id(body);
                    if (kind == "strl")
                    {
                        stream = streamCount++;
                        ReadStream(body + 4, next, stream);
                    }
                    else Walk(body + 4, next, movie || kind == "movi" || kind == "rec ", nesting + 1);
                }
                else if (id.SequenceEqual("idx1"u8))
                {
                    if (size == 0 || size % 16 != 0) throw Invalid();
                    indexed = true;
                }
                // The video stream's number in two digits, then db or dc.
                else if (movie && videoStream is >= 0 and < 100 && id[0] == '0' + videoStream / 10
                         && id[1] == '0' + videoStream % 10 && id[2] == 'd' && id[3] is (byte)'b' or (byte)'c')
                {
                    if (size != 0)
                    {
                        chunkFrames.Add(frameCount);
                        chunkOffsets.Add(body);
                    }
                    frameCount = checked(frameCount + 1);
                }
                p = checked(next + (size & 1));
                if (p > end) throw Invalid();
            }
        }

        private int streamCount;

        private void ReadStream(int start, int end, int stream)
        {
            bool video = false;
            for (int p = start; p < end;)
            {
                if (end - p < 8) throw Invalid();
                int size = checked((int)U32(p + 4)), body = p + 8, next = checked(body + size);
                if (next > end) throw Invalid();
                switch (Id(p))
                {
                    case "strh":
                        if (size < 48) throw Invalid();
                        video = Id(body) == "vids" && videoStream < 0;
                        if (video)
                        {
                            videoStream = stream;
                            scale = U32(body + 20);
                            rate = U32(body + 24);
                        }
                        break;
                    case "strf" when video:
                        if (size < 40 || U32(body) != 40) throw Invalid();
                        width = I32(body + 4);
                        height = I32(body + 8);
                        depth = U16(body + 14);
                        compression = I32(body + 16);
                        if (U16(body + 12) != 1 || width <= 0 || height <= 0 ||
                            !(compression == 0 && depth is 4 or 8 or 16 or 24 or 32 || compression == 1 && depth == 8)) throw Invalid();
                        if (depth <= 8)
                        {
                            int colors = U32(body + 32) == 0 ? 1 << depth : checked((int)U32(body + 32));
                            if (colors > 1 << depth || size - 40 < colors * 4) throw Invalid();
                            palette = data.AsSpan(body + 40, colors * 4).ToArray();
                        }
                        break;
                }
                p = checked(next + (size & 1));
                if (p > end) throw Invalid();
            }
        }

        private string Id(int p) => System.Text.Encoding.ASCII.GetString(data, p, 4);
        private uint U32(int p) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p, 4));
        private int I32(int p) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p, 4));
        private ushort U16(int p) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p, 2));
        private static AnimationClipException Invalid() => new(35752);
    }
}

internal sealed class AnimationClipException(int errorNumber) : Exception
{
    internal int ErrorNumber { get; } = errorNumber;
}
