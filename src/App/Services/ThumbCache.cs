using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;

namespace TextureCodex.App.Services;

/// <summary>Disk-persistent cache of thumbnail PNG blobs, keyed by tag id + size.
/// Mirrors Audio Codex's MetaCache: magic-tagged, versioned, atomic flush.</summary>
public sealed class ThumbCache
{
    private const uint Magic = 0x4341_4354;   // "TCAC"
    private const int Version = 1;

    private readonly string _path;
    private readonly ConcurrentDictionary<string, byte[]> _map = new();
    private volatile bool _dirty;
    private readonly object _ioLock = new();

    public ThumbCache(string path) { _path = path; }
    public int Count => _map.Count;

    public bool TryGet(string key, out byte[] png) => _map.TryGetValue(key, out png!);

    public void Set(string key, byte[] png) { _map[key] = png; _dirty = true; }

    public void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            using var fs = File.OpenRead(_path);
            using var r = new BinaryReader(fs);
            if (r.ReadUInt32() != Magic || r.ReadInt32() != Version) return;
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                string key = r.ReadString();
                int n = r.ReadInt32();
                _map[key] = r.ReadBytes(n);
            }
        }
        catch { _map.Clear(); }
    }

    public void Flush()
    {
        if (!_dirty) return;
        lock (_ioLock)
        {
            if (!_dirty) return;
            try
            {
                var snapshot = _map.ToArray();
                string tmp = _path + ".tmp";
                using (var fs = File.Create(tmp))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write(Magic); w.Write(Version); w.Write(snapshot.Length);
                    foreach (var kv in snapshot)
                    {
                        w.Write(kv.Key);
                        w.Write(kv.Value.Length);
                        w.Write(kv.Value);
                    }
                }
                if (File.Exists(_path)) File.Delete(_path);
                File.Move(tmp, _path);
                _dirty = false;
            }
            catch { /* best-effort cache */ }
        }
    }
}
