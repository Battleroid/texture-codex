using System.Collections.Generic;
using System.IO;
using Tiger;

namespace TextureCodex.App.Services;

/// <summary>Persists computed asset groups so the ~material scan only runs once per package set.</summary>
public static class GroupCache
{
    private const uint Magic = 0x50475443;   // "CTGP"
    private const int Version = 1;

    public static void Save(string path, AssetGroups groups, int textureCount)
    {
        try
        {
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var w = new BinaryWriter(fs))
            {
                w.Write(Magic); w.Write(Version); w.Write(textureCount);
                w.Write(groups.Groups.Count);
                foreach (uint[] g in groups.Groups)
                {
                    w.Write(g.Length);
                    foreach (uint t in g) w.Write(t);
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
        catch { }
    }

    /// <summary>Load groups if the cache matches the current texture count; else null.</summary>
    public static AssetGroups? TryLoad(string path, int textureCount)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = File.OpenRead(path);
            using var r = new BinaryReader(fs);
            if (r.ReadUInt32() != Magic || r.ReadInt32() != Version) return null;
            if (r.ReadInt32() != textureCount) return null;     // package set changed
            int n = r.ReadInt32();
            var groups = new List<uint[]>(n);
            for (int i = 0; i < n; i++)
            {
                int len = r.ReadInt32();
                var g = new uint[len];
                for (int j = 0; j < len; j++) g[j] = r.ReadUInt32();
                groups.Add(g);
            }
            return new AssetGroups(groups);
        }
        catch { return null; }
    }
}
