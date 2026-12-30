using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
// Hidden host clothing must not suspend the animator that supplies our bone
// transforms. A pooled view may briefly serve two rigs during a wardrobe swap.
internal sealed class PreviewAnimator : System.IDisposable {
    sealed class Lease {
        internal AnimatorCullingMode original;
        internal int users;
    }
    static readonly Dictionary<Animator, Lease> active = new();
    Animator current;
    internal Animator Current => current;

    // Sample the final animator parameters together with the host's wrists.
    // The first idle event may leave the operation active, and a start
    // callback can already have returned to idle by the time it exits.
    internal static void Read(Animator animator, int typeKey, int operationKey, out int type, out bool moving, bool readOperation = true) {
        type = -1;
        moving = false;
        if (!animator || !animator.isInitialized) return;
        type = animator.GetInteger(typeKey);
        moving = readOperation && animator.GetBool(operationKey);
    }

    internal void Bind(Animator animator) {
        if (current && current == animator) return;
        Dispose();
        if (!animator) return;
        if (!active.TryGetValue(animator, out var lease)) {
            lease = new Lease { original = animator.cullingMode };
            if (lease.original != AnimatorCullingMode.AlwaysAnimate)
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            active.Add(animator, lease);
        }
        current = animator;
        lease.users++;
    }
    public void Dispose() {
        var animator = current;
        current = null;
        if (ReferenceEquals(animator, null) || !active.TryGetValue(animator, out var lease) || --lease.users != 0) return;
        active.Remove(animator);
        if (animator && lease.original != AnimatorCullingMode.AlwaysAnimate && animator.cullingMode == AnimatorCullingMode.AlwaysAnimate)
            animator.cullingMode = lease.original;
    }
}
}
