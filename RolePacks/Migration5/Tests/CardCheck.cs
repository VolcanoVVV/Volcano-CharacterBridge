using System;
using System.IO;
using System.Text.RegularExpressions;
using CharacterBridge;
using UnityEditor;
using UnityEngine;

public static class CardCheck
{
    public static void Bake()
    {
        var input = Environment.GetEnvironmentVariable("CB_CARD_INPUT");
        var output = Environment.GetEnvironmentVariable("CB_CARD_OUTPUT");
        var ids = Environment.GetEnvironmentVariable("CB_CARD_IDS").Split(',');
        foreach (var id in ids)
        {
            if (!Regex.IsMatch(id, @"\A[A-Za-z][A-Za-z0-9]{1,29}\z"))
                throw new InvalidDataException("Unexpected ID " + id);
            string source = Path.Combine(input, "Volcano-" + id, "bundles", "characterbridge",
                                         id.ToLowerInvariant() + ".bundle");
            var dest = Path.Combine(output, "volcano_" + id.ToLowerInvariant());
            RoleCardBaker.Bake(id, source, dest);
            foreach (var part in new[] { "head", "top", "bottom" })
            {
                var card = new PreviewCardTexture(File.ReadAllBytes(Path.Combine(dest, part + ".png")));
                var sprite = card.Sprite;
                var texture = sprite.texture;
                try
                {
                    if (!card.Alive || sprite.rect.size != new Vector2(512, 512) ||
                        sprite.pivot != new Vector2(256, 256) || sprite.vertices.Length != 4 ||
                        texture.isReadable || texture.mipmapCount < 2 || texture.wrapMode != TextureWrapMode.Clamp)
                        throw new InvalidDataException("Sprite load failed " + id + "/" + part);
                }
                finally { card.Dispose(); }
                if (card.Alive || sprite || texture) throw new InvalidDataException("Sprite leaked " + id + "/" + part);
            }
            Debug.Log("CARD DECODE PASS " + id);
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        Debug.Log("CARD BATCH PASS " + ids.Length);
    }
}
