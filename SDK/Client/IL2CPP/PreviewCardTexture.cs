using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge {
// One immutable sprite per displayed role/slot. Never put these objects in
// EFT's disk or memory caches, whose cleanup destroys their backing textures.
internal sealed class PreviewCardTexture : IDisposable {
    Texture2D texture;
    internal Sprite Sprite { get; private set; }

    internal PreviewCardTexture(byte[] png) {
        try {
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            texture.hideFlags = HideFlags.HideAndDontSave;
#if CB_IL2CPP
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> data = png;
#else
            var data = png;
#endif
            if (!ImageConversion.LoadImage(texture, data, true) || texture.width != 512 || texture.height != 512)
                throw new InvalidDataException("Rejected preview texture");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            Sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, 512, 512),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            if (!Sprite) throw new InvalidDataException("Missing preview sprite");
            Sprite.hideFlags = HideFlags.HideAndDontSave;
        } catch { Dispose(); throw; }
    }

    internal bool Alive => Sprite && texture;

    static void Release(Object value) {
        if (!value) return;
        if (Application.isPlaying) Object.Destroy(value);
        else Object.DestroyImmediate(value);
    }

    public void Dispose() {
        Release(Sprite);
        Release(texture);
        Sprite = null;
        texture = null;
    }
}
}
