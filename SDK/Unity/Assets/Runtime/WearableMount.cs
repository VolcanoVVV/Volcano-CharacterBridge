using UnityEngine;
namespace CharacterBridge {
// Optional integration for visual clothing outside the game's slot system.
// Place this component on the attachment root, never on the player root.
public sealed class WearableMount:MonoBehaviour {
#if CB_IL2CPP
 // Retain the original public signature alongside the IL2CPP wrapper.
 // Runtime attachments should still use GameObject.AddComponent.
 public WearableMount(){}
 public WearableMount(System.IntPtr pointer):base(pointer){}
#endif
 public Transform driver;
 public WearableFit.Region region;
}
}
