using System.Text;
using HexIDE.Runtime.Media;

namespace HexIDE.Runtime.Tests;

public class AnimationClipTests
{
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void Uncompressed_DecodesBottomUpRowsAndPadding(int depth)
    {
        byte[] pixels = depth switch
        {
            4 => [0x10, 0, 0, 0, 0x00, 0, 0, 0],
            8 => [1, 0, 0, 0, 0, 0, 0, 0],
            16 => [0, 124, 0, 0, 0, 0, 0, 0],
            24 => [0, 0, 255, 0, 0, 0, 0, 0],
            _ => [0, 0, 255, 7, 0, 0, 0, 9]
        };
        var clip = AnimationClip.Read(Avi(depth, 0, [pixels]));
        clip.Width.Should().Be(1);
        clip.Height.Should().Be(2);
        clip.FrameDuration.Should().Be(TimeSpan.FromSeconds(1.0 / 25));
        clip.FrameCount.Should().Be(1);
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 0, 255, 0, 0, 255, 255);
    }

    [Fact]
    public void Rle8_DecodesRunsLiteralsDeltaAndRetainedPixels()
    {
        var clip = AnimationClip.Read(Avi(8, 1,
            [[0, 3, 1, 0, 1, 0, 0, 0, 3, 1, 0, 1], [0, 2, 1, 0, 1, 1, 0, 1]], width: 3));
        clip.FrameCount.Should().Be(2);
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(
            0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255,
            0, 0, 255, 255, 0, 0, 0, 255, 0, 0, 255, 255);
        clip.Frame(1, TestContext.Current.CancellationToken).ToArray().Should().Equal(
            0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255,
            0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255);
        var sparse = AnimationClip.Read(Avi(8, 1, [[0, 2, 0, 1, 1, 1, 0, 1]]));
        sparse.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 255, 255, 0, 0, 0, 255);
    }

    [Fact]
    public void AudioStreamBeforeVideo_IsIgnored()
    {
        var clip = AnimationClip.Read(Avi(8, 0, [[1, 0, 0, 0, 0, 0, 0, 0]], audio: true));
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 0, 255, 0, 0, 255, 255);
    }

    [Theory]
    [InlineData(4, 2)] // RLE4
    [InlineData(24, 0x64697663)] // cvid
    public void UnsupportedCodec_IsRefused(int depth, int compression)
    {
        Action read = () => AnimationClip.Read(Avi(depth, compression, [[0, 1]]));
        read.Should().Throw<AnimationClipException>().Which.ErrorNumber.Should().Be(35752);
    }

    [Fact]
    public void MissingIndex_UsesMeasuredFreshControlError()
    {
        Action read = () => AnimationClip.Read(Avi(8, 0, [[0, 0, 0, 0, 0, 0, 0, 0]], index: false));
        read.Should().Throw<AnimationClipException>().Which.ErrorNumber.Should().Be(-2147417848);
    }

    [Fact]
    public void NonAvi_IsRefused()
    {
        Action read = () => AnimationClip.Read(Encoding.ASCII.GetBytes("not an AVI file"));
        read.Should().Throw<AnimationClipException>().Which.ErrorNumber.Should().Be(35752);
    }

    [Fact]
    public void TruncatedChunksAndPixels_AreRefused()
    {
        byte[] valid = Avi(8, 0, [[0, 0, 0, 0, 0, 0, 0, 0]]);
        for (int length = 0; length < valid.Length; length++)
        {
            byte[] truncated = valid[..length];
            Action read = () => AnimationClip.Read(truncated);
            read.Should().Throw<AnimationClipException>();
        }
        byte[] nested = Chunk("LIST", Encoding.ASCII.GetBytes("movi"));
        for (int i = 0; i < 100; i++) nested = Chunk("LIST", Join(Encoding.ASCII.GetBytes("rec "), nested));
        byte[] recursive = Chunk("RIFF", Join(Encoding.ASCII.GetBytes("AVI "), nested));
        Action deepLists = () => AnimationClip.Read(recursive);
        deepLists.Should().Throw<AnimationClipException>().Which.ErrorNumber.Should().Be(35752);
    }

    // VB6 SP6 opens and plays a clip whose chunk runs past the frame, or is too short, with no error (#6471, measured).
    // HexIDE decodes a frame as it's shown, so such a chunk ends its own frame's decode, keeping what it wrote, and never
    // throws: it would be thrown from a timer as the clip plays. Each frame here is 1 pixel wide and 2 high, palette entry
    // 0 black and 1 red, and the file's first row is the bottom one.
    [Theory]
    [InlineData("a run past the row's end", 1, new byte[] { 2, 1, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 255, 255 })]
    [InlineData("a delta past the frame", 1, new byte[] { 0, 2, 5, 0, 1, 1, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 })]
    [InlineData("a literal past the row's end", 1, new byte[] { 0, 3, 1, 1, 1, 0, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 255, 255 })]
    [InlineData("a literal cut short", 1, new byte[] { 0, 3, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 })]
    [InlineData("a run on a row below the frame", 1, new byte[] { 0, 0, 0, 0, 1, 1, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 })]
    [InlineData("no end of bitmap", 1, new byte[] { 1, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 255, 255 })]
    [InlineData("an uncompressed frame with no whole row", 0, new byte[] { 1 }, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData("an uncompressed frame with one whole row", 0, new byte[] { 1, 0, 0, 0, 1 }, new byte[] { 0, 0, 0, 0, 0, 0, 255, 255 })]
    public void A_malformed_chunk_ends_its_frame_without_throwing(string _, int compression, byte[] chunk, byte[] frame)
    {
        var clip = AnimationClip.Read(Avi(8, compression, [chunk, compression == 1 ? [1, 1, 0, 0, 1, 1, 0, 1] : [1, 0, 0, 0, 1, 0, 0, 0]]));
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(frame);
        // The frame after it decodes as it would have anyway.
        clip.Frame(1, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 255, 255, 0, 0, 255, 255);
    }

    // A palette can be shorter than its depth allows (biClrUsed), and a chunk can name a colour past its end. That ends
    // the frame's decode too, before anything is written for it. Here the palette has two entries, black and red.
    [Theory]
    [InlineData("an RLE run", 1, new byte[] { 1, 5, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 })]
    [InlineData("an RLE literal", 1, new byte[] { 0, 3, 5, 1, 1, 0, 0, 1 }, new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 })]
    [InlineData("an uncompressed pixel", 0, new byte[] { 5, 0, 0, 0, 1, 0, 0, 0 }, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void A_colour_past_a_short_palette_ends_its_frame_without_throwing(string _, int compression, byte[] chunk, byte[] frame)
    {
        var clip = AnimationClip.Read(Avi(8, compression, [chunk, compression == 1 ? [1, 1, 0, 0, 1, 1, 0, 1] : [1, 0, 0, 0, 1, 0, 0, 0]],
            colours: 2));
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(frame);
        clip.Frame(1, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 255, 255, 0, 0, 255, 255);
    }

    // A clip of random chunks, played forward and back: nothing a chunk holds makes a frame's decode throw.
    [Fact]
    public void Random_chunks_never_throw_from_a_frame()
    {
        var random = new Random(6471);
        var cancel = TestContext.Current.CancellationToken;
        for (int run = 0; run < 3000; run++)
        {
            int compression = random.Next(2), width = random.Next(1, 9);
            var chunks = new byte[random.Next(1, 6)][];
            for (int i = 0; i < chunks.Length; i++)
            {
                chunks[i] = new byte[random.Next(0, 40)];
                random.NextBytes(chunks[i]);
            }
            // Half the clips have a palette of 2 or 3 entries, so a random index often falls past it.
            var clip = AnimationClip.Read(Avi(8, compression, chunks, width: width, colours: random.Next(2) == 0 ? random.Next(2, 4) : 0));
            for (int i = 0; i < clip.FrameCount; i++) clip.Frame(i, cancel);
            clip.Mark(random.Next(clip.FrameCount), cancel);
            for (int i = clip.FrameCount - 1; i >= 0; i--) clip.Frame(i, cancel).Length.Should().Be(width * 2 * 4);
        }
    }

    // Each empty chunk is a frame the same as the one before it, at no cost but its count (#6471). Before, each cost a
    // copy of the whole frame.
    [Fact]
    public void An_empty_chunk_repeats_the_frame_before_it()
    {
        var chunks = new byte[1001][];
        chunks[0] = [0, 2, 0, 1, 1, 1, 0, 1];
        for (int i = 1; i < chunks.Length; i++) chunks[i] = [];
        var clip = AnimationClip.Read(Avi(8, 1, chunks));
        clip.FrameCount.Should().Be(1001);
        clip.Frame(1000, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 255, 255, 0, 0, 0, 255);
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 255, 255, 0, 0, 0, 255);
    }

    // A frame is decoded forward from the one held, so a seek back starts again from frame 0, or from the mark a
    // repeating Play range leaves at its first frame.
    [Fact]
    public void A_seek_back_gives_the_frame_it_names()
    {
        // Four frames over a 1 by 2 picture: the bottom pixel red, then the top red too, then the bottom black, then both.
        byte[][] chunks = [[1, 1, 0, 1], [0, 0, 1, 1, 0, 1], [1, 0, 0, 1], [1, 0, 0, 0, 1, 0, 0, 1]];
        var clip = AnimationClip.Read(Avi(8, 1, chunks));
        byte[][] expected =
        [
            [0, 0, 0, 255, 0, 0, 255, 255], [0, 0, 255, 255, 0, 0, 255, 255],
            [0, 0, 255, 255, 0, 0, 0, 255], [0, 0, 0, 255, 0, 0, 0, 255],
        ];
        var cancel = TestContext.Current.CancellationToken;
        foreach (int i in new[] { 3, 1, 2, 0, 3, 2 }) clip.Frame(i, cancel).ToArray().Should().Equal(expected[i], $"frame {i}");
        clip.Mark(2, cancel);
        foreach (int i in new[] { 3, 2, 3, 1, 2, 0 }) clip.Frame(i, cancel).ToArray().Should().Equal(expected[i], $"frame {i}, marked 2");
    }

    // The decoder observes cancellation after applying a chunk (#6476).
    [Fact]
    public void A_cancelled_seek_leaves_the_clip_at_the_chunk_it_applied()
    {
        byte[][] chunks = [[1, 1, 0, 1], [0, 0, 1, 1, 0, 1], [1, 0, 0, 1], [1, 0, 0, 0, 1, 0, 0, 1]];
        var clip = AnimationClip.Read(Avi(8, 1, chunks));
        var cancelled = new CancellationToken(canceled: true);

        Action seek = () => clip.Frame(3, cancelled);
        seek.Should().Throw<OperationCanceledException>();
        clip.Frame(0, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 0, 255, 0, 0, 255, 255);
        clip.Frame(3, TestContext.Current.CancellationToken).ToArray().Should().Equal(0, 0, 0, 255, 0, 0, 0, 255);
    }

    // HexIDE's own limit on a frame, 2^28 pixels; VB6 plays one of 46000 by 46000 (#6471, measured). The header is
    // refused before anything is allocated for it.
    [Fact]
    public void A_frame_over_2_to_the_28_pixels_is_refused_before_anything_is_allocated()
    {
        Action read = () => AnimationClip.Read(Avi(8, 1, [[0, 1]], width: (1 << 27) + 1));
        read.Should().Throw<AnimationClipException>().Which.ErrorNumber.Should().Be(35752);
    }

    private static byte[] Avi(int depth, int compression, byte[][] frames, int width = 1, bool audio = false, bool index = true,
        int colours = 0)
    {
        byte[] header = new byte[56];
        Encoding.ASCII.GetBytes("vids").CopyTo(header, 0);
        Write(header, 20, 1);
        Write(header, 24, 25);
        Write(header, 32, frames.Length);
        // A palette of colours entries when given (the header's biClrUsed), else the depth's whole palette.
        byte[] format = new byte[40 + (depth <= 8 ? (colours > 0 ? colours : 1 << depth) * 4 : 0)];
        if (colours > 0) Write(format, 32, colours);
        Write(format, 0, 40);
        Write(format, 4, width);
        Write(format, 8, 2);
        format[12] = 1;
        format[14] = (byte)depth;
        Write(format, 16, compression);
        if (depth <= 8) format[46] = 255;
        byte[] video = Chunk("LIST", Join(Encoding.ASCII.GetBytes("strl"), Chunk("strh", header), Chunk("strf", format)));
        byte[] audioHeader = new byte[56];
        Encoding.ASCII.GetBytes("auds").CopyTo(audioHeader, 0);
        byte[] audioStream = audio ? Chunk("LIST", Join(Encoding.ASCII.GetBytes("strl"), Chunk("strh", audioHeader))) : [];
        var movie = new List<byte[]> { Encoding.ASCII.GetBytes("movi") };
        if (audio) movie.Add(Chunk("00wb", [1, 2, 3]));
        var entries = new List<byte[]>();
        int offset = 4;
        foreach (byte[] frame in frames)
        {
            string id = audio ? "01db" : "00db";
            byte[] entry = new byte[16];
            Encoding.ASCII.GetBytes(id).CopyTo(entry, 0);
            Write(entry, 4, 16);
            Write(entry, 8, offset);
            Write(entry, 12, frame.Length);
            entries.Add(entry);
            byte[] chunk = Chunk(id, frame);
            movie.Add(chunk);
            offset += chunk.Length;
        }
        return Chunk("RIFF", Join(Encoding.ASCII.GetBytes("AVI "),
            Chunk("LIST", Join(Encoding.ASCII.GetBytes("hdrl"), audioStream, video)),
            Chunk("LIST", Join(movie.ToArray())), index ? Chunk("idx1", Join(entries.ToArray())) : []));
    }

    private static byte[] Chunk(string id, byte[] body)
    {
        byte[] result = new byte[8 + body.Length + (body.Length & 1)];
        Encoding.ASCII.GetBytes(id).CopyTo(result, 0);
        Write(result, 4, body.Length);
        body.CopyTo(result, 8);
        return result;
    }

    private static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    private static void Write(byte[] data, int offset, int value) =>
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), value);
}
