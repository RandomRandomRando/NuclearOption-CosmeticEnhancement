using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// Keeps a missile's own engine smoke behind its nozzle. The game gives every new puff the missile's full speed and draws it as a streak along that
// speed (50 m long for an IRM-S1 at 500 m/s), and starts the long trail at the physics position, up to one step ahead of the missile on screen.
// Here the puffs and the trail stay in the air where the nozzle left them, start narrow, and widen the way a real one does (see Wide), never wider
// than the game's own. Only how the smoke is drawn changes.
// Weapons without parts of their own here. Same idea as RearSmoke.Haze: what the real one leaves behind it.
public static class Trails
{
    public static Func<bool> Live;
    static readonly AccessTools.FieldRef<TrailEmitter, ParticleSystem> Puffs = AccessTools.FieldRefAccess<TrailEmitter, ParticleSystem>("trailSystem"); static readonly AccessTools.FieldRef<TrailEmitter, float> Opacity = AccessTools.FieldRefAccess<TrailEmitter, float>("opacity");
    public static void Trim(Missile m)
    {
        string n = m.name; float dense, linger;
        if (n.StartsWith("Shell_")) { dense = 0f; linger = 1f; }                                       // guided gun shells have no motor
        else if (n.StartsWith("Rocket1") || n.StartsWith("Rocket2")) { dense = 0.12f; linger = 0.30f; }  // pod rockets, after the 70 mm Mk 66 and the 127 mm Mk 71: double-base propellant, mainly smokeless with a bright flame
        else if (n.StartsWith("AGM_scanner1")) { dense = 0.25f; linger = 0.45f; }                     // Eyeball: a small low-smoke motor, judged from its size; no real counterpart
        else return;
        foreach (TrailEmitter e in m.GetComponentsInChildren<TrailEmitter>(true))
        {
            if (dense <= 0f) { e.enabled = false; continue; }
            Opacity(e) *= dense; ParticleSystem p = Puffs(e); if (p == null) p = e.GetComponent<ParticleSystem>(); if (p == null) continue; var main = p.main; main.startLifetimeMultiplier *= linger;
        }
        foreach (ParticleSystem p in m.GetComponentsInChildren<ParticleSystem>(true)) if (p.name == "smokeParticles" && dense > 0f) { var main = p.main; Color c = main.startColor.colorMax; c.a *= dense; main.startColor = c; }
    }
}

public class RearSmoke
{
    static readonly AccessTools.FieldRef<TrailEmitter, Transform> From = Field<Transform>("emitTransform"); static readonly AccessTools.FieldRef<TrailEmitter, float> Segment = Field<float>("segmentLength"), Vary = Field<float>("scaleVariation"), Base = Field<float>("baseSize"), Delay = Field<float>("emitDelay"); static readonly AccessTools.FieldRef<TrailEmitter, Rigidbody> Body = Field<Rigidbody>("rb");
    static AccessTools.FieldRef<TrailEmitter, T> Field<T>(string name) { var f = AccessTools.Field(typeof(TrailEmitter), name); return f != null && f.FieldType == typeof(T) ? AccessTools.FieldRefAccess<TrailEmitter, T>(name) : null; }

    class Puffs { public ParticleSystem p; public ParticleSystemRenderer r; public Vector3 at; public ParticleSystemRenderMode mode; public ParticleSystem.MinMaxCurve inherit, speed, rate, grow; public bool grows, first; public float full, life; public ParticleSystem.MinMaxGradient colour; public int max; public float cap, radius; }
    class Trail { public TrailEmitter e; public ParticleSystem p; public ParticleSystemRenderer r; public bool drawn, puffy; public readonly PuffTrail.Line line = new PuffTrail.Line(); public Transform from; public float segment, life; public ParticleSystem.MinMaxCurve grow, inherit, limit; public bool limits; public float dampen, full, push, vary; public ParticleSystem.MinMaxGradient colour; public int max; }
    readonly List<Puffs> puffs = new List<Puffs>(); readonly List<Trail> trails = new List<Trail>(); readonly List<ParticleSystem> early = new List<ParticleSystem>(); Missile missile; MissilesHD.Kind kind; Transform point; bool on, held, lit; public static bool Thin; static int frame, live, last; const int Most = 2000; const float Near = 400f;

    public static RearSmoke Make(Missile m, MissilesHD.Kind kind)
    {
        var s = new RearSmoke { missile = m, kind = kind };
        foreach (ParticleSystem p in m.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (kind.jetZ > 0f && p.name == "launchParticles") s.early.Add(p);          // streams from the tail as soon as the missile is thrown out, and again at ignition
            if (p.name != "smokeParticles" && p.name != "smokeParticlesStart") continue;
            var r = p.GetComponent<ParticleSystemRenderer>(); if (r == null) continue; var main = p.main;
            s.puffs.Add(new Puffs { p = p, r = r, at = p.transform.localPosition, mode = r.renderMode, inherit = p.inheritVelocity.curve, speed = main.startSpeed, grow = p.sizeOverLifetime.size, grows = p.sizeOverLifetime.enabled, first = p.name == "smokeParticlesStart", full = main.startSize.Evaluate(0f, 1f), life = main.startLifetime.constantMax, rate = p.emission.rateOverTime, colour = p.colorOverLifetime.color, max = main.maxParticles, cap = 600f / Mathf.Max(0.5f, main.startLifetime.constantMax), radius = 0.5f * main.startSize.Evaluate(0f, 1f) * (p.sizeOverLifetime.enabled ? p.sizeOverLifetime.size.Evaluate(0f, 1f) : 1f) });
        }
        if (From != null && Segment != null) foreach (TrailEmitter e in m.GetComponentsInChildren<TrailEmitter>(true))
        {
            ParticleSystem p = e.GetComponent<ParticleSystem>(); if (p == null || From(e) == null) continue;
            var tr = p.GetComponent<ParticleSystemRenderer>(); s.trails.Add(new Trail { e = e, p = p, r = tr, drawn = tr != null && tr.enabled, from = From(e), segment = Segment(e), life = p.main.startLifetime.constantMax, grow = p.sizeOverLifetime.size, inherit = p.inheritVelocity.curve, limits = p.limitVelocityOverLifetime.enabled, limit = p.limitVelocityOverLifetime.limit, dampen = p.limitVelocityOverLifetime.dampen, full = Mathf.Max(p.main.startSize.constantMax, Base != null ? Base(e) : 0f), vary = Vary != null ? Mathf.Clamp(Vary(e), 0f, 0.9f) : 0f, push = p.name.EndsWith("Sustainer") ? kind.push2 : kind.push, colour = p.colorOverLifetime.color, max = p.main.maxParticles });
        }
        return s;
    }

    // rear: where the nozzle ends now, in metres along the missile
    public void Step(bool use, float rear)
    {
        if (use != on) { on = use; if (use) Apply(); else Restore(); }
        if (!on) return;
        if (!lit && kind.jetZ > 0f) { if (EngineFlame.Burning(missile) || missile.timeSinceSpawn > 4f) lit = true; Hold(!lit); }
        if (missile.disabled) return;
        if (point != null) point.localPosition = new Vector3(0f, 0f, rear - 0.3f - missile.speed * Mathf.Max(Time.fixedDeltaTime, Time.deltaTime));      // the picture lags the physics by up to one step, and a new point can move for one frame
        if (PuffTrail.On && point != null) foreach (Trail t in trails)                    // puffs instead of the game's ribbon, for as long as the game itself would lay a trail
        {
            if (t.e == null || t.p == null || t.r == null) continue; ParticleSystemRenderer like = null; foreach (Puffs s in puffs) if (s.r != null) { like = s.r; break; } if (like == null) continue;
            bool going = !held && t.e.isActiveAndEnabled && (Body == null || Body(t.e) != null) && (Delay == null || Delay(t.e) <= 0f); float weight = Weight(), life = Mathf.Max(4f, t.life * 1.9f * Mathf.Pow(weight, 0.15f)); if (Thin) life = Mathf.Max(2.5f, life * kind.linger);
            if (PuffTrail.Step(t.line, going, missile.transform.TransformPoint(0f, 0f, rear - 0.5f - Mathf.Min(5f, kind.jet * 0.5f)), Trailing(weight, t.push, life) / 0.34f, life, Haze * Mathf.Pow(weight, 0.12f), kind.exit, like)) { if (!t.puffy) { t.puffy = true; t.r.enabled = false; } }
        }
        if (frame != Time.frameCount) { frame = Time.frameCount; last = live; live = 0; }       // all missiles share one budget of puffs
        Camera cam = Camera.main; float gap = Mathf.Max(1f, last / (float)Most) * (cam != null && (cam.transform.position - missile.transform.position).sqrMagnitude > Near * Near ? 6f : 1.2f);
        bool replaced = false; if (PuffTrail.On && !held) foreach (Trail t in trails) if (t.puffy && t.e != null) replaced = true;
        foreach (Puffs s in puffs)
        {
            if (s.p != null) live += s.p.particleCount;
            if (s.p == null || !s.p.transform.IsChildOf(missile.transform)) continue;
            s.p.transform.position = missile.transform.TransformPoint(0f, 0f, rear - 0.15f - s.radius);      // even the front edge of a new puff is behind the nozzle
            var em = s.p.emission; if (replaced) { em.rateOverTime = 0f; continue; }          // the new trail starts at the nozzle: the game's own puffs under it, one every few metres, looked like beads on a string
            em.rateOverTime = Mathf.Min(s.cap, Mathf.Max(s.rate.constantMax, missile.speed / gap));     // close to the camera a puff every 1.2 m of flight, as they no longer smear
        }
    }

    // The RAM-45 is thrown out cold, but the game starts its engine smoke at once with a dummy first stage. None of it shows until the motor lights.
    void Hold(bool hold)
    {
        if (hold == held) return; held = hold;
        foreach (Puffs s in puffs) if (s.p != null) { var em = s.p.emission; em.enabled = !hold; if (hold) s.p.Clear(); }
        foreach (ParticleSystem p in early) if (p != null) { var em = p.emission; em.enabled = !hold; if (hold) p.Clear(); }
        foreach (Trail t in trails) if (t.e != null && t.p != null) { Segment(t.e) = hold ? 1e9f : Mathf.Min(t.segment, 5f); if (hold) t.p.Clear(); }
    }

    void Apply()
    {
        if (point == null) { point = new GameObject("trail start").transform; point.SetParent(missile.transform, false); }
        foreach (Puffs s in puffs)
        {
            if (s.p == null || s.r == null) continue;
            var main = s.p.main; main.startSpeed = Mathf.Min(s.speed.constantMax, 12f); main.maxParticles = Mathf.Max(s.max, 1000);
            var v = s.p.inheritVelocity; v.curve = new ParticleSystem.MinMaxCurve(0f); s.r.renderMode = ParticleSystemRenderMode.Billboard;
            if (s.grows && !s.first && s.grow.mode == ParticleSystemCurveMode.Curve && s.full > 0f) { var z = s.p.sizeOverLifetime; z.size = Widen(s.grow, s.full, s.life, kind.push, 0.8f); s.radius = 0.5f * s.full * z.size.Evaluate(0f, 1f); }
            var c = s.p.colorOverLifetime; c.color = Fade(s.colour, 0.25f, 0.02f, Haze);
        }
        foreach (Trail t in trails)
        {
            if (t.e == null || t.p == null) continue;
            From(t.e) = point; Segment(t.e) = Mathf.Min(t.segment, 5f)          /* close together, so no gap shows behind the nozzle. The trail must not be tied to the missile (attachRibbonsToTransform): Unity then runs it to the map's zero point, kilometres away */; var main = t.p.main; main.maxParticles = Mathf.Max(t.max, 1000);
            var size = t.p.sizeOverLifetime; size.size = Widen(t.grow, t.full, t.p.main.startLifetime.constantMax, t.push, 0.53f * (1f - 0.5f * t.vary)); var c = t.p.colorOverLifetime; c.color = Fade(t.colour, 0.15f, 0.004f, Haze);
            var v = t.p.inheritVelocity; v.curve = new ParticleSystem.MinMaxCurve(0f); var l = t.p.limitVelocityOverLifetime; l.enabled = true; l.limit = new ParticleSystem.MinMaxCurve(3f); l.dampen = 1f;      // the game throws each point forward at the missile's speed
        }
    }

    // A reduced-smoke motor burns without aluminium. What still shows is its hydrogen chloride and water turning into droplets, and that happens far more readily in cold air:
    // faint down low, a proper white trail from about 5 km up. A minimum-smoke motor (linger below 0.5) has no chloride either and stays faint until the air is so cold that its water alone freezes out.
    float Haze { get { if (!Thin) return 1f; if (kind.haze >= 1f) return kind.haze; float up = missile.transform.position.y - Datum.LocalSeaY; if (kind.linger < 0.5f) return kind.haze * Mathf.Lerp(1f, 3f, Mathf.InverseLerp(8000f, 11000f, up)); return Mathf.Min(0.6f, kind.haze * Mathf.Lerp(1f, 4f, Mathf.InverseLerp(4000f, 9000f, up))); } }

    // Missiles that reach much the same speed push on the air, for every metre they fly, in proportion to what they weigh, and a trail widens with the cube root of that push. So its width follows the missile's own weight
    // in the game, about as its body's thickness does: R9 500 kg, RAM-45 170 kg, shoulder-fired ones 10 kg. (Thrust over a guessed speed gave the R9 and the RAM-45 the same trail.) A booster leaves a wider one than the motor after it.
    static float Weight0(Missile m) { return m.definition != null && m.definition.mass > 1f ? m.definition.mass : 150f; }
    float Weight() { return Mathf.Clamp(Weight0(missile) / 500f, 0.01f, 8f); }
    float Trailing(float weight, float push, float t)
    {
        float now = push > 0f ? push : kind.push, mean = kind.push2 > 0f ? Mathf.Sqrt(kind.push * kind.push2) : kind.push; if (kind.push2 <= 0f && EngineFlame.Thrust != null) { float f = EngineFlame.Thrust(missile); if (f > 100f) now = f; }
        return 14.5f * Mathf.Pow(weight * t / 28f, 1f / 3f) * Mathf.Clamp(Mathf.Pow(now / Mathf.Max(1f, mean), 1f / 3f), 0.75f, 1.25f);
    }

    // How wide the smoke looks (m) some time after the nozzle passed. A jet's trail in still air widens with the cube root of its push per metre of
    // flight and of time; the 1.9 is measured from photographs of Stinger and Sparrow launches.
    float Wide(float push, float t) { return 1.9f * Mathf.Pow(Mathf.Max(1f, push) * t / (Mathf.PI * 1.2f * kind.pace), 1f / 3f); }

    // The same as a share of the particle's full size over its life. seen: how much of the picture's width is thick enough to see.
    ParticleSystem.MinMaxCurve Widen(ParticleSystem.MinMaxCurve stock, float full, float life, float push, float seen)
    {
        float[] at = { 0f, 0.0007f, 0.003f, 0.01f, 0.035f, 0.12f, 0.4f, 1f }; var w = new float[at.Length]; var k = new Keyframe[at.Length];
        for (int i = 0; i < w.Length; i++) w[i] = Mathf.Min(stock.Evaluate(at[i], 1f), Mathf.Max(2.5f * kind.exit, Wide(push, at[i] * life)) / (seen * full));
        for (int i = 0; i < k.Length; i++) { float l = i > 0 ? (w[i] - w[i - 1]) / (at[i] - at[i - 1]) : 0f, r = i + 1 < k.Length ? (w[i + 1] - w[i]) / (at[i + 1] - at[i]) : 0f; k[i] = new Keyframe(at[i], w[i], l, r); }
        return new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(k));
    }

    // The same colours, but seen almost at once instead of only far behind the missile.
    static ParticleSystem.MinMaxGradient Fade(ParticleSystem.MinMaxGradient like, float first, float full, float haze)
    {
        var g = new Gradient(); GradientColorKey[] c = like.gradient != null ? like.gradient.colorKeys : new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) };
        g.SetKeys(c, new[] { new GradientAlphaKey(first * haze, 0f), new GradientAlphaKey(haze, full), new GradientAlphaKey(0f, 1f) }); return g;
    }

    public void Restore()
    {
        Hold(false); on = false;
        foreach (Puffs s in puffs)
        {
            if (s.p == null || s.r == null) continue;
            var main = s.p.main; main.startSpeed = s.speed; main.maxParticles = s.max; var v = s.p.inheritVelocity; v.curve = s.inherit; s.r.renderMode = s.mode;
            if (s.grows) { var z = s.p.sizeOverLifetime; z.size = s.grow; }
            var c = s.p.colorOverLifetime; c.color = s.colour; var em = s.p.emission; em.rateOverTime = s.rate; if (missile != null && s.p.transform.IsChildOf(missile.transform)) s.p.transform.localPosition = s.at;
        }
        foreach (Trail t in trails)
        {
            if (t.e == null || t.p == null) continue;
            if (t.puffy && t.r != null) { t.puffy = false; t.r.enabled = t.drawn; } From(t.e) = t.from; Segment(t.e) = t.segment; var main = t.p.main; main.maxParticles = t.max; var size = t.p.sizeOverLifetime; size.size = t.grow; var v = t.p.inheritVelocity; v.curve = t.inherit; var l = t.p.limitVelocityOverLifetime; l.limit = t.limit; l.dampen = t.dampen; l.enabled = t.limits; var c = t.p.colorOverLifetime; c.color = t.colour;
        }
    }
}

// The launch motor's blast out of the back of an IRM-S1 tube: a short flash, a cone of smoke, and dust where it meets the ground.
public class Backblast : MonoBehaviour
{
    static readonly System.Random Dice = new System.Random(); const float Farthest = 3000f; public static bool On = true;
    Transform watch; Vector3 still; Unit owner; Missile like; float age; bool lit; Light flash; ParticleSystem smoke; MeshRenderer flame; MaterialPropertyBlock block; Vector3 back;
    static float Roll(float a, float b) { return a + (b - a) * (float)Dice.NextDouble(); }

    static Missile Prefab(GameObject g) { Missile m = g != null ? g.GetComponent<Missile>() : null; return m != null && m.name == "SAM_IR1" ? m : null; }

    static Backblast New(Missile like, Unit owner, Vector3 at)
    {
        Camera cam = Camera.main; if (!On || !MissilesHD.on || like == null || Datum.origin == null || cam == null || (cam.transform.position - at).sqrMagnitude > Farthest * Farthest) return null;
        var g = new GameObject("backblast"); g.transform.SetParent(Datum.origin, false); g.transform.position = at;
        var b = g.AddComponent<Backblast>(); b.like = like; b.owner = owner; return b;
    }

    // ground launchers, trucks and boats
    [HarmonyPatch(typeof(MissileLauncher), "Fire")]
    static class Tube
    {
        static void Prefix(MissileLauncher __instance, out int __state) { __state = __instance.ammo; }
        static void Postfix(MissileLauncher __instance, int __state, Transform ___launchTransform)
        {
            try
            {
                if (__instance.ammo >= __state || ___launchTransform == null || __instance.missile == null || __instance.missile.name != "SAM_IR1") return;
                Backblast b = New(Prefab(__instance.missile.unitPrefab), __instance.attachedUnit, ___launchTransform.position); if (b == null) return;
                float behind = 1.55f; MeshFilter f = __instance.GetComponent<MeshFilter>(); if (f == null && __instance.transform.parent != null) f = __instance.transform.parent.GetComponent<MeshFilter>();
                if (f != null && f.sharedMesh != null)
                {
                    Bounds box = f.sharedMesh.bounds; float low = 0f;
                    for (int i = 0; i < 8; i++) low = Mathf.Min(low, Vector3.Dot(f.transform.TransformPoint(box.center + Vector3.Scale(box.extents, new Vector3(i % 2 * 2 - 1, i / 2 % 2 * 2 - 1, i / 4 * 2 - 1))) - ___launchTransform.position, ___launchTransform.forward));
                    behind = Mathf.Clamp(-low, 1.0f, 2.2f);
                }
                b.Fire(___launchTransform.position - ___launchTransform.forward * behind, -___launchTransform.forward);
            }
            catch (Exception e) { MissilesHD.slog.LogError(e); }
        }
    }

    // aircraft: waits for bay doors and rails, and fires when the missile starts to slide out
    [HarmonyPatch(typeof(MountedMissile), "Fire")]
    static class Mounted
    {
        static void Prefix(bool ___fired, out bool __state) { __state = ___fired; }
        static void Postfix(MountedMissile __instance, bool __state, bool ___fired, Unit owner)
        {
            try
            {
                if (__state || !___fired || __instance.info == null) return;
                Backblast b = New(Prefab(__instance.info.weaponPrefab), owner, __instance.transform.position); if (b == null) return;
                b.watch = __instance.transform; b.still = b.watch.localPosition;
            }
            catch (Exception e) { MissilesHD.slog.LogError(e); }
        }
    }

    void Fire(Vector3 at, Vector3 way)
    {
        lit = true; age = 0f; back = way.normalized; transform.position = at; transform.rotation = Quaternion.LookRotation(back);
        smoke = SideMotors.PuffsLike(like);
        flash = gameObject.AddComponent<Light>(); flash.type = LightType.Point; flash.range = 18f; flash.color = new Color(1f, 0.72f, 0.42f); flash.shadows = LightShadows.None; flash.intensity = 0f;
        if (EngineFlame.mat != null && EngineFlame.frames[0] != null)
        {
            var g = new GameObject("flash") { layer = like.gameObject.layer }; g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = EngineFlame.frames[Dice.Next(4)];
            flame = g.AddComponent<MeshRenderer>(); flame.sharedMaterial = EngineFlame.mat; flame.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; flame.receiveShadows = false; block = new MaterialPropertyBlock();
        }
        if (smoke == null) return;
        Vector3 carried = owner != null && owner.rb != null ? owner.rb.linearVelocity : Vector3.zero; bool slow = carried.sqrMagnitude < 30f * 30f;
        for (int i = 0; i < 26; i++)
        {
            float t = i / 25f; Vector3 side = Vector3.ProjectOnPlane(new Vector3(Roll(-1f, 1f), Roll(-1f, 1f), Roll(-1f, 1f)), back);
            Emit(at + back * (0.2f + 2.6f * t) + side * (0.25f * t), back * Roll(8f, 34f) + side * Roll(1f, 5f) + carried * 0.8f, Roll(0.7f, 1.3f) + 1.3f * t, slow ? Roll(1.3f, 2.8f) : Roll(0.5f, 1.0f), new Color(0.80f, 0.79f, 0.77f, slow ? 0.42f : 0.30f));
        }
        RaycastHit hit; if (!slow || !Physics.Linecast(at, at + (back + Vector3.down * 0.35f).normalized * 7f, out hit, PhysicsLayers.StaticsMask) || hit.point.y < Datum.LocalSeaY + 0.1f) return;
        float near = 1f - hit.distance / 9f; Vector3 along = Vector3.ProjectOnPlane(back, hit.normal);
        for (int i = 0; i < 18; i++)
        {
            Vector3 d = Quaternion.AngleAxis(Roll(-75f, 75f), hit.normal) * (along.sqrMagnitude > 0.01f ? along.normalized : Vector3.ProjectOnPlane(Vector3.right, hit.normal).normalized);
            Emit(hit.point + hit.normal * 0.25f + d * Roll(0f, 0.8f), d * Roll(4f, 15f) + hit.normal * Roll(0.5f, 3f), Roll(1.0f, 2.2f), Roll(1.8f, 3.6f), new Color(0.62f, 0.54f, 0.43f, 0.45f * near));
        }
    }

    void Emit(Vector3 at, Vector3 go, float size, float life, Color c)
    {
        Transform s = smoke.transform; smoke.Emit(new ParticleSystem.EmitParams { position = s.InverseTransformPoint(at), velocity = s.InverseTransformDirection(go), startSize = size, startLifetime = life, startColor = c, rotation = Roll(0f, 360f) }, 1);
    }

    void LateUpdate()
    {
        try
        {
            age += Time.deltaTime;
            if (!lit)
            {
                if (watch == null || age > 12f) { Destroy(gameObject); return; }
                if ((watch.localPosition - still).sqrMagnitude < 1e-4f) return;
                Vector3 seat = watch.parent != null ? watch.parent.TransformPoint(still) : still; MeshFilter body = watch.GetComponent<MeshFilter>(); if (body != null && body.sharedMesh != null) { Vector3 c = body.sharedMesh.bounds.center; seat += watch.TransformVector(new Vector3(c.x, c.y, 0f)); }      // the lower tube's missile is drawn off its own centre
                Fire(seat - watch.forward * 0.86f, -watch.forward);
            }
            float l = Mathf.Clamp01(1f - age / 0.11f); flash.intensity = 45f * l * l * MissilesHD.FlameLight; if (flash.enabled != l > 0f) flash.enabled = l > 0f;
            if (flame != null)
            {
                Camera cam = Camera.main; bool see = l > 0.02f && cam != null; if (flame.enabled != see) flame.enabled = see;
                if (see)
                {
                    Vector3 to = cam.transform.position - transform.position; float end = Mathf.Abs(Vector3.Dot(to.normalized, back)); if (end < 0.999f) flame.transform.rotation = Quaternion.LookRotation(-back, to);
                    flame.transform.localScale = new Vector3(0.16f, 1f, 1.5f * Mathf.Min(1f, 0.4f + age / 0.02f)); float p = 26f * l * MissilesHD.FlameLight; block.SetVector("_BaseColor", new Vector4(0f, 0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, (end - 0.8f) / 0.18f))); block.SetVector("_EmissionColor", new Vector4(p, p, p, 1f)); flame.SetPropertyBlock(block);
                }
            }
            if (age > 4.5f) Destroy(gameObject);
        }
        catch (Exception e) { MissilesHD.slog.LogError(e); Destroy(gameObject); }
    }

    void OnDestroy() { if (smoke != null) Destroy(smoke.gameObject); }
}
