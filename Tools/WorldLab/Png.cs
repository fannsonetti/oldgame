using System; using System.IO; using System.IO.Compression; using UnityEngine;

/// <summary>Writes rows from the south, as textures store them, to a PNG file.</summary>
static class Png
{
    static readonly uint[] table = Table();
    static uint[] Table() { var t = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; t[n] = c; } return t; }

    public static void Save(string path, Color32[] px, int w, int h)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        using var f = File.Create(path); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var head = new byte[13]; Big(head, 0, w); Big(head, 4, h); head[8] = 8; head[9] = 2; Chunk(f, "IHDR", head);
        using var m = new MemoryStream();
        using (var z = new ZLibStream(m, System.IO.Compression.CompressionLevel.Fastest, true))
            for (int y = h - 1; y >= 0; y--) { var row = new byte[1 + w * 3]; for (int x = 0; x < w; x++) { var c = px[y * w + x]; row[1 + x * 3] = c.r; row[2 + x * 3] = c.g; row[3 + x * 3] = c.b; } z.Write(row); }
        Chunk(f, "IDAT", m.ToArray()); Chunk(f, "IEND", new byte[0]);
    }
    static void Big(byte[] b, int at, int v) { for (int k = 0; k < 4; k++) b[at + k] = (byte)(v >> 24 - 8 * k); }
    static void Chunk(Stream f, string type, byte[] data)
    {
        var b = new byte[data.Length + 12]; Big(b, 0, data.Length); for (int k = 0; k < 4; k++) b[4 + k] = (byte)type[k]; data.CopyTo(b, 8);
        uint c = 0xFFFFFFFF; for (int k = 4; k < b.Length - 4; k++) c = table[(c ^ b[k]) & 255] ^ c >> 8; Big(b, b.Length - 4, (int)~c); f.Write(b);
    }
}
