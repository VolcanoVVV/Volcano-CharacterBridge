using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EFT.Visual;
using UnityEngine;

// Unity identifies the serialized file inside a bundle, not the directory
// SPT redirects to. Use the same build names as the SDK's StarterHost.
internal static class RoleHostCatalog
{
    static readonly string[] Parts = { "head", "top", "bottom", "hands" };

    internal static string BuildName(string id, string part) =>
        id.ToLowerInvariant() + (part == "avatar" ? "" : "_" + part) + ".bundle";

    // Keep the whole catalog loaded through the last lookup, just as the
    // character selector and Ragman's services can do in a single session.
    internal static void CheckTogether(IEnumerable<string> ids, Func<string, string> directory)
    {
        var open = new List<AssetBundle>();
        try
        {
            var jobs = (from id in ids from part in Parts
                        select (id, part, stem: id.ToLowerInvariant())).ToArray();
            foreach (var job in jobs)
            {
                string file = Path.Combine(directory(job.id), "volcano_" + job.stem, job.part + ".bundle");
                var bundle = AssetBundle.LoadFromFile(file);
                if (!bundle) throw new InvalidDataException("Concurrent load failed " + file);
                open.Add(bundle);
                if (bundle.name != BuildName(job.id, job.part))
                    throw new InvalidDataException("Unexpected internal name " + bundle.name + " in " + file);
            }
            for (int n = 0; n < jobs.Length; ++n)
            {
                var job = jobs[n];
                string key = "assets/output/" + job.stem + "_" + job.part + ".prefab";
                var prefab = open[n].LoadAsset<GameObject>(key);
                if (!prefab || !prefab.GetComponent<LoddedSkin>() || prefab.name != job.id + "_" + job.part)
                    throw new InvalidDataException("Missing or mismatched skin " + key);
            }
            Debug.Log("PORT CONCURRENT HOSTS PASS " + jobs.Length);
        }
        finally
        {
            for (int n = open.Count - 1; n >= 0; --n) open[n].Unload(true);
        }
    }
}
