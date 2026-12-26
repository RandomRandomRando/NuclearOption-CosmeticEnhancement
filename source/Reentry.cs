using System;
using UnityEngine;

// What the Piledriver goes through on its way up and down, worked out from its real speed and height on this PC. Only pictures; nothing about the flight changes.
//  - Its nose tip and the front edges of its fins heat up as they would in air of that density, and start to glow a dull red in the last seconds of the dive.
//  - The engine flame spreads as the air thins.
//  - Near the top the game corrects the path every five seconds with small thrusters it does not show: a short puff from the control section.
public class Reentry : MonoBehaviour
{
    public static bool On = true; const float Near = 600f, Show = 4000f, Puffing = 5f;
    static readonly MissilesHD.Kind Engine = new MissilesHD.Kind { file = "tbm", exit = 0.218f, jet = 8.5f, thin = 0.35f };
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    Missile missile; MeshRenderer[] skin; MaterialPropertyBlock block; EngineFlame flame; Light lamp; ParticleSystem gas; Vector3 lastFlat, push; float nextPuff, age; bool glowing, broken; System.Random dice = new System.Random();
    public float Heat = 290f;                // temperature of the nose tip (K)

    public static void Make(Missile m)
    {
        if (!On || m.GetComponent<Reentry>() != null) return; var r = m.gameObject.AddComponent<Reentry>(); r.missile = m; r.block = new MaterialPropertyBlock();
        MeshRenderer hull = m.GetComponent<MeshRenderer>(); Transform f = m.transform.Find("fins"); MeshRenderer fins = f != null ? f.GetComponent<MeshRenderer>() : null; r.skin = fins != null ? new[] { hull, fins } : new[] { hull };
        if (MissilesHD.FlamesOn && MissilesHD.FlameTex != null) try { r.flame = EngineFlame.Make(m, Engine, -3.50f); } catch (Exception e) { MissilesHD.slog.LogError(e); }
    }

    static float AirTemperature(float h) { h *= 0.001f; return h < 11f ? 288.15f - 6.5f * h : h < 20f ? 216.65f : h < 32f ? 196.65f + h : h < 47f ? 139.05f + 2.8f * h : 270f; }

    // Air brought to rest at the tip reaches T (1 + 0.2 M^2); the metal follows it, quickly in dense air and hardly at all in thin air, and always loses some heat by radiation.
    void Warm(float dt, float height)
    {
        float air = AirTemperature(Mathf.Max(0f, height)), mach = missile.speed / (20.05f * Mathf.Sqrt(air)), wall = air * (1f + 0.186f * mach * mach), rho = Mathf.Max(1e-5f, height > 25000f ? 0.04f * Mathf.Exp((25000f - height) / 6800f) : LevelInfo.GetAirDensity(height));
        Heat += (wall - Heat) * (1f - Mathf.Exp(-dt * Mathf.Pow(rho / 1.225f, 0.6f) / 1.6f)); Heat -= dt * 1.2e-11f * Heat * Heat * Heat * Heat; Heat = Mathf.Clamp(Heat, 200f, 2500f);
    }

    // Hot metal first shows in the dark at about 800 K. Every 31 K more makes its red light e times brighter: at 850 K it outshines a moonlit hull a few times over, yet in
    // daylight it cannot be seen at all until far hotter than this missile ever gets.
    static Color Glow(float kelvin)
    {
        if (kelvin < 760f) return Color.black; LevelInfo l = NetworkSceneSingleton<LevelInfo>.i; float day = l != null && l.sun != null ? Mathf.Clamp01(-l.sun.transform.forward.y * 5f + 0.5f) : 1f;
        float t = Mathf.Clamp01((kelvin - 800f) / 500f), light = Mathf.Min(14f, 1.5f * Mathf.Exp((kelvin - 848f) / 31f)) * Mathf.Lerp(1f, 0.02f, day); return new Color(1f, 0.05f + 0.40f * t, 0.005f + 0.10f * t * t) * light;
    }

    void LateUpdate()
    {
        if (broken || missile == null) return;
        try
        {
            float dt = Time.deltaTime; if (dt <= 0f) return; age += dt; bool ours = MissilesHD.on && skin[0] != null && skin[0].enabled && !missile.disabled; float height = GlobalPositionExtensions.GlobalPosition(transform).y; Warm(dt, height);
            Camera cam = Camera.main; float gap = cam == null ? 1e9f : (cam.transform.position - transform.position).magnitude;
            Color c = ours && gap < Show ? Glow(Heat) : Color.black; bool hot = c.r > 0.004f;
            if (hot) { block.SetColor(Emission, c); foreach (MeshRenderer r in skin) if (r != null) r.SetPropertyBlock(block); } else if (glowing) foreach (MeshRenderer r in skin) if (r != null) r.SetPropertyBlock(null);
            glowing = hot; Lamp(hot && gap < Near, c);
            if (flame != null) { bool lit = ours && flame.Close(gap * gap); flame.Show(lit, ours); if (lit) { flame.Step(dt, age); flame.Face(cam); } }
            Thrusters(height, ours && gap < Near * 2f);
        }
        catch (Exception e) { broken = true; MissilesHD.slog.LogError(e); try { if (flame != null) flame.Show(false, false); foreach (MeshRenderer r in skin) if (r != null) r.SetPropertyBlock(null); } catch (Exception) { } }
    }

    void Lamp(bool on, Color c)
    {
        if (!on) { if (lamp != null && lamp.enabled) lamp.enabled = false; return; }
        if (lamp == null) { var g = new GameObject("hot nose") { layer = gameObject.layer }; g.transform.SetParent(transform, false); g.transform.localPosition = new Vector3(0f, 0f, 3.62f); lamp = g.AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 3f; lamp.shadows = LightShadows.None; }
        lamp.enabled = true; lamp.color = new Color(1f, 0.25f, 0.06f); lamp.intensity = Mathf.Min(1.5f, 0.06f * c.r);
    }

    void Thrusters(float height, bool see)
    {
        Vector3 v = missile.rb != null ? missile.rb.linearVelocity : Vector3.zero, flat = new Vector3(v.x, 0f, v.z), change = flat - lastFlat; lastFlat = flat; if (change.sqrMagnitude > 0.04f && change.sqrMagnitude < 9f) push = change;      // which way the last correction went
        if (height < 19000f || EngineFlame.Burning(missile) || age < nextPuff) return; nextPuff = age + Puffing; if (!see) return;
        if (gas == null) { gas = SideMotors.PuffsLike(missile); if (gas == null) return; var slow = gas.limitVelocityOverLifetime; slow.enabled = false; }      // hardly any air up there to stop the gas
        Vector3 to = transform.InverseTransformDirection(push); to.z = 0f; if (to.sqrMagnitude < 0.01f) { float a = 6.283f * (float)dice.NextDouble(); to = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f); } push = Vector3.zero; to = -to.normalized;      // the gas goes the other way
        for (int i = 0; i < 9; i++)
        {
            float far = (float)dice.NextDouble(); Vector3 side = to + new Vector3((float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f) * 0.5f;      // no air to hold it together: it fans out and is gone
            gas.Emit(new ParticleSystem.EmitParams { position = gas.transform.InverseTransformPoint(transform.TransformPoint(to * 0.36f + new Vector3(0f, 0f, 0.55f))), velocity = gas.transform.InverseTransformDirection(v + transform.TransformDirection(side) * (14f + 16f * far)), startSize = 0.25f + 0.55f * far, startLifetime = 0.35f + 0.30f * far, startColor = new Color(0.92f, 0.95f, 1f, 0.60f - 0.35f * far), rotation = 360f * far }, 1);
        }
    }

    void OnDestroy() { if (gas != null) Destroy(gas.gameObject, 2f); }
}
