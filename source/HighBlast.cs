using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

// Warheads that go off where the air is thin. Low down, air stops the gas within a few metres and it rolls up into smoke. High up nothing stops it: it snaps outwards as a round,
// hollow bubble until its pressure has dropped to the little that is around it, gives off no smoke, and whatever is left keeps flying the way the missile went.
// Blends in from about 15 km and is complete at about 35 km. Only pictures and sound: the game's own blast, its damage and its timing are not touched. Nuclear warheads are left alone.
public class HighBlast : MonoBehaviour
{
    public static bool On = true; const float From = 15000f, Full = 35000f, Most = 650f; static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static Material glowMat, shellMat, sparkMat; static Mesh quad; static bool looked;
    float thin, reach, age, power; Vector3 drift; MeshRenderer flash, core, shellA, shellB; MaterialPropertyBlock block; float turn; ParticleSystem sparks;

    public static void Patch(Harmony h) { var m = AccessTools.Method(typeof(Missile.Warhead), "Detonate"); if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(HighBlast), nameof(Before)), postfix: new HarmonyMethod(typeof(HighBlast), nameof(After))); }
    static void Before(out int __state) { __state = Datum.origin != null ? Datum.origin.childCount : -1; }
    static void After(int __state, Rigidbody rb, Vector3 position, float blastYield)
    {
        try
        {
            if (!On || __state < 0 || Datum.origin == null || Datum.origin.childCount <= __state) return; float height = GlobalPositionExtensions.GlobalPosition(Datum.origin.GetChild(Datum.origin.childCount - 1)).y; if (height < From) return;
            for (int i = Datum.origin.childCount - 1; i >= __state; i--)
            {
                GameObject g = Datum.origin.GetChild(i).gameObject; float kg = Kilograms(g.name); if (kg <= 0f || (g.transform.position - position).sqrMagnitude > 2500f) continue;
                Make(g, height, kg, rb != null ? rb.linearVelocity : Vector3.zero); return;
            }
        }
        catch (Exception e) { MissilesHD.slog.LogError(e); }
    }
    static float Kilograms(string n) { return n.StartsWith("explosion_1000kg") ? 1000f : n.StartsWith("explosion_100kg") ? 100f : n.StartsWith("explosion_10kg") ? 10f : 0f; }
    // Pressure of the standard atmosphere (Pa), close enough for a picture.
    static float Pressure(float h) { return h < 20000f ? 101325f * Mathf.Exp(-h / 7300f) : 5529f * Mathf.Exp(-(h - 20000f) / 6900f); }

    public static HighBlast Make(GameObject blast, float height, float kg, Vector3 velocity)
    {
        float t = Mathf.Clamp01((height - From) / (Full - From)); t = t * t * (3f - 2f * t); if (t <= 0f || !Ready()) return null;
        var o = new GameObject("high blast") { layer = blast.layer }; o.transform.SetParent(Datum.origin, false); o.transform.position = blast.transform.position; var b = o.AddComponent<HighBlast>();
        b.thin = t; b.power = Mathf.Pow(kg / 100f, 1f / 3f); b.reach = Mathf.Min(Most, 1.5f * Mathf.Pow(0.3f * 4.6e6f * kg / Pressure(height) * 0.75f / Mathf.PI, 1f / 3f)); b.drift = velocity * 0.6f * t; b.block = new MaterialPropertyBlock(); b.turn = UnityEngine.Random.Range(0f, 360f);
        b.flash = b.Part("flash", glowMat); b.core = b.Part("core", glowMat); b.shellA = b.Part("shell", shellMat); b.shellB = b.Part("shell", shellMat); b.Sparks(); b.Calm(blast, velocity); UnityEngine.Object.Destroy(o, 12f); b.LateUpdate(); return b;
    }

    // The game's own blast: no rolling smoke, no smoke trails behind the pieces, a round fireball instead of half a one, and next to no sound.
    void Calm(GameObject blast, Vector3 velocity)
    {
        foreach (ParticleSystem p in blast.GetComponentsInChildren<ParticleSystem>(true))
        {
            string n = p.name.ToLowerInvariant(); var r = p.GetComponent<ParticleSystemRenderer>(); var main = p.main; var shape = p.shape;
            if (n.Contains("smoke") || n.Contains("dust")) { if (thin > 0.75f) { p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); if (r != null) r.enabled = false; } else { Color c = main.startColor.color; c.a *= 1f - thin; main.startColor = c; main.startSizeMultiplier *= 1f + 1.6f * thin; main.startSpeedMultiplier *= 1f + 2f * thin; main.startLifetimeMultiplier *= 1f - 0.7f * thin; } }
            else if (n.Contains("fireball") || n.Contains("flash")) { shape.shapeType = ParticleSystemShapeType.Sphere; if (thin > 0.75f && r != null) r.enabled = false; }
            else if (n.Contains("shrapnel")) { shape.shapeType = ParticleSystemShapeType.Sphere; var drag = p.limitVelocityOverLifetime; drag.enabled = false; if (thin > 0.4f) { var trails = p.trails; trails.enabled = false; } main.startSpeedMultiplier *= 1f + 1.5f * thin; }
        }
        foreach (AudioSource a in blast.GetComponentsInChildren<AudioSource>(true)) a.volume *= Mathf.Lerp(1f, 0.04f, thin);
        foreach (MeshRenderer m in blast.GetComponentsInChildren<MeshRenderer>(true)) if (thin > 0.4f && m.name.ToLowerInvariant().Contains("shockwave")) m.enabled = false;      // the white ring is water vapour, and there is none
    }

    MeshRenderer Part(string name, Material mat)
    {
        var g = new GameObject(name) { layer = gameObject.layer }; g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = quad; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.enabled = false; return r;
    }

    // Hot fragments. In air they would trail smoke and slow down; here they fly dead straight and only cool.
    void Sparks()
    {
        var g = new GameObject("fragments") { layer = gameObject.layer }; g.SetActive(false); g.transform.SetParent(transform, false); sparks = g.AddComponent<ParticleSystem>(); var main = sparks.main; main.playOnAwake = false; main.loop = false; main.duration = 0.1f; main.simulationSpace = ParticleSystemSimulationSpace.Local; main.maxParticles = 200; main.gravityModifier = 0.5f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(110f, 850f); main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 3.2f); main.startSize = new ParticleSystem.MinMaxCurve(0.9f * power, 2.6f * power);
        var e = sparks.emission; e.rateOverTime = 0f; e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(90f * Mathf.Clamp(power, 0.6f, 1.8f))) }); var s = sparks.shape; s.shapeType = ParticleSystemShapeType.Sphere; s.radius = 1f;
        var col = sparks.colorOverLifetime; col.enabled = true; var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.62f, 0.25f), 0.25f), new GradientColorKey(new Color(0.8f, 0.18f, 0.04f), 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) }); col.color = gr;
        var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = sparkMat; r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.030f; r.lengthScale = 2f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 0.5f; g.SetActive(true); sparks.Play();
    }

    void Set(MeshRenderer r, Camera cam, float radius, Color c, float spin, float least)
    {
        bool see = c.maxColorComponent > 0.002f && radius > 0.01f && cam != null; if (r.enabled != see) r.enabled = see; if (!see) return; Vector3 to = r.transform.position - cam.transform.position; float far = Mathf.Max(1f, to.magnitude);
        if (radius > 0.6f * far) c *= Mathf.Clamp01((far - 0.6f * radius) / (0.4f * radius));      // the camera is inside it
        radius = Mathf.Max(radius, far * least); r.transform.rotation = Quaternion.LookRotation(to) * Quaternion.Euler(0f, 0f, spin); r.transform.localScale = new Vector3(radius, radius, 1f); block.SetColor(BaseColor, c); r.SetPropertyBlock(block);
    }

    void LateUpdate()
    {
        age += Time.deltaTime; transform.localPosition += drift * Time.deltaTime; Camera cam = Camera.main;
        // flash: over in a tenth of a second, but as bright as a star tens of kilometres away
        float f = Mathf.Exp(-age / 0.045f) * thin; Set(flash, cam, 26f * power * (1f + 6f * age), new Color(1f, 0.96f, 0.90f) * (22f * f), turn, 0.0045f);
        float k = Mathf.Exp(-age / 0.22f) * thin; Set(core, cam, 0.16f * reach * (1f - Mathf.Exp(-age / 0.10f)) + 6f * power, new Color(1f, 0.66f, 0.36f) * (3.2f * k), -turn, 0.0012f);
        // bubble: fast at first, stopped by the last of the air, then drifting apart. It glows while it is hot, and after that only the sun shows it
        float r = reach * (0.86f * (1f - Mathf.Exp(-age / 0.17f)) + 0.10f * age), hot = Mathf.Exp(-age / 0.48f), day = Sun();
        Color glow = Color.Lerp(Color.Lerp(new Color(1f, 0.34f, 0.10f), new Color(1f, 0.72f, 0.50f), 0.8f * day), new Color(1f, 0.90f, 0.78f), Mathf.Exp(-age / 0.16f)) * (3.6f * hot * (1f - 0.5f * day)) + new Color(0.62f, 0.72f, 0.88f) * (0.80f * day * Mathf.Clamp01(age / 0.3f) * Mathf.Exp(-age / 3.2f)); glow *= thin;
        Set(shellA, cam, r, glow, turn, 0f); Set(shellB, cam, r * 0.80f, glow * 0.55f, turn + 137f, 0f);
    }

    // At 40 km the sun still shines for a while after it has set on the ground.
    static float Sun() { LevelInfo l = NetworkSceneSingleton<LevelInfo>.i; return l != null && l.sun != null ? Mathf.Clamp01(-l.sun.transform.forward.y * 8f + 1f) : 1f; }

    static bool Ready()
    {
        if (glowMat != null) return true; if (looked) return false; Material like = null;
        foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) if (m.shader != null && m.shader.name.EndsWith("Particles/Unlit") && m.HasProperty("_DstBlend") && m.GetFloat("_DstBlend") == 1f && m.HasProperty("_EmissionColor") && !m.IsKeywordEnabled("_COLORCOLOR_ON")) { like = m; if (m.IsKeywordEnabled("_SOFTPARTICLES_ON")) break; }
        if (like == null) { looked = true; MissilesHD.slog.LogWarning("No additive particle material found; high blasts keep the game's look."); return false; }
        quad = new Mesh { name = "high_blast", hideFlags = HideFlags.HideAndDontSave, vertices = new[] { new Vector3(-1f, -1f), new Vector3(1f, -1f), new Vector3(1f, 1f), new Vector3(-1f, 1f) }, uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }, normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back }, colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 } };
        shellMat = Additive(like, "high_blast_shell", Shell(384)); sparkMat = Additive(like, "high_blast_spark", Dot(64, 2.2f)); glowMat = Additive(like, "high_blast_glow", Dot(128, 5f)); return true;
    }
    static Material Additive(Material like, string name, Texture2D t) { var m = new Material(like) { name = name, hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_BaseMap", t); m.SetTexture("_EmissionMap", Texture2D.blackTexture); m.SetColor("_EmissionColor", Color.black); m.SetColor("_BaseColor", new Color(3f, 3f, 3f, 1f)); return m; }
    static Texture2D Picture(int n, Func<float, float, float> f)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "high_blast", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave }; var c = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { byte v = (byte)Mathf.Clamp(255f * f((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f), 0f, 255f); c[y * n + x] = new Color32(v, v, v, v); }
        t.SetPixels32(c); t.Apply(true, true); return t;
    }
    static Texture2D Dot(int n, float tight) { return Picture(n, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(1f - r) * Mathf.Exp(-r * r * tight); }); }

    // A thin hollow ball of gas seen from outside: where the line of sight grazes the wall there is more gas along it, so the edge is brightest, drifting in soft wisps.
    static Texture2D Shell(int n)
    {
        const float outer = 0.94f, inner = 0.74f; float full = 2f * Mathf.Sqrt(outer * outer - inner * inner);
        return Picture(n, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x); if (r >= 1f) return 0f; float ragged = 0.07f * (Fan(a, 3.5f, 3f) - 0.5f) + 0.035f * (Fan(a, 9f, 9f) - 0.5f), q = r / (1f + ragged);
            float path = q < outer ? 2f * (Mathf.Sqrt(outer * outer - q * q) - Mathf.Sqrt(Mathf.Max(0f, inner * inner - q * q))) / full : 0f, soft = Mathf.Clamp01((outer - q) * 14f); path *= soft * (2f - soft);
            float wx = x + 0.22f * Mathf.PerlinNoise(x * 2.3f + 31f, y * 2.3f + 7f), wy = y + 0.22f * Mathf.PerlinNoise(x * 2.3f + 3f, y * 2.3f + 41f), wisp = 0f, w = 0.5f, scale = 3.2f; for (int o = 0; o < 4; o++) { wisp += w * Mathf.PerlinNoise(wx * scale + 17f * o + 40f, wy * scale + 11f * o + 40f); w *= 0.5f; scale *= 2.1f; }
            return 0.80f * path * Mathf.Clamp(0.25f + 1.5f * wisp, 0.2f, 1.3f) * (0.80f + 0.40f * Fan(a, 6f, 5f));
        });
    }
    static float Fan(float a, float count, float seed) { return Mathf.PerlinNoise(Mathf.Cos(a) * count * 0.5f + seed * 7.3f + 50f, Mathf.Sin(a) * count * 0.5f + seed * 3.1f + 50f); }      // noise that closes on itself round the circle
}
