using CharacterBridge;
using Blend = CharacterBridge.PortraitContract.Blend;

internal static class PortraitContractTests
{
    public static void Run()
    {
        int count = 0;
        if (!RendererCompatibility.OwnsInk("Native", null) || RendererCompatibility.OwnsInk("Auto", "WutheringWaves") ||
            !RendererCompatibility.OwnsInk(null, "WutheringWaves") || RendererCompatibility.OwnsInk(null, null) ||
            !RendererCompatibility.OwnsInk("UnknownProvider", null))
            throw new InvalidDataException("Incorrect brush ownership");
        void Check(string declaration, string tag, int pass, uint crc, Blend mode, bool direct = false, bool old = false)
        {
            var result = PortraitContract.Resolve(declaration, tag, pass, crc);
            if (result.Mode != mode || result.PrivateDirect != direct || result.Historical != old)
                throw new InvalidOperationException($"Portrait contract {declaration}/{tag}/{pass}/{crc:x8}");
            count++;
        }
        void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { count++; return; }
            throw new InvalidOperationException("Invalid composite declaration accepted");
        }
        foreach (var crc in new uint[] { 0x3bb343c2, 0x1c108666, 0x5f1731f5, 0x6dfd0c35, 0x28dd5a80, 0x8c142706 })
        {
            Check(null, "", 1, crc, crc switch {
                0x28dd5a80 => Blend.PremulRGBA, 0x8c142706 => Blend.Private, _ => Blend.PremulRGB
            }, crc == 0x8c142706, true);
            Check("", "", 2, crc, Blend.Private);
            Check(null, "future", 1, crc, Blend.Private);
            Check("Private", "", 1, crc, Blend.Private);
            Check("PremulRGBA", "PremulRGBA", 1, crc, Blend.PremulRGBA);
            Check(null, "PremulRGB", 1, crc, Blend.PremulRGB);
            Check("FilteredRGBA", "EF30", 1, crc, Blend.FilteredRGBA);
            Check(null, "EF30", 1, crc, Blend.FilteredRGBA);
            Check("PrivatePremulRGBA", "PrivatePremulRGBA", 1, crc, Blend.Private, true);
            Check(null, "PrivatePremulRGBA", -1, crc, Blend.Private);
        }
        Check(null, null, 1, 0, Blend.Private);
        Check("PremulRGBA", "PremulRGBA", 1, 123, Blend.PremulRGBA);
        Reject(() => PortraitContract.Resolve("PremulRGB", "PremulRGBA", 1, 0));
        Reject(() => PortraitContract.Resolve("PremulRGB", "", 1, 0x3bb343c2));
        Reject(() => PortraitContract.Resolve("Unknown", "Unknown", 1, 0));
        var spec = PackageContract.Create("Probe01", new[] { "Portrait" });
        var opts = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
        PackageContract Read() => PackageContract.Parse(System.Text.Json.JsonSerializer.Serialize(spec, opts), spec.id);
        spec.portraitComposite = "FilteredRGBA";
        if (Read().portraitComposite != spec.portraitComposite) throw new InvalidDataException("lost declaration");
        spec.portraitComposite = "EF30";
        Reject(() => Read());
        Console.WriteLine($"PORTRAIT CONTRACT PASS cases={count} plus descriptor roundtrip");
    }
}
