using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CharacterBridge;

// Optional local art. Paths and dimensions are fixed by the client. Neither the
// SPT catalog nor the index supplies file names, URLs or executable content.
internal static class PreviewCardFile
{
    internal const string Parts = "部位特写", Face = "统一头像", Native = "游戏原生";

    internal static string Part(string mode, string part) =>
        part is "head" or "top" or "bottom" ? mode switch
        {
            Parts => part,
            Face => "head",
            _ => null
        } : null;

    internal static byte[] Read(string pluginDir, string key, uint crc, string part)
    {
        if (key == null || !RoleDiscovery.RoleKey(key) || Part(Parts, part) == null)
            throw new ArgumentException("Invalid preview owner or slot");
        string stem = key["characterbridge/".Length..^".bundle".Length];
        string root = Path.Combine(pluginDir, "Portraits");
        string folder = Path.Combine(root, "volcano_" + stem);
        if (!Directory.Exists(folder)) return null;
        Plain(root);
        Plain(folder);
        string filename = part + ".png";
        string[] rows = Encoding.ASCII.GetString(Bytes(Path.Combine(folder, "cards.txt"), 512))
            .Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        if (rows.Length != 4 || rows[0] != $"CB1 {stem} {crc:X8}")
            throw new InvalidDataException("Preview and avatar version differ");
        int slot = part switch { "head" => 1, "top" => 2, _ => 3 };
        byte[] png = Bytes(Path.Combine(folder, filename), 2 * 1024 * 1024);
        if (rows[slot] != Convert.ToHexString(SHA256.HashData(png)) + "  " + filename)
            throw new InvalidDataException("Preview checksum mismatch");
        // Only the baker's square 8-bit RGBA format is accepted before Unity
        // allocates the native texture. The decoder checks the complete stream.
        ReadOnlySpan<byte> header = [137,80,78,71,13,10,26,10, 0,0,0,13,73,72,68,82,
                                     0,0,2,0, 0,0,2,0, 8,6,0,0,0];
        if (!png.AsSpan().StartsWith(header))
            throw new InvalidDataException("Expected a square 512 px RGBA preview");
        return png;
    }

    static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Linked preview path");
    }

    static byte[] Bytes(string file, int max)
    {
        Plain(file);
        using var stream = File.OpenRead(file);
        if (stream.Length <= 0 || stream.Length > max) throw new InvalidDataException("Invalid preview size");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
