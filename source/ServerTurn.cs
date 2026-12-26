using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.NetworkTransforms;
using UnityEngine;

// On someone else's server the game is told where a missile is and how fast it moves, but not where it points, and points it along its path. A
// RAM-45 leaves its cell slowly, tips over and only then lights its motor, so its path bends in a moment and the missile snapped round with it.
// This works out the attitude it must have had: towards the target while the gas jets tip it, then along the push of its motor. Only what is drawn
// changes: the server flies the missile and decides every hit.
public static class ServerTurn
{
    const float Begin = 0.34f, Over = 1.45f, Push = 40f, Longest = 6f;      // the tip-over starts and how long it lasts (s), as recorded in the game's own flight; the push that shows the motor is alight (m/s2); when to stop (s)
    class State { public Vector3 up, dir, aim; public float at, lit, blend; public bool done, tipped; }
    static readonly Dictionary<Missile, State> live = new Dictionary<Missile, State>(); static readonly List<Missile> gone = new List<Missile>(); static bool failed;
    static readonly AccessTools.FieldRef<Missile, Unit> Target = AccessTools.Field(typeof(Missile), "target")?.FieldType == typeof(Unit) ? AccessTools.FieldRefAccess<Missile, Unit>("target") : null;

    public static void Patch(Harmony h)
    {
        var m = AccessTools.Method(typeof(MissileNetworkTransform), "ApplySnapshot"); if (m == null) { MissilesHD.slog.LogWarning("Game code changed; missiles on servers point along their path."); return; }
        h.Patch(m, postfix: new HarmonyMethod(typeof(ServerTurn), nameof(After)));
    }

    static void After(MissileNetworkTransform __instance, NetworkTransformBase.ViewSnapshot __0)
    {
        if (failed || !MissilesHD.on) return;
        try
        {
            Missile m = __instance.Missile; if (m == null || m.LocalSim || m.timeSinceSpawn > Longest) return;
            State s; if (!live.TryGetValue(m, out s)) { MissileParts p = m.GetComponent<MissileParts>(); if (p == null) return; Clean(); live[m] = s = new State { done = !p.TipsOver || m.timeSinceSpawn > 0.8f || __0.Velocity.normalized.y < 0.7f, up = __0.Velocity.normalized, at = m.timeSinceSpawn }; s.dir = s.aim = s.up; }
            if (s.done) return;
            float dt = Mathf.Clamp(m.timeSinceSpawn - s.at, 0f, 0.25f); s.at = m.timeSinceSpawn; Unit t = Target != null ? Target(m) : null;
            Quaternion q = Turn(s, m.timeSinceSpawn, dt, __0.Velocity, __0.Acceleration, t != null ? t.transform.position - m.transform.position : Vector3.zero, m.transform.up);
            if (s.done) return;
            m.transform.rotation = q; m.rb.MoveRotation(q);
        }
        catch (Exception e) { failed = true; MissilesHD.slog.LogError(e); }
    }

    static Quaternion Turn(State s, float age, float dt, Vector3 speed, Vector3 change, Vector3 target, Vector3 roof)
    {
        Vector3 push = change + Vector3.up * 9.81f; bool lit = push.sqrMagnitude > Push * Push && age > 0.5f; Vector3 path = speed.normalized;
        if (lit) { s.lit += dt; s.tipped = true; }
        if (!s.tipped) { if (target != Vector3.zero) s.aim = target.normalized; float x = Mathf.Clamp01((age - Begin) / Over); s.dir = Vector3.Slerp(s.up, s.aim, x * x * (3f - 2f * x)); }
        else
        {
            Vector3 want = lit ? push.normalized : path; s.dir = Vector3.Slerp(s.dir, want, 1f - Mathf.Exp(-dt / 0.10f));
            if (s.lit > 0.6f) s.blend += dt / 0.5f;          // the path has caught up with the missile: hand over to the game's own way
            if (s.blend >= 1f) { s.done = true; return Quaternion.identity; }
        }
        Vector3 d = Vector3.Slerp(s.dir, path, Mathf.SmoothStep(0f, 1f, s.blend)); return Quaternion.LookRotation(d, Mathf.Abs(Vector3.Dot(d, roof)) < 0.98f ? roof : Vector3.forward);
    }

    static void Clean() { gone.Clear(); foreach (var k in live) if (k.Key == null || k.Key.timeSinceSpawn > Longest) gone.Add(k.Key); foreach (Missile m in gone) live.Remove(m); }
}
