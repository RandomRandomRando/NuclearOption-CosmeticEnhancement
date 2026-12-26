using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Visual only: gives the Eyeball Mk.II, AGR-18 and AGR-24 new meshes and materials on this PC.
// Steering command, motor state, speed and target are only read, to move the parts you see.
// Positions, colliders, mass, seekers, stats and networking are never changed.
[BepInPlugin("local.nuclearoption.munitionshd", "Munitions HD", "0.1.1")]
public class MunitionsHD : BaseUnityPlugin
{
    public enum Fold { None, Back, Wrap, Slide }

    // Four equal blades round the hull. The mesh points outwards along +x with its hinge at the origin.
    public class Blades
    {
        public string part; public float at, outward, along;      // angle of the first one (deg), hinge distance from the axis and along the missile (m)
        public Fold fold; public float folded;                    // how it is put away before launch, and by how many degrees
        public float steer; public bool nose;                     // travel (deg) if it steers; nose blades push the other way round from tail blades
        public Mesh mesh;
    }

    public class Kind
    {
        public string file, oldMesh, oldMat, oldStow;
        public float seekerZ, look, lose; public bool sweep;      // camera pivot (m), how far it can turn, angle at which it loses the target (deg; 10 is the game's own limit for both rockets), looks around when it has no target
        public Blades[] blades;
        public Mesh hd, body, stow, noz, gimbal, head, stock, stockStow;
        public Texture2D b, n, m, e;
    }

    // One per set of original materials, because the same missile wears different ones on different racks. Switching back restores exactly those.
    public class Look { public Kind kind; public Material[] stock, hd, stowed; public Material nozzle; }

    public static readonly Kind[] Kinds =
    {
        new Kind { file = "eye", oldMesh = "agm_scanner1", oldMat = "Missiles1", seekerZ = 0.7463f, look = 20f, lose = 30f, sweep = true, blades = new[] {
            new Blades { part = "_fin", at = 45f, along = -0.6585f, steer = 14f } } },
        new Kind { file = "r18", oldMesh = "rocket1", oldMat = "Weapons3", oldStow = "rocket1_stowed", blades = new[] {
            new Blades { part = "_wing", at = 45f, outward = 0.0180f, along = 0.4100f, fold = Fold.Back, folded = 60f, steer = 8f, nose = true },
            new Blades { part = "_tail", at = 45f, outward = 0.0345f, fold = Fold.Slide } } },
        new Kind { file = "r24", oldMesh = "rocket2", oldMat = "Missiles4", oldStow = "rocket2_folded", seekerZ = 0.9450f, look = 10f, lose = 10f, blades = new[] {
            new Blades { part = "_wing", at = 45f, outward = 0.0350f, along = 0.4390f, fold = Fold.Back, folded = 90f, steer = 10f, nose = true },
            new Blades { part = "_tail", at = 75f, outward = 0.0612f, fold = Fold.Wrap, folded = 125f } } },
    };
    static readonly List<Look> looks = new List<Look>();

    internal static ManualLogSource slog;
    static bool partsOn = true;
    ConfigEntry<KeyboardShortcut> toggle;
    bool on, broken, waiting; float nextTry;

    void Awake()
    {
        slog = Logger;
        on = Config.Bind("General", "Enabled", true, "Use the high-fidelity models.").Value;
        toggle = Config.Bind("General", "CompareKey", new KeyboardShortcut(KeyCode.F11, KeyCode.LeftControl), "Switch between original and high-fidelity models in flight.");
        partsOn = Config.Bind("General", "AnimateParts", true, "Unfold and steer the fins, move the cameras and make the nozzle glow while it is hot.").Value;
        var start = AccessTools.Method(typeof(Missile), "StartMissile");
        if (start != null) new Harmony("local.nuclearoption.munitionshd").Patch(start, postfix: new HarmonyMethod(typeof(MunitionsHD), nameof(AfterStart)));
        else slog.LogWarning("Game code changed; the parts will not move.");
        SceneManager.sceneLoaded += OnScene;
        StartCoroutine(Later());
        slog.LogInfo("Ready");
    }

    void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }
    void OnScene(Scene s, LoadSceneMode m) { if (on) { Scan(true); StartCoroutine(Later()); } }
    IEnumerator Later() { yield return new WaitForSecondsRealtime(3f); if (on) Scan(true); }

    static void AfterStart(Missile __instance)
    {
        try
        {
            if (!partsOn || __instance.GetComponent<MunitionParts>() != null) return;
            MeshFilter f = __instance.GetComponent<MeshFilter>(); MeshRenderer r = __instance.GetComponent<MeshRenderer>();
            if (f == null || r == null || f.sharedMesh == null) return;
            foreach (Kind k in Kinds)
                if ((k.hd != null && f.sharedMesh == k.hd) || f.sharedMesh.name == k.oldMesh) { __instance.gameObject.AddComponent<MunitionParts>().Init(__instance, k, f, r); return; }
        }
        catch (Exception e) { slog.LogError(e); }
    }

    void Update()
    {
        if (toggle.Value.IsDown())
        {
            on = !on; Scan(on);
            slog.LogInfo(on ? "High-fidelity models on" : "Original models on");
        }
        else if (on && waiting && Time.unscaledTime > nextTry) { nextTry = Time.unscaledTime + 5f; Scan(true); }
    }

    void Scan(bool toHd)
    {
        if (broken) return;
        if (toHd && BlueprinterWait.Hold(this, Logger, () => { if (on) Scan(true); })) return;
        try
        {
            int count = 0; waiting = false;
            foreach (MeshFilter f in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                Mesh m = f.sharedMesh; if (m == null) continue;
                foreach (Kind k in Kinds)
                {
                    bool folded = toHd ? k.oldStow != null && m.name == k.oldStow : k.stow != null && m == k.stow;
                    if (!folded && !(toHd ? m.name == k.oldMesh : k.hd != null && (m == k.hd || m == k.body))) continue;
                    MeshRenderer r = f.GetComponent<MeshRenderer>(); if (r == null) break;
                    if (toHd)
                    {
                        Material first = r.sharedMaterial;
                        if (first == null || !first.name.StartsWith(k.oldMat)) break;                 // someone else changed it: leave it alone
                        Material paint = Lit(first); if (paint == null) { waiting = true; break; }      // no ordinary paint loaded yet to copy from: try again soon
                        if (k.hd == null) Load(k);
                        if (folded) k.stockStow = m; else k.stock = m;
                        Look look = LookFor(k, r.sharedMaterials, paint);
                        f.sharedMesh = folded ? k.stow : k.hd; r.sharedMaterials = folded ? look.stowed : look.hd;
                    }
                    else
                    {
                        Look look = LookOf(r.sharedMaterial); if (look == null) break;
                        f.sharedMesh = folded ? k.stockStow : k.stock; r.sharedMaterials = look.stock;
                    }
                    count++; break;
                }
            }
            if (count > 0) slog.LogInfo((toHd ? "High-fidelity models applied: " : "Original models restored: ") + count);
        }
        catch (Exception e) { broken = true; slog.LogError(e); }
    }

    public static Look LookOf(Material hd) { foreach (Look l in looks) if (l.hd[0] == hd) return l; return null; }

    static Look LookFor(Kind k, Material[] stock, Material paint)
    {
        foreach (Look l in looks)
        {
            if (l.kind != k || l.stock.Length != stock.Length) continue;
            bool same = true; for (int i = 0; i < stock.Length; i++) same &= l.stock[i] == stock[i];
            if (same) return l;
        }
        Material skin = Skin(paint, k);
        var made = new Look { kind = k, stock = stock, stowed = new[] { skin }, nozzle = Nozzle(paint.shader, k) };
        // glass: 1 = coated lens window, 2 = clear window in front of the Eyeball's camera
        var coated = Glass(paint.shader, new Color(0.03f, 0.018f, 0.11f, 0.14f)); var clear = Glass(paint.shader, new Color(0.02f, 0.025f, 0.03f, 0.14f));
        made.hd = k.hd.subMeshCount > 2 ? new[] { skin, coated, clear } : new[] { skin, coated };
        looks.Add(made); return made;
    }

    // The AGR-24 wears a recolourable paint shader with no slots for these textures: start from an ordinary missile's material instead.
    static Material lit;
    static bool Plain(Material m) { return m != null && m.HasProperty("_BaseMap") && m.HasProperty("_BumpMap") && m.HasProperty("_MetallicGlossMap") && m.HasProperty("_OcclusionMap"); }
    static Material Lit(Material m)
    {
        if (Plain(m)) return m;
        if (lit == null) foreach (Material x in Resources.FindObjectsOfTypeAll<Material>()) if ((x.name == "Missiles1" || x.name == "Missiles2" || x.name == "Weapons3") && Plain(x)) { lit = x; break; }
        return lit;
    }

    void Load(Kind k)
    {
        string dir = Path.GetDirectoryName(Info.Location);
        Mesh whole = ReadMesh(dir, k.file, ""); k.body = ReadMesh(dir, k.file, "_body"); k.noz = ReadMesh(dir, k.file, "_noz");
        k.stow = ReadMesh(dir, k.file, "_stow"); k.gimbal = ReadMesh(dir, k.file, "_gimbal"); k.head = ReadMesh(dir, k.file, "_head");
        bool ok = whole != null && k.body != null && k.noz != null && (k.oldStow == null || k.stow != null) && (k.look <= 0f || (k.gimbal != null && k.head != null));
        foreach (Blades b in k.blades) { b.mesh = ReadMesh(dir, k.file, b.part); ok &= b.mesh != null; }
        if (!ok) throw new FileNotFoundException("Missing mesh files for " + k.file);
        k.b = Tex(dir, k.file + "_b"); k.n = Tex(dir, k.file + "_n"); k.m = Tex(dir, k.file + "_m"); k.e = Tex(dir, k.file + "_e");
        k.hd = whole; slog.LogInfo("Loaded " + k.file);
    }

    static Material Skin(Material from, Kind k)
    {
        var mat = new Material(from) { name = k.file + "_HD", hideFlags = HideFlags.HideAndDontSave };
        mat.SetTexture("_BaseMap", k.b); if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", k.b); mat.SetTexture("_BumpMap", k.n);
        mat.SetTexture("_MetallicGlossMap", k.m); mat.SetTexture("_OcclusionMap", k.m);      // metal in R, shading in G, smoothness in A
        mat.SetColor("_BaseColor", Color.white);
        foreach (string t in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" }) { mat.SetTextureScale(t, Vector2.one); mat.SetTextureOffset(t, Vector2.zero); }
        return mat;
    }

    // the nozzle liner: same paint, plus a glow that stays black until the motor heats it
    static Material Nozzle(Shader shader, Kind k)
    {
        var mat = new Material(shader) { name = k.file + "_nozzle", hideFlags = HideFlags.HideAndDontSave };
        mat.SetTexture("_BaseMap", k.b); mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", 0.25f);
        mat.SetTexture("_EmissionMap", k.e); mat.SetColor("_EmissionColor", Color.black);
        mat.EnableKeyword("_EMISSION"); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return mat;
    }

    // Uses a see-through variant the game itself ships, which keeps reflections at full strength.
    static Material Glass(Shader shader, Color tint)
    {
        var g = new Material(shader) { name = "window_glass", hideFlags = HideFlags.HideAndDontSave };
        g.SetColor("_BaseColor", tint); g.SetFloat("_Metallic", 0f); g.SetFloat("_Smoothness", 0.95f);
        g.SetFloat("_Surface", 1f); g.SetFloat("_Blend", 0f); g.SetFloat("_ZWrite", 0f);
        g.SetFloat("_SrcBlend", (float)BlendMode.One); g.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        g.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); g.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        g.SetOverrideTag("RenderType", "Transparent"); g.renderQueue = (int)RenderQueue.Transparent;
        g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); g.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        g.SetShaderPassEnabled("ShadowCaster", false); g.SetShaderPassEnabled("DepthOnly", false);
        return g;
    }

    // Returns null when this model has no such part.
    static Mesh ReadMesh(string dir, string model, string part)
    {
        string file = Path.Combine(dir, model + part + ".mhm");
        if (!File.Exists(file)) return null;
        using (var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file))))
        {
            if (new string(r.ReadChars(4)) != "MHM1") throw new InvalidDataException("Bad mesh file: " + file);
            int nv = r.ReadInt32(); var count = new int[r.ReadInt32()];
            for (int i = 0; i < count.Length; i++) count[i] = r.ReadInt32() * 3;
            var v = new Vector3[nv]; var n = new Vector3[nv]; var u = new Vector2[nv];
            for (int i = 0; i < nv; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) u[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var m = new Mesh { name = model + "_HD" + part, hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt16 };
            m.vertices = v; m.normals = n; m.uv = u; m.subMeshCount = count.Length;
            for (int k = 0; k < count.Length; k++) { var t = new int[count[k]]; for (int i = 0; i < t.Length; i++) t[i] = r.ReadInt32(); m.SetTriangles(t, k); }
            m.RecalculateTangents(); m.RecalculateBounds(); m.UploadMeshData(true);
            return m;
        }
    }

    static Texture2D Tex(string dir, string name)
    {
        byte[] b = File.ReadAllBytes(Path.Combine(dir, name + ".mhd")); const int head = 20;
        if (b.Length < head || b[0] != 'M' || b[1] != 'H' || b[2] != 'D' || b[3] != '1') throw new InvalidDataException("Bad texture file: " + name);
        int w = BitConverter.ToInt32(b, 4), h = BitConverter.ToInt32(b, 8), mips = BitConverter.ToInt32(b, 12); bool srgb = BitConverter.ToInt32(b, 16) != 0;
        var raw = new byte[b.Length - head]; Buffer.BlockCopy(b, head, raw, 0, raw.Length);
        var t = new Texture2D(w, h, TextureFormat.BC7, mips, !srgb);
        t.LoadRawTextureData(raw); t.Apply(false, true);
        t.name = name; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.HideAndDontSave;
        return t;
    }
}

// Sits on a munition in flight and moves the parts you can see. Pure decoration: it never moves the munition itself.
public class MunitionParts : MonoBehaviour
{
    static AccessTools.FieldRef<Missile, T> Field<T>(string name) { var f = AccessTools.Field(typeof(Missile), name); return f != null && f.FieldType == typeof(T) ? AccessTools.FieldRefAccess<Missile, T>(name) : null; }
    static readonly AccessTools.FieldRef<Missile, Vector3> Inputs = Field<Vector3>("inputs");
    static readonly AccessTools.FieldRef<Missile, Unit> Target = Field<Unit>("target");
    static readonly AccessTools.FieldRef<Missile, float> Thrust = Field<float>("engineCurrentThrust");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    const float ServoSpeed = 250f, SeekerSpeed = 90f;      // degrees per second
    const float OpenStart = 0.08f, OpenTime = 0.15f;       // fins stay folded until clear of the tube, then spring out (s)
    const float ViewRange = 1500f;                         // beyond this the parts are far smaller than a pixel, so the one-piece model is used

    Missile missile; MunitionsHD.Kind kind; MeshFilter hull; MeshRenderer hullRenderer; MeshRenderer nozzle; Transform gimbal, head; Transform[][] blade; float[][] angle;
    readonly List<MeshRenderer> shown = new List<MeshRenderer>(); MaterialPropertyBlock block; Material skin;
    float heat = 290f, age, yaw, pitch, sinceSample, phase; Quaternion lastRotation, lastFrame; Vector3 spin, lastSpin, demand; bool built, failed;

    public void Init(Missile m, MunitionsHD.Kind k, MeshFilter f, MeshRenderer r) { missile = m; kind = k; hull = f; hullRenderer = r; lastRotation = lastFrame = transform.rotation; phase = (GetInstanceID() & 1023) * 0.01f; }

    Transform Add(string name, Mesh mesh, Material mat, Transform parent, Vector3 at)
    {
        var g = new GameObject(name) { layer = gameObject.layer };
        g.transform.SetParent(parent, false); g.transform.localPosition = at; g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = hullRenderer.shadowCastingMode; r.receiveShadows = hullRenderer.receiveShadows;
        shown.Add(r); return g.transform;
    }

    void Build(MunitionsHD.Look look)
    {
        built = true; block = new MaterialPropertyBlock(); skin = look.hd[0];
        nozzle = Add("nozzle", kind.noz, look.nozzle, transform, Vector3.zero).GetComponent<MeshRenderer>();
        blade = new Transform[kind.blades.Length][]; angle = new float[kind.blades.Length][];
        for (int s = 0; s < blade.Length; s++)
        {
            blade[s] = new Transform[4]; angle[s] = new float[4];
            for (int i = 0; i < 4; i++) { blade[s][i] = Add("blade" + s + i, kind.blades[s].mesh, skin, transform, Vector3.zero); Place(blade[s][i], kind.blades[s], i, 0f, 0f); }
        }
        if (kind.head != null) { gimbal = Add("gimbal", kind.gimbal, skin, transform, new Vector3(0f, 0f, kind.seekerZ)); head = Add("camera", kind.head, skin, gimbal, Vector3.zero); }
    }

    // Puts one blade in place. turn = steering angle, away = 1 folded .. 0 open.
    static void Place(Transform t, MunitionsHD.Blades b, int i, float turn, float away)
    {
        Quaternion at = Quaternion.AngleAxis(b.at + 90f * i, Vector3.forward), pose = Quaternion.AngleAxis(turn, Vector3.right);
        if (b.fold == MunitionsHD.Fold.Back) pose *= Quaternion.AngleAxis(b.folded * away, Vector3.up);             // swings rearwards into its slot
        else if (b.fold == MunitionsHD.Fold.Wrap) pose *= Quaternion.AngleAxis(b.folded * away, Vector3.forward);   // curls round the body
        t.localPosition = at * new Vector3(b.outward, 0f, b.along); t.localRotation = at * pose;
        t.localScale = b.fold == MunitionsHD.Fold.Slide ? new Vector3(Mathf.Max(1f - away, 0.01f), 1f, 1f) : Vector3.one;
    }

    // Fin deflection for a wanted turn. Turning a fin about its shaft swings its leading edge along (uy, -ux) and the air pushes it that way,
    // so nose fins and tail fins need opposite signs for the same turn. Result is -1..1 of full travel.
    static float Deflect(Vector3 want, float finDegrees, bool nose)
    {
        float a = finDegrees * Mathf.Deg2Rad, turn = want.x * Mathf.Cos(a) + want.y * Mathf.Sin(a);
        return Mathf.Clamp((nose ? turn : -turn) - want.z * 0.4f, -1f, 1f);
    }

    // Colour of hot metal: nothing below about 800 K, dull red, orange, then yellow-white.
    static Color Glow(float kelvin) { float t = Mathf.Clamp01((kelvin - 800f) / 1400f); return new Color(1f, 0.02f + 0.29f * t * t, 0.02f * t * t * t) * (7f * t * t * t); }

    void LateUpdate()
    {
        if (failed || missile == null || hull == null || hullRenderer == null) return;
        try { Step(); }
        catch (Exception e)                                   // never let decoration disturb a flight: go back to the one-piece model
        {
            failed = true; MunitionsHD.slog.LogError(e);
            foreach (MeshRenderer r in shown) if (r != null) r.enabled = false;
            if (kind.hd != null && hull.sharedMesh == kind.body) hull.sharedMesh = kind.hd;
        }
    }

    void Step()
    {
        Camera cam = Camera.main;
        bool near = cam == null || (cam.transform.position - transform.position).sqrMagnitude < ViewRange * ViewRange;
        if (near && kind.hd != null && hull.sharedMesh == kind.hd)                                      // swap to the hull with separate parts
        {
            MunitionsHD.Look look = MunitionsHD.LookOf(hullRenderer.sharedMaterial);
            if (!built && look != null) Build(look);
            if (built) hull.sharedMesh = kind.body;
        }
        else if (!near && hull.sharedMesh == kind.body && kind.body != null) hull.sharedMesh = kind.hd;
        bool show = built && hullRenderer.enabled && hull.sharedMesh == kind.body;
        for (int i = 0; i < shown.Count; i++) if (shown[i].enabled != show) shown[i].enabled = show;

        float dt = Time.deltaTime; if (dt <= 0f) return;
        age += dt;
        // nozzle: heats in under a second while the motor burns, then cools quickly at first and slowly later, as radiated heat does
        if (!missile.disabled && missile.EngineOn() && (Thrust == null || Thrust(missile) > 100f)) heat += (2050f - heat) * (1f - Mathf.Exp(-dt / 0.35f));
        else heat = Mathf.Max(290f, heat - dt * (6.0e-11f * heat * heat * heat * heat + 0.02f * (heat - 290f)));
        // how it is really rotating, in its own axes. Measured between two poses at least 0.12 s apart, and only on a frame where it has just
        // moved, so network or physics steps do not make the fins shake
        sinceSample += dt; Quaternion q = transform.rotation;
        bool moved = q.x != lastFrame.x || q.y != lastFrame.y || q.z != lastFrame.z || q.w != lastFrame.w; lastFrame = q;
        if ((sinceSample >= 0.12f && moved) || sinceSample > 0.3f)
        {
            Quaternion d = Quaternion.Inverse(lastRotation) * q; if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            lastSpin = new Vector3(d.x, d.y, d.z) * (2f / sinceSample); lastRotation = q; sinceSample = 0f;
        }
        spin = Vector3.Lerp(spin, lastSpin, 1f - Mathf.Exp(-dt / 0.10f));
        if (!show) return;

        Color glow = Glow(heat); block.SetVector(EmissionColor, new Vector4(glow.r, glow.g, glow.b, 1f)); nozzle.SetPropertyBlock(block);      // already linear light

        Vector3 want = Inputs != null && missile.LocalSim ? Inputs(missile) : new Vector3(spin.x / 0.7f, spin.y / 0.7f, 0f);      // someone else's server: read it from the motion
        if (float.IsNaN(want.x + want.y + want.z)) want = Vector3.zero;
        want = new Vector3(Mathf.Clamp(want.x, -1f, 1f), Mathf.Clamp(want.y, -1f, 1f), Mathf.Clamp(want.z, -1f, 1f)) * Mathf.Clamp01((age - 0.25f) / 0.25f);      // locked until clear of the aircraft
        demand = Vector3.Lerp(demand, want, 1f - Mathf.Exp(-dt / 0.05f));
        float away = 1f - Mathf.SmoothStep(0f, 1f, (age - OpenStart) / OpenTime);
        for (int s = 0; s < blade.Length; s++)
        {
            MunitionsHD.Blades b = kind.blades[s];
            for (int i = 0; i < 4; i++)
            {
                if (b.steer > 0f) angle[s][i] = Mathf.MoveTowards(angle[s][i], Deflect(demand, b.at + 90f * i, b.nose) * b.steer, ServoSpeed * dt);
                Place(blade[s][i], b, i, angle[s][i] * (1f - away), away);
            }
        }
        if (head != null) Seek(dt);
    }

    void Seek(float dt)
    {
        float y = 0f, p = 0f; Unit t = Target != null ? Target(missile) : null; bool seen = false;
        if (t != null && age > 0.1f)
        {
            Vector3 to = transform.InverseTransformPoint(t.transform.position) - new Vector3(0f, 0f, kind.seekerZ);
            float off = Vector3.Angle(Vector3.forward, to);
            if (off <= kind.lose)                            // further off than that it has lost sight of the target
            {
                seen = true; if (off > kind.look) to = Vector3.RotateTowards(Vector3.forward, to, kind.look * Mathf.Deg2Rad, 0f);
                to.Normalize(); y = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; p = -Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
        }
        float speed = SeekerSpeed;
        if (!seen && kind.sweep) { float c = age * 0.7f + phase; y = Mathf.Sin(c) * 13f; p = 5f + Mathf.Sin(c * 2f) * 4f; speed = 25f; }      // nothing to look at: a slow search pattern
        yaw = Mathf.MoveTowards(yaw, y, speed * dt); pitch = Mathf.MoveTowards(pitch, p, speed * dt);
        gimbal.localRotation = Quaternion.AngleAxis(yaw, Vector3.up); head.localRotation = Quaternion.AngleAxis(pitch, Vector3.right);
    }
}
