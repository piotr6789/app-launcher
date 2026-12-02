namespace AppLauncher.App.Tests;

/// <summary>
/// A small animated-GIF encoder (GIF89a, one adaptive 256-colour palette for all frames, LZW), so the
/// README animation can be produced from the headless renders without installing any tool.
/// Frames are raw BGRA pixels of equal size.
/// </summary>
internal static class GifWriter
{
    public static void Write(string path, IReadOnlyList<byte[]> frames, int width, int height, int delayHundredths)
    {
        var palette = BuildPalette(frames);
        var lookup = BuildLookup(palette);

        using var stream = File.Create(path);
        stream.Write("GIF89a"u8);
        WriteShort(stream, width);
        WriteShort(stream, height);
        stream.WriteByte(0xF7); // global colour table, 256 entries
        stream.WriteByte(0);
        stream.WriteByte(0);
        foreach (var (r, g, b) in palette)
        {
            stream.WriteByte(r);
            stream.WriteByte(g);
            stream.WriteByte(b);
        }

        // Netscape extension: loop forever.
        stream.Write(new byte[] { 0x21, 0xFF, 0x0B });
        stream.Write("NETSCAPE2.0"u8);
        stream.Write(new byte[] { 0x03, 0x01, 0x00, 0x00, 0x00 });

        foreach (var frame in frames)
        {
            stream.Write(new byte[] { 0x21, 0xF9, 0x04, 0x04 });
            WriteShort(stream, delayHundredths);
            stream.Write(new byte[] { 0x00, 0x00 });

            stream.WriteByte(0x2C);
            WriteShort(stream, 0);
            WriteShort(stream, 0);
            WriteShort(stream, width);
            WriteShort(stream, height);
            stream.WriteByte(0);

            var indices = new byte[width * height];
            for (var i = 0; i < indices.Length; i++)
            {
                // 4x4 ordered dither hides the banding of soft gradients that 256 colours cannot show.
                var noise = (Bayer[((i / width % 4) * 4) + (i % width % 4)] - 8) / 2;
                indices[i] = lookup[Key(Clamp(frame[(i * 4) + 2] + noise), Clamp(frame[(i * 4) + 1] + noise), Clamp(frame[i * 4] + noise))];
            }

            stream.WriteByte(8);
            WriteBlocks(stream, Lzw(indices));
        }

        stream.WriteByte(0x3B);
    }

    private static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private static int Key(byte r, byte g, byte b) => ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);

    private static void WriteShort(Stream stream, int value)
    {
        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)((value >> 8) & 0xFF));
    }

    private static void WriteBlocks(Stream stream, byte[] data)
    {
        for (var offset = 0; offset < data.Length; offset += 255)
        {
            var count = Math.Min(255, data.Length - offset);
            stream.WriteByte((byte)count);
            stream.Write(data, offset, count);
        }

        stream.WriteByte(0);
    }

    // ---- palette: median cut over a 15-bit colour histogram of all frames

    private static List<(byte R, byte G, byte B)> BuildPalette(IReadOnlyList<byte[]> frames)
    {
        var histogram = new long[32768];
        foreach (var frame in frames)
        {
            for (var i = 0; i < frame.Length; i += 4)
            {
                histogram[Key(frame[i + 2], frame[i + 1], frame[i])]++;
            }
        }

        var boxes = new List<List<int>> { Enumerable.Range(0, 32768).Where(k => histogram[k] > 0).ToList() };
        while (boxes.Count < 256)
        {
            var splittable = boxes.Where(b => b.Count > 1).ToList();
            if (splittable.Count == 0)
            {
                break;
            }

            var box = splittable.MaxBy(b => b.Sum(k => histogram[k]))!;
            var channel = WidestChannel(box);
            var sorted = box.OrderBy(k => Channel(k, channel)).ToList();
            var half = sorted.Sum(k => histogram[k]) / 2;
            long running = 0;
            var cut = 1;
            for (var i = 0; i < sorted.Count - 1; i++)
            {
                running += histogram[sorted[i]];
                cut = i + 1;
                if (running >= half)
                {
                    break;
                }
            }

            boxes.Remove(box);
            boxes.Add(sorted.Take(cut).ToList());
            boxes.Add(sorted.Skip(cut).ToList());
        }

        var palette = boxes.Select(box =>
        {
            var total = (double)box.Sum(k => histogram[k]);
            byte Avg(int channel) => (byte)Math.Round(box.Sum(k => Channel(k, channel) * (double)histogram[k]) / total * 255 / 31);
            return (Avg(0), Avg(1), Avg(2));
        }).ToList();

        while (palette.Count < 256)
        {
            palette.Add((0, 0, 0));
        }

        return palette;
    }

    private static int Channel(int key, int channel) => channel switch
    {
        0 => (key >> 10) & 31,
        1 => (key >> 5) & 31,
        _ => key & 31,
    };

    private static int WidestChannel(List<int> box)
    {
        var best = 0;
        var bestRange = -1;
        for (var channel = 0; channel < 3; channel++)
        {
            var min = box.Min(k => Channel(k, channel));
            var max = box.Max(k => Channel(k, channel));
            if (max - min > bestRange)
            {
                bestRange = max - min;
                best = channel;
            }
        }

        return best;
    }

    private static byte[] BuildLookup(List<(byte R, byte G, byte B)> palette)
    {
        var lookup = new byte[32768];
        for (var key = 0; key < 32768; key++)
        {
            int r = ((key >> 10) & 31) * 255 / 31;
            int g = ((key >> 5) & 31) * 255 / 31;
            int b = (key & 31) * 255 / 31;
            var bestIndex = 0;
            var bestDistance = int.MaxValue;
            for (var i = 0; i < palette.Count; i++)
            {
                var dr = r - palette[i].R;
                var dg = g - palette[i].G;
                var db = b - palette[i].B;
                var distance = (dr * dr) + (dg * dg) + (db * db);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            lookup[key] = (byte)bestIndex;
        }

        return lookup;
    }

    // ---- LZW (variable code size 9..12, clear when the table is full)

    private static byte[] Lzw(byte[] indices)
    {
        const int clear = 256;
        const int end = 257;
        var output = new MemoryStream();
        var buffer = 0;
        var bits = 0;
        var codeSize = 9;
        var next = 258;
        var table = new Dictionary<int, int>();

        void Emit(int code)
        {
            buffer |= code << bits;
            bits += codeSize;
            while (bits >= 8)
            {
                output.WriteByte((byte)(buffer & 0xFF));
                buffer >>= 8;
                bits -= 8;
            }

            if (next > (1 << codeSize) - 1 && codeSize < 12)
            {
                codeSize++;
            }
        }

        Emit(clear);
        int prefix = indices[0];
        for (var i = 1; i < indices.Length; i++)
        {
            int symbol = indices[i];
            var key = (prefix << 8) | symbol;
            if (table.TryGetValue(key, out var known))
            {
                prefix = known;
                continue;
            }

            Emit(prefix);
            if (next < 4096)
            {
                table[key] = next++;
            }
            else
            {
                Emit(clear);
                table.Clear();
                next = 258;
                codeSize = 9;
            }

            prefix = symbol;
        }

        Emit(prefix);
        Emit(end);
        if (bits > 0)
        {
            output.WriteByte((byte)(buffer & 0xFF));
        }

        return output.ToArray();
    }
}
