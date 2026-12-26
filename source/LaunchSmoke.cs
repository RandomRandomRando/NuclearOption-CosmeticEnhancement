using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

// Lingering smoke at R9 launchers on land. Only draws: it never changes a launcher, a missile or anything sent to other players.
[BepInPlugin("local.nuclearoption.launchsmoke", "Launch Smoke", "0.1.0")]
public class LaunchSmokePlugin : BaseUnityPlugin
{
    // the game enters a new missile in its list of units only some time after it has left the tube
    internal static readonly List<Missile> Flying = new List<Missile>(); static void Born(Missile __instance) { Flying.RemoveAll(m => m == null); Flying.Add(__instance); }
    internal static ManualLogSource Log; internal static ConfigEntry<bool> Enabled; internal static ConfigEntry<float> Amount, Thickness; internal static ConfigEntry<int> MaxPuffs; internal static ConfigEntry<bool> Volume; internal static string Dir;

    void Awake()
    {
        Log = Logger; Dir = Path.GetDirectoryName(Info.Location);
        Enabled = Config.Bind("General", "Enabled", true, "Lingering smoke at R9 launchers.");
        Amount = Config.Bind("General", "Amount", 1f, new ConfigDescription("How much smoke each launch makes.", new AcceptableValueRange<float>(0.2f, 2f)));
        Thickness = Config.Bind("General", "Thickness", 1f, new ConfigDescription("How hard the smoke is to see through.", new AcceptableValueRange<float>(0.2f, 1.4f)));
        Volume = Config.Bind("General", "VolumetricLight", true, "Light the launch smoke through a 3D density grid: bright towards the sun, shaded inside and underneath. Uses more, smaller puffs. Off: the simpler smoke of earlier versions.");
        MaxPuffs = Config.Bind("General", "MaxPuffsFine", 1800, new ConfigDescription("Most smoke puffs at once at one launch site. Lower this if the frame rate drops near a busy site. Needs a restart.", new AcceptableValueRange<int>(100, 2500)));
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;            // a server without a screen has nothing to draw
        new Harmony("local.nuclearoption.launchsmoke").PatchAll(typeof(LauncherFire)); { var h = new Harmony("local.nuclearoption.launchsmoke.missiles"); h.Patch(AccessTools.Method(typeof(Missile), "Awake"), postfix: new HarmonyMethod(typeof(LaunchSmokePlugin), nameof(Born))); } try { SmokeGlow.Watch(new Harmony("local.nuclearoption.launchsmoke.glow")); } catch (Exception e) { Log.LogError(e); } LaunchSmoke.Prepare(); Log.LogInfo("Ready");
    }
}

[HarmonyPatch(typeof(MissileLauncher), "Fire")]
static class LauncherFire
{
    static void Prefix(MissileLauncher __instance, out int __state) { __state = __instance.ammo; }

    static void Postfix(MissileLauncher __instance, int __state, Transform ___launchTransform, ParticleSystem ___launchParticles)
    {
        try
        {
            if (!LaunchSmokePlugin.Enabled.Value || __instance.ammo >= __state || ___launchTransform == null || ___launchParticles == null) return;      // nothing left the tube
            if (__instance.missile == null || __instance.missile.name != "SAM_Radar2" || !(__instance.attachedUnit is GroundVehicle)) return;             // R9 trailer and truck only
            LaunchSmoke.Launch(___launchTransform, ___launchParticles.GetComponent<ParticleSystemRenderer>());
        }
        catch (Exception e) { LaunchSmokePlugin.Log.LogError(e); }
    }
}

public class LaunchSmoke : MonoBehaviour
{
    const float Tube = 6.6f, Farthest = 20000f; const int Sites = 8; Vector3 home; const int Layer = 13;            // the layer the game draws missiles and their smoke on
    static readonly List<LaunchSmoke> sites = new List<LaunchSmoke>(); static readonly Dictionary<int, LaunchSmoke> owners = new Dictionary<int, LaunchSmoke>(); static readonly List<LightAnimation> blasts = new List<LightAnimation>(); static int blastFrame = -1; static Texture2D colour, normal;
    SmokeSim sim; SmokeVolume volume; SmokeAir air; float awake; static readonly HashSet<string> Rotors = new HashSet<string> { "AttackHelo1", "UtilityHelo1", "QuadVTOL1" }; SmokeGlow glow; ParticleSystem system; ParticleSystem.Particle[] drawn; Material mat; bool showing; ParticleSystemRenderer rend; float order, orderAt; static bool asked; static Func<Vector3, Vector3, float, float> Nearer;

    public static void Launch(Transform tube, ParticleSystemRenderer like)
    {
        if (Datum.origin == null || like == null) return;
        Camera cam = Camera.main; if (cam != null && (cam.transform.position - tube.position).sqrMagnitude > Farthest * Farthest) return;
        // Every launch site has air and smoke of its own: launchers within 75 m of each other share one, so their clouds roll into each other; one further off gets the next. A site that has cleared is used again
        Vector3 at = Datum.origin.InverseTransformPoint(tube.position); LaunchSmoke one = null, idle = null, near = null; float best = float.MaxValue; sites.RemoveAll(x => x == null);
        foreach (LaunchSmoke x in sites)
        {
            if (!x.sim.Any && Time.time > x.awake) { if (idle == null) idle = x; continue; } Vector3 d = x.home - at; d.y = 0f; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; near = x; }
        }
        if (near != null && best < 75f * 75f) one = near; else if (idle != null) one = idle; else if (sites.Count >= Sites) one = near;
        if (one == null) { var w0 = System.Diagnostics.Stopwatch.StartNew(); one = new GameObject("R9 launch smoke").AddComponent<LaunchSmoke>(); one.Setup(like); sites.Add(one); LaunchSmokePlugin.Log.LogInfo("Launch site " + sites.Count + " made ready in " + w0.Elapsed.TotalMilliseconds.ToString("F1") + " ms"); }           // made again after each map change
        if (!one.sim.Any && Time.time > one.awake) { one.home = at; if (one.air != null) { LevelInfo w = NetworkSceneSingleton<LevelInfo>.i; one.air.Begin(at, one.Under(at), w != null ? w.GetWind() : Vector3.zero); } }
        one.awake = Time.time + 8f; if (one.air != null) return;                          // from here on the missile's own exhaust makes the smoke
        one.sim.Launch(at, Datum.origin.InverseTransformDirection(tube.forward).normalized, Tube, LaunchSmokePlugin.Amount.Value);
    }

    static Texture2D Tex(string name, bool srgb)
    {
        byte[] b = File.ReadAllBytes(Path.Combine(LaunchSmokePlugin.Dir, name + ".vhd")); int size = BitConverter.ToInt32(b, 4), mips = BitConverter.ToInt32(b, 8);
        byte[] raw = new byte[b.Length - 16]; Buffer.BlockCopy(b, 16, raw, 0, raw.Length);
        var t = new Texture2D(size, size, TextureFormat.BC7, mips, !srgb); t.LoadRawTextureData(raw); t.Apply(false, true);
        t.name = name; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.HideAndDontSave; return t;
    }

    void Setup(ParticleSystemRenderer like)
    {
        int max = LaunchSmokePlugin.MaxPuffs.Value; sim = new SmokeSim(max, Environment.TickCount) { Cast = Cast, Fine = LaunchSmokePlugin.Volume.Value ? 2.6f : 1f }; if (LaunchSmokePlugin.Volume.Value) { volume = new SmokeVolume(max); air = new SmokeAir { Ground = Under }; sim.Air = air; sim.Strike = Strike; sim.Dig = Dig; } drawn = new ParticleSystem.Particle[max];
        if (colour == null) { colour = Tex("smoke_b", true); normal = Tex("smoke_n", false); }
        mat = new Material(like.sharedMaterial) { name = "launch_smoke" }; mat.SetTexture("_BaseMap", colour); mat.SetTexture("_BumpMap", normal); if (volume != null && mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.42f);          // the volume does the shading; steep bumps would catch the sun like scratches
        gameObject.layer = Layer; transform.SetParent(Datum.origin, false);
        system = gameObject.AddComponent<ParticleSystem>(); system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main; main.playOnAwake = false; main.loop = true; main.maxParticles = max; main.startSpeed = 0f; main.simulationSpace = ParticleSystemSimulationSpace.Local; main.scalingMode = ParticleSystemScalingMode.Local; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission; emission.enabled = false; var shape = system.shape; shape.enabled = false;
        var sheet = system.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2; sheet.animation = ParticleSystemAnimationType.WholeSheet; sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f); sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.9999f);
        var r = GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.sortMode = ParticleSystemSortMode.Distance; r.alignment = ParticleSystemRenderSpace.Facing; r.maxParticleSize = 2f; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = like.lightProbeUsage; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        var streams = new List<ParticleSystemVertexStream>(); like.GetActiveVertexStreams(streams); r.SetActiveVertexStreams(streams);
        system.Play(); glow = SmokeGlow.Make(system, colour, max);
    }

    // The colour of the ground the exhaust tears up: a tiny picture of it from straight above, without vehicles, smoke or shadows of the mod's own. Only its hue is used, mixed with bare earth, because what flies up from
    // under grass is soil. Taken once for each place.
    static Camera digger; static RenderTexture plot; readonly List<Vector4> dug = new List<Vector4>(); readonly List<Vector3> soils = new List<Vector3>(); static readonly Vector3 Earth = new Vector3(0.86f, 0.72f, 0.56f);
    void Dig(Vector3 at)
    {
        for (int i = 0; i < dug.Count; i++) if (((Vector3)dug[i] - at).sqrMagnitude < 400f) { sim.Soil = soils[i]; return; } if (dug.Count > 40) { dug.Clear(); soils.Clear(); }
        int k = soils.Count; dug.Add(at); soils.Add(Earth); sim.Soil = Earth; Vector3 w = Datum.origin.TransformPoint(at); RaycastHit h; if (!Physics.Raycast(w + Vector3.up * 3f, Vector3.down, out h, 30f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore)) return;
        if (digger == null) { var o = new GameObject("soil colour") { hideFlags = HideFlags.HideAndDontSave }; digger = o.AddComponent<Camera>(); digger.enabled = false; digger.orthographic = true; digger.orthographicSize = 7f; digger.nearClipPlane = 0.1f; digger.farClipPlane = 60f; digger.clearFlags = CameraClearFlags.SolidColor; digger.backgroundColor = Color.clear; plot = new RenderTexture(16, 16, 16, RenderTextureFormat.ARGBHalf); digger.targetTexture = plot; digger.allowMSAA = false; }
        digger.cullingMask = 1 << h.collider.gameObject.layer; digger.transform.SetPositionAndRotation(h.point + Vector3.up * 40f, Quaternion.Euler(90f, 0f, 0f)); digger.Render(); LevelInfo l = NetworkSceneSingleton<LevelInfo>.i; Color sun = l != null && l.sun != null && l.sun.isActiveAndEnabled ? l.sun.color.linear : Color.white;
        AsyncGPUReadback.Request(plot, 0, TextureFormat.RGBAFloat, r => { if (r.hasError || this == null || k >= soils.Count) return; Vector3 c = Vector3.zero; int n = 0; foreach (Color p in r.GetData<Color>()) if (p.a > 0f || p.maxColorComponent > 0f) { c += new Vector3(p.r / Mathf.Max(0.2f, sun.r), p.g / Mathf.Max(0.2f, sun.g), p.b / Mathf.Max(0.2f, sun.b)); n++; } if (n < 40) return; c /= n; float top = Mathf.Max(c.x, Mathf.Max(c.y, c.z)); if (top < 0.002f) return; c /= top; c.y = Mathf.Min(c.y, c.x * 0.86f); c.z = Mathf.Min(c.z, c.y); c /= c.x > 0f ? c.x : 1f; Vector3 s = new Vector3(0.86f, 0.86f * Mathf.Clamp(Mathf.Pow(c.y, 0.7f), 0.70f, 0.94f), 0.86f * Mathf.Clamp(Mathf.Pow(c.z, 0.7f), 0.46f, 0.90f)); soils[k] = Vector3.Lerp(Earth, s, 0.55f); sim.Soil = soils[k]; LaunchSmokePlugin.Log.LogInfo("Soil here: " + soils[k].ToString("F2")); });
    }

    // height of the ground, or of a building's roof, below a point
    float Under(Vector3 at) { Vector3 h, n; return Cast(at + Vector3.up * 60f, Vector3.down, 260f, out h, out n) ? Mathf.Max(h.y, sim.SeaLevel) : at.y - 40f; }

    // what an exhaust jet runs into: the ground, a building, or a vehicle such as the launcher it has just left. Missiles and aircraft in the way are ignored
    static readonly RaycastHit[] struck = new RaycastHit[16];
    static bool Strike(Vector3 from, Vector3 dir, float distance, out Vector3 point, out Vector3 normal, out bool ground)
    {
        Transform o = Datum.origin; Vector3 a = o.TransformPoint(from), d = o.TransformDirection(dir); int n = Physics.RaycastNonAlloc(a, d, struck, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), best = -1;
        for (int i = 0; i < n; i++) { Unit u = struck[i].collider.GetComponentInParent<Unit>(); if (u is Missile || u is Aircraft || struck[i].collider.attachedRigidbody != null && u == null) continue; if (best < 0 || struck[i].distance < struck[best].distance) best = i; }
        point = best >= 0 ? o.InverseTransformPoint(struck[best].point) : Vector3.zero; normal = best >= 0 ? o.InverseTransformDirection(struck[best].normal) : Vector3.up; ground = best >= 0 && struck[best].collider.GetComponentInParent<Unit>() == null; return best >= 0;
    }

    // The fire where the exhaust strikes lights the ground, the launchers and the smoke around it from the first moment. (The missile's own lamp comes on later and leaves with it.) As with flares, the game's nights are
    // shown much brighter than real ones, so the lamp is weak by day and strong in the dark. Light only: it is not a heat source to any seeker.
    readonly Light[] lamps = new Light[4];
    void Shine()
    {
        int used = 0; float dark = volume != null ? 1f - Mathf.Clamp01(volume.Sunlight / 0.5f) : 0f;
        for (int i = 0; i < 32 && used < lamps.Length; i++)
        {
            SmokeSim.Fire f = sim.fires[i]; if (f.strength < 25f || f.age <= 0f || f.age >= f.last) continue; Light l = lamps[used]; if (l == null) { var o = new GameObject("exhaust fire"); o.transform.SetParent(transform, false); l = lamps[used] = o.AddComponent<Light>(); l.type = LightType.Point; l.range = 130f; l.color = new Color(1f, 0.48f, 0.24f); l.shadows = LightShadows.None; }
            float u = f.age / f.last; l.transform.localPosition = f.at + Vector3.up * 3.2f; l.intensity = Mathf.Lerp(60f, 2300f, dark * dark) * (f.strength / 900f) * (1f - u * u) * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 31f, i * 7.3f)); l.enabled = true; used++;
        }
        for (; used < lamps.Length; used++) if (lamps[used] != null && lamps[used].enabled) lamps[used].enabled = false;
    }

    // whose smoke this missile makes: the site it started from. Its jet still stirs the air of every site it passes
    static LaunchSmoke Owner(Missile m, Vector3 at)
    {
        int id = m.GetInstanceID(); LaunchSmoke o; if (owners.TryGetValue(id, out o) && o != null) return o; if (owners.Count > 200) owners.Clear(); float best = float.MaxValue; o = null;
        foreach (LaunchSmoke x in sites) { if (x == null || !x.sim.Any && Time.time > x.awake) continue; Vector3 d = x.home - at; d.y = 0f; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; o = x; } } owners[id] = o; return o;
    }

    // everything around that moves air
    void Stir(Unit u, Vector3 at, Transform o, float dt)
    {
        Missile m = u as Missile;
        if (m != null) { if (m.timeSinceSpawn < 9f) { Vector3 back = -o.InverseTransformDirection(m.transform.forward).normalized; bool big = u.name.StartsWith("SAM_Radar2", StringComparison.Ordinal); air.Jet(at + back * 2.6f, back, big ? 42f : 24f, big ? 90000f : 20000f, dt); if (big && m.timeSinceSpawn < 5f && Owner(m, at) == this) { sim.Exhaust(m.GetInstanceID(), at + back * 2.9f, back, 47000f, 0.19f, LaunchSmokePlugin.Amount.Value, dt); sim.Glow(m.GetInstanceID(), at + back * 4f, 47000f); } } return; }
        Aircraft a = u as Aircraft; if (a == null || a.rb == null) return;
        if (Rotors.Contains(Kind(a)) && u.speed < 70f) { float lift = 9.8f * Mathf.Clamp(a.GetMass(), 3000f, 40000f) * (1f - u.speed / 90f); for (int i = 0; i < 6; i++) { float t = i * 1.0472f; air.Jet(at + new Vector3(Mathf.Cos(t) * 5f, 1f, Mathf.Sin(t) * 5f), Vector3.down, 26f, lift / 6f, dt); } }
    }
    static string Kind(Aircraft a) { return a.definition != null && a.definition.unitPrefab != null ? a.definition.unitPrefab.name : ""; }

    static bool Cast(Vector3 from, Vector3 dir, float distance, out Vector3 point, out Vector3 normal)
    {
        RaycastHit h; bool hit = Physics.Raycast(Datum.origin.TransformPoint(from), Datum.origin.TransformDirection(dir), out h, distance, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);
        point = hit ? Datum.origin.InverseTransformPoint(h.point) : Vector3.zero; normal = hit ? Datum.origin.InverseTransformDirection(h.normal) : Vector3.up; return hit;
    }

    void OnDestroy() { if (mat != null) Destroy(mat); if (glow != null) glow.Close(); sites.Remove(this); }

    void LateUpdate()
    {
        try { Draw(); } catch (Exception e) { LaunchSmokePlugin.Log.LogError(e); enabled = false; Destroy(gameObject); }          // on any fault, remove the smoke and leave the game alone
    }

    void Draw()
    {
        if (sim == null) return;
        if (!LaunchSmokePlugin.Enabled.Value) { Destroy(gameObject); return; }
        if (!sim.Any && !showing && sim.count == 0 && !Pending() && Time.time > awake) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f); Transform o = Datum.origin; LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        Camera cam = Camera.main; Vector3 eye = cam != null ? o.InverseTransformPoint(cam.transform.position) : sim.Centre;
        if (dt > 0f)
        {
            sim.SeaLevel = o.InverseTransformPoint(new Vector3(0f, Datum.LocalSeaY, 0f)).y;
            if (level != null) { sim.Wind = level.GetWind(); if (level.sun != null) sim.Sun = level.sun.transform.forward.y < 0f ? -level.sun.transform.forward : Vector3.up; }
            if (volume != null && level != null && level.sun != null) { Light sl = level.sun; float s = sl.isActiveAndEnabled && sl.transform.forward.y < 0f ? sl.intensity * sl.color.linear.maxColorComponent * Mathf.Clamp01(-sl.transform.forward.y * 6f) : 0f; Color sky = RenderSettings.ambientProbe[0, 0] * new Color(1f, 0f, 0f) + RenderSettings.ambientProbe[1, 0] * new Color(0f, 1f, 0f) + RenderSettings.ambientProbe[2, 0] * new Color(0f, 0f, 1f); float a = 3.14f * Mathf.Max(0.02f, sky.maxColorComponent); volume.Sunlight = Mathf.Clamp(s / (s + a), 0f, 0.75f);
                // Thick smoke sends back about 0.7 of the light that falls on it, grass 0.25 and soil 0.17: without the sun it must still be some 2.5 times as bright as the ground beside it. The game's shader gives it far less of the sky's light than that
                if (mat.HasProperty("_BaseColor")) { float k = Mathf.Pow(Mathf.Lerp(2.3f, 1f, volume.Sunlight / 0.45f), 0.4545f); mat.SetColor("_BaseColor", new Color(k, k, k, 1f)); } Through(mat, sl, s, Mathf.Lerp(0.044f, 0.004f, Mathf.Clamp01(-sl.transform.forward.y * 1.8f))); if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", Mathf.Lerp(0.32f, 0.42f, Mathf.Clamp01(-sl.transform.forward.y * 1.8f))); }
            bool up = sim.Any || air != null && Time.time < awake; if (!sim.Any && up) { sim.Centre = air.Middle; sim.Radius = 60f; }
            if (up)
            {
                if (air != null) for (int i = LaunchSmokePlugin.Flying.Count - 1; i >= 0; i--)
                {
                    Missile m = LaunchSmokePlugin.Flying[i]; if (m == null || m.disabled) { LaunchSmokePlugin.Flying.RemoveAt(i); continue; } if (!m.gameObject.activeInHierarchy) continue; Vector3 at = o.InverseTransformPoint(m.transform.position); if ((at - sim.Centre).sqrMagnitude < (sim.Radius + 90f) * (sim.Radius + 90f)) Stir(m, at, o, dt);
                }
                List<Unit> all = UnitRegistry.allUnits;
                for (int i = 0; i < all.Count; i++)
                {
                    Unit u = all[i]; if (u == null || u.speed < 15f && !(air != null && (u is Missile || u is Aircraft && Rotors.Contains(Kind((Aircraft)u)))) || !(u is Aircraft || u is Missile) || u.rb == null) continue;
                    Vector3 at = o.InverseTransformPoint(u.transform.position); float far = sim.Radius + 30f; if (air != null && u is Aircraft && (at - sim.Centre).sqrMagnitude < (far + 60f) * (far + 60f)) Stir(u, at, o, dt); if ((at - sim.Centre).sqrMagnitude < far * far) if (u.speed >= 15f && (air == null || u is Aircraft)) sim.Pass(at, u.rb.linearVelocity, u.maxRadius, dt);
                }
            }
            if (air != null) { if (blastFrame != Time.frameCount) { blastFrame = Time.frameCount; blasts.Clear(); blasts.AddRange(SmokeGlow.Fresh); SmokeGlow.Fresh.Clear(); } foreach (LightAnimation b in blasts) { float r = SmokeGlow.Power(b); if (r > 5f) { Vector3 at = o.InverseTransformPoint(b.transform.position); if ((at - sim.Centre).sqrMagnitude < 250f * 250f) sim.Shock(at, Mathf.Clamp(12f + r * 0.16f, 14f, 95f), Mathf.Clamp(8f + r * 0.12f, 10f, 70f)); } } } if (blastFrame != Time.frameCount) SmokeGlow.Fresh.Clear();
            sim.Eye = eye; sim.Step(dt); if (air != null && up) air.Step(dt, sim.Wind, sim.Centre); if (volume != null && sim.Any) volume.Step(sim.puffs, sim.Sun, eye, dt);
        }
        if (air != null) Shine(); float thick = LaunchSmokePlugin.Thickness.Value; int n = 0;
        for (int i = 0; i < sim.puffs.Length; i++)
        {
            if (!sim.puffs[i].live) continue;
            Puff q = sim.puffs[i]; float a = q.Alpha * thick; float size = q.Size;
            if (cam != null) a *= Mathf.Clamp01(((q.p - eye).magnitude / size - 0.22f) / 0.45f);           // a puff around the camera is left out: the ones beyond it make the haze
            if (a < 0.004f) continue;
            // Inside or right beside the cloud every puff fills the screen, and hundreds over each other cost more time than anything else in the picture. There a share of them is drawn, each as thick as the ones it stands for
            if (cam != null) { float big = size / Mathf.Max(0.1f, (q.p - eye).magnitude), share = 1f / Mathf.Clamp(big / 0.45f, 1f, 5f); if (share < 0.999f) { float h = (q.seed * 0.6180339f) % 1f, band = Mathf.Clamp01((share - h) / 0.08f); if (band <= 0f) continue; a = Mathf.Min(0.97f, 1f - Mathf.Pow(1f - Mathf.Min(a, 0.95f), 1f / share)) * band; } }
            float l = q.look, d = q.dust * Mathf.Exp(-q.age / (volume != null ? 70f : 14f)); Color c = new Color(l * (0.95f - 0.10f * d), l * (0.95f - 0.20f * d) , l * (0.96f - 0.36f * d) + 0.02f * (1f - l), Mathf.Clamp01(a)); if (volume != null) { Color v = volume.Of(i); c = new Color(Mathf.Clamp01(v.r * Mathf.Lerp(0.90f, q.soil.x, d)), Mathf.Clamp01(v.g * Mathf.Lerp(0.88f, q.soil.y, d)), Mathf.Clamp01(v.b * Mathf.Lerp(0.87f, q.soil.z, d)), Mathf.Clamp01(a)); }
            var p = new ParticleSystem.Particle { position = q.p, startSize = size, rotation = q.rot, startColor = c, randomSeed = q.seed, startLifetime = 1000f, remainingLifetime = 999f }; drawn[n++] = p;
        }
        // Whole particle effects are sorted by their middles. For an eye inside the cloud everything else is behind it: chimneys, wrecks and trails far off must not be drawn over it
        if (rend == null) rend = GetComponent<ParticleSystemRenderer>(); bool within = cam != null && (eye - sim.Centre).sqrMagnitude < sim.Radius * sim.Radius;
        if (cam != null && Time.time > orderAt) { orderAt = Time.time + 0.2f; if (!asked) { asked = true; Type t0 = AccessTools.TypeByName("PuffTrail"); var m0 = t0 != null ? t0.GetMethod("Nearer", new[] { typeof(Vector3), typeof(Vector3), typeof(float) }) : null; if (m0 != null) Nearer = (Func<Vector3, Vector3, float, float>)Delegate.CreateDelegate(typeof(Func<Vector3, Vector3, float, float>), m0); } float r0 = Nearer != null ? Nearer(cam.transform.position, o.TransformPoint(sim.Centre), Mathf.Max(20f, sim.Radius - 20f)) : 0f; if (r0 > 0.15f) order = 20000f; else if (r0 < -0.15f) order = -20000f; }          // behind the trails that cross it, or in front of them
        rend.sortingFudge = within ? -40000f : order;
        system.SetParticles(drawn, n); showing = n > 0; if (glow != null) glow.Draw(drawn, n, volume != null ? sim.fires : null);
    }

    // sunlight that has gone through the smoke and comes out on its shaded side; the shader leaves that side to the blue sky alone
    static void Through(Material m, Light sun, float strength, float share)
    {
        if (!m.HasProperty("_EmissionColor")) return; Color c = sun.color.linear; c = Color.Lerp(c / Mathf.Max(0.001f, c.maxColorComponent), Color.white, 0.42f) * (strength * share);
        m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; m.SetTexture("_EmissionMap", Texture2D.whiteTexture); m.SetColor("_EmissionColor", new Color(c.r, c.g, c.b, 1f));
    }

    // the smoke's code is made ready on another thread at the start, not in the frame of the first launch
    internal static void Prepare()
    {
        System.Threading.Tasks.Task.Run(() => { foreach (Type t in typeof(LaunchSmoke).Assembly.GetTypes()) { if (t.ContainsGenericParameters) continue; foreach (var m in t.GetMethods(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)) if (!m.IsAbstract && !m.ContainsGenericParameters) try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); } catch (Exception) { } } });
    }

    // how much of a light is left after the launch smoke between it and the eye: asked by Missiles HD for the engine flames
    public static float Clear(Vector3 eyeWorld, Vector3 lightWorld) { float k = 1f; foreach (LaunchSmoke l in sites) if (l != null && k > 0f) k *= Clear(l, eyeWorld, lightWorld); return k; }
    static float Clear(LaunchSmoke l, Vector3 eyeWorld, Vector3 lightWorld)
    {
        Transform o = Datum.origin; if (l.sim == null || o == null || !l.showing) return 1f; Vector3 e = o.InverseTransformPoint(eyeWorld), to = o.InverseTransformPoint(lightWorld) - e; float far = to.magnitude, depth = 0f; if (far < 1f) return 1f; to /= far;
        Puff[] p = l.sim.puffs; for (int i = 0; i < p.Length; i++)
        {
            if (!p[i].live) continue; float s = p[i].Size, r = 0.36f * s; Vector3 a = p[i].p - e; float t = Vector3.Dot(a, to); if (t < 0f || t > far + r) continue; float d2 = (a - to * t).sqrMagnitude; if (d2 > 4f * r * r) continue; float al = p[i].Alpha; if (al < 0.01f) continue;
            depth += -1.6f * Mathf.Log(1f - Mathf.Min(0.95f, al)) * Mathf.Exp(-d2 / (r * r)) * Mathf.SmoothStep(0f, 1f, 0.5f + 0.5f * (far - t) / r); if (depth > 12f) return 0f;
        }
        return Mathf.Exp(-depth);
    }

    bool Pending() { for (int i = 0; i < sim.puffs.Length; i++) if (sim.puffs[i].live) return true; return false; }
}
