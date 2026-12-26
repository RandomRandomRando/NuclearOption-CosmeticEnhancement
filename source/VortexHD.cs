using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// A high-fidelity FS-20 Vortex. Pictures only: it swaps textures and adds child objects that have no collider and no rigidbody. The game's own meshes stay in place and are only left undrawn close up.
// Hit points, colliders, joints, mass, aiming, the flares' flight and seekers, and everything sent over the network stay the game's own.
[BepInPlugin("local.nuclearoption.vortexhd", "Vortex HD", "0.4.0")]
public class VortexHD : BaseUnityPlugin
{
    internal static ManualLogSource log; static bool broken; internal static bool on = true, flaresOn = true; internal static string dir;
    static ConfigEntry<bool> enabledCfg, flareCfg, preloadCfg; static ConfigEntry<KeyboardShortcut> toggle;
    internal static readonly List<VortexLook> looks = new List<VortexLook>();

    void Awake()
    {
        log = Logger; dir = Path.GetDirectoryName(Info.Location); PlayersCopy.PlayersGame.say = t => log.LogInfo(t);
        enabledCfg = Config.Bind("General", "Enabled", true, "Show the high-fidelity Vortex.");
        toggle = Config.Bind("General", "CompareKey", new KeyboardShortcut(KeyCode.F5, KeyCode.LeftControl), "Switch between the game's Vortex and the high-fidelity one.");
        flareCfg = Config.Bind("General", "FlareDispensers", true, "Flares leave a cell of the dispenser: cap, gas, flash. Off: the cells still empty and refill.");
        preloadCfg = Config.Bind("General", "LoadEarly", true, "Load the shared pictures in the main menu (about 160 MB), so the first Vortex causes no hitch.");
        if (toggle.Value.MainKey == KeyCode.F10) toggle.Value = new KeyboardShortcut(KeyCode.F5, KeyCode.LeftControl);      // up to 0.1.0 this was the missiles' key too
        on = enabledCfg.Value; flaresOn = flareCfg.Value; flareCfg.SettingChanged += (a, b) => { flaresOn = flareCfg.Value; if (!flaresOn) FlareShow.Off(); };
        try
        {
            Skins.Init(preloadCfg.Value && on); var h = new Harmony("local.nuclearoption.vortexhd"); Type me = typeof(VortexHD);
            h.Patch(AccessTools.Method(typeof(UnitPart), "SetLivery"), postfix: new HarmonyMethod(me, nameof(AfterPart)));
            h.Patch(AccessTools.Method(typeof(UnitPart), "ApplyDamage"), postfix: new HarmonyMethod(me, nameof(AfterHit)));
            h.Patch(AccessTools.Method(typeof(UnitPart), "SpawnFragments"), postfix: new HarmonyMethod(me, nameof(AfterHit)));
            h.Patch(AccessTools.Method(typeof(UnitPart), "Repair"), postfix: new HarmonyMethod(me, nameof(AfterHit)));
            h.Patch(AccessTools.Method(typeof(Aircraft), "SetCockpitRenderers"), postfix: new HarmonyMethod(me, nameof(AfterCockpit)));
            h.Patch(AccessTools.Method(typeof(IRFlare), "LaunchFlare"), postfix: new HarmonyMethod(me, nameof(AfterFlare)));
            if (Squadron.Load(dir)) try      // an extra, only where its paint is present: if the menu has changed in the game, everything else still works
            {
                h.Patch(AccessTools.Method(typeof(LoadoutSelector), "RefreshLiveryOptions", new[] { typeof(TMPro.TMP_Dropdown), typeof(List<ValueTuple<LiveryKey, string>>), typeof(AircraftDefinition), typeof(string), typeof(bool), typeof(bool) }), postfix: new HarmonyMethod(typeof(Squadron), nameof(Squadron.List)));
                foreach (string m in new[] { "SelectLivery", "LoadDefaults", "get_CurrentLivery" }) h.Patch(AccessTools.Method(typeof(LoadoutSelector), m), postfix: new HarmonyMethod(typeof(Squadron), nameof(Squadron.Chosen)));
            }
            catch (Exception e) { log.LogWarning("The private schemes are not in the livery list: " + e.Message); }
            log.LogInfo("Ready.");
        }
        catch (Exception e) { log.LogError(e); on = false; broken = true; try { new Harmony("local.nuclearoption.vortexhd").UnpatchSelf(); } catch (Exception f) { log.LogError(f); } }          // the game has changed: leave it exactly as it is
    }

    void Update()
    {
        Skins.Step(); if (broken) return;
        if (!toggle.Value.IsDown()) return;
        on = !on; Skins.Show(on); if (!on) FlareShow.Off(); foreach (VortexLook l in looks.ToArray()) if (l != null) l.Show(on); log.LogInfo(on ? "High-fidelity Vortex on" : "The game's Vortex on");
    }

    static VortexLook Look(UnitPart p)                                         // parts can be separate objects in the scene, so the aircraft is asked for by reference, never by parent
    {
        Aircraft a = p != null ? p.parentUnit as Aircraft : null; if (a == null) return null; VortexLook l; if (a.TryGetComponent(out l)) return l;
        MeshFilter f; if (!a.TryGetComponent(out f) || f.sharedMesh == null || f.sharedMesh.name != "smallFighter1_fuselage") return null; return a.gameObject.AddComponent<VortexLook>();
    }

    static void AfterPart(UnitPart __instance) { try { VortexLook l = Look(__instance); if (l != null) l.dirty = true; } catch (Exception e) { log.LogError(e); } }
    static void AfterHit(UnitPart __instance) { if (looks.Count == 0) return; try { Unit u = __instance.parentUnit; VortexLook l; if (u != null && u.TryGetComponent(out l)) l.check = true; } catch (Exception e) { log.LogError(e); } }
    static void AfterCockpit(Aircraft __instance) { try { VortexLook l; if (__instance.TryGetComponent(out l)) l.Follow(); } catch (Exception e) { log.LogError(e); } }
    static void AfterFlare(IRFlare __instance, Aircraft aircraft, Transform launchPoint, Vector3 launchVelocity)
    {
        if (aircraft == null) return; VortexLook l; if (!aircraft.TryGetComponent(out l)) return;
        try { l.Launched(__instance, launchPoint, launchVelocity); } catch (Exception e) { log.LogError(e); l.noFlares = true; }
    }
}

// ---------------------------------------------------------------------------------------------------- private schemes in the livery list
// Optional: paint schemes of a player's own, listed in private_schemes.txt beside the plugin, one a line: name|picture. Not part of the download. A livery travels to the other players as a number that
// their game must know, so these carry the navy scheme's number: everybody else sees plain BDF navy, and only this computer paints this player's own aircraft. The navy scheme itself is never changed.
static class Squadron
{
    static readonly List<string[]> all = new List<string[]>(); internal static string paint; internal static Aircraft preview;
    internal static bool Load(string dir) { string f = Path.Combine(dir, "private_schemes.txt"); if (File.Exists(f)) foreach (string l in File.ReadAllLines(f)) { string[] q = l.Split('|'); if (q.Length == 2) all.Add(q); } return all.Count > 0; }
    static string Of(string name) { foreach (string[] q in all) if (q[0] == name) return q[1]; return null; }

    internal static void List(TMPro.TMP_Dropdown liveryDropdown, List<ValueTuple<LiveryKey, string>> liveryOptions, AircraftDefinition aircraft)
    {
        try
        {
            MeshFilter f; if (aircraft == null || aircraft.unitPrefab == null || !aircraft.unitPrefab.TryGetComponent(out f) || f.sharedMesh == null || f.sharedMesh.name != "smallFighter1_fuselage") return;
            foreach (var o in liveryOptions)
            {
                if (o.Item1.Type != LiveryKey.KeyType.Builtin || o.Item2 == null || o.Item2.IndexOf("navy", StringComparison.OrdinalIgnoreCase) < 0) continue; LiveryKey navy = o.Item1;
                foreach (string[] q in all) { string n = q[0]; liveryOptions.Add(new ValueTuple<LiveryKey, string>(navy, n)); liveryDropdown.options.Add(new TMPro.TMP_Dropdown.OptionData(n)); }
                liveryDropdown.RefreshShownValue(); return;
            }
        }
        catch (Exception e) { VortexHD.log.LogError(e); }
    }

    internal static void Chosen(TMPro.TMP_Dropdown ___liveryDropdown, List<ValueTuple<LiveryKey, string>> ___liveryOptions, Aircraft ___aircraft)
    {
        try { int i = ___liveryDropdown.value; paint = i >= 0 && i < ___liveryOptions.Count ? Of(___liveryOptions[i].Item2) : null; preview = ___aircraft; VortexLook l; if (preview != null && preview.TryGetComponent(out l)) l.check = true; } catch (Exception e) { VortexHD.log.LogError(e); }
    }
}

// ---------------------------------------------------------------------------------------------------- files
static class Files
{
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    internal static Mesh Get(string name)
    {
        Mesh m; if (meshes.TryGetValue(name, out m)) return m; meshes[name] = null; if (!PlayersCopy.PlayersGame.Has(VortexHD.dir, name, ".bhm")) return null;
        byte[] b = PlayersCopy.PlayersGame.Mesh(VortexHD.dir, name, ".bhm"); if (b == null) { meshes.Remove(name); return null; } if (b.Length < 16 || b[0] != 'B' || b[1] != 'H' || b[2] != 'M' || b[3] != '1') throw new InvalidDataException("Bad mesh file: " + name);
        int n = BitConverter.ToInt32(b, 4), s = BitConverter.ToInt32(b, 8), at = 12; var count = new int[s]; for (int i = 0; i < s; i++) { count[i] = BitConverter.ToInt32(b, at); at += 4; }
        var v = new Vector3[n]; var nn = new Vector3[n]; var u = new Vector2[n]; var c = new Color32[n];
        for (int i = 0; i < n; i++, at += 12) v[i] = V3(b, at); for (int i = 0; i < n; i++, at += 12) nn[i] = V3(b, at);
        for (int i = 0; i < n; i++, at += 8) u[i] = new Vector2(BitConverter.ToSingle(b, at), BitConverter.ToSingle(b, at + 4)); for (int i = 0; i < n; i++, at += 4) c[i] = new Color32(b[at], b[at + 1], b[at + 2], b[at + 3]);
        m = new Mesh { name = "vohd_" + name, hideFlags = HideFlags.HideAndDontSave, vertices = v, normals = nn, uv = u, colors32 = c, subMeshCount = s };
        for (int k = 0; k < s; k++) { var t = new int[count[k] * 3]; Buffer.BlockCopy(b, at, t, 0, t.Length * 4); at += t.Length * 4; m.SetTriangles(t, k, false); }
        if (at != b.Length) throw new InvalidDataException("Wrong length: " + name);
        m.RecalculateBounds(); m.RecalculateTangents(); if (name != "cap") m.UploadMeshData(true); return meshes[name] = m;
    }
    static Vector3 V3(byte[] b, int a) { return new Vector3(BitConverter.ToSingle(b, a), BitConverter.ToSingle(b, a + 4), BitConverter.ToSingle(b, a + 8)); }
    internal static Vector3 V3(string s) { string[] q = s.Split(' '); return new Vector3(F(q[0]), F(q[1]), F(q[2])); }
    internal static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
}

// Textures: read in small pieces on another thread straight into the texture's own memory, sent to the graphics card one at a time, and put on the materials the aircraft already uses.
static class Skins
{
    static readonly int[] Ids = Array.ConvertAll(new[] { "_Livery", "_Basecolor", "_BasecolorDmg", "_Normal", "_NormalDmg", "_Metallic", "_AO", "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap" }, Shader.PropertyToID);
    static readonly string[] Shared = { "SmallFighter1_n", "SmallFighter1_m", "SmallFighter1_skin_dmg_b", "SmallFighter1_skin_dmg_n", "detail_b", "detail_m" };
    const string Navy = "SmallFighter1_skin_BDF_navy_b";                       // the squadron paint is the same picture with the tail and markings redone
    struct Slot : IEquatable<Slot> { public readonly Material mat; public readonly int prop; readonly int id; public Slot(Material m, int p) { mat = m; prop = p; id = m.GetInstanceID(); } public bool Equals(Slot o) { return id == o.id && prop == o.prop; } public override int GetHashCode() { return id * 31 + prop; } public override bool Equals(object o) { return o is Slot && Equals((Slot)o); } }          // the number is kept: a destroyed material can no longer give it
    class Swap { public Texture original; public string name; }
    class Job { public string name; public Texture2D tex; public Task task; }
    static readonly Dictionary<string, string> files = new Dictionary<string, string>(); static readonly Dictionary<string, Texture2D> loaded = new Dictionary<string, Texture2D>(); static readonly HashSet<string> asked = new HashSet<string>(); static readonly Queue<string> queue = new Queue<string>(); static Job job;
    static readonly Dictionary<Slot, Swap> swaps = new Dictionary<Slot, Swap>(); static readonly Dictionary<Texture, Texture> originals = new Dictionary<Texture, Texture>(); static readonly List<Material> mats = new List<Material>(); static Queue<string> meshes; static int wait = 120;

    internal static void Init(bool early)
    {
        foreach (string f in Directory.GetFiles(VortexHD.dir, "*.own")) files[Path.GetFileNameWithoutExtension(f)] = f; foreach (string f in Directory.GetFiles(VortexHD.dir, "*.vhd")) files[Path.GetFileNameWithoutExtension(f)] = f; if (!early) return;
        foreach (string s in Shared) Get(s); meshes = new Queue<string>(); foreach (string f in Directory.GetFiles(VortexHD.dir, "*.bhm")) meshes.Enqueue(Path.GetFileNameWithoutExtension(f)); foreach (string f in Directory.GetFiles(VortexHD.dir, "*.mrc")) meshes.Enqueue(Path.GetFileNameWithoutExtension(f));
    }

    internal static void Apply(Renderer r, string own)
    {
        r.GetSharedMaterials(mats);
        foreach (Material m in mats)
        {
            if (m == null) continue;
            foreach (int id in Ids)
            {
                if (!m.HasTexture(id)) continue; Texture t = m.GetTexture(id); if (t == null) continue; Texture was; if (originals.TryGetValue(t, out was)) t = was;             // a copy the game made of a material that already carried ours
                string name = t.name; if (!files.ContainsKey(name)) continue; if (own != null && name == Navy && files.ContainsKey(own)) name = own; swaps[new Slot(m, id)] = new Swap { original = t, name = name };                 // Workshop and custom skins are left alone
                PlayersCopy.PlayersGame.Seen(name, t); Texture2D hd = Get(name); if (hd != null) originals[hd] = t; m.SetTexture(id, hd != null && VortexHD.on ? hd : t);
            }
        }
    }

    internal static Texture2D Get(string name) { Texture2D t; if (loaded.TryGetValue(name, out t)) return t; if (files.ContainsKey(name) && asked.Add(name)) queue.Enqueue(name); return null; }

    internal static void Step()
    {
        if (wait > 0) { wait--; return; }
        if (making != null) { if (!making.IsCompleted) return; Task done = making; string n = made; making = null; if (done.IsFaulted) { VortexHD.log.LogError(done.Exception); loaded[n] = null; } else Start(n); return; }
        if (job == null)
        {
            if (queue.Count > 0) { Start(queue.Dequeue()); return; }
            if (meshes != null) { if (meshes.Count == 0) { meshes = null; VortexLook.Prepare(); } else try { Files.Get(meshes.Dequeue()); } catch (Exception e) { VortexHD.log.LogError(e); } }
            return;
        }
        if (!job.task.IsCompleted) return; Job j = job; job = null; wait = 2;
        if (j.task.IsFaulted) { VortexHD.log.LogError(j.task.Exception); loaded[j.name] = null; UnityEngine.Object.Destroy(j.tex); return; }
        j.tex.Apply(false, true); loaded[j.name] = j.tex;
        foreach (var s in swaps) if (s.Value.name == j.name && s.Key.mat != null) { originals[j.tex] = s.Value.original; if (VortexHD.on) s.Key.mat.SetTexture(s.Key.prop, j.tex); }
        VortexLook.TextureReady(j.name, j.tex);
    }

    static Task making; static string made;                                        // a picture being built from the player's own game
    static void Start(string name)
    {
        string f = files[name];
        try
        {
            if (f.EndsWith(".own", StringComparison.Ordinal)) { string c; Task w; PlayersCopy.PlayersGame.Picture(VortexHD.dir, f, name, out c, out w); if (w != null) { making = w; made = name; return; } if (c == null) { asked.Remove(name); return; } f = c; }
            var h = new byte[16]; using (FileStream s = File.OpenRead(f)) if (s.Read(h, 0, 16) != 16 || h[0] != 'V' || h[1] != 'H' || h[2] != 'D' || h[3] != '1') throw new InvalidDataException("Bad texture file: " + name);
            int size = BitConverter.ToInt32(h, 4), mips = BitConverter.ToInt32(h, 8); long skip = 16; if (size > 4096 && SystemInfo.graphicsMemorySize < 6000) { skip += (long)size * size; size /= 2; mips--; }             // small graphics cards get the 4096 step of the same picture
            var t = new Texture2D(size, size, TextureFormat.BC7, mips, BitConverter.ToInt32(h, 12) == 0) { name = name + "_HF", anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            NativeArray<byte> raw = t.GetRawTextureData<byte>(); if (new FileInfo(f).Length - skip != raw.Length) { UnityEngine.Object.Destroy(t); throw new InvalidDataException("Wrong length: " + name); }
            job = new Job { name = name, tex = t, task = Task.Run(() => { var piece = new byte[1 << 20]; using (FileStream s = File.OpenRead(f)) { s.Position = skip; int at = 0, n; while ((n = s.Read(piece, 0, piece.Length)) > 0) { NativeArray<byte>.Copy(piece, 0, raw, at, n); at += n; } } }) };
        }
        catch (Exception e) { VortexHD.log.LogError(e); loaded[name] = null; }
    }

    static readonly List<Slot> dead = new List<Slot>();
    internal static void Clean() { dead.Clear(); foreach (var s in swaps) if (s.Key.mat == null) dead.Add(s.Key); foreach (Slot s in dead) swaps.Remove(s); }
    internal static void Show(bool hd) { Clean(); foreach (var s in swaps) { if (s.Key.mat == null) continue; Texture2D t = hd ? Get(s.Value.name) : null; s.Key.mat.SetTexture(s.Key.prop, t != null ? t : s.Value.original); } }
}

// ---------------------------------------------------------------------------------------------------- one aircraft
public class VortexLook : MonoBehaviour
{
    const float NearHeight = 0.15f;                                             // share of the screen's height: about 100 m away
    enum Kind { Whole, Detail, Glass, Torn, Caps, Door }
    class Extra { public MeshRenderer own; public Renderer host; public Kind kind; public string subs; public Material skin; public int level = -1, count = -1, side = -1; public Vector3 pivot, axis, outward; public float angle; }
    static readonly Material[] detail = new Material[11]; static Material pane, crazed; static readonly int HitPoints = Shader.PropertyToID("_HitPoints");
    static readonly AccessTools.FieldRef<FlareEjector, int> Most = AccessTools.FieldRefAccess<FlareEjector, int>("maxAmmo"); static readonly AccessTools.FieldRef<FlareEjector, float> Interval = AccessTools.FieldRefAccess<FlareEjector, float>("ejectionInterval"); static readonly AccessTools.FieldRef<Countermeasure, int> Left = AccessTools.FieldRefAccess<Countermeasure, int>("ammo");
    static string[] partLines, rigLines; static readonly string[] Points = { "flareEjector_L", "flareEjector_r" }, Launchers = Points;     // the game's own firing order

    internal bool dirty = true, check, noFlares; bool built, failed, shown; float next; LODGroup group; LOD[] original, ours; readonly List<Extra> extras = new List<Extra>(); readonly List<Renderer> all = new List<Renderer>();
    FlareEjector ejector; readonly Magazine[] mags = new Magazine[2]; int seen = int.MinValue; Aircraft craft;

    string paint, flown; bool taken;                                          // the squadron's paint: the aircraft in the menu follows the list, the one being flown keeps what was chosen when it was taken
    string Paint() { if (craft != null && craft == Squadron.preview) return Squadron.paint; if (!taken && GameManager.IsLocalAircraft(craft)) { taken = true; flown = Squadron.paint; } return flown; }

    void Awake() { VortexHD.looks.Add(this); }
    // The flare launchers lie behind a pair of flush doors, as on the F-35. They move like this aircraft's own gun door: open in 1/30 s, shut in 1/10 s right behind the flare; in a burst they wait just long enough for the next one (the aircraft's own firing interval). No figure is published for the real doors.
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

    void OnDestroy() { VortexHD.looks.Remove(this); foreach (Extra x in extras) if (x.own != null) Destroy(x.own.gameObject); Skins.Clean(); }

    void LateUpdate()
    {
        if (failed) return;
        try
        {
            if (dirty) { dirty = false; if (!built) Build(); paint = Paint(); if (VortexHD.on != shown) Show(VortexHD.on); foreach (Renderer r in all) if (r != null) Skins.Apply(r, paint); Follow(); }
            if (!shown) return; if (doors.Count > 0) Doors(); if (ejector != null) { int a = Left(ejector); if (a != seen) Count(a); }
            if (check || Time.unscaledTime > next) { check = false; next = Time.unscaledTime + 1f; Follow(); if (Paint() != paint) dirty = true; }
        }
        catch (Exception e) { Fail(e); }
    }

    void Fail(Exception e)
    {
        VortexHD.log.LogError(e); failed = true; try { if (original != null && group != null) group.SetLODs(original); foreach (Extra x in extras) if (x.own != null) Destroy(x.own.gameObject); } catch (Exception f) { VortexHD.log.LogError(f); }
    }

    internal static void Prepare() { try { Lines(); Magazine.Prepare(rigLines); } catch (Exception e) { VortexHD.log.LogError(e); } }
    static void Lines() { if (partLines == null) { rigLines = File.ReadAllLines(Path.Combine(VortexHD.dir, "rig.txt")); partLines = File.ReadAllLines(Path.Combine(VortexHD.dir, "parts.txt")); Magazine.ReadTones(rigLines); } }

    void Build()
    {
        built = true; craft = GetComponent<Aircraft>(); var filters = new HashSet<MeshFilter>(); var found = new HashSet<Renderer>();
        foreach (MeshFilter f in GetComponentsInChildren<MeshFilter>(true)) filters.Add(f); foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) found.Add(r); var groups = new HashSet<LODGroup>(GetComponentsInChildren<LODGroup>(true)); ejector = GetComponentInChildren<FlareEjector>(true);
        foreach (UnitPart p in craft.partLookup) { if (p == null) continue; foreach (MeshFilter f in p.GetComponentsInChildren<MeshFilter>(true)) filters.Add(f); foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true)) found.Add(r); foreach (LODGroup g in p.GetComponentsInChildren<LODGroup>(true)) groups.Add(g); if (ejector == null) ejector = p.GetComponentInChildren<FlareEjector>(true); }
        foreach (Renderer r in found) if (!(r is ParticleSystemRenderer)) all.Add(r); Renderer hull = GetComponent<Renderer>();
        foreach (LODGroup g in groups) { LOD[] l = g.GetLODs(); if (l.Length > 1 && Array.IndexOf(l[0].renderers, hull) >= 0) { group = g; original = l; break; } }                    // weapons and the seat carry groups of their own: ours is the one that draws the hull
        Timing(); if (group == null) throw new InvalidOperationException("The Vortex's distance group was not found");
        Materials(); Lines(); var near0 = new HashSet<Renderer>(original[0].renderers); var replaced = new HashSet<Renderer>(); var hosts = new Dictionary<string, MeshFilter>();
        foreach (MeshFilter f in filters)
        {
            Mesh g = f.sharedMesh; if (g == null || f.name.IndexOf("lod", StringComparison.OrdinalIgnoreCase) >= 0) continue; hosts[f.name + "|" + g.name] = f; Mesh m = Files.Get("m_" + g.name); Renderer hr = f.GetComponent<Renderer>(); if (m == null || hr == null || !near0.Contains(hr)) continue;
            if (m.subMeshCount != g.subMeshCount) { VortexHD.log.LogWarning(g.name + " has changed in the game; left alone"); continue; }
            Add("m_" + g.name, f.transform, hr, m, Kind.Whole, "", hr.shadowCastingMode != ShadowCastingMode.Off); replaced.Add(hr);
        }
        foreach (string line in partLines)
        {
            string[] q = line.Split('\t'); MeshFilter h; if (q.Length < 6 || !hosts.TryGetValue(q[1] + "|" + q[2], out h) || h == null) continue; Renderer hr = h.GetComponent<Renderer>(); Mesh m = Files.Get(q[0]); if (hr == null || m == null) continue;
            Add(q[0], h.transform, hr, m, q[3] == "glass" ? Kind.Glass : q[3] == "torn" ? Kind.Torn : q[3] == "door" ? Kind.Door : Kind.Detail, q[4], q[5] == "1");
            if (q[3] == "door" && q.Length > 10) { Extra d = extras[extras.Count - 1]; d.pivot = Files.V3(q[6]); d.axis = Files.V3(q[7]); d.outward = Files.V3(q[8]); d.angle = Files.F(q[9]); d.side = Array.IndexOf(Points, q[10]); doors.Add(d); d.own.transform.localPosition = d.pivot; }
        }
        foreach (string line in rigLines)
        {
            string[] q = line.Split('\t'); int i = q.Length > 8 ? Array.IndexOf(Points, q[0]) : -1; MeshFilter h; if (i < 0 || !hosts.TryGetValue(q[1] + "|" + q[2], out h) || h == null) continue; Renderer hr = h.GetComponent<Renderer>(); if (hr == null) continue;
            var g = new Magazine(q, h.transform); Extra x = Add("caps", h.transform, hr, g.Pattern(0), Kind.Caps, "", false); g.filter = x.own.GetComponent<MeshFilter>(); g.look = this; g.side = i; mags[i] = g;
        }
        var near = new List<Renderer>(); foreach (Renderer r in original[0].renderers) if (r != null && !replaced.Contains(r)) near.Add(r); foreach (Extra x in extras) near.Add(x.own);
        ours = new LOD[original.Length + 1]; ours[0] = new LOD(Mathf.Max(NearHeight, original[0].screenRelativeTransitionHeight * 1.5f), near.ToArray()); Array.Copy(original, 0, ours, 1, original.Length);
    }

    Extra Add(string name, Transform h, Renderer host, Mesh m, Kind kind, string subs, bool shadow)
    {
        var o = new GameObject("vohd_" + name) { layer = h.gameObject.layer }; o.transform.SetParent(h, false); o.AddComponent<MeshFilter>().sharedMesh = m; var r = o.AddComponent<MeshRenderer>(); r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.lightProbeUsage = host.lightProbeUsage; r.reflectionProbeUsage = host.reflectionProbeUsage; r.renderingLayerMask = host.renderingLayerMask;
        o.SetActive(false); var x = new Extra { own = r, host = host, kind = kind, subs = subs }; extras.Add(x); return x;
    }

    // Our metal and plastic use the aircraft's own paint shader, so a hit darkens them by the game's own formula. One copy per tenth of damage, shared by every Vortex.
    void Materials()
    {
        if (detail[0] != null) return; Material skin = null, solid = null; foreach (Renderer r in all) foreach (Material m in r.sharedMaterials) { if (m == null) continue; if (skin == null && m.name.StartsWith("SmallFighter1_skin", StringComparison.Ordinal) && m.HasProperty(HitPoints)) skin = m; if (solid == null && m.name.StartsWith("jet_mechanical", StringComparison.Ordinal)) solid = m; }
        if (skin == null || solid == null) throw new InvalidOperationException("The game's paint or metal material was not found");
        Texture2D flat = Plain("flat", new Color(1f, 0.5f, 0.5f, 0.5f), true), white = Plain("white", Color.white, true), dull = Plain("dull", new Color(0f, 1f, 0f, 0.4f), true), soot = Plain("soot", new Color(0.42f, 0.40f, 0.38f, 1f), false);
        for (int i = 0; i <= 10; i++)
        {
            var m = new Material(skin) { name = "Vortex HD details " + i, hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_Livery", soot); m.SetTexture("_Basecolor", soot); m.SetTexture("_Normal", flat); m.SetTexture("_NormalDmg", flat); m.SetTexture("_AO", white); m.SetTexture("_Metallic", dull); m.SetTexture("_BasecolorDmg", soot); m.SetFloat("_Glossiness", 0f); m.SetFloat(HitPoints, 100f - 10f * i); detail[i] = m;
        }
        pane = Glass(solid.shader, "window", 0.96f); crazed = Glass(solid.shader, "cracked window", 0.45f); pane.SetTexture("_BaseMap", Tints(1f, 0f)); crazed.SetTexture("_BaseMap", Tints(1.4f, 0.55f));
        foreach (string n in new[] { "detail_b", "detail_m" }) { Texture2D t = Skins.Get(n); if (t != null) TextureReady(n, t); }
    }

    static Texture2D Plain(string name, Color c, bool linear) { var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { name = "vohd_" + name, hideFlags = HideFlags.HideAndDontSave }; var p = new Color[16]; for (int i = 0; i < 16; i++) p[i] = c; t.SetPixels(p); t.Apply(false, true); return t; }

    // four window tints side by side: sapphire, thermal, ultraviolet filter, day camera
    static Texture2D Tints(float strength, float frost)
    {
        Color[] c = { new Color(0.022f, 0.030f, 0.026f, 0.62f), new Color(0.060f, 0.040f, 0.018f, 0.58f), new Color(0.030f, 0.018f, 0.060f, 0.60f), new Color(0.022f, 0.027f, 0.034f, 0.60f) }; var t = new Texture2D(16, 4, TextureFormat.RGBA32, false, false) { name = "vohd_tints", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int x = 0; x < 16; x++) for (int y = 0; y < 4; y++) { Color q = Color.Lerp(c[x / 4], new Color(0.70f, 0.72f, 0.70f, 0.85f), frost); q.a = Mathf.Clamp01(q.a * strength); t.SetPixel(x, y, q); } t.Apply(false, true); return t;
    }

    static Material Glass(Shader shader, string name, float smooth)             // a see-through variant the game itself ships; keeps reflections at full strength
    {
        var g = new Material(shader) { name = "Vortex HD " + name, hideFlags = HideFlags.HideAndDontSave }; g.SetColor("_BaseColor", Color.white); g.SetFloat("_Metallic", 0f); g.SetFloat("_Smoothness", smooth); g.SetFloat("_Surface", 1f); g.SetFloat("_Blend", 0f); g.SetFloat("_ZWrite", 0f);
        g.SetFloat("_SrcBlend", (float)BlendMode.One); g.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); g.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); g.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha); g.SetOverrideTag("RenderType", "Transparent"); g.renderQueue = (int)RenderQueue.Transparent;
        g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); g.EnableKeyword("_ALPHAPREMULTIPLY_ON"); g.SetShaderPassEnabled("ShadowCaster", false); g.SetShaderPassEnabled("DepthOnly", false); return g;
    }

    internal static void TextureReady(string name, Texture2D t)
    {
        if (detail[0] == null || t == null) return; foreach (Material m in detail) { if (name == "detail_b") { m.SetTexture("_Livery", t); m.SetTexture("_Basecolor", t); } else if (name == "detail_m") m.SetTexture("_Metallic", t); }
    }

    internal void Show(bool hd)
    {
        if (failed || !built) { dirty = true; return; }
        try { foreach (Extra x in extras) if (x.own != null) x.own.gameObject.SetActive(hd); if (group != null) group.SetLODs(hd ? ours : original); shown = hd; seen = int.MinValue; if (hd) Follow(); }
        catch (Exception e) { Fail(e); }
    }

    // ours take the host's own paint (so livery and holes match), follow its damage, and vanish when the game hides the host
    internal void Follow()
    {
        if (!built || failed) return;
        foreach (Extra x in extras)
        {
            if (x.own == null) continue; if (x.host == null) { x.own.enabled = false; continue; } GameObject o = x.own.gameObject, h = x.host.gameObject; if (o.layer != h.layer) o.layer = h.layer;
            Material s = x.host.sharedMaterial; float hp = s != null && s.HasProperty(HitPoints) ? s.GetFloat(HitPoints) : 100f; float d = 1f - Mathf.Clamp01(hp * 0.01f); int level = d < 0.12f ? 0 : Mathf.RoundToInt(d * 10f);
            bool see = x.host.enabled && (x.kind != Kind.Torn || d > 0.45f) && (x.kind != Kind.Glass || d < 0.75f) && (x.kind != Kind.Caps || d < 0.999f); if (x.own.enabled != see) x.own.enabled = see;
            if (s == x.skin && level == x.level && x.own.sharedMaterial != null) continue; x.skin = s; x.level = level; Material m = detail[level];
            if (x.kind == Kind.Whole) x.own.sharedMaterials = x.host.sharedMaterials; else if (x.kind == Kind.Glass) x.own.sharedMaterial = d > 0.5f ? crazed : pane; else if (x.kind == Kind.Torn) x.own.sharedMaterial = detail[Mathf.Clamp(level - 5, 1, 4)];
            else if (x.kind == Kind.Caps || x.subs == "d") x.own.sharedMaterial = m; else if (x.subs == "p") x.own.sharedMaterial = s; else x.own.sharedMaterials = new[] { s, m };
        }
    }

    // ------------------------------------------------------------------------------------------------ flares
    // Every machine replays each shot and counts this aircraft's flares itself, so the count here is what this player's game believes.
    void Count(int left)
    {
        seen = left; int most = Mathf.Max(1, Most(ejector) > 0 ? Most(ejector) : left), gone = Mathf.Clamp(most - left, 0, most); if (most != 72) gone = Mathf.RoundToInt(gone * 72f / most);
        int have = 0; foreach (Magazine g in mags) if (g != null) have += g.empty; if (gone == have) return;
        for (int i = 0; i < 2; i++) if (mags[i] != null) mags[i].Set(gone / 2 + (gone % 2 > i ? 1 : 0));                 // rearmed, part loaded, or joined late: spread evenly in the game's firing order
    }

    internal void Launched(IRFlare flare, Transform point, Vector3 speed)
    {
        if (!built || !shown || failed || noFlares || ejector == null || flare == null || point == null) return; int i = Array.IndexOf(Launchers, point.name); Magazine g = i < 0 ? null : mags[i]; if (g == null || g.host == null || g.empty >= 36) return;
        until[i] = Time.time + hold; int cell = g.Next(); g.Set(g.empty + 1); Vector3 mouth = g.Mouth(cell); if ((mouth - point.position).sqrMagnitude > 1.44f) return;              // the dispenser is no longer beside the launch point
        if (VortexHD.flaresOn) FlareShow.Go(flare, g, cell, speed - point.forward * 20f, detail[0]);                       // 20 m/s is the game's own throw; what is left is the aircraft's speed
    }
}

// the 36 live cells at one of the game's two ejection points
class Magazine
{
    internal static readonly Vector2[] Tones = new Vector2[3]; static readonly Dictionary<string, Mesh> patterns = new Dictionary<string, Mesh>(); readonly string id; readonly int[] order; readonly Vector2[] cells; internal readonly Transform host; internal readonly Vector3 at, right, up, outward; internal MeshFilter filter; internal int empty, side; internal VortexLook look;

    internal Magazine(string[] q, Transform host)
    {
        id = q[0]; this.host = host; at = Files.V3(q[3]); right = Files.V3(q[4]); up = Files.V3(q[5]); outward = Files.V3(q[6]); string[] c = q[7].Split(' '); cells = new Vector2[c.Length / 2]; for (int i = 0; i < cells.Length; i++) cells[i] = new Vector2(Files.F(c[2 * i]), Files.F(c[2 * i + 1])); order = Array.ConvertAll(q[8].Split(' '), int.Parse); if (cells.Length != 36 || order.Length != 36) throw new InvalidDataException("rig.txt");
    }

    internal static void ReadTones(string[] lines) { foreach (string l in lines) if (l.StartsWith("tones\t", StringComparison.Ordinal)) { string[] t = l.Split('\t')[1].Split(' '); for (int i = 0; i < 3; i++) Tones[i] = new Vector2(Files.F(t[2 * i]), Files.F(t[2 * i + 1])); } }
    internal static void Prepare(string[] lines) { foreach (string l in lines) { string[] q = l.Split('\t'); if (q.Length < 9) continue; var g = new Magazine(q, null); for (int i = 0; i <= 36; i++) g.Pattern(i); } }     // all lid patterns once, before any fight
    internal int Next() { return order[Mathf.Clamp(empty, 0, 35)]; }
    internal void Set(int gone) { gone = Mathf.Clamp(gone, 0, 36); if (gone == empty) return; empty = gone; if (filter != null) filter.sharedMesh = Pattern(gone); }
    internal Vector3 Mouth(int cell) { return host.TransformPoint(at + right * cells[cell].x + up * cells[cell].y); }

    internal Mesh Pattern(int gone)                                           // the lids still there, as one mesh, shared by every Vortex
    {
        string key = id + gone; Mesh m; if (patterns.TryGetValue(key, out m) && m != null) return m; Mesh one = Files.Get("cap"); Vector3[] v = one.vertices, n = one.normals; Vector2[] u = one.uv; int[] t = one.triangles; int left = 36 - gone; var V = new Vector3[v.Length * left]; var N = new Vector3[V.Length]; var U = new Vector2[V.Length]; var C = new Color32[V.Length]; var T = new int[t.Length * left]; bool flip = Vector3.Dot(Vector3.Cross(right, up), outward) < 0f;
        for (int k = 0; k < left; k++)
        {
            int cell = order[gone + k]; Vector2 c = cells[cell]; int a = k * v.Length, b = k * t.Length; Vector2 tone = Tones[(cell * 7 + 3) % 3] - Tones[0];
            for (int i = 0; i < v.Length; i++) { V[a + i] = at + right * (v[i].x + c.x) + up * (v[i].y + c.y) + outward * v[i].z; N[a + i] = right * n[i].x + up * n[i].y + outward * n[i].z; U[a + i] = u[i] + tone; C[a + i] = new Color32(255, 255, 255, 255); }
            for (int i = 0; i < t.Length; i += 3) { T[b + i] = a + t[i]; T[b + i + 1] = a + t[i + (flip ? 2 : 1)]; T[b + i + 2] = a + t[i + (flip ? 1 : 2)]; }
        }
        m = new Mesh { name = "vohd_caps_" + key, hideFlags = HideFlags.HideAndDontSave, vertices = V, normals = N, uv = U, colors32 = C, triangles = T }; m.RecalculateBounds(); m.RecalculateTangents(); m.UploadMeshData(true); return patterns[key] = m;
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
    const float Speed = 20f, Drag = 0.005f, Far = 2500f; const int Most = 72, Lamps = 4;
    static FlareShow it; readonly List<Bit> lids = new List<Bit>(); readonly Stack<GameObject> grains = new Stack<GameObject>(); readonly Stack<ParticleSystem> trails = new Stack<ParticleSystem>(); readonly List<KeyValuePair<float, ParticleSystem>> fading = new List<KeyValuePair<float, ParticleSystem>>(); readonly List<Shot> shots = new List<Shot>(); readonly List<Hidden> hidden = new List<Hidden>();
    readonly Light[] lamps = new Light[Lamps]; Light mouthLamp; float mouthLit; int lid; ParticleSystem gas, flash, pattern; static readonly Color LampColour = new Color(1f, 0.80f, 0.55f);
    static readonly AccessTools.FieldRef<IRFlare, ParticleSystem> Glow = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("flareParticles"), Smoke = AccessTools.FieldRefAccess<IRFlare, ParticleSystem>("smokeParticles"); static readonly AccessTools.FieldRef<IRFlare, Light> Lamp = AccessTools.FieldRefAccess<IRFlare, Light>("flareLight"); static readonly AccessTools.FieldRef<IRFlare, float> Burn = AccessTools.FieldRefAccess<IRFlare, float>("burnTime");

    internal static void Go(IRFlare flare, Magazine g, int cell, Vector3 carried, Material paint)
    {
        if (Datum.origin == null) return; Camera cam = Camera.main; if (cam == null || (cam.transform.position - g.host.position).sqrMagnitude > Far * Far) return;            // too far to tell: the game's own picture will do
        if (it != null && it.mouthLamp == null) { Destroy(it.gameObject); it = null; }
        if (it == null) { var o = new GameObject("vohd_flares"); o.transform.SetParent(Datum.origin, false); it = o.AddComponent<FlareShow>(); if (!it.Setup(flare)) { Destroy(o); it = null; return; } } it.enabled = true; it.Take(flare, g, cell, carried, paint);
    }
    // the mod is switched off: the game's flares are drawn again
    internal static void Off() { if (it != null) it.Finish(); }

    bool Setup(IRFlare f)
    {
        ParticleSystem s = Smoke(f), w = Glow(f); if (s == null || w == null) return false; gas = Puffs("gas", s.GetComponent<ParticleSystemRenderer>(), 500); flash = Puffs("flash", w.GetComponent<ParticleSystemRenderer>(), 600);
        ParticleSystem.SizeOverLifetimeModule z = gas.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.10f), new Keyframe(0.2f, 0.55f), new Keyframe(1f, 1f)));
        ParticleSystem.ColorOverLifetimeModule c = gas.colorOverLifetime; c.enabled = true; var fade = new Gradient(); fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.4f, 0.3f), new GradientAlphaKey(0f, 1f) }); c.color = fade;
        ParticleSystem.LimitVelocityOverLifetimeModule d = gas.limitVelocityOverLifetime; d.enabled = true; d.limit = 1000f; d.dampen = 0f; d.drag = 6f; d.multiplyDragByParticleSize = false; d.multiplyDragByParticleVelocity = false;             // air stops the gas at once: the aircraft flies out of it
        ParticleSystem.ForceOverLifetimeModule p = gas.forceOverLifetime; p.enabled = true; p.space = ParticleSystemSimulationSpace.World; p.y = -0.5f;
        pattern = Instantiate(s, transform); pattern.name = "smoke pattern"; pattern.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); pattern.gameObject.SetActive(false); 
        for (int i = 0; i < Lamps; i++) lamps[i] = NewLamp("flare lamp", 220f, LampColour); mouthLamp = NewLamp("mouth lamp", 4f, new Color(1f, 0.78f, 0.52f)); return true;
    }
    Light NewLamp(string name, float range, Color colour) { var o = new GameObject(name); o.transform.SetParent(transform, false); Light l = o.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.color = colour; l.shadows = LightShadows.None; l.enabled = false; return l; }

    ParticleSystem Puffs(string name, ParticleSystemRenderer like, int most)
    {
        var o = new GameObject(name); o.transform.SetParent(transform, false); ParticleSystem p = o.AddComponent<ParticleSystem>(); p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); ParticleSystem.MainModule m = p.main; m.playOnAwake = false; m.loop = false; m.maxParticles = most; m.simulationSpace = ParticleSystemSimulationSpace.Custom; m.customSimulationSpace = Datum.origin; m.startSpeed = 0f;
        ParticleSystem.EmissionModule e = p.emission; e.enabled = false; ParticleSystem.ShapeModule s = p.shape; s.enabled = false; var r = o.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = like.sharedMaterial; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off; return p;
    }

    GameObject Piece(string mesh, Material paint) { var o = new GameObject("vohd_" + mesh); o.transform.SetParent(transform, false); o.AddComponent<MeshFilter>().sharedMesh = Files.Get(mesh); var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = paint; r.shadowCastingMode = ShadowCastingMode.Off; o.SetActive(false); return o; }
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

    void LateUpdate() { try { Step(); } catch (Exception e) { VortexHD.log.LogError(e); VortexHD.flaresOn = false; enabled = false; try { Off(); } catch (Exception f) { VortexHD.log.LogError(f); } } }          // one error, once: the game's own flares are drawn again

    void Step()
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
