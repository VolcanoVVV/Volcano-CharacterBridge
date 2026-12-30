using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EFT;
using EFT.Customization;
using EFT.PlayerIcons;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace CharacterBridge;

internal sealed partial class OverviewRuntime
{
    readonly CardCache cards = new();

    sealed class CardCache : IDisposable
    {
        readonly string pluginDir = Path.GetDirectoryName(typeof(OverviewRuntime).Assembly.Location);
        readonly Dictionary<(string Key, uint Crc, string Part), PreviewCardTexture> cache = new();

        internal Sprite Load(string key, uint crc, string part, Action<string> log)
        {
            var id = (key, crc, part);
            if (cache.TryGetValue(id, out var slot))
            {
                if (slot == null) return null;
                if (slot.Alive) return slot.Sprite;
                slot.Dispose();
            }

            // Do not repeatedly open corrupt or absent files as a list scrolls.
            cache[id] = null;
            try
            {
                var bytes = PreviewCardFile.Read(pluginDir, key, crc, part);
                if (bytes == null) return null;
                var created = new PreviewCardTexture(bytes);
                cache[id] = created;
                log($"Preview card {key} {part} CRC={crc:X8} 512x512");
                return created.Sprite;
            }
            catch (Exception error)
            {
                log($"Preview card {key} {part} unavailable: {error.Message}");
                return null;
            }
        }

        public void Dispose()
        {
            foreach (var entry in cache.Values) entry?.Dispose();
            cache.Clear();
        }
    }

    static OverviewRuntime CardOwner()
    {
        var current = listener;
        return current != null && current.mainThread == Environment.CurrentManagedThreadId &&
               current.rendering.Cards != PreviewCardFile.Native ? current : null;
    }

    Sprite Card(string path, string part)
    {
        var key = PreviewIconKey.Role(path, part);
        string slot = PreviewCardFile.Part(rendering.Cards, part);
        if (key == null || slot == null || !SptContent.Index.TryGet(key, out var row)) return null;
        // One-shot views can be requested before asynchronous avatar discovery.
        // Only use local, version-matched artwork and never load a rig from a UI patch.
        var sprite = cards.Load(key, row.Crc, slot, log);
        return sprite || slot == "head" ? sprite : cards.Load(key, row.Crc, "head", log);
    }

    void ReportCardError(Exception error)
    {
        if (!reportedIconError) log("Preview card request, using game renderer: " + error.Message);
        reportedIconError = true;
    }

    [IgnoreAutoPatch]
    sealed class BridgeClothingCardPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(ClothingIconCreator), "GetIcon", [typeof(CustomizationClothing), typeof(IntVec2)]);

        [PatchPrefix]
        static bool Prefix(CustomizationClothing __0, ref ClothingIcon __result)
        {
            var current = CardOwner();
            if (current == null || __0 == null) return true;
            try
            {
                var part = __0.BodyPart switch
                {
                    EBodyModelPart.Body => "top",
                    EBodyModelPart.Feet => "bottom",
                    EBodyModelPart.Head => "head",
                    _ => null
                };
                if (part == null) return true;
                var sprite = current.Card(__0.Prefab?.path, part);
                if (!sprite) return true;
                __result = new ClothingIcon(__0.GetHashCode(), sprite);
                return false;
            }
            catch (Exception error) { current.ReportCardError(error); return true; }
        }
    }

    // Both public and internal entry points exist on 5.0. Do not patch the
    // shared generic IconCreatorBase used by unrelated inventory items.
    [IgnoreAutoPatch]
    sealed class BridgePlayerCardPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(PlayerIconCreator), "GetIcon", [typeof(PlayerIconRequest)]);

        [PatchPrefix]
        static bool Prefix(PlayerIconRequest __0, ref ItemIcon __result) => PlayerCard(__0, ref __result);
    }

    [IgnoreAutoPatch]
    sealed class BridgePlayerCardInternalPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(PlayerIconCreator), "GetIconInternal", [typeof(PlayerIconRequest), typeof(IntVec2)]);

        [PatchPrefix]
        static bool Prefix(PlayerIconRequest __0, ref ItemIcon __result) => PlayerCard(__0, ref __result);
    }

    static bool PlayerCard(PlayerIconRequest request, ref ItemIcon result)
    {
        var current = CardOwner();
        if (current == null || request == null) return true;
        try
        {
            var parts = request.customization;
            if (parts == null || !parts.TryGetValue(EBodyModelPart.Head, out var head)) return true;
            var solver = Comfort.Common.Singleton<CustomizationSolver>.Instance;
            var sprite = current.Card(solver?.GetBundle(head)?.path, "head");
            if (!sprite) return true;
            var icon = new ItemIcon(request.GetHashSum(), false) { Sprite = sprite };
            if (request.progress < 1f) request.Progress(1f);
            result = icon;
            return false;
        }
        catch (Exception error) { current.ReportCardError(error); return true; }
    }
}
