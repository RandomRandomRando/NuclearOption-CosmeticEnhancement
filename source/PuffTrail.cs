using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// The smoke behind a rocket motor, as thousands of soft round puffs instead of one flat ribbon. The game stamps the whole smoke picture on every piece of its ribbon, so close points
// under a wide trail turn into a comb of spikes. Puffs widen with the cube root of time like a real jet's wake, drift with the game's wind, are twisted by slow turbulence and thin out unevenly.
// Pictures only. One system for all missiles, so the trail stays in the air when its missile is gone.
public static class PuffTrail
{
    public static bool On = true; public static string Dir; public static float Amount = 1f;
    const int Most = 24000; static ParticleSystem system; static Material mat; static bool four; static float windAt; static Vector3 wind, sun = Vector3.up; static readonly System.Random dice = new System.Random();
    static float R(float a, float b) { return a + (b - a) * (float)dice.NextDouble(); }
    internal static int Count { get { return system != null ? system.particleCount : 0; } }

    public class Line { public Vector3 last; public float rest, gone, marked, fill, off; public readonly float seed = R(0f, 900f); public bool going; }

    // at: where the nozzle's smoke starts now. wide: how wide the smoke gets by the end of its life (m). life in seconds, haze 0..1.
    public static bool Step(Line l, bool on, Vector3 world, float wide, float life, float haze, float exit, ParticleSystemRenderer like)
    {
        Transform o = Datum.origin; if (o == null || like == null) return false; if (system == null && !Make(o, like)) return false;
        Vector3 at = o.InverseTransformPoint(world); if (!on) { if (l.going && (l.off += Time.deltaTime) > 0.3f) l.going = false; return true; } l.off = 0f;          // a motor that seems out for a moment (a stutter of the game) leaves no hole
        if (!l.going) { l.going = true; l.last = at; l.rest = 0f; return true; }
        Vector3 d = at - l.last; float far = d.magnitude; if (far < 0.01f) return true; if (far > 400f + 2500f * Time.deltaTime) { l.last = at; return true; }                             // a jump, not a flight
        Camera cam = Camera.main; float away = cam != null ? (cam.transform.position - world).magnitude : 0f, full = system.particleCount / (float)Most, thin = 1f + 1.6f * Mathf.Clamp01((full - 0.55f) / 0.4f), broad = 1f + 0.22f * (thin - 1f);          // fewer puffs when very many missiles fly, but wider ones, so the trail stays closed
       
        float gap = Mathf.Clamp(1.8f + away * 0.0004f, 1.8f, 3.2f) * thin / Mathf.Max(0.3f, Amount); Vector3 way = d / far, a = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(way, a); float s = gap - l.rest;
        if (Time.time > windAt) { windAt = Time.time + 1f; LevelInfo w = NetworkSceneSingleton<LevelInfo>.i; if (w != null) { wind = w.GetWind(); if (w.sun != null) sun = w.sun.transform.forward.y < 0f ? -w.sun.transform.forward : Vector3.up; if (w != null && w.sun != null && mat != null && mat.HasProperty("_BaseColor")) { Light sl = w.sun; float s0 = sl.isActiveAndEnabled && sl.transform.forward.y < 0f ? sl.intensity * sl.color.linear.maxColorComponent * Mathf.Clamp01(-sl.transform.forward.y * 6f) : 0f, a0 = 3.14f * Mathf.Max(0.02f, Mathf.Max(RenderSettings.ambientProbe[0, 0], Mathf.Max(RenderSettings.ambientProbe[1, 0], RenderSettings.ambientProbe[2, 0]))), k = Mathf.Pow(Mathf.Lerp(2.3f, 1f, Mathf.Clamp(s0 / (s0 + a0), 0f, 0.75f) / 0.45f), 0.4545f); mat.SetColor("_BaseColor", new Color(k, k, k, 1f)); Through(mat, sl, s0, Mathf.Lerp(0.070f, 0.012f, Mathf.Clamp01(-sl.transform.forward.y * 1.8f))); if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", Mathf.Lerp(0.10f, 0.36f, Mathf.Clamp01(-sl.transform.forward.y * 1.8f)));          // a low sun rakes across the bumps and draws every one as a hard bright vein
                } } Drift(); }          // without the sun, pale smoke is still well brighter than the ground
        for (; s <= far; s += gap * R(0.85f, 1.15f))
        {
            float t = R(0f, 6.2832f), q = Mathf.Sqrt(R(0f, 1f)); Vector3 side = a * Mathf.Cos(t) + b * Mathf.Sin(t); float lit = Mathf.Clamp01(0.5f + 0.5f * q * Vector3.Dot(side, sun)), tone = Mathf.Lerp(0.68f, 0.93f, lit) * R(0.96f, 1.02f), lasts = life * R(0.93f, 1.07f) * Mathf.Lerp(0.84f, 1.14f, Mathf.PerlinNoise(l.seed + l.gone * 0.0016f, l.seed * 0.37f));          // neighbours last about as long as each other: an old trail breaks up in stretches, not into single balls
            l.gone += gap; if (l.gone - l.marked >= Apart) { l.marked = l.gone; if (marks.Count > 2400) marks.RemoveRange(0, 400); marks.Add(new Mark { p = p0(l, way, s), wind = wind, born = Time.time, life = lasts, wide = wide, haze = haze }); }
            var p = new ParticleSystem.EmitParams { position = l.last + way * s + side * (q * exit), velocity = side * (q * wide * 0.32f / life) + way * R(-0.2f, 0.3f), startSize = wide * broad * R(0.80f, 1.28f), startLifetime = lasts, rotation = R(0f, 360f), angularVelocity = R(-9f, 9f), startColor = new Color(tone * 0.985f, tone * 0.99f, Mathf.Lerp(tone + 0.03f, tone, lit), Mathf.Clamp01(haze * R(0.62f, 1f))) };
            system.Emit(p, 1);
        }
        // the first half second behind the nozzle, seen from close by: puffs that young are smaller than the gaps between them and would look like beads on a string. Small ones that live only that long close the gaps
        if (away < 700f && full < 0.6f)
        {
            float brief = Mathf.Min(0.55f, life * 0.2f), small = wide * Mathf.Pow(brief / life, 0.3333f), fine = Mathf.Lerp(0.55f, 1.3f, away / 700f); float f = fine - l.fill;
            for (; f <= far; f += fine) { float t = R(0f, 6.2832f), q = Mathf.Sqrt(R(0f, 1f)); Vector3 side = a * Mathf.Cos(t) + b * Mathf.Sin(t); float tone = Mathf.Lerp(0.72f, 0.93f, Mathf.Clamp01(0.5f + 0.5f * q * Vector3.Dot(side, sun))); system.Emit(new ParticleSystem.EmitParams { position = l.last + way * f + side * (q * exit), velocity = side * (q * small * 0.3f / brief), startSize = small * R(0.7f, 1.15f), startLifetime = brief * R(0.8f, 1.2f), rotation = R(0f, 360f), startColor = new Color(tone * 0.985f, tone * 0.99f, tone, Mathf.Clamp01(haze * 0.8f)) }, 1); }
            l.fill = Mathf.Clamp(far - (f - fine), 0f, fine);
        }
        l.rest = far - (s - gap); l.rest = Mathf.Clamp(l.rest, 0f, gap); l.last = at; return true;
    }

    // White smoke swallows almost no light: a good part of the sunlight goes in, is thrown about and comes out on the shaded side. The game's shader leaves that side to the blue sky alone, so against a low sun the smoke
    // turned dark navy. This is that light, in the sun's own colour, and it goes out with the sun.
    internal static void Through(Material m, Light sun, float strength, float share)
    {
        if (!m.HasProperty("_EmissionColor")) return; Color c = sun != null ? sun.color.linear : Color.black; float top = Mathf.Max(0.001f, c.maxColorComponent), e = strength * share; c = Color.Lerp(c / top, Color.white, 0.42f) * e;
        m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; m.SetTexture("_EmissionMap", Texture2D.whiteTexture); m.SetColor("_EmissionColor", new Color(c.r, c.g, c.b, 1f));
    }

    // A burning motor behind a trail shows only as far as the smoke lets it. The trails are one drawing and each flame is another, so the graphics card cannot sort one inside the other: a flame behind thick smoke
    // used to shine through it with a hard edge. Here every trail leaves a mark each few metres, and the marks between the eye and the flame say how much of it is left. Its light on the smoke around it stays.
    const float Apart = 14f; struct Mark { public Vector3 p, wind; public float born, life, wide, haze; } static readonly List<Mark> marks = new List<Mark>(); static float swept; static bool asked; static Func<Vector3, Vector3, float> Cloud;
    static Vector3 p0(Line l, Vector3 way, float s) { return l.last + way * s; }
    public static float Clear(Vector3 eyeWorld, Vector3 flameWorld)
    {
        Transform o = Datum.origin; if (o == null) return 1f; if (!asked) { asked = true; Type t0 = HarmonyLib.AccessTools.TypeByName("LaunchSmoke"); var m0 = t0 != null ? t0.GetMethod("Clear", new[] { typeof(Vector3), typeof(Vector3) }) : null; if (m0 != null) Cloud = (Func<Vector3, Vector3, float>)Delegate.CreateDelegate(typeof(Func<Vector3, Vector3, float>), m0); }          // the launch smoke is a mod of its own: asked by name, and left out if it is not there
        float now = Time.time;
        if (now > swept) { swept = now + 2f; for (int i = marks.Count - 1; i >= 0; i--) if (now - marks[i].born > marks[i].life || now < marks[i].born) marks.RemoveAt(i); }
        Vector3 eye = o.InverseTransformPoint(eyeWorld), to = o.InverseTransformPoint(flameWorld) - eye; float far = to.magnitude; if (far < 1f) return 1f; to /= far; float depth = 0f;
        for (int i = 0; i < marks.Count; i++)
        {
            Mark m = marks[i]; float age = now - m.born, u = age / m.life; if (u >= 1f || age < 0.25f) continue; float r = Mathf.Max(0.8f, 0.42f * m.wide * Mathf.Pow(u, 0.3333f)); Vector3 a = m.p + m.wind * age - eye; float t = Vector3.Dot(a, to);
            if (t < 0f || t > far + r) continue; float before = Mathf.SmoothStep(0f, 1f, 0.5f + 0.5f * (far - t) / r);          // a missile that flies inside the trail has part of the smoke in front of it
            float d2 = (a - to * t).sqrMagnitude, w = r * r; if (d2 > 5f * w) continue; depth += 7.5f * m.haze * (1f - u) * (1f - 0.5f * u) * Mathf.Exp(-d2 / w) * Mathf.Min(1f, Apart / (1.77f * r)) * before; if (depth > 12f) return 0f;
        }
        return Mathf.Exp(-depth) * (Cloud != null ? Cloud(eyeWorld, flameWorld) : 1f);
    }

    // Are the trails in front of a cloud or behind it? Unity draws one whole particle effect after the other, so a far cloud could be painted over a near trail. Counted over the trail pieces that cross the cloud on screen:
    // +1 all of them are nearer than the cloud, -1 all further away, 0 none, or they start in it. Asked by the launch smoke.
    public static float Nearer(Vector3 eyeWorld, Vector3 cloudWorld, float radius)
    {
        Transform o = Datum.origin; if (o == null) return 0f; Vector3 eye = o.InverseTransformPoint(eyeWorld), to = o.InverseTransformPoint(cloudWorld) - eye; float far = to.magnitude; if (far < radius) return 0f; to /= far; float near = 0f, back = 0f, now = Time.time;
        for (int i = 0; i < marks.Count; i++)
        {
            Mark m = marks[i]; float age = now - m.born; if (age < 0f || age > m.life) continue; Vector3 a = m.p + m.wind * age - eye; float t = Vector3.Dot(a, to); if (t < 1f) continue; float off = (a - to * t).magnitude * far / t; if (off > radius * 1.1f + 0.4f * m.wide) continue;
            float wide = 1f / t; if (t < far - radius) near += wide; else if (t > far + radius) back += wide;
        }
        return near + back <= 0f ? 0f : (near - back) / (near + back);
    }

    static void Drift()
    {
        if (system == null) return; var v = system.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; var c = new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.12f, 1f), new Keyframe(1f, 1f));
        v.x = new ParticleSystem.MinMaxCurve(wind.x, c); v.y = new ParticleSystem.MinMaxCurve(wind.y + 0.15f, c); v.z = new ParticleSystem.MinMaxCurve(wind.z, c);
    }

    static Texture2D Tex(string name, bool srgb)
    {
        string f = Path.Combine(Dir ?? "", name + ".vhd"); if (!File.Exists(f)) return null; byte[] b = File.ReadAllBytes(f); int size = BitConverter.ToInt32(b, 4), mips = BitConverter.ToInt32(b, 8); var raw = new byte[b.Length - 16]; Buffer.BlockCopy(b, 16, raw, 0, raw.Length);
        var t = new Texture2D(size, size, TextureFormat.BC7, mips, !srgb) { name = name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; t.LoadRawTextureData(raw); t.Apply(false, true); return t;
    }

    static bool Make(Transform origin, ParticleSystemRenderer like)
    {
        if (mat == null) { mat = new Material(like.sharedMaterial) { name = "missile trail", hideFlags = HideFlags.HideAndDontSave }; if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.36f); Texture2D c = Tex("trail_b", true), n = Tex("trail_n", false); if (c != null && n != null) { mat.SetTexture("_BaseMap", c); mat.SetTexture("_BumpMap", n); four = true; } }
        var o = new GameObject("mhd_trails"); o.transform.SetParent(origin, false); ParticleSystem p = o.AddComponent<ParticleSystem>(); p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = p.main; m.playOnAwake = false; m.loop = true; m.duration = 10f; m.maxParticles = Most; m.simulationSpace = ParticleSystemSimulationSpace.Custom; m.customSimulationSpace = origin; m.startSpeed = 0f; m.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var e = p.emission; e.enabled = false; var h = p.shape; h.enabled = false;
        var k = new Keyframe[12]; float[] at = { 0f, 0.0004f, 0.002f, 0.008f, 0.027f, 0.064f, 0.125f, 0.216f, 0.343f, 0.512f, 0.729f, 1f }; for (int i = 0; i < k.Length; i++) k[i] = new Keyframe(at[i], Mathf.Max(0.05f, Mathf.Pow(at[i], 1f / 3f)) * (1f + 0.45f * at[i] * at[i]));
        for (int i = 0; i < k.Length; i++) { k[i].inTangent = i > 0 ? (k[i].value - k[i - 1].value) / (at[i] - at[i - 1]) : 0f; k[i].outTangent = i + 1 < k.Length ? (k[i + 1].value - k[i].value) / (at[i + 1] - at[i]) : 0f; }
        var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(k));
        var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.93f, 0.95f, 0.98f), 1f) }, new[] { new GradientAlphaKey(0.25f, 0f), new GradientAlphaKey(0.95f, 0.004f), new GradientAlphaKey(0.92f, 0.10f), new GradientAlphaKey(0.76f, 0.32f), new GradientAlphaKey(0.40f, 0.58f), new GradientAlphaKey(0.10f, 0.80f), new GradientAlphaKey(0f, 1f) }); var col = p.colorOverLifetime; col.enabled = true; col.color = g;
        var u = p.noise; u.enabled = true; u.separateAxes = false; u.quality = ParticleSystemNoiseQuality.Medium; u.frequency = 0.0017f; u.octaveCount = 2; u.octaveMultiplier = 0.2f;          // broad and gentle: over many seconds a finer or stronger swirl gathers the puffs into regular clumps
        u.octaveScale = 2.6f; u.scrollSpeed = 0.06f; u.damping = false; u.strength = new ParticleSystem.MinMaxCurve(2.6f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.10f, 0.6f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.8f)));
        var r = o.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.Facing; r.sortMode = ParticleSystemSortMode.Distance; r.minParticleSize = 0.0012f; r.maxParticleSize = 2f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
        if (four) { var sheet = p.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2; sheet.animation = ParticleSystemAnimationType.WholeSheet; sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f); sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.9999f); }
        o.layer = like.gameObject.layer; r.renderingLayerMask = like.renderingLayerMask; var streams = new List<ParticleSystemVertexStream>(); like.GetActiveVertexStreams(streams); r.SetActiveVertexStreams(streams); system = p; Drift(); p.Play(false); return true;
    }
}
