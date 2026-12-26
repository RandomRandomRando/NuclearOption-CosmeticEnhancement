using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Unity.Collections;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

// A high-fidelity SAH-46 Chicane. Pictures only: it swaps textures and adds child objects that have no collider and no rigidbody. The game's own meshes are not replaced, only left undrawn close up.
// Hit points, colliders, joints, mass, aiming, flares' flight and seekers, and everything sent over the network stay the game's own.
[BepInPlugin("local.nuclearoption.chicanehd", "Chicane HD", "0.5.0")]
public class ChicaneHD : BaseUnityPlugin
{
    internal static ManualLogSource log; internal static bool on = true, flaresOn = true, preload = true; internal static string dir;
    static ConfigEntry<bool> enabledCfg, flareCfg; static ConfigEntry<KeyboardShortcut> toggle;
    internal static readonly List<ChicaneLook> looks = new List<ChicaneLook>();

    void Awake()
    {
        log = Logger; dir = Path.GetDirectoryName(Info.Location); PlayersCopy.PlayersGame.say = t => log.LogInfo(t);
        enabledCfg = Config.Bind("General", "Enabled", true, "Show the high-fidelity Chicane.");
        toggle = Config.Bind("General", "CompareKey", new KeyboardShortcut(KeyCode.F9, KeyCode.LeftControl), "Switch between the game's Chicane and the high-fidelity one.");
        flareCfg = Config.Bind("General", "FlareDispensers", true, "Draw the Chicane's flares leaving their cells and burning on from there. Off: the game's own picture of them; the cells still empty and refill. Missiles see the same flares either way.");
        on = enabledCfg.Value; flaresOn = flareCfg.Value; flareCfg.SettingChanged += (a, b) => { flaresOn = flareCfg.Value; if (!flaresOn) FlareShow.Off(); };
        try
        {
            preload = Config.Bind("General", "LoadEarly", true, "Read the shared Chicane textures while the main menu is up, so the first Chicane does not have to wait for them.").Value; Skins.Init(); var h = new Harmony("local.nuclearoption.chicanehd"); Type me = typeof(ChicaneHD);
            h.Patch(AccessTools.Method(typeof(UnitPart), "SetLivery"), postfix: new HarmonyMethod(me, nameof(AfterPart)));
            h.Patch(AccessTools.Method(typeof(WeaponManager), "UpdateColorables"), postfix: new HarmonyMethod(me, nameof(AfterWeapons)));
            h.Patch(AccessTools.Method(typeof(UnitPart), "SpawnFragments"), postfix: new HarmonyMethod(me, nameof(AfterFragments)));
            h.Patch(AccessTools.Method(typeof(UnitPart), "ApplyDamage"), postfix: new HarmonyMethod(me, nameof(AfterDamage)));
            h.Patch(AccessTools.Method(typeof(IRFlare), "LaunchFlare"), postfix: new HarmonyMethod(me, nameof(AfterFlare)));
            log.LogInfo("Ready.");
        }
        catch (Exception e) { log.LogError(e); on = false; }
    }

    void Update()
    {
        Skins.Step(); if (!toggle.Value.IsDown()) return;
        on = !on; if (!on) FlareShow.Off(); Skins.Show(on); foreach (ChicaneLook l in looks.ToArray()) if (l != null) l.Show(on); log.LogInfo(on ? "High-fidelity Chicane on" : "The game's Chicane on");
    }

    static ChicaneLook Look(Component c)
    {
        Aircraft a = c.GetComponentInParent<Aircraft>(); if (a == null) return null; ChicaneLook l = a.GetComponent<ChicaneLook>(); if (l != null) return l;
        MeshFilter f = a.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || f.sharedMesh.name != "attackhelo1_fuselage") return null; return a.gameObject.AddComponent<ChicaneLook>();
    }

    static void AfterPart(UnitPart __instance) { try { ChicaneLook l = Look(__instance); if (l != null) l.dirty = true; } catch (Exception e) { log.LogError(e); } }
    static void AfterWeapons(WeaponManager __instance) { try { ChicaneLook l = Look(__instance); if (l != null) l.dirty = true; } catch (Exception e) { log.LogError(e); } }
    static void AfterDamage(UnitPart __instance) { try { foreach (ChicaneLook l in looks) if (l != null && l.Mine(__instance)) l.soon = true; } catch (Exception e) { log.LogError(e); } }
    // a part that breaks up has some of its renderers switched off: ours on it go too
    static void AfterFragments(UnitPart __instance) { try { foreach (ChicaneLook l in looks) if (l != null) l.Follow(); } catch (Exception e) { log.LogError(e); } }
    static void AfterFlare(IRFlare __instance, Aircraft aircraft, Transform launchPoint, Vector3 launchVelocity)
    {
        if (aircraft == null) return; ChicaneLook l; if (!aircraft.TryGetComponent(out l)) return;
        try { l.Launched(__instance, launchPoint, launchVelocity); } catch (Exception e) { log.LogError(e); l.noFlares = true; }
    }
}

// ---------------------------------------------------------------------------------------------------- files
static class Files
{
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    internal static Mesh Get(string name)
    {
        Mesh m; if (meshes.TryGetValue(name, out m)) return m; meshes[name] = null; if (!PlayersCopy.PlayersGame.Has(ChicaneHD.dir, name, ".chm")) return null;
        byte[] b = PlayersCopy.PlayersGame.Mesh(ChicaneHD.dir, name, ".chm"); if (b == null) { meshes.Remove(name); return null; } if (b.Length < 16 || b[0] != 'C' || b[1] != 'H' || b[2] != 'M' || b[3] != '1') throw new InvalidDataException("Bad mesh file: " + name);
        int n = BitConverter.ToInt32(b, 4), s = BitConverter.ToInt32(b, 8), at = 12; var count = new int[s]; for (int i = 0; i < s; i++) { count[i] = BitConverter.ToInt32(b, at); at += 4; }
        var v = new Vector3[n]; var nn = new Vector3[n]; var u = new Vector2[n]; var c = new Color32[n];
        for (int i = 0; i < n; i++, at += 12) v[i] = V3(b, at); for (int i = 0; i < n; i++, at += 12) nn[i] = V3(b, at);
        for (int i = 0; i < n; i++, at += 8) u[i] = new Vector2(BitConverter.ToSingle(b, at), BitConverter.ToSingle(b, at + 4)); for (int i = 0; i < n; i++, at += 4) c[i] = new Color32(b[at], b[at + 1], b[at + 2], b[at + 3]);
        m = new Mesh { name = "chd_" + name, hideFlags = HideFlags.HideAndDontSave, vertices = v, normals = nn, uv = u, colors32 = c, subMeshCount = s };
        for (int k = 0; k < s; k++) { var t = new int[count[k] * 3]; Buffer.BlockCopy(b, at, t, 0, t.Length * 4); at += t.Length * 4; m.SetTriangles(t, k, false); }
        if (at != b.Length) throw new InvalidDataException("Wrong length: " + name);
        m.RecalculateBounds(); m.RecalculateTangents(); if (name != "cap") m.UploadMeshData(true); return meshes[name] = m;
    }
    static Vector3 V3(byte[] b, int a) { return new Vector3(BitConverter.ToSingle(b, a), BitConverter.ToSingle(b, a + 4), BitConverter.ToSingle(b, a + 8)); }
    internal static Vector3 V3(string s) { string[] q = s.Split(' '); return new Vector3(F(q[0]), F(q[1]), F(q[2])); }
    internal static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
}

// textures: read from disk in 1 MB pieces straight into the texture's own memory, a few pieces a frame, then put on the materials the aircraft already uses
static class Skins
{
    const int Piece = 1 << 20, PerFrame = 4;
    static readonly string[] Props = { "_Livery", "_Basecolor", "_BasecolorDmg", "_Normal", "_NormalDmg", "_Metallic", "_AO", "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap" };
    static readonly string[] Shared = { "detail_b", "detail_m", "bay_b", "bay_m", "bay_n", "attackHelo1_skin_n", "attackHelo1_skin_m", "attackHelo1_skin_ao", "attackHelo1_skin_dmg_b", "attackHelo1_skin_dmg_n", "attackHelo1_b", "attackHelo1_rotor_b", "attackHelo1_rotor_n", "attackHelo1_rotor_m" };
    static readonly int[] Ids = Array.ConvertAll(Props, Shader.PropertyToID);
    struct Key : IEquatable<Key> { public int mat, prop; public bool Equals(Key o) { return mat == o.mat && prop == o.prop; } public override int GetHashCode() { return mat * 397 ^ prop; } }
    class Swap { public Material mat; public int prop; public Texture original; public string name; }
    class Loading { public string name; public FileStream file; public Texture2D tex; public int at, size; public Task<int> read; }
    static readonly Dictionary<string, string> files = new Dictionary<string, string>(); static readonly Dictionary<string, Texture2D> loaded = new Dictionary<string, Texture2D>(); static readonly Queue<string> wanted = new Queue<string>(); static readonly HashSet<string> asked = new HashSet<string>();
    static readonly Dictionary<Key, Swap> swaps = new Dictionary<Key, Swap>(); static readonly Dictionary<string, Texture> gameOwn = new Dictionary<string, Texture>(); static readonly Dictionary<Texture, string> ourName = new Dictionary<Texture, string>(); static readonly List<Material> mats = new List<Material>(); static readonly byte[] buffer = new byte[Piece]; static Loading now; static int prune = 400;

    internal static void Init() { foreach (string f in Directory.GetFiles(ChicaneHD.dir, "*.own")) files[Path.GetFileNameWithoutExtension(f)] = f; foreach (string f in Directory.GetFiles(ChicaneHD.dir, "*.vhd")) files[Path.GetFileNameWithoutExtension(f)] = f; if (ChicaneHD.preload) foreach (string n in Shared) Get(n); }

    internal static void Apply(Renderer r)
    {
        r.GetSharedMaterials(mats);
        foreach (Material m in mats)
        {
            if (m == null) continue;
            for (int i = 0; i < Ids.Length; i++)
            {
                if (!m.HasTexture(Ids[i])) continue; Texture t = m.GetTexture(Ids[i]); if (t == null) continue; string name; Texture own;
                if (ourName.TryGetValue(t, out name)) { if (!gameOwn.TryGetValue(name, out own)) continue; }                     // a copy of a material that already wore ours: remember what the game would show
                else { name = t.name; if (!files.ContainsKey(name)) continue; own = t; gameOwn[name] = t; }                        // Workshop and custom skins are left alone
                var k = new Key { mat = m.GetInstanceID(), prop = Ids[i] }; swaps[k] = new Swap { mat = m, prop = Ids[i], original = own, name = name }; PlayersCopy.PlayersGame.Seen(name, own); Texture2D hd = Get(name); m.SetTexture(Ids[i], hd != null && ChicaneHD.on ? hd : own);
            }
        }
        if (swaps.Count > prune) { var dead = new List<Key>(); foreach (var s in swaps) if (s.Value.mat == null) dead.Add(s.Key); foreach (Key k in dead) swaps.Remove(k); prune = Mathf.Max(400, swaps.Count * 2); }
    }

    internal static Texture2D Get(string name)
    {
        Texture2D t; if (loaded.TryGetValue(name, out t)) return t; if (files.ContainsKey(name) && asked.Add(name)) wanted.Enqueue(name); return null;
    }

    internal static void Step()
    {
        if (making != null) { if (!making.IsCompleted) return; Task done = making; string n0 = made; making = null; if (done.IsFaulted) { ChicaneHD.log.LogError(done.Exception); loaded[n0] = null; } else Begin(n0); return; }
        if (now == null) { if (wanted.Count == 0) { Magazine.Prepare(); return; } Begin(wanted.Dequeue()); return; }
        try
        {
            for (int i = 0; i < PerFrame; i++)
            {
                if (!now.read.IsCompleted) return; int n = now.read.Result; if (n <= 0) throw new EndOfStreamException(now.name); NativeArray<byte>.Copy(buffer, 0, now.tex.GetRawTextureData<byte>(), now.at, n); now.at += n;
                if (now.at < now.size) { Read(); continue; }
                Loading d = now; now = null; d.file.Dispose(); d.tex.Apply(false, true); loaded[d.name] = d.tex; ourName[d.tex] = d.name; foreach (Swap s in swaps.Values) if (s.name == d.name && s.mat != null && ChicaneHD.on) s.mat.SetTexture(s.prop, d.tex); ChicaneLook.TextureReady(d.name, d.tex); return;
            }
        }
        catch (Exception e) { ChicaneHD.log.LogError(e); if (now != null) { now.file.Dispose(); UnityEngine.Object.Destroy(now.tex); now = null; } }
    }

    static void Read() { Loading d = now; int left = Mathf.Min(Piece, d.size - d.at); d.read = Task.Run(() => d.file.Read(buffer, 0, left)); }

    static Task making; static string made;                                        // a picture being built from the player's own game
    static void Begin(string name)
    {
        FileStream f = null;
        try
        {
            string from = files[name]; if (from.EndsWith(".own", StringComparison.Ordinal)) { string c; Task w; PlayersCopy.PlayersGame.Picture(ChicaneHD.dir, from, name, out c, out w); if (w != null) { making = w; made = name; return; } if (c == null) { asked.Remove(name); return; } from = c; }
            f = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan); var h = new byte[16]; if (f.Read(h, 0, 16) != 16 || h[0] != 'V' || h[1] != 'H' || h[2] != 'D' || h[3] != '1') throw new InvalidDataException("Bad texture file: " + name);
            int size = BitConverter.ToInt32(h, 4), mips = BitConverter.ToInt32(h, 8); long skip = 16; if (size > 4096 && SystemInfo.graphicsMemorySize < 6000) { skip += (long)size * size; size /= 2; mips--; }             // small graphics cards get the 4096 step of the same picture
            var t = new Texture2D(size, size, TextureFormat.BC7, mips, BitConverter.ToInt32(h, 12) == 0) { name = name + "_HF", anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            now = new Loading { name = name, file = f, tex = t, size = t.GetRawTextureData<byte>().Length }; if (now.size != f.Length - skip) throw new InvalidDataException("Wrong length: " + name); f.Position = skip; Read();
        }
        catch (Exception e) { ChicaneHD.log.LogError(e); if (f != null) f.Dispose(); if (now != null) UnityEngine.Object.Destroy(now.tex); now = null; loaded[name] = null; }
    }

    internal static void Show(bool hd) { foreach (Swap s in swaps.Values) { if (s.mat == null) continue; Texture2D t; loaded.TryGetValue(s.name, out t); if (hd && t == null) Get(s.name); s.mat.SetTexture(s.prop, hd && t != null ? t : s.original); } }
}

// ---------------------------------------------------------------------------------------------------- one aircraft
public class ChicaneLook : MonoBehaviour
{
    const float CloseHeight = 0.42f, NearHeight = 0.20f;                        // share of the screen's height the aircraft fills: about 35 and 70 m away
    class Extra { public MeshRenderer own; public Renderer host; public Material skin; public int level = -1; public string kinds, tag; public Bay bay; public int side = -1; public Vector3 pivot, axis, outward; public float angle; }           // kinds: which materials its parts use, p paint, d details, g glass, o optics, b weapon bay; empty: a rounder copy of the host itself, in the host's own materials
    const int Steps = 9; static readonly Material[] worn = new Material[Steps], bayWorn = new Material[Steps]; static Material detail, pane, crazed, gone; static readonly int HitPoints = Shader.PropertyToID("_HitPoints");
    static readonly AccessTools.FieldRef<FlareEjector, int> Most = AccessTools.FieldRefAccess<FlareEjector, int>("maxAmmo"); static readonly AccessTools.FieldRef<FlareEjector, float> Interval = AccessTools.FieldRefAccess<FlareEjector, float>("ejectionInterval"); static readonly AccessTools.FieldRef<Countermeasure, int> Left = AccessTools.FieldRefAccess<Countermeasure, int>("ammo");

    internal bool dirty = true, noFlares, soon; Aircraft craft; bool built, failed, shown; float next; LODGroup group; LOD[] original, ours; readonly List<Extra> extras = new List<Extra>(); Renderer[] all;
    FlareEjector ejector; Eye eye; Renderer gameBall; readonly List<Bay> bays = new List<Bay>(); readonly Magazine[] mags = new Magazine[2]; int seen = int.MinValue;

    // The flare launchers lie behind a pair of flush doors, cut from the aircraft's own skin, as on the F-35 and our Vortex: open in 1/30 s, shut in 1/10 s right behind the flare; in a burst they wait just long enough for the next one (the aircraft's own firing interval). No figure is published for the real doors.
    // Hinged above and below, in line with the airflow; the lower one swings wider because the flares are thrown square to the boom, 30 degrees below the skin's own direction.
    const float OpenSpeed = 30f, CloseSpeed = 10f, Lift = 0.010f; readonly List<Extra> doors = new List<Extra>(); float hold = 0.15f; readonly float[] until = { -1f, -1f }, open = new float[2];
    void Timing() { if (ejector != null) hold = Mathf.Clamp(Interval(ejector) + 0.06f, 0.10f, 0.50f); }
    internal bool DoorOpen(int side) { return doors.Count == 0 || !shown || failed || open[side] >= 0.75f; }
    void Doors()
    {
        for (int i = 0; i < 2; i++)
        {
            float want = Time.time < until[i] ? 1f : 0f; if (open[i] == want) continue; open[i] = Mathf.MoveTowards(open[i], want, Time.deltaTime * (want > 0f ? OpenSpeed : CloseSpeed));
            foreach (Extra d in doors) if (d.side == i && d.own != null) { Transform t = d.own.transform; t.localPosition = d.pivot + d.outward * (Lift * Mathf.Clamp01(open[i] * 5f)); t.localRotation = Quaternion.AngleAxis(d.angle * open[i], d.axis); }
        }
    }

    void Awake() { craft = GetComponent<Aircraft>(); ChicaneHD.looks.Add(this); }
    internal bool Mine(UnitPart p) { return craft != null && p.parentUnit == craft; }
    void OnDestroy() { ChicaneHD.looks.Remove(this); }

    void LateUpdate()
    {
        if (failed) return;
        try
        {
            if (dirty) { dirty = false; if (!built) Build(); if (ChicaneHD.on != shown) Show(ChicaneHD.on); foreach (Renderer r in all) if (r != null) Skins.Apply(r); Follow(); }
            if (!shown) return; if (doors.Count > 0) Doors(); if (ejector != null) { int a = Left(ejector); if (a != seen) Count(a); } if (eye != null) eye.Step(); bool turn = false; foreach (Bay b in bays) turn |= b.Step(); if (turn) soon = true;
            if (soon || Time.unscaledTime > next) { soon = false; next = Time.unscaledTime + 1f; Follow(); }
        }
        catch (Exception e) { Fail(e); }
    }

    void Fail(Exception e)
    {
        ChicaneHD.log.LogError(e); failed = true; try { if (gameBall != null) gameBall.forceRenderingOff = false; if (original != null && group != null) group.SetLODs(original); foreach (Extra x in extras) if (x.own != null) Destroy(x.own.gameObject); } catch (Exception f) { ChicaneHD.log.LogError(f); }
    }

    Transform ResolvePart(string path)
    {
        Transform live = transform.Find(path);
        if (live != null) return live;
        string[] names = path.Split('/');
        for (int i = names.Length - 1; i >= 0; i--)
            foreach (UnitPart part in craft.partLookup) {
                if (part == null || part.parentUnit != craft || part.name != names[i]) continue;
                Transform node = part.transform;
                for (int j = i + 1; j < names.Length && node != null; j++) node = node.Find(names[j]);
                if (node != null) return node;
            }
        return null;
    }

    void Build()
    {
        built = true;
        // Physics separates the prefab into independent rigid bodies. Stay within this aircraft.
        var renderers = new HashSet<Renderer>(GetComponentsInChildren<Renderer>(true));
        group = GetComponentInChildren<LODGroup>(true);
        foreach (UnitPart part in craft.partLookup) {
            if (part == null || part.parentUnit != craft) continue;
            if (group == null) group = part.GetComponentInChildren<LODGroup>(true);
            renderers.UnionWith(part.GetComponentsInChildren<Renderer>(true));
        }
        all = new Renderer[renderers.Count]; renderers.CopyTo(all); if (group == null) throw new InvalidOperationException("No distance group on the Chicane"); original = group.GetLODs(); if (original.Length < 2) throw new InvalidOperationException("Unexpected distance levels");
        Materials(); var replaced = new HashSet<Renderer>();
        foreach (Renderer source in original[0].renderers)
        {
            if (source == null) continue; MeshFilter f = source.GetComponent<MeshFilter>(); if (f == null) continue; Mesh g = f.sharedMesh; if (g == null || f.name.EndsWith("_lod1", StringComparison.Ordinal)) continue; Mesh m = Files.Get("m_" + g.name); if (m == null) continue;
            if (m.subMeshCount != g.subMeshCount) { ChicaneHD.log.LogWarning(g.name + " has changed in the game; left alone"); continue; } Renderer hr = f.GetComponent<Renderer>(); if (hr == null || Array.IndexOf(original[0].renderers, hr) < 0) continue; Add("m_" + g.name, f.transform, hr, m, "", hr.shadowCastingMode != ShadowCastingMode.Off, "x"); replaced.Add(hr);
        }
        foreach (string line in File.ReadAllLines(Path.Combine(ChicaneHD.dir, "parts.txt")))
        {
            string[] q = line.Split('\t'); if (q.Length < 5) continue; Transform h = ResolvePart(q[1]); Renderer hr = h != null ? h.GetComponent<Renderer>() : null; Mesh m = Files.Get(q[0]); if (hr == null || m == null) continue;    // the part is already gone
            if (m.subMeshCount != q[4].Length) throw new InvalidDataException("parts.txt and " + q[0]);
            Transform at = h; if (h.name == "targetCamForward") { if (eye == null) { eye = new Eye(craft, h, hr); gameBall = hr; } at = q[3].StartsWith("az", StringComparison.Ordinal) ? eye.housing : eye.ball; } Extra x = Add(q[0], at, hr, m, q[4], q[2] == "1", q[3]);
            if (q[3] == "b" || q[3] == "d" || q[3] == "k") { x.bay = BayAt(h, q[3] == "b"); if (x.bay == null) x.own.enabled = false; }
        }
        string[] rig = File.ReadAllLines(Path.Combine(ChicaneHD.dir, "rig.txt"));
        for (int i = 3; i < rig.Length; i++)
        {
            string[] q = rig[i].Split('\t'); if (q.Length < 5) continue; Transform h = ResolvePart(q[1]); Renderer hr = h != null ? h.GetComponent<Renderer>() : null; Bay b = h != null ? BayAt(h, true) : null; if (b == null || hr == null) continue;
            Extra c = Add("act_body", h, hr, Files.Get("act_body"), "d", false, "a"), d = Add("act_rod", h, hr, Files.Get("act_rod"), "d", false, "a"); c.bay = d.bay = b; b.Rod(c.own.transform, d.own.transform, Files.V3(q[3]), Files.V3(q[4]));
        }
        ejector = GetComponentInChildren<FlareEjector>(true); if (ejector == null) foreach (UnitPart part in craft.partLookup) if (part != null && part.parentUnit == craft && ejector == null) ejector = part.GetComponentInChildren<FlareEjector>(true); int[] order = Array.ConvertAll(rig[2].Split(' '), int.Parse);
        for (int i = 0; i < 2; i++)
        {
            string[] q = rig[i].Split('\t'); Transform h = ResolvePart(q[1]); Renderer hr = h != null ? h.GetComponent<Renderer>() : null; if (hr == null) continue; var g = new Magazine(i, q, order, h); Extra x = Add("caps", h, hr, g.Full(), "d", false, "x"); g.filter = x.own.GetComponent<MeshFilter>(); mags[q[0] == "1" ? 1 : 0] = g; g.look = this; g.side = q[0] == "1" ? 1 : 0;
        }
        foreach (string line in File.ReadAllLines(Path.Combine(ChicaneHD.dir, "doors.txt")))
        {
            string[] q = line.Split('\t'); if (q.Length < 7) continue; Transform h = ResolvePart(q[1]); Renderer hr = h != null ? h.GetComponent<Renderer>() : null; Mesh m = Files.Get(q[0]); if (hr == null || m == null) continue; if (m.subMeshCount != 2) throw new InvalidDataException("doors.txt and " + q[0]);
            Extra x = Add(q[0], h, hr, m, "pd", false, "x"); x.side = int.Parse(q[2], CultureInfo.InvariantCulture); x.pivot = Files.V3(q[3]); x.axis = Files.V3(q[4]); x.outward = Files.V3(q[5]); x.angle = Files.F(q[6]); x.own.transform.localPosition = x.pivot; doors.Add(x);
        }
        Timing(); var close = new List<Renderer>(); var near = new List<Renderer>(); var middle = new List<Renderer>(); foreach (Renderer r in original[0].renderers) if (r != null && r != gameBall) { middle.Add(r); if (!replaced.Contains(r)) near.Add(r); }
        foreach (Extra x in extras) { bool mid = x.tag == "azm" || x.tag == "elm"; if (mid) middle.Add(x.own); else { close.Add(x.own); if (x.tag != "c") near.Add(x.own); } } foreach (Renderer r in near) if (!close.Contains(r)) close.Add(r);
        float last = original[0].screenRelativeTransitionHeight, h1 = Mathf.Max(NearHeight, last * 1.5f); ours = new LOD[original.Length + 2]; ours[0] = new LOD(Mathf.Max(CloseHeight, h1 * 1.5f), close.ToArray()); ours[1] = new LOD(h1, near.ToArray()); ours[2] = new LOD(last, middle.ToArray()); Array.Copy(original, 1, ours, 3, original.Length - 1);
        if (gameBall != null) for (int i = 3; i < ours.Length; i++) { var far = new List<Renderer>(ours[i].renderers); if (!far.Remove(gameBall)) continue; foreach (Extra x in extras) if (x.tag == "azm" || x.tag == "elm") far.Add(x.own); ours[i].renderers = far.ToArray(); }
        ChicaneHD.log.LogInfo("Chicane HD built: " + extras.Count + " meshes, " + replaced.Count + " replacements, " + (eye != null ? "ball" : "no ball") + ", " + bays.Count + " bays.");
    }

    // the bay a part of the bay or of its door belongs to
    Bay BayAt(Transform h, bool inside)
    {
        foreach (Bay b in bays) if (b.For(h)) return b; string side = h.name.EndsWith("_L", StringComparison.Ordinal) ? "L" : "R"; Transform bay = ResolvePart("weaponbay_" + side), leaf = ResolvePart("weaponbay_" + side + "/weaponDoorHinge_" + side + "a/weaponDoorHinge_" + side + "b/weaponDoor_" + side); if (bay == null || leaf == null) return null; var n = new Bay(bay, leaf); bays.Add(n); return n;
    }

    Extra Add(string name, Transform h, Renderer host, Mesh m, string kinds, bool shadow, string tag)
    {
        var o = new GameObject("chd_" + name) { layer = host.gameObject.layer }; o.transform.SetParent(h, false); o.AddComponent<MeshFilter>().sharedMesh = m; var r = o.AddComponent<MeshRenderer>(); r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.lightProbeUsage = host.lightProbeUsage; r.reflectionProbeUsage = host.reflectionProbeUsage; r.renderingLayerMask = host.renderingLayerMask;
        o.SetActive(false); var x = new Extra { own = r, host = host, kinds = kinds, tag = tag }; extras.Add(x); return x;
    }

    void Materials()
    {
        if (detail != null) return; Material solid = null, glass = null; foreach (Renderer r in all) foreach (Material m in r.sharedMaterials) { if (m == null) continue; if (solid == null && m.name.StartsWith("jet_mechanical", StringComparison.Ordinal)) solid = m; if (glass == null && m.name.StartsWith("AttackHelo1_glass", StringComparison.Ordinal) && !m.name.StartsWith("AttackHelo1_glass_int", StringComparison.Ordinal)) glass = m; }
        if (solid == null || glass == null) throw new InvalidOperationException("The game's metal or glass material was not found");
        detail = new Material(solid) { name = "Chicane HD details", hideFlags = HideFlags.HideAndDontSave }; foreach (string p in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" }) if (detail.HasProperty(p)) { detail.SetTexture(p, null); detail.SetTextureScale(p, Vector2.one); detail.SetTextureOffset(p, Vector2.zero); }
        detail.SetColor("_BaseColor", Color.white); worn[0] = detail; float gloss = detail.HasProperty("_Smoothness") ? detail.GetFloat("_Smoothness") : 0f;
        for (int i = 1; i < Steps; i++) { float k = i / (Steps - 1f); worn[i] = new Material(detail) { name = "Chicane HD details, scorched " + i, hideFlags = HideFlags.HideAndDontSave }; worn[i].SetColor("_BaseColor", Color.Lerp(Color.white, new Color(0.13f, 0.12f, 0.11f), Mathf.Pow(k, 1.25f))); if (gloss > 0f) worn[i].SetFloat("_Smoothness", gloss * (1f - 0.7f * k)); }
        pane = new Material(glass) { name = "Chicane HD sensor window", hideFlags = HideFlags.HideAndDontSave }; if (pane.HasProperty("_Color")) pane.SetColor("_Color", new Color(0.30f, 0.33f, 0.35f, 0.07f));
        crazed = new Material(pane) { name = "Chicane HD sensor window, crazed", hideFlags = HideFlags.HideAndDontSave }; gone = new Material(pane) { name = "Chicane HD sensor window, broken out", hideFlags = HideFlags.HideAndDontSave }; if (pane.HasProperty("_Color")) { crazed.SetColor("_Color", new Color(0.62f, 0.64f, 0.63f, 0.62f)); gone.SetColor("_Color", new Color(0f, 0f, 0f, 0f)); }
        for (int i = 0; i < Steps; i++) { bayWorn[i] = new Material(worn[i]) { name = "Chicane HD weapon bay " + i, hideFlags = HideFlags.HideAndDontSave }; bayWorn[i].EnableKeyword("_NORMALMAP"); if (bayWorn[i].HasProperty("_BumpScale")) bayWorn[i].SetFloat("_BumpScale", 1f); }
        foreach (string n in new[] { "detail_b", "detail_m", "bay_b", "bay_m", "bay_n" }) { Texture2D t = Skins.Get(n); if (t != null) TextureReady(n, t); }
    }

    internal static void TextureReady(string name, Texture2D t)
    {
        if (detail == null) return; if (name.StartsWith("bay_", StringComparison.Ordinal)) { string p = name == "bay_b" ? "_BaseMap" : name == "bay_m" ? "_MetallicGlossMap" : "_BumpMap"; foreach (Material m in bayWorn) if (m.HasProperty(p)) { m.SetTexture(p, t); if (name == "bay_b" && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t); } return; }
        foreach (Material m in worn) { if (name == "detail_b") { m.SetTexture("_BaseMap", t); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t); } else if (name == "detail_m") m.SetTexture("_MetallicGlossMap", t); }
    }

    internal void Show(bool hd)
    {
        if (failed || !built) { dirty = true; return; }
        try
        {
            foreach (Extra x in extras) if (x.own != null) x.own.gameObject.SetActive(hd);
            if (gameBall != null) gameBall.forceRenderingOff = hd;                      // in none of our levels, so Unity would draw it at any distance, inside ours
            if (group != null) group.SetLODs(hd ? ours : original); shown = hd; seen = int.MinValue; if (hd) Follow();
        }
        catch (Exception e) { Fail(e); }
    }

    // ours take the host's own paint (so livery and scorching match) and vanish when the game hides the host
    internal void Follow()
    {
        if (!built || failed) return;
        foreach (Extra x in extras)
        {
            if (x.own == null) continue; if (x.host == null) { x.own.enabled = false; continue; } if (x.bay != null && x.tag == "b") x.bay.Look(); bool draw = x.host.enabled && (x.bay == null ? x.tag != "b" && x.tag != "d" && x.tag != "k" : x.bay.Draws(x.tag)); if (x.own.enabled != draw) x.own.enabled = draw; if (x.own.gameObject.layer != x.host.gameObject.layer) x.own.gameObject.layer = x.host.gameObject.layer;
            Material s = x.host.sharedMaterial; float hp = s != null && s.HasProperty(HitPoints) ? s.GetFloat(HitPoints) : 100f; int l = hp > 85f ? 0 : Mathf.Clamp(Mathf.CeilToInt((85f - hp) / 85f * (Steps - 1)), 1, Steps - 1), g = hp > 50f ? 0 : hp > 25f ? 1 : 2; l += g * 100; if (x.bay != null && x.tag == "b") x.bay.holed = hp < 50f; if (s == x.skin && l == x.level) continue;
            x.skin = s; x.level = l; // sensor glass crazes below 50 hit points and is broken out below 25; lenses do not scorch, their glass goes instead
            if (x.kinds.Length == 0) { x.own.sharedMaterials = x.host.sharedMaterials; continue; } var set = new Material[x.kinds.Length]; for (int i = 0; i < set.Length; i++) { char c = x.kinds[i]; set[i] = c == 'p' ? s : c == 'd' ? worn[l % 100] : c == 'b' ? bayWorn[l % 100] : c == 'g' ? (g == 0 ? pane : g == 1 ? crazed : gone) : detail; } x.own.sharedMaterials = set;
        }
    }

    // ------------------------------------------------------------------------------------------------ flares
    // Every machine replays each shot and counts this aircraft's flares itself, so the count here is what this player's game believes.
    int Fired(int left) { int most = Mathf.Max(1, Most(ejector) > 0 ? Most(ejector) : left); int gone = Mathf.Clamp(most - left, 0, most); return most == 72 ? gone : Mathf.RoundToInt(gone * 72f / most); }

    void Count(int left)
    {
        seen = left; int gone = Fired(left), have = (mags[0] != null ? mags[0].empty : 0) + (mags[1] != null ? mags[1].empty : 0); if (gone == have) return;
        if (mags[0] != null) mags[0].Set((gone + 1) / 2); if (mags[1] != null) mags[1].Set(gone / 2);                       // rearmed, part loaded, or joined late: the left one fires first
    }

    internal void Launched(IRFlare flare, Transform point, Vector3 speed)
    {
        if (!built || !shown || failed || noFlares || ejector == null || flare == null || point == null) return; Magazine g = mags[transform.InverseTransformPoint(point.position).x > 0f ? 1 : 0]; if (g == null || g.host == null || g.empty >= 36) return;
        until[g.side] = Time.time + hold; int cell = g.Next(); if (Most(ejector) > 72) g.Set(Mathf.Min(g.empty, 36)); else g.Set(g.empty + 1);
        if (!ChicaneHD.flaresOn) return;
        if ((g.Mouth(cell) - point.position).sqrMagnitude > 1.2f * 1.2f) return;                                              // the boom with the wells is no longer beside the game's launch point
        FlareShow.Go(flare, g, cell, speed - point.forward * 40f, detail);                                                // 40 m/s is the game's own throw; what is left is the aircraft's speed
    }
}

// one side's 36 cells: two magazines of 6 by 3
class Magazine
{
    static readonly Dictionary<int, Mesh> patterns = new Dictionary<int, Mesh>(); readonly int id; readonly int[] order; readonly Vector3[] cells; internal readonly Transform host; internal readonly Vector3 at, right, up, outward; internal MeshFilter filter; internal int empty, side; internal ChicaneLook look;

    internal Magazine(int id, string[] q, int[] order, Transform host)
    {
        this.id = id; this.order = order; this.host = host; at = Files.V3(q[2]); right = Files.V3(q[3]); up = Files.V3(q[4]); outward = Files.V3(q[5]); string[] c = q[6].Split(' '); cells = new Vector3[c.Length / 3]; for (int i = 0; i < cells.Length; i++) cells[i] = new Vector3(Files.F(c[3 * i]), Files.F(c[3 * i + 1]), Files.F(c[3 * i + 2])); known[id] = this; if (cells.Length != 36 || order.Length != 36) throw new InvalidDataException("rig.txt");
    }

    static readonly Magazine[] known = new Magazine[2]; static int ready;
    internal static void Prepare() { if (ready < 74 && known[ready / 37] != null) { known[ready / 37].Pattern(ready % 37); ready++; } }          // one lid pattern a frame, before they are needed
    internal Mesh Full() { return Pattern(0); }
    internal int Next() { return order[Mathf.Clamp(empty, 0, 35)]; }
    internal void Set(int gone) { gone = Mathf.Clamp(gone, 0, 36); if (gone == empty) return; empty = gone; if (filter != null) filter.sharedMesh = Pattern(gone); }
    internal Vector3 Mouth(int cell) { Vector3 c = cells[cell]; return host.TransformPoint(at + right * c.x + up * c.y + outward * c.z); }

    Mesh Pattern(int gone)                                                    // the lids still there, as one mesh, shared by every Chicane
    {
        int key = id * 64 + gone; Mesh m; if (patterns.TryGetValue(key, out m) && m != null) return m; Mesh one = Files.Get("cap"); Vector3[] v = one.vertices, n = one.normals; Vector2[] u = one.uv; int[] t = one.triangles; int left = 36 - gone; var V = new Vector3[v.Length * left]; var N = new Vector3[V.Length]; var U = new Vector2[V.Length]; var T = new int[t.Length * left]; bool flip = Vector3.Dot(Vector3.Cross(right, up), outward) < 0f;
        for (int k = 0; k < left; k++)
        {
            int o = order[gone + k]; Vector3 c = cells[o]; float tone = (((o * 37) % 11) / 10f - 0.5f) * 0.1f; int a = k * v.Length, b = k * t.Length; for (int i = 0; i < v.Length; i++) { V[a + i] = at + right * (v[i].x + c.x) + up * (v[i].y + c.y) + outward * (v[i].z + c.z); N[a + i] = right * n[i].x + up * n[i].y + outward * n[i].z; U[a + i] = u[i] + new Vector2(tone, 0f); }
            for (int i = 0; i < t.Length; i += 3) { T[b + i] = a + t[i]; T[b + i + 1] = a + t[i + (flip ? 2 : 1)]; T[b + i + 2] = a + t[i + (flip ? 1 : 2)]; }
        }
        m = new Mesh { name = "chd_caps_" + key, hideFlags = HideFlags.HideAndDontSave, vertices = V, normals = N, uv = U, triangles = T }; m.RecalculateBounds(); m.RecalculateTangents(); m.UploadMeshData(true); return patterns[key] = m;
    }
}

// The sensor ball: housing turns left and right, ball nods inside it. Only our own objects turn; the game's own part, which carries the targeting camera, is never touched.
// Rates and stops after the WESCAM MX-25D sheet (40 degrees a second at most), narrowed to what the nose leaves free: any further and a window would run into the cowl (gimbal.py).
class Eye
{
    const float Rate = 40f, Push = 110f, Side = 40f, Up = 8f, Down = -45f;
    static readonly AccessTools.FieldRef<Aircraft, TargetCam> CamOf = AccessTools.FieldRefAccess<Aircraft, TargetCam>("targetCam"); static readonly AccessTools.FieldRef<TargetCam, Camera> Lens = AccessTools.FieldRefAccess<TargetCam, Camera>("cam"); static readonly AccessTools.FieldRef<TargetCam, Transform> Mount = AccessTools.FieldRefAccess<TargetCam, Transform>("currentMount");
    readonly Aircraft craft; readonly Transform game, nose; internal readonly Transform housing, ball; readonly Renderer host; float yaw, pitch, vy, vp, wait, wantYaw, wantPitch;

    internal Eye(Aircraft a, Transform gamePart, Renderer r)
    {
        craft = a; game = gamePart; nose = gamePart.parent; host = r; housing = new GameObject("chd_housing").transform; housing.SetParent(nose, false); housing.localPosition = gamePart.localPosition; ball = new GameObject("chd_ball").transform; ball.SetParent(housing, false); wait = UnityEngine.Random.Range(0f, 3f);
    }

    internal void Step()
    {
        if (host == null || nose == null || housing == null) return; float dt = Mathf.Min(Time.deltaTime, 0.1f); if (dt <= 0f) return; float y, p;
        if (craft == null || craft.disabled) return;                                            // no power: it stays as it fell
        Vector3 look; bool live = craft.Ignition;
        if (!live) { y = 0f; p = 0f; }                                                          // engines off: stowed ahead
        else if (Target(out look)) { Angles(look, out y, out p); wait = 0f; }
        else { wait -= dt; if (wait <= 0f) { wait = UnityEngine.Random.Range(2.5f, 7f); wantYaw = Mathf.Clamp(wantYaw + UnityEngine.Random.Range(-35f, 35f), -36f, 36f); wantPitch = UnityEngine.Random.Range(-16f, 1f); } y = wantYaw; p = wantPitch; }
        Turn(ref yaw, ref vy, Mathf.Clamp(y, -Side, Side), dt); Turn(ref pitch, ref vp, Mathf.Clamp(p, Down, Up), dt); housing.localRotation = Quaternion.Euler(0f, yaw, 0f); ball.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
    }

    bool Target(out Vector3 look)
    {
        look = Vector3.zero; TargetCam c = CamOf(craft); if (c != null && c.isActiveAndEnabled) { Camera l = Lens(c); if (l != null && l.enabled && Mount(c) == game) { look = game.forward; return true; } }          // the player's own targeting picture is live: look exactly where it looks
        if (craft.weaponManager != null) { List<Unit> t = craft.weaponManager.GetTargetList(); if (t != null) for (int i = 0; i < t.Count; i++) if (t[i] != null && !t[i].disabled) { look = t[i].transform.position - housing.position; return look.sqrMagnitude > 1f; } }
        CameraStateManager m = SceneSingleton<CameraStateManager>.i; if (m != null && m.currentState == m.cockpitState && m.followingUnit == craft && GameManager.IsLocalAircraft(craft)) { Camera v = Camera.main; if (v != null) { look = v.transform.forward; return true; } }                                      // slaved to the pilot's head
        return false;
    }

    void Angles(Vector3 world, out float y, out float p) { Vector3 d = nose.InverseTransformDirection(world).normalized; y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; p = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg; if (Mathf.Abs(y) > 150f) y = Mathf.Abs(yaw) > 1f ? Mathf.Sign(yaw) * Side : Mathf.Sign(y) * Side; }

    static void Turn(ref float at, ref float v, float to, float dt)                           // speeds up, holds the top rate, and brakes in time to stop on the mark
    {
        float e = to - at, best = Mathf.Sign(e) * Mathf.Min(Rate, Mathf.Sqrt(2f * Push * 0.8f * Mathf.Abs(e))); v = Mathf.MoveTowards(v, best, Push * dt); float s = v * dt; if (Mathf.Abs(e) <= Mathf.Abs(s) || Mathf.Abs(e) < 0.02f) { at = to; if (Mathf.Abs(v) < 6f) v = 0f; } else at += s;
    }
}

// A flare as it looks. The game's own flare object is never moved, changed or timed: missiles go for it exactly as before. While the mod is on it is only not drawn (glow, smoke, lamp),
// and this one is drawn instead: a grain that leaves one real cell along the cell's axis with the aircraft's speed, lights a couple of metres out, slows, falls, burns and smokes on its own path,
// for as long as the game's flare burns. The two may drift apart by a little. Switching the mod off gives the game's pictures back, also for flares in the air.
class FlareShow : MonoBehaviour
{
    class Bit { public GameObject o; public Vector3 v, axis; public float spin, age, life; public bool used; }
    class Hidden { public IRFlare flare; public Renderer glow, smoke; public Light lamp; }
    class Shot { public Magazine from; public int cell; public GameObject grain; public ParticleSystem trail; public Vector3 v, carried; public float age, light, burn, last, spin; public bool gone, lit, down; }
    const float Speed = 40f, Drag = 0.005f, Far = 2500f; const int Most = 72, Lamps = 4;
    static FlareShow it; readonly List<Bit> lids = new List<Bit>(); readonly Stack<GameObject> grains = new Stack<GameObject>(); readonly Stack<ParticleSystem> trails = new Stack<ParticleSystem>(); readonly List<KeyValuePair<float, ParticleSystem>> fading = new List<KeyValuePair<float, ParticleSystem>>(); readonly List<Shot> shots = new List<Shot>(); readonly List<Hidden> hidden = new List<Hidden>();
    readonly Light[] lamps = new Light[Lamps]; Light mouthLamp; float mouthLit; int lid; ParticleSystem gas, flash, pattern; static readonly Color LampColour = new Color(1f, 0.80f, 0.55f);
    static readonly AccessTools.FieldRef<IRFlare, ParticleSystem> Glow = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("flareParticles"), Smoke = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("smokeParticles"); static readonly AccessTools.FieldRef<IRFlare, Light> Lamp = AccessTools.FieldRefAccess<IRFlare, Light>("flareLight"); static readonly AccessTools.FieldRef<IRFlare, float> Burn = AccessTools.FieldRefAccess<IRFlare, float>("burnTime");

    internal static void Go(IRFlare flare, Magazine g, int cell, Vector3 carried, Material paint)
    {
        if (Datum.origin == null) return; Camera cam = Camera.main; if (cam == null || (cam.transform.position - g.host.position).sqrMagnitude > Far * Far) return;            // too far to tell: the game's own picture will do
        if (it != null && it.mouthLamp == null) { Destroy(it.gameObject); it = null; }
        if (it == null) { var o = new GameObject("chd_flares"); o.transform.SetParent(Datum.origin, false); it = o.AddComponent<FlareShow>(); if (!it.Setup(flare)) { Destroy(o); it = null; return; } } it.enabled = true; it.Take(flare, g, cell, carried, paint);
    }
    // the mod is switched off: the game's flares are drawn again
    internal static void Off() { if (it != null) it.Finish(); }

    bool Setup(IRFlare f)
    {
        ParticleSystem s = Smoke(f), w = Glow(f); if (s == null || w == null) return false; gas = Puffs("gas", s.GetComponent<ParticleSystemRenderer>(), 500); flash = Puffs("flash", w.GetComponent<ParticleSystemRenderer>(), 600);
        ParticleSystem.SizeOverLifetimeModule z = gas.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.10f), new Keyframe(0.2f, 0.55f), new Keyframe(1f, 1f)));
        ParticleSystem.ColorOverLifetimeModule c = gas.colorOverLifetime; c.enabled = true; var fade = new Gradient(); fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.4f, 0.3f), new GradientAlphaKey(0f, 1f) }); c.color = fade;
        ParticleSystem.LimitVelocityOverLifetimeModule d = gas.limitVelocityOverLifetime; d.enabled = true; d.limit = 1000f; d.dampen = 0f; d.drag = 6f; d.multiplyDragByParticleSize = false; d.multiplyDragByParticleVelocity = false;             // air stops the gas at once: the aircraft flies out of it
        ParticleSystem.ForceOverLifetimeModule p = gas.forceOverLifetime; p.enabled = true; p.space = ParticleSystemSimulationSpace.World; p.y = -9f;                                        // rotor wash
        pattern = Instantiate(s, transform); pattern.name = "smoke pattern"; pattern.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); pattern.gameObject.SetActive(false); 
        for (int i = 0; i < Lamps; i++) lamps[i] = NewLamp("flare lamp", 220f, LampColour); mouthLamp = NewLamp("mouth lamp", 4f, new Color(1f, 0.78f, 0.52f)); return true;
    }
    Light NewLamp(string name, float range, Color colour) { var o = new GameObject(name); o.transform.SetParent(transform, false); Light l = o.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.color = colour; l.shadows = LightShadows.None; l.enabled = false; return l; }

    ParticleSystem Puffs(string name, ParticleSystemRenderer like, int most)
    {
        var o = new GameObject(name); o.transform.SetParent(transform, false); ParticleSystem p = o.AddComponent<ParticleSystem>(); p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ParticleSystem.MainModule m = p.main; m.playOnAwake = false; m.loop = false; m.maxParticles = most; m.simulationSpace = ParticleSystemSimulationSpace.Custom; m.customSimulationSpace = Datum.origin; m.startSpeed = 0f;
        ParticleSystem.EmissionModule e = p.emission; e.enabled = false; ParticleSystem.ShapeModule s = p.shape; s.enabled = false; var r = o.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = like.sharedMaterial; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off; return p;
    }

    GameObject Piece(string mesh, Material paint) { var o = new GameObject("chd_" + mesh); o.transform.SetParent(transform, false); o.AddComponent<MeshFilter>().sharedMesh = Files.Get(mesh); var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = paint; r.shadowCastingMode = ShadowCastingMode.Off; o.SetActive(false); return o; }
    ParticleSystem Trail()
    {
        ParticleSystem p; if (trails.Count > 0) p = trails.Pop(); else { p = Instantiate(pattern, transform); p.name = "smoke"; } p.gameObject.SetActive(true); var r = p.GetComponent<Renderer>(); r.enabled = true; ParticleSystem.MainModule m = p.main; m.simulationSpace = ParticleSystemSimulationSpace.Custom; m.customSimulationSpace = Datum.origin; ParticleSystem.EmissionModule e = p.emission; e.enabled = false; p.Clear(false); p.Play(false); return p;
    }
    Vector3 Local(Vector3 p) { return Datum.origin.InverseTransformPoint(p); }
    Vector3 LocalWay(Vector3 v) { return Datum.origin.InverseTransformDirection(v); }

    // The game gives a flare a deep orange light of 20 at any hour; on the ground 14 m below that changes nothing one can see (measured: under 1 %), day or night. Burning magnesium is nearly white and outshines
    // the moon many times over, but not the sun. The picture's exposure does not adapt, so the strength does: weak in daylight, strong in the dark. Light only; the heat seekers look for is the game's own.
    // Yardstick: the US Army gives 125,000 candela for its M127A1 magnesium signal flare; no visible figure is published for decoys. 14 m away that is 640 lux: under 1 % of the sun, thousands of times the full moon.
    // By day the game's own 20 is therefore enough. By night 2000 is still far below the true ratio, because the game's nights are shown much brighter than real ones.
    const float ByDay = 20f, ByNight = 2000f; float dark;
    static float Darkness() { LevelInfo w = NetworkSceneSingleton<LevelInfo>.i; Light sun = w != null ? w.sun : null; if (sun == null) return 0f; return 1f - Mathf.Clamp01(sun.isActiveAndEnabled ? sun.intensity * Mathf.Clamp01(-sun.transform.forward.y * 4f) / 3f : 0f); }

    // at the moment the game launches, in a physics step: its flare goes undrawn, ours waits for the next picture
    void Take(IRFlare flare, Magazine g, int cell, Vector3 carried, Material paint)
    {
        if (shots.Count >= Most) return; if (lids.Count < 40) lids.Add(new Bit { o = Piece("lid", paint) }); GameObject o = grains.Count > 0 ? grains.Pop() : Piece("grain", paint); float burn = Burn(flare);
        shots.Add(new Shot { from = g, cell = cell, grain = o, carried = carried, light = UnityEngine.Random.Range(0.05f, 0.08f), burn = burn > 0f ? burn : 4f, spin = UnityEngine.Random.Range(-500f, 500f) });
        ParticleSystem q = Glow(flare), k = Smoke(flare); var h = new Hidden { flare = flare, glow = q != null ? q.GetComponent<Renderer>() : null, smoke = k != null ? k.GetComponent<Renderer>() : null, lamp = Lamp(flare) }; if (h.glow != null) h.glow.enabled = false; if (h.smoke != null) h.smoke.enabled = false; if (h.lamp != null) h.lamp.enabled = false; hidden.Add(h);
    }

    // the first picture after that: everything leaves the cell where the cell is drawn. (The game draws the aircraft up to one physics step behind its true place, so the launch moment itself is no use for this.)
    void Leave(Shot s)
    {
        s.gone = true; if (s.from.host == null) { s.burn = 0f; return; } Vector3 mouth = s.from.Mouth(s.cell), way = s.from.host.TransformDirection(s.from.outward).normalized, up = s.from.host.TransformDirection(s.from.up).normalized; Quaternion pose = Quaternion.LookRotation(way, up); s.v = s.carried + way * (Speed + UnityEngine.Random.Range(-0.6f, 0.6f)); s.grain.transform.SetPositionAndRotation(mouth - way * 0.095f, pose); s.grain.SetActive(true);
        lid = (lid + 1) % lids.Count; Bit b = lids[lid]; b.used = true; b.age = 0f; b.life = 3f; b.v = s.v + way * UnityEngine.Random.Range(1f, 5f) + UnityEngine.Random.insideUnitSphere * 2.5f; b.axis = UnityEngine.Random.onUnitSphere; b.spin = UnityEngine.Random.Range(900f, 2600f); b.o.transform.SetPositionAndRotation(mouth, pose); b.o.SetActive(true);
        for (int i = 0; i < 10; i++)
        {
            float k = i / 9f; gas.Emit(new ParticleSystem.EmitParams { position = Local(mouth + way * (0.03f + 0.55f * k)), velocity = LocalWay(s.carried + way * Mathf.Lerp(3f, 24f, k) + UnityEngine.Random.insideUnitSphere * 1.5f), startSize = UnityEngine.Random.Range(0.35f, 0.80f), startLifetime = UnityEngine.Random.Range(0.4f, 0.95f), rotation = UnityEngine.Random.Range(0f, 360f), startColor = new Color(0.80f, 0.80f, 0.79f, UnityEngine.Random.Range(0.22f, 0.42f)) }, 1);
        }
        flash.Emit(new ParticleSystem.EmitParams { position = Local(mouth + way * 0.05f), velocity = LocalWay(s.carried + way * 2f), startSize = 0.20f, startLifetime = 0.045f, rotation = UnityEngine.Random.Range(0f, 360f), startColor = new Color(1f, 0.80f, 0.55f, 1f) }, 1);
        mouthLamp.transform.position = mouth + way * 0.15f; mouthLamp.intensity = Mathf.Lerp(4f, 12f, dark); mouthLamp.enabled = true; mouthLit = 0.05f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime; bool busy = false; if (mouthLamp == null || Datum.origin == null) { Destroy(gameObject); it = null; return; } if (mouthLamp.enabled) { mouthLit -= dt; busy = true; if (mouthLit <= 0f) mouthLamp.enabled = false; }
        for (int i = hidden.Count - 1; i >= 0; i--) { Hidden h = hidden[i]; if (h.flare == null && h.smoke == null) { hidden.RemoveAt(i); continue; } if (h.lamp != null && h.lamp.enabled) h.lamp.enabled = false; }
        int lampsUsed = 0, burning = 0; if (shots.Count > 0) { dark = Darkness(); foreach (Shot s in shots) if (s.lit) burning++; } float strength = Mathf.Lerp(ByDay, ByNight, dark) * (1f + 0.1f * Mathf.Clamp(burning - Lamps, 0, 10));          // no more than four lamps reach any one surface, so in a long burst each stands for several flares
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot s = shots[i]; busy = true; Transform t = s.grain.transform; if (!s.gone) { if (s.from.look != null && !s.from.look.DoorOpen(s.from.side) && (s.last += Time.deltaTime) < 0.25f) continue; s.last = 0f; Leave(s); continue; }          // a flare never goes through a shut door
            float left = Mathf.Min(dt, 0.25f); s.age += dt; Vector3 before = t.position;
            while (left > 0f && !s.down) { float h = Mathf.Min(left, 0.02f); left -= h; s.v += (Physics.gravity - s.v * (s.v.magnitude * Drag)) * h; t.position += s.v * h; }
            if (!s.down)
            {
                RaycastHit hit; Vector3 step = t.position - before; float far = step.magnitude; if (s.age > 0.15f && far > 1e-4f && Physics.Raycast(before, step / far, out hit, far + 0.05f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore)) { t.position = hit.point + hit.normal * 0.05f; s.v = Vector3.zero; s.down = true; }
                t.rotation = Quaternion.AngleAxis(s.spin * dt, t.right) * t.rotation;
            }
            if (s.age < s.light) continue; float b = s.age - s.light, end = s.burn - s.age;
            if (end <= 0f || t.position.y < Datum.LocalSeaY) { End(s); shots.RemoveAt(i); continue; }
            if (!s.lit) { s.lit = true; s.grain.SetActive(false); s.trail = Trail(); s.trail.transform.position = t.position; }
            // the burning grain: a white-hot core every picture, and sparks that stay behind
            float grow = Mathf.Clamp01(0.3f + b / 0.15f) * Mathf.Clamp01(end / 0.5f); flash.Emit(new ParticleSystem.EmitParams { position = Local(t.position), velocity = LocalWay(s.v), startSize = Mathf.Lerp(0.12f, Mathf.Lerp(0.60f, 0.85f, dark), grow) * UnityEngine.Random.Range(0.85f, 1.15f), startLifetime = Mathf.Max(dt * 1.15f, 0.010f), rotation = UnityEngine.Random.Range(0f, 360f), startColor = new Color(1f, 0.88f, 0.70f, 1f) }, 1);
            if (UnityEngine.Random.value < dt * 14f) flash.Emit(new ParticleSystem.EmitParams { position = Local(t.position), velocity = LocalWay(s.v * 0.6f + UnityEngine.Random.insideUnitSphere * 4f), startSize = UnityEngine.Random.Range(0.06f, 0.18f), startLifetime = UnityEngine.Random.Range(0.15f, 0.45f), startColor = new Color(1f, 0.72f, 0.42f, 1f) }, 1);
            s.last += dt * Mathf.Clamp(s.v.magnitude, 6f, 120f); if (s.last > 3.5f || !s.trail.IsAlive(false)) { s.last = 0f; s.trail.transform.position = t.position; s.trail.Emit(new ParticleSystem.EmitParams { position = Local(t.position), velocity = LocalWay(s.v * 0.02f + UnityEngine.Random.insideUnitSphere * 0.5f) }, 1); }
            if (lampsUsed < Lamps) { Light l = lamps[lampsUsed++]; l.transform.position = t.position; float off = s.from.host != null ? (t.position - s.from.host.position).sqrMagnitude : 1e6f; l.intensity = Mathf.Min(strength, 6f * off) * grow * (0.80f + 0.25f * Mathf.PerlinNoise(s.age * 14f, s.spin)); l.enabled = true; }                     // the newest four light their surroundings
        }
        for (int i = lampsUsed; i < Lamps; i++) if (lamps[i].enabled) lamps[i].enabled = false;
        for (int i = fading.Count - 1; i >= 0; i--) { busy = true; if (Time.time < fading[i].Key) continue; ParticleSystem p = fading[i].Value; fading.RemoveAt(i); if (p != null) { p.Clear(false); p.gameObject.SetActive(false); trails.Push(p); } }
        foreach (Bit b in lids)
        {
            if (!b.used) continue; b.age += dt; if (b.age > b.life) { b.used = false; b.o.SetActive(false); continue; } busy = true; b.v += Physics.gravity * dt; b.v *= Mathf.Exp(-3.2f * dt); b.spin *= Mathf.Exp(-0.5f * dt);        // light plastic: the air stops it quickly
            b.o.transform.position += b.v * dt; b.o.transform.rotation = Quaternion.AngleAxis(b.spin * dt, b.axis) * b.o.transform.rotation;
        }
        if (!busy && hidden.Count == 0 && !gas.IsAlive(true) && !flash.IsAlive(true)) enabled = false;                    // nothing runs between bursts
    }

    void End(Shot s) { s.grain.SetActive(false); grains.Push(s.grain); if (s.trail != null) fading.Add(new KeyValuePair<float, ParticleSystem>(Time.time + 11f, s.trail)); s.trail = null; }          // the smoke hangs on after the light is out
    void Finish()
    {
        foreach (Shot s in shots) { if (s.grain != null) { s.grain.SetActive(false); grains.Push(s.grain); } if (s.trail != null) { s.trail.Clear(false); s.trail.gameObject.SetActive(false); trails.Push(s.trail); } } shots.Clear(); foreach (var f in fading) if (f.Value != null) { f.Value.Clear(false); f.Value.gameObject.SetActive(false); trails.Push(f.Value); } fading.Clear();
        foreach (Bit b in lids) { b.used = false; if (b.o != null) b.o.SetActive(false); } foreach (Light l in lamps) if (l != null) l.enabled = false; if (mouthLamp != null) mouthLamp.enabled = false;
        foreach (Hidden h in hidden) { if (h.glow != null) h.glow.enabled = true; if (h.smoke != null) h.smoke.enabled = true; if (h.lamp != null && h.flare != null && Burn(h.flare) > 0f) h.lamp.enabled = true; } hidden.Clear();
    }
    void OnDestroy() { Finish(); if (it == this) it = null; }
}

// One internal weapon bay: its inside, the door's inside, the rack on the door and the two actuators. Drawn only while there is something to see: the door is not quite shut, or the skin is holed.
// The game's door, hardpoint and missiles are only read. The rack hangs on the door, exactly where the game hangs the missiles, and swings with it.
class Bay
{
    static readonly AccessTools.FieldRef<BayDoor, float> Open = AccessTools.FieldRefAccess<BayDoor, float>("openAmount");
    readonly BayDoor door; readonly Transform mount; internal bool holed, seen, rack = true; readonly List<Transform[]> rods = new List<Transform[]>(); readonly List<Vector3[]> ends = new List<Vector3[]>(); readonly Transform bay, leaf;

    internal Bay(Transform bay, Transform leaf) { this.bay = bay; this.leaf = leaf; door = leaf.GetComponentInParent<BayDoor>(); if (door != null) foreach (Transform t in door.transform) if (t.name.StartsWith("pyon_bay", StringComparison.Ordinal)) mount = t; }
    internal bool For(Transform h) { return h == bay || h == leaf; }
    internal void Rod(Transform body, Transform rod, Vector3 onBay, Vector3 onDoor) { rods.Add(new[] { body, rod }); ends.Add(new[] { onBay, onDoor }); Place(); }
    internal bool Draws(string tag) { return seen && (tag != "k" || rack); }

    // true when something has to be shown or hidden
    internal bool Step()
    {
        bool now = holed || door == null || Open(door) > 0.002f; if (now) Place(); if (now == seen) return false; seen = now; if (now) Look(); return true;
    }

    // the Scythe-type missiles come with a pylon and launchers of their own; every other load, and an empty bay, uses the quad rack
    internal void Look() { rack = true; if (mount == null) return; foreach (Transform t in mount) if (t.name.StartsWith("IRMS", StringComparison.Ordinal)) rack = false; }

    void Place()
    {
        if (bay == null || leaf == null) return;
        for (int i = 0; i < rods.Count; i++) { if (rods[i][0] == null || rods[i][1] == null) continue; Vector3 a = bay.TransformPoint(ends[i][0]), b = leaf.TransformPoint(ends[i][1]), d = b - a; if (d.sqrMagnitude < 1e-4f) continue; rods[i][0].SetPositionAndRotation(a, Quaternion.LookRotation(d, bay.forward)); rods[i][1].SetPositionAndRotation(b, Quaternion.LookRotation(-d, bay.forward)); }
    }
}

