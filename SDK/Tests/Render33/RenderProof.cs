using System;
using System.IO;
using UnityEngine;

// Batch fixtures share the same isolated Unity workspace, never a game path.
public static class RenderProof {
    public static string Start(string fallback) {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required");
        string name = Environment.GetEnvironmentVariable("CB_TEST32");
        if (string.IsNullOrEmpty(name)) name = fallback;
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z"))
            throw new ArgumentException("Invalid capture run name");
        var basePath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build"));
        var path = Path.Combine(basePath, name);
        if (Directory.Exists(path) || File.Exists(path)) throw new IOException("Output exists: " + path);
        Directory.CreateDirectory(path);
        return path;
    }
}
