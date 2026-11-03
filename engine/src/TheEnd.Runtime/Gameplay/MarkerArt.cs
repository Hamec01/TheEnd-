using System.Buffers.Binary;
using System.IO.Compression;

namespace TheEnd.Runtime.Gameplay;

/// <summary>Built-in placeholder art (arena ring, spawn, NPC) so gameplay can be laid out before final art exists.</summary>
public static class MarkerArt
{
    public static readonly string[] Kinds = ["arena", "spawn", "npc", "enemy"];

    public static byte[] Png(string kind)
    {
        const int size = 128;
        var rgba = new byte[size * size * 4];
        void Put(int x, int y, (byte R, byte G, byte B, byte A) c)
        {
            if (x < 0 || y < 0 || x >= size || y >= size) return;
            var i = (y * size + x) * 4; rgba[i] = c.R; rgba[i + 1] = c.G; rgba[i + 2] = c.B; rgba[i + 3] = c.A;
        }
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                double dx = x - 63.5, dy = y - 63.5, r = Math.Sqrt(dx * dx + dy * dy);
                switch (kind)
                {
                    case "arena":
                        if (r is > 56 and < 63) Put(x, y, (214, 160, 72, 255));
                        else if (r < 56) Put(x, y, (150, 112, 64, 70));
                        if (Math.Abs(dx) < 3 && r < 20 || Math.Abs(dy) < 3 && r < 20) Put(x, y, (230, 200, 120, 220));
                        break;
                    case "spawn":
                        if (r is > 40 and < 50) Put(x, y, (96, 200, 250, 230));
                        if (Math.Abs(dx) + Math.Abs(dy) < 26) Put(x, y, (190, 235, 255, 240));
                        break;
                    default:
                        // Standing token: head and body, bottom-centre pivot like characters.
                        var color = kind == "enemy" ? ((byte)200, (byte)60, (byte)60, (byte)255) : ((byte)80, (byte)180, (byte)110, (byte)255);
                        var head = Math.Sqrt(dx * dx + Math.Pow(y - 34, 2)) < 20;
                        var body = y is > 56 and < 124 && Math.Abs(dx) < 30 - (124 - y) * .12;
                        if (head || body) Put(x, y, color);
                        break;
                }
            }
        return Encode(size, size, rgba);
    }

    private static byte[] Encode(int width, int height, byte[] rgba)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            for (var y = 0; y < height; y++) { z.WriteByte(0); z.Write(rgba, y * width * 4, width * 4); }
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width); BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = 6;
        Chunk(png, "IHDR", header); Chunk(png, "IDAT", raw.ToArray()); Chunk(png, "IEND", []);
        return png.ToArray();
    }
    private static void Chunk(Stream stream, string type, byte[] data)
    {
        var buffer = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length); stream.Write(buffer);
        var body = new byte[4 + data.Length]; System.Text.Encoding.ASCII.GetBytes(type, body); data.CopyTo(body, 4);
        stream.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc(body)); stream.Write(buffer);
    }
    private static uint Crc(byte[] bytes)
    {
        var crc = 0xffffffffu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xedb88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }
}
