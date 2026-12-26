using System;
using HarmonyLib;
using UnityEngine;

// The light every flare in the game throws on its surroundings, for all aircraft. The game gives a flare a deep orange light of 20 at any hour, which changes the ground 14 m below by less than 1 %.
// Yardstick: the US Army gives 125,000 candela for its M127A1 magnesium signal flare; no visible figure is published for decoy flares. 14 m away that is 640 lux: under 1 % of full sun, thousands of times the full moon.
// So by day the game's own strength is enough, and by night it is raised a hundredfold (still below the true ratio, since the game's nights are shown brighter than real ones).
// Light only: the heat that seekers look for, the flight, the burning time and everything on the network stay the game's.
static class FlareLight
{
    const float ByNight = 2000f, Reach = 220f, Near = 6f; static readonly Color Colour = new Color(1f, 0.80f, 0.55f);
    static readonly AccessTools.FieldRef<IRFlare, Light> Lamp = AccessTools.FieldRefAccess<IRFlare, Light>("flareLight"); static readonly AccessTools.FieldRef<IRFlare, Aircraft> From = AccessTools.FieldRefAccess<IRFlare, Aircraft>("aircraft");
    static float own = -1f, dark; static int seen = -1;

    internal static void Patch(Harmony h) { h.Patch(AccessTools.Method(typeof(IRFlare), "Update"), postfix: new HarmonyMethod(typeof(FlareLight), nameof(After))); }

    // 0 in daylight, 1 at night; worked out once a picture
    static float Dark()
    {
        if (seen == Time.frameCount) return dark; seen = Time.frameCount; LevelInfo w = NetworkSceneSingleton<LevelInfo>.i; Light sun = w != null ? w.sun : null;
        return dark = sun == null ? 0f : 1f - Mathf.Clamp01(sun.isActiveAndEnabled ? sun.intensity * Mathf.Clamp01(-sun.transform.forward.y * 4f) / 3f : 0f);
    }
    static void After(IRFlare __instance)
    {
        Light l = Lamp(__instance); if (l == null || !l.enabled) return; if (own < 0f) own = l.intensity;          // switched off: burnt out, or the Chicane's own flares are drawn in its place
        float k = Dark(), strength = Mathf.Lerp(own, ByNight, k); Aircraft a = From(__instance); if (a != null) strength = Mathf.Min(strength, Mathf.Max(own, Near * (a.transform.position - l.transform.position).sqrMagnitude));          // not blinding beside the aircraft that throws it
        l.color = Colour; l.range = Reach; l.intensity = strength * (0.80f + 0.25f * Mathf.PerlinNoise(Time.time * 14f, __instance.GetInstanceID() % 997 * 0.37f));
    }
}
