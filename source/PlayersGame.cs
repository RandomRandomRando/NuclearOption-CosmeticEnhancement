// Asks the running game for its own mesh or picture, lets FromGame build the finished one, and keeps the result in the folder "built" beside the plugin.
// A result is made again when our file, the game's build or the texture quality changes. If the game's part cannot be found or has changed, the game's own look stays.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayersCopy
{
    static class PlayersGame
    {
        internal static Action<string> say = s => { };
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>(); static readonly Dictionary<string, Texture> seen = new Dictionary<string, Texture>(); static readonly HashSet<string> told = new HashSet<string>();

        static string Built(string dir, string name) { string d = Path.Combine(dir, "built"); Directory.CreateDirectory(d); return Path.Combine(d, name); }
        static string Stamp(byte[] f, bool picture) { ulong h = 14695981039346656037UL; foreach (byte b in f) h = (h ^ b) * 1099511628211UL; return h.ToString("x") + " " + Application.buildGUID + ""; }
        static bool Fresh(string file, string stamp) { return File.Exists(file) && File.Exists(file + ".txt") && File.ReadAllText(file + ".txt") == stamp; }
        static void Once(string s) { if (told.Add(s)) say(s); }

        // the finished mesh file: ours as it is, or built from the game's. null: not possible (yet)
        internal static byte[] Mesh(string dir, string name, string ext)
        {
            string own = Path.Combine(dir, name + ext); if (File.Exists(own)) return File.ReadAllBytes(own); string rec = Path.Combine(dir, name + ".mrc"); if (!File.Exists(rec)) return null;
            byte[] f = File.ReadAllBytes(rec); string c = Built(dir, name + ext), stamp = Stamp(f, false); if (Fresh(c, stamp)) return File.ReadAllBytes(c);
            try { byte[] r = FromGame.Mesh(f, Ask); File.WriteAllBytes(c, r); File.WriteAllText(c + ".txt", stamp); return r; } catch (InvalidDataException e) { Once(name + ": " + e.Message + ". The game's own part stays for now."); return null; }
        }
        internal static bool Has(string dir, string name, string ext) { return File.Exists(Path.Combine(dir, name + ext)) || File.Exists(Path.Combine(dir, name + ".mrc")); }

        static GameMesh Ask(string key)
        {
            Mesh m; if (!meshes.TryGetValue(key, out m) || m == null) { foreach (Mesh q in Resources.FindObjectsOfTypeAll<Mesh>()) if (q != null && (q.hideFlags & HideFlags.HideAndDontSave) == 0) { string k = q.name + "|" + q.vertexCount; Mesh old; if (!meshes.TryGetValue(k, out old) || old == null) meshes[k] = q; } if (!meshes.TryGetValue(key, out m) || m == null) return null; }
            int n = m.vertexCount; var raw = new byte[m.vertexBufferCount][]; var stride = new int[raw.Length]; for (int i = 0; i < raw.Length; i++) using (GraphicsBuffer b = m.GetVertexBuffer(i)) { stride[i] = b.stride; raw[i] = new byte[b.count * b.stride]; b.GetData(raw[i]); }
            var g = new GameMesh { p = Floats(m, VertexAttribute.Position, 3, n, raw, stride), n = Floats(m, VertexAttribute.Normal, 3, n, raw, stride), u = Floats(m, VertexAttribute.TexCoord0, 2, n, raw, stride) }; if (g.p == null) return null;
            if (m.HasVertexAttribute(VertexAttribute.Color) && m.GetVertexAttributeFormat(VertexAttribute.Color) == VertexAttributeFormat.UNorm8) { int s = m.GetVertexAttributeStream(VertexAttribute.Color), o = m.GetVertexAttributeOffset(VertexAttribute.Color); g.c = new byte[n * 4]; for (int i = 0; i < n; i++) Buffer.BlockCopy(raw[s], i * stride[s] + o, g.c, i * 4, 4); }
            byte[] ix; int w; using (GraphicsBuffer b = m.GetIndexBuffer()) { w = b.stride; ix = new byte[b.count * w]; b.GetData(ix); } var t = new List<int>();
            for (int k = 0; k < m.subMeshCount; k++) { SubMeshDescriptor d = m.GetSubMesh(k); if (d.topology != MeshTopology.Triangles) continue; for (int i = 0; i < d.indexCount; i++) { int a = (d.indexStart + i) * w; t.Add((w == 2 ? BitConverter.ToUInt16(ix, a) : BitConverter.ToInt32(ix, a)) + d.baseVertex); } }
            g.t = t.ToArray(); return g;
        }
        static float[] Floats(Mesh m, VertexAttribute a, int dim, int n, byte[][] raw, int[] stride)
        {
            if (!m.HasVertexAttribute(a) || m.GetVertexAttributeFormat(a) != VertexAttributeFormat.Float32 || m.GetVertexAttributeDimension(a) < dim) return null; int s = m.GetVertexAttributeStream(a), o = m.GetVertexAttributeOffset(a); var r = new float[n * dim]; for (int i = 0; i < n; i++) Buffer.BlockCopy(raw[s], i * stride[s] + o, r, i * dim * 4, dim * 4); return r;
        }

        // the game's picture that a picture of ours belongs to, told by whoever holds the material
        internal static void Seen(string name, Texture t) { if (t != null) seen[name] = t; }

        // file: the finished picture when it is there. work: it is being made. both null: the game has not loaded its picture yet
        internal static void Picture(string dir, string own, string name, out string file, out Task work)
        {
            file = null; work = null; byte[] f = File.ReadAllBytes(own); string c = Built(dir, name + ".vhd"), stamp = Stamp(f, true); if (Fresh(c, stamp)) { file = c; return; }
            Texture t; if (!seen.TryGetValue(name, out t) || t == null) { foreach (Texture2D q in Resources.FindObjectsOfTypeAll<Texture2D>()) if (q != null && q.name == name) { t = q; break; } if (t == null) return; }
            int w = t.width; if (w != FromGame.SourceWidth(f) || t.height != FromGame.SourceHeight(f)) throw new InvalidDataException(name + ": the game's picture has changed; the game's own look stays.");
            // with reduced texture quality the graphics card holds a smaller picture: ask for the whole one just for this
            // with reduced texture quality the graphics card holds a smaller picture: ask for the whole one just for this moment
            int limit = QualitySettings.globalTextureMipmapLimit; if (limit > 0) QualitySettings.globalTextureMipmapLimit = 0; byte[] g; try { g = Pixels(t); } finally { if (limit > 0) QualitySettings.globalTextureMipmapLimit = limit; }
            int un = FromGame.Unlike(f, g, w); if (un > 30) throw new InvalidDataException(name + ": the game's picture has changed (" + un + "); the game's own look stays.");
            Once("First start with this version: building the paint from your own copy of the game. This happens once."); int threads = Mathf.Clamp(SystemInfo.processorCount / 2, 1, 6); SemaphoreSlim turn = Turn();
            work = Task.Run(() => { turn.Wait(); try { FromGame.Paint(f, g, w, c, threads); File.WriteAllText(c + ".txt", stamp); } finally { turn.Release(); } });
        }
        // one picture at a time over all our mods, so the game's own start is not held up
        static SemaphoreSlim Turn() { const string key = "local.nuclearoption.hd.turn"; var s = AppDomain.CurrentDomain.GetData(key) as SemaphoreSlim; if (s == null) { s = new SemaphoreSlim(1, 1); AppDomain.CurrentDomain.SetData(key, s); } return s; }
        static byte[] Pixels(Texture t)
        {
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, t.isDataSRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear); RenderTexture was = RenderTexture.active; var c = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, !t.isDataSRGB);
            try { Graphics.Blit(t, rt); RenderTexture.active = rt; c.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0, false); return c.GetRawTextureData(); } finally { RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.Destroy(c); }
        }
    }
}
