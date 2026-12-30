using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CharacterBridge {
// A one-shot head camera has no display rig to remove scale inherited from
// the host skeleton. Only substitute the head reference for this render.
// Do not write to the shared animator, the bind poses or the character mesh.
internal sealed class PreviewHeadShape : IDisposable {
    readonly SkinnedMeshRenderer skin;
    readonly Transform driver;
    readonly int slot;
    Transform proxy;
    bool installed;

    PreviewHeadShape(SkinnedMeshRenderer skin, Transform driver, int slot) {
        this.skin = skin;
        this.driver = driver;
        this.slot = slot;
    }

    internal static PreviewHeadShape Find(SkinnedMeshRenderer skin) {
        var bones = skin.bones;
        for (int i = 0; i < bones.Length; ++i) {
            var bone = bones[i];
            if (bone && bone.name == "Base HumanHead")
                return new PreviewHeadShape(skin, bone, i);
        }
        return null;
    }

    // Median axis length preserves a uniform preview zoom even when one
    // animated axis was stretched. Reject mirrored, collapsed or invalid poses.
    internal static bool Stretched(Matrix4x4 matrix, out float size) {
        size = 0;
        var x = (Vector3)matrix.GetColumn(0);
        var y = (Vector3)matrix.GetColumn(1);
        var z = (Vector3)matrix.GetColumn(2);
        float a = x.magnitude, b = y.magnitude, c = z.magnitude;
        float min = Mathf.Min(a, Mathf.Min(b, c)), max = Mathf.Max(a, Mathf.Max(b, c));
        if (!(min > .0001f && max < 1000f && Vector3.Dot(Vector3.Cross(x, y), z) > .01f * a * b * c))
            return false;
        size = a + b + c - min - max;
        const float tolerance = .005f;
        return max - min > size * tolerance || Mathf.Abs(Vector3.Dot(x, y)) > a * b * tolerance ||
            Mathf.Abs(Vector3.Dot(x, z)) > a * c * tolerance || Mathf.Abs(Vector3.Dot(y, z)) > b * c * tolerance;
    }

    internal bool Apply() {
        if (installed || !skin || !driver || !Stretched(driver.localToWorldMatrix, out float size)) return false;
        var current = skin.bones;
        if (slot >= current.Length || current[slot] != driver) return false;
        if (!proxy) {
            var go = new GameObject("CB Head Preview") { hideFlags = HideFlags.HideAndDontSave };
            proxy = go.transform;
        }
        proxy.SetPositionAndRotation(driver.position, driver.rotation);
        proxy.localScale = Vector3.one * size;
        current[slot] = proxy;
        skin.bones = current;
        installed = true;
        return true;
    }

    internal void Restore() {
        if (!installed) return;
        installed = false;
        if (!skin || !proxy) return;
        var current = skin.bones;
        // The icon pool may already have rebound some or all of the array.
        if (slot >= current.Length || current[slot] != proxy) return;
        current[slot] = driver;
        skin.bones = current;
    }

    public void Dispose() {
        try { Restore(); }
        finally {
            if (proxy) {
                if (Application.isPlaying) Object.Destroy(proxy.gameObject);
                else Object.DestroyImmediate(proxy.gameObject);
            }
            proxy = null;
        }
    }
}
}
