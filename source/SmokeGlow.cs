using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

// Blast light on our own smoke. The game's smoke shader never gets brighter than white, and white smoke in the sun is nearly there already, so a warhead
// going off beside it lit the ground and the vehicles but not the smoke. This draws the light above that limit as a second, additive layer over the same puffs.
// Shared by the gun smoke (VehiclesHD) and the R9 launch smoke (LaunchSmoke).
internal class SmokeGlow
{
    const float Peak = 1.5f, Share = 0.10f, Thin = 0.30f;          // brightest a puff can glow, and how much of the light smoke this thin sends back
    static readonly List<LightAnimation> blasts = new List<LightAnimation>(); static readonly AccessTools.FieldRef<LightAnimation, Light> Lamp = AccessTools.Field(typeof(LightAnimation), "animatedLight")?.FieldType == typeof(Light) ? AccessTools.FieldRefAccess<LightAnimation, Light>("animatedLight") : null; static bool watching;
    readonly ParticleSystem system; readonly Material mat; readonly ParticleSystem.Particle[] drawn; bool showing;

    // every explosion in the game runs its light through this component
    public static void Watch(Harmony h) { var m = AccessTools.Method(typeof(LightAnimation), "OnEnable"); if (m == null || Lamp == null) return; h.Patch(m, postfix: new HarmonyMethod(typeof(SmokeGlow), nameof(Seen))); watching = true; }
    public static readonly List<LightAnimation> Fresh = new List<LightAnimation>(); public static float Power(LightAnimation b) { Light l = b != null ? Lamp(b) : null; return l != null ? l.range : 0f; }
    static void Seen(LightAnimation __instance) { if (Fresh.Count < 32) Fresh.Add(__instance); blasts.RemoveAll(b => b == null); if (!blasts.Contains(__instance)) blasts.Add(__instance); }

    public static SmokeGlow Make(ParticleSystem smoke, Texture picture, int max)
    {
        if (!watching) return null; Material like = null;
        foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) if (m.shader != null && m.shader.name.EndsWith("Particles/Unlit") && m.HasProperty("_DstBlend") && m.GetFloat("_DstBlend") == 1f && m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_SOFTPARTICLES_ON") && !m.IsKeywordEnabled("_COLORCOLOR_ON")) { like = m; break; }
        return like == null ? null : new SmokeGlow(smoke, picture, max, like);
    }

    SmokeGlow(ParticleSystem smoke, Texture picture, int max, Material like)
    {
        drawn = new ParticleSystem.Particle[max]; var from = smoke.GetComponent<ParticleSystemRenderer>();
        mat = new Material(like) { name = "smoke_glow", hideFlags = HideFlags.HideAndDontSave }; mat.SetTexture("_BaseMap", picture); mat.SetTexture("_EmissionMap", Texture2D.blackTexture); mat.SetColor("_EmissionColor", Color.black); mat.SetColor("_BaseColor", new Color(Peak, Peak, Peak, 1f)); mat.renderQueue = from.sharedMaterial.renderQueue + 1;
        var o = new GameObject("smoke glow") { layer = smoke.gameObject.layer }; o.transform.SetParent(smoke.transform, false); system = o.AddComponent<ParticleSystem>(); system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main; main.playOnAwake = false; main.loop = true; main.maxParticles = max; main.startSpeed = 0f; main.simulationSpace = ParticleSystemSimulationSpace.Local; main.scalingMode = ParticleSystemScalingMode.Local; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission; emission.enabled = false; var shape = system.shape; shape.enabled = false;
        var sheet = system.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2; sheet.animation = ParticleSystemAnimationType.WholeSheet; sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f); sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.9999f);
        var r = o.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.sortMode = ParticleSystemSortMode.Distance; r.alignment = ParticleSystemRenderSpace.Facing; r.maxParticleSize = 2f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; system.Play();
    }

    // puffs: this frame's smoke, in the smoke's own space
    public void Draw(ParticleSystem.Particle[] puffs, int n, SmokeSim.Fire[] fires = null)
    {
        if (system == null) return; bool any = false; Vector3 middle = Vector3.zero;
        if (n > 0 && fires != null) foreach (SmokeSim.Fire f in fires)              // burning exhaust inside the smoke
        {
            if (f.strength <= 0f || f.age <= 0f || f.age >= f.last) continue; if (!any) { any = true; for (int i = 0; i < n; i++) sum(i) = Vector3.zero; } float u = f.age / f.last, s = f.strength * Mathf.Clamp01(f.age / 0.04f) * (1f - u * u) * (0.85f + 0.3f * Mathf.PerlinNoise(f.age * 34f, f.strength));
            for (int i = 0; i < n; i++) { float d2 = (puffs[i].position - f.at).sqrMagnitude; if (d2 > f.reach * f.reach) continue; float e = Share * s * Mathf.Exp(-3.3f / f.reach * Mathf.Sqrt(d2)) / (d2 + 6f); sum(i) += f.colour * e; }
        }
        if (n > 0 && blasts.Count > 0)
        {
            for (int i = 0; i < n; i += 8) middle += puffs[i].position; middle /= (n + 7) / 8;
            foreach (LightAnimation b in blasts)
            {
                Light l = b != null ? Lamp(b) : null; if (l == null || !l.enabled || l.intensity < 20f || !l.gameObject.activeInHierarchy) continue; Vector3 at = system.transform.InverseTransformPoint(l.transform.position); float reach = Mathf.Min(l.range, 400f);
                if ((at - middle).sqrMagnitude > (reach + 150f) * (reach + 150f)) continue; float nearest = float.MaxValue; for (int i = 0; i < n; i++) nearest = Mathf.Min(nearest, (puffs[i].position - at).sqrMagnitude); nearest = Mathf.Sqrt(nearest); if (nearest > reach) continue; if (!any) { any = true; for (int i = 0; i < n; i++) sum(i) = Vector3.zero; }
                Color c = l.color.linear; float w = Mathf.Max(0.01f, c.maxColorComponent); c = new Color(Mathf.Pow(c.r / w, 1.15f), Mathf.Pow(c.g / w, 1.15f), Mathf.Pow(c.b / w, 1.15f)) * (w * l.intensity);          // many thin layers add up towards white, so each starts out a little deeper in colour
                for (int i = 0; i < n; i++) { float d2 = (puffs[i].position - at).sqrMagnitude, e = Share * Mathf.Exp(-0.07f * (Mathf.Sqrt(d2) - nearest)) / (d2 + 6f); sum(i) += new Vector3(c.r, c.g, c.b) * e; }          // the far side of a cloud gets less, as the near side stands in its light
            }
        }
        if (!any) { if (showing) { system.SetParticles(drawn, 0); showing = false; } return; }
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            Vector3 v = sum(i); float top = Mathf.Max(v.x, Mathf.Max(v.y, v.z)); if (top < 0.05f) continue; v *= (1f - Mathf.Exp(-top / Peak)) / top;          // strong light levels off instead of turning everything white
            ParticleSystem.Particle p = puffs[i]; p.startColor = new Color(v.x, v.y, v.z, puffs[i].startColor.a / 255f * Thin); drawn[k++] = p;
        }
        system.SetParticles(drawn, k); showing = true;
    }

    Vector3[] sums; ref Vector3 sum(int i) { if (sums == null) sums = new Vector3[drawn.Length]; return ref sums[i]; }
    public void Close() { if (mat != null) Object.Destroy(mat); }
}
