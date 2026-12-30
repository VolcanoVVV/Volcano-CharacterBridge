using CharacterBridge;
using System.Security.Cryptography;
using System.Text;

static class PreviewCardTests
{
    static readonly string[] Names = ["head", "top", "bottom"];

    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Preview cards: " + what);
    }

    internal static void Installed(string plugin, string key, uint crc)
    {
        var unique = new HashSet<string>();
        foreach (var part in Names)
        {
            var png = PreviewCardFile.Read(plugin, key, crc, part);
            Check(png is { Length: > 100 } && unique.Add(Convert.ToHexString(SHA256.HashData(png))), key + "/" + part);
        }
    }

    internal static void Run(string plugin)
    {
        const string key = "characterbridge/test1.bundle";
        foreach (var part in Names)
        {
            Check(PreviewCardFile.Part(PreviewCardFile.Native, part) == null, "native");
            Check(PreviewCardFile.Part(PreviewCardFile.Parts, part) == part, "individual");
            Check(PreviewCardFile.Part(PreviewCardFile.Face, part) == "head", "portrait");
            Check(PreviewCardFile.Read(plugin, key, 0, part) == null, "optional");
            foreach (var expected in Names)
                Check(PreviewIconKey.Role("volcano_test1/" + part + ".bundle", expected)
                      == (part == expected ? key : null), "slot mismatch");
        }
        foreach (var invalid in new[] { null, "hands", "Head", "../top", "", "head/../top" })
        {
            Check(PreviewCardFile.Part(PreviewCardFile.Face, invalid) == null, "invalid slot");
            Check(PreviewIconKey.Role("volcano_test1/" + invalid + ".bundle", invalid) == null, "path traversal");
        }
        string folder = Directory.CreateDirectory(Path.Combine(plugin, "Portraits", "volcano_test1")).FullName;
        // Only the managed envelope is tested here. The editor checks full PNG
        // decoding, sprite ownership, pixel coverage, mip levels and teardown.
        byte[] data = [137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,0,2,0,0,0,2,0,8,6,0,0,0,1];
        void Save()
        {
            File.WriteAllBytes(Path.Combine(folder, "head.png"), data);
            string digest = Convert.ToHexString(SHA256.HashData(data));
            File.WriteAllText(Path.Combine(folder, "cards.txt"),
                $"CB1 test1 01234567\n{digest}  head.png\n{digest}  top.png\n{digest}  bottom.png\n", Encoding.ASCII);
        }
        const uint crc = 0x1234567;
        void Reject(uint claim, string reason)
        {
            try { PreviewCardFile.Read(plugin, key, claim, "head"); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted invalid preview " + reason);
        }
        Save();
        Check(data.SequenceEqual(PreviewCardFile.Read(plugin, key, crc, "head")), "valid envelope");
        Reject(0x7654321, "different role version");
        data[^1]++;
        File.WriteAllBytes(Path.Combine(folder, "head.png"), data);
        Reject(crc, "tampered");
        data[18] = 4;
        Save();
        Reject(crc, "wrong dimensions");
        Array.Resize(ref data, 2 * 1024 * 1024 + 1);
        Save();
        Reject(crc, "oversize");
        File.Delete(Path.Combine(folder, "head.png"));
        File.Delete(Path.Combine(folder, "cards.txt"));
        Directory.Delete(folder);
        Directory.Delete(Path.Combine(plugin, "Portraits"));
        Console.WriteLine("PASS optional slot cards, native fallback, avatar CRC, digest and image bounds");
    }
}
