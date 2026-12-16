namespace TheEnd.Runtime.Library;

/// <summary>
/// Packs a picture into the block format every video card reads directly (DXT1 without transparency, DXT5 with it): an eighth or
/// a quarter of the memory, and less to move when drawing. Each 4×4 block keeps two colours and mixes of them.
/// </summary>
public static class TextureBlocks
{
    /// <summary>True when every pixel is opaque, so the smaller format is enough.</summary>
    public static bool Opaque(ReadOnlySpan<byte> rgba) { for (var i = 3; i < rgba.Length; i += 4) if (rgba[i] != 255) return false; return true; }

    /// <summary>Square picture, straight alpha → its blocks, row by row. Sizes under 4 still take one block.</summary>
    public static byte[] Pack(ReadOnlySpan<byte> rgba, int size, bool alpha) => Pack(rgba, size, size, alpha);
    /// <summary>The same for the upper part of the picture only.</summary>
    public static byte[] Pack(ReadOnlySpan<byte> rgba, int size, int height, bool alpha)
    {
        int blocks = Math.Max(1, (size + 3) / 4), down = Math.Max(1, (height + 3) / 4); var step = alpha ? 16 : 8; var output = new byte[blocks * down * step];
        Span<byte> pixels = stackalloc byte[64];
        for (var by = 0; by < down; by++)
            for (var bx = 0; bx < blocks; bx++)
            {
                for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++)
                    rgba.Slice((Math.Min(size - 1, by * 4 + y) * size + Math.Min(size - 1, bx * 4 + x)) * 4, 4).CopyTo(pixels[((y * 4 + x) * 4)..]);
                var target = output.AsSpan((by * blocks + bx) * step, step);
                if (alpha) { PackAlpha(pixels, target); target = target[8..]; }
                PackColour(pixels, target, alpha);
            }
        return output;
    }

    /// <summary>The picture a video card shows for these blocks (for checks).</summary>
    public static byte[] Unpack(ReadOnlySpan<byte> data, int size, bool alpha)
    {
        var blocks = Math.Max(1, (size + 3) / 4); var step = alpha ? 16 : 8; var output = new byte[size * size * 4];
        Span<int> palette = stackalloc int[12]; Span<int> alphas = stackalloc int[8];
        for (var block = 0; block < blocks * blocks; block++)
        {
            var source = data.Slice(block * step, step); ulong alphaBits = 0;
            if (alpha) { AlphaPalette(source[0], source[1], alphas); for (var i = 0; i < 6; i++) alphaBits |= (ulong)source[2 + i] << (8 * i); source = source[8..]; }
            Palette((ushort)(source[0] | source[1] << 8), (ushort)(source[2] | source[3] << 8), palette);
            var bits = (uint)(source[4] | source[5] << 8 | source[6] << 16 | source[7] << 24);
            for (var i = 0; i < 16; i++)
            {
                int x = block % blocks * 4 + i % 4, y = block / blocks * 4 + i / 4; if (x >= size || y >= size) continue;
                var p = (int)(bits >> (i * 2) & 3) * 3; var o = (y * size + x) * 4;
                output[o] = (byte)palette[p]; output[o + 1] = (byte)palette[p + 1]; output[o + 2] = (byte)palette[p + 2];
                output[o + 3] = alpha ? (byte)alphas[(int)(alphaBits >> (i * 3) & 7)] : (byte)255;
            }
        }
        return output;
    }

    private static void PackColour(ReadOnlySpan<byte> p, Span<byte> target, bool alpha)
    {
        // The line through the colours along which they differ most; fully transparent pixels have no colour of their own.
        double mr = 0, mg = 0, mb = 0; var n = 0;
        for (var i = 0; i < 64; i += 4) if (p[i + 3] > 0) { mr += p[i]; mg += p[i + 1]; mb += p[i + 2]; n++; }
        if (n == 0) { target.Clear(); return; }
        mr /= n; mg /= n; mb /= n; double rr = 0, rg = 0, rb = 0, gg = 0, gb = 0, bb = 0;
        for (var i = 0; i < 64; i += 4)
        {
            if (p[i + 3] == 0) continue; double r = p[i] - mr, g = p[i + 1] - mg, b = p[i + 2] - mb;
            rr += r * r; rg += r * g; rb += r * b; gg += g * g; gb += g * b; bb += b * b;
        }
        double ax = .5, ay = .6, az = .4;
        for (var k = 0; k < 4; k++)
        {
            double x = rr * ax + rg * ay + rb * az, y = rg * ax + gg * ay + gb * az, z = rb * ax + gb * ay + bb * az; var length = Math.Sqrt(x * x + y * y + z * z);
            if (length < 1e-6) break; ax = x / length; ay = y / length; az = z / length;
        }
        double low = double.MaxValue, high = double.MinValue;
        for (var i = 0; i < 64; i += 4) if (p[i + 3] > 0) { var t = (p[i] - mr) * ax + (p[i + 1] - mg) * ay + (p[i + 2] - mb) * az; low = Math.Min(low, t); high = Math.Max(high, t); }
        var inset = (high - low) / 24; low += inset; high -= inset; // the ends are rarely met exactly: a little inside is closer on average
        ushort c0 = To565(mr + ax * high, mg + ay * high, mb + az * high), c1 = To565(mr + ax * low, mg + ay * low, mb + az * low);
        if (c0 < c1) (c0, c1) = (c1, c0); // this order means four colours and no transparency
        target[0] = (byte)c0; target[1] = (byte)(c0 >> 8); target[2] = (byte)c1; target[3] = (byte)(c1 >> 8);
        uint bits = 0;
        if (c0 != c1)
        {
            Span<int> palette = stackalloc int[12]; Palette(c0, c1, palette);
            for (var i = 0; i < 16; i++)
            {
                int best = 0, least = int.MaxValue;
                for (var k = 0; k < 4; k++) { int r = p[i * 4] - palette[k * 3], g = p[i * 4 + 1] - palette[k * 3 + 1], b = p[i * 4 + 2] - palette[k * 3 + 2]; var d = r * r + g * g + b * b; if (d < least) { least = d; best = k; } }
                bits |= (uint)best << (i * 2);
            }
        }
        for (var i = 0; i < 4; i++) target[4 + i] = (byte)(bits >> (8 * i));
    }
    private static ushort To565(double r, double g, double b) =>
        (ushort)((int)Math.Clamp(Math.Round(r * 31 / 255), 0, 31) << 11 | (int)Math.Clamp(Math.Round(g * 63 / 255), 0, 63) << 5 | (int)Math.Clamp(Math.Round(b * 31 / 255), 0, 31));
    private static void Palette(ushort c0, ushort c1, Span<int> palette)
    {
        for (var k = 0; k < 2; k++)
        {
            var c = k == 0 ? c0 : c1; int r = c >> 11, g = c >> 5 & 63, b = c & 31;
            palette[k * 3] = r << 3 | r >> 2; palette[k * 3 + 1] = g << 2 | g >> 4; palette[k * 3 + 2] = b << 3 | b >> 2;
        }
        for (var i = 0; i < 3; i++) { palette[6 + i] = (palette[i] * 2 + palette[3 + i]) / 3; palette[9 + i] = (palette[i] + palette[3 + i] * 2) / 3; }
    }

    private static void PackAlpha(ReadOnlySpan<byte> p, Span<byte> target)
    {
        byte high = 0, low = 255; for (var i = 3; i < 64; i += 4) { high = Math.Max(high, p[i]); low = Math.Min(low, p[i]); }
        target[0] = high; target[1] = low; ulong bits = 0;
        if (high != low)
        {
            Span<int> alphas = stackalloc int[8]; AlphaPalette(high, low, alphas);
            for (var i = 0; i < 16; i++)
            {
                int best = 0, least = 256; for (var k = 0; k < 8; k++) { var d = Math.Abs(p[i * 4 + 3] - alphas[k]); if (d < least) { least = d; best = k; } }
                bits |= (ulong)best << (i * 3);
            }
        }
        for (var i = 0; i < 6; i++) target[2 + i] = (byte)(bits >> (8 * i));
    }
    private static void AlphaPalette(int a0, int a1, Span<int> alphas)
    {
        alphas[0] = a0; alphas[1] = a1;
        if (a0 > a1) for (var i = 1; i < 7; i++) alphas[i + 1] = ((7 - i) * a0 + i * a1) / 7;
        else { for (var i = 1; i < 5; i++) alphas[i + 1] = ((5 - i) * a0 + i * a1) / 5; alphas[6] = 0; alphas[7] = 255; }
    }
}
