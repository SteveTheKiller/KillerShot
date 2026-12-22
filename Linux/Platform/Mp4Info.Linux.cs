using System.Buffers.Binary;

namespace KillerShot.Services;

/// <summary>
/// The frame size and length of an MP4, read from its own header (ISO/IEC 14496-12), where Windows asks
/// its property system. Only the few boxes that hold them are read, so a long recording costs no more.
/// </summary>
internal static class Mp4Info
{
    /// <summary>Zero for what the file does not say, as when it is cut short or no MP4.</summary>
    internal static (int Width, int Height, TimeSpan Duration) Read(string path)
    {
        int width = 0, height = 0;
        var duration = TimeSpan.Zero;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            foreach (var movie in Boxes(file, 0, file.Length, "moov"))
            {
                foreach (var header in Boxes(file, movie.Start, movie.End, "mvhd")) duration = Length(Body(file, header, 32));
                // The picture track is the one with a video media header. Its sample description holds the frame as it was
                // encoded, which is what Windows gives; the track header's size can be a pixel off, for display only.
                foreach (var track in Boxes(file, movie.Start, movie.End, "trak"))
                    foreach (var media in Boxes(file, track.Start, track.End, "mdia"))
                        foreach (var info in Boxes(file, media.Start, media.End, "minf"))
                            if (width == 0 && Boxes(file, info.Start, info.End, "vmhd").Any())
                                foreach (var table in Boxes(file, info.Start, info.End, "stbl"))
                                    foreach (var samples in Boxes(file, table.Start, table.End, "stsd"))
                                        (width, height) = Frame(Body(file, samples, 44));
                break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return (width, height, duration);
    }

    /// <summary>The boxes of one kind between two places in the file, each as where its content starts and ends.</summary>
    private static IEnumerable<(long Start, long End)> Boxes(FileStream file, long at, long end, string kind)
    {
        var head = new byte[16];
        while (end - at >= 8)
        {
            file.Position = at;
            int got = file.ReadAtLeast(head, 16, throwOnEndOfStream: false);
            if (got < 8) yield break;
            long size = BinaryPrimitives.ReadUInt32BigEndian(head);
            int start = 8;
            if (size == 1 && got == 16) (size, start) = (BinaryPrimitives.ReadInt64BigEndian(head.AsSpan(8)), 16);
            else if (size == 0) size = end - at;   // the last box may run to the end
            if (size < start || size > end - at) yield break;
            if (System.Text.Encoding.ASCII.GetString(head, 4, 4) == kind) yield return (at + start, at + size);
            at += size;
        }
    }

    private static byte[] Body(FileStream file, (long Start, long End) box, int most)
    {
        var body = new byte[Math.Min(most, box.End - box.Start)];
        file.Position = box.Start;
        return body[..file.ReadAtLeast(body, body.Length, throwOnEndOfStream: false)];
    }

    // Version 1 has 64-bit times, version 0 has 32-bit ones; the time scale is units a second.
    private static TimeSpan Length(ReadOnlySpan<byte> header)
    {
        bool wide = header.Length > 0 && header[0] == 1;
        if (header.Length < (wide ? 32 : 20)) return TimeSpan.Zero;
        uint scale = BinaryPrimitives.ReadUInt32BigEndian(header[(wide ? 20 : 12)..]);
        ulong units = wide ? BinaryPrimitives.ReadUInt64BigEndian(header[24..]) : BinaryPrimitives.ReadUInt32BigEndian(header[16..]);
        if (scale == 0 || units == (wide ? ulong.MaxValue : uint.MaxValue)) return TimeSpan.Zero;   // all ones: not known
        double seconds = units / (double)scale;
        return seconds < TimeSpan.FromDays(365).TotalSeconds ? TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond)) : TimeSpan.Zero;
    }

    // Eight bytes of version and count, then the first entry, with its width and height 32 bytes in.
    private static (int Width, int Height) Frame(ReadOnlySpan<byte> samples) => samples.Length < 44 ? default
        : (BinaryPrimitives.ReadUInt16BigEndian(samples[40..]), BinaryPrimitives.ReadUInt16BigEndian(samples[42..]));
}
