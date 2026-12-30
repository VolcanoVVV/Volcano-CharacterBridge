using Il2CppInterop.Runtime;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace CharacterBridge;

// Use the bound actor's equipped slots only. No inventory, collider, weapon,
// animator or shared material changes. Borrow renderer state for one camera.
internal sealed class AIEquipment
{
    readonly GearVisibility visibility=new();
    readonly HashSet<Renderer> worn=new();
    internal static bool Wearable(EquipmentSlot slot)=>slot is
        EquipmentSlot.Headwear or EquipmentSlot.FaceCover or EquipmentSlot.Eyewear or
        EquipmentSlot.Earpiece or EquipmentSlot.ArmorVest or EquipmentSlot.TacticalVest or
        EquipmentSlot.Backpack or EquipmentSlot.ArmBand or EquipmentSlot.Pockets or EquipmentSlot.Dogtag;

    void Include(Renderer item)
    {
        if(item && !item.isPartOfStaticBatch &&
            (item.TryCast<MeshRenderer>() || item.TryCast<SkinnedMeshRenderer>()))worn.Add(item);
    }
    void IncludeRoot(Transform root,Transform pelvis)
    {
        if(!root || root==pelvis || pelvis.IsChildOf(root))return;
        foreach(var item in root.GetComponentsInChildren<Renderer>(true))Include(item);
    }

    internal void Hide(Camera camera,PlayerBody body,Transform pelvis)
    {
        // Slot models are pooled and can change owner between frames.
        // Resolve from current views after the replacement passes camera checks.
        worn.Clear();
        var slots=body.SlotViews;
        if(slots==null)return;
        int count=slots.Count;
        for(int i=0;i<count;i++)
        {
            var view=slots.GetByIndex(i);
            if(view==null || !Wearable(view.EquipmentSlot))continue;
            var items=view.Renderers;
            if(items!=null && items.Length!=0)
            {
                foreach(var item in items)Include(item);
                continue;
            }
            if(view.Model)IncludeRoot(view.Model.transform,pelvis);
            var dresses=view.Dresses;
            if(dresses!=null)foreach(var dress in dresses)if(dress)IncludeRoot(dress.transform,pelvis);
        }
        visibility.Hide(camera,worn,null);
    }

    internal void Restore()
    {
        visibility.Restore();
        worn.Clear();
    }
}
