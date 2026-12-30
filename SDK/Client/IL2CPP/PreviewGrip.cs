using EFT.InventoryLogic;
using UnityEngine;

namespace CharacterBridge {
// Both the hand targets and the visual must use the same factor. Never
// accumulate scale on a pooled transform or move a newly substituted item.
internal static class PreviewGrip {
    internal static HoldMotion Motion(int type, int two, int one, int melee, int throwable, bool operation) =>
        type == melee ? HoldMotion.Melee : type == throwable ? HoldMotion.Throwable :
        type == two || type == one ? operation ? HoldMotion.Inspect : HoldMotion.Firearm : HoldMotion.Shared;

    // MenuPlayerPoser already animates the native body and weapon during an
    // inspect operation. Keep the operation flag for diagnostics, while the
    // custom rig follows the native wrists as a firearm hold. Treating this as
    // a split custom pose moves the support wrist away from the native check
    // animation and leaves the weapon floating for one or more camera passes.
    internal static HoldMotion NativeMotion(int type, int two, int one, int melee, int throwable, bool operation) =>
        operation && type == two ? HoldMotion.Firearm :
        Motion(type, two, one, melee, throwable, operation);

    internal static float Strength(int type, int twoHanded, int oneHanded, float ratio, float setting) =>
        ratio < 1 && (type == twoHanded || type == oneHanded) ? setting : 0;

    // Keep weapon classification identical for the native player and menu
    // preview paths. A Pistol is also a Weapon, so check the one-handed
    // subtype before the general firearm category.
    internal static int WeaponType(Item item, int twoHanded, int oneHanded, int throwable) {
        if (item == null) return -1;
        if (item.TryCast<Pistol>() != null) return oneHanded;
        if (item.TryCast<ThrowWeap>() != null) return throwable;
        if (item.TryCast<Weapon>() != null) return twoHanded;
        return -1;
    }
}

// Both preview and live equipment must verify the target again at render time.
// Never follow an item into a new owner, a weapon camera or a pooled assembly.
internal static class HeldGrip {
    internal static bool Apply(RenderOffset offset, Camera camera, Rig rig, Transform sampled, Transform parent, Transform current) {
        if (!camera || !sampled || sampled != current || current.parent != parent || !current.gameObject.activeInHierarchy ||
            camera.transform.IsChildOf(current) || rig.Anchor.IsChildOf(current) || !rig.MatchesGrip(current)) return false;
        float scale = Mathf.Lerp(1, rig.ItemScale, rig.P.ik);
        if (rig.HasItemRotation)
            offset.ApplyGrip(camera, current, rig.LocalGripPoint, rig.DisplayGripPoint, rig.ItemRotation, scale);
        else
            offset.Apply(camera, current, rig.ItemOffset, rig.ItemPivot, scale);
        return true;
    }
}
}
