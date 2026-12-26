// Blueprinter builds other people's aircraft and weapons out of the game's own models, which they look up by name while it loads.
// If one of ours is in its place by then, that lookup fails and Blueprinter gives up on every mod. So our swaps wait until it has finished.
using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

static class BlueprinterWait
{
    static PropertyInfo state; static bool looked, waiting;

    /// true while Blueprinter still has work to do. Its states: NotStarted, LoadingBundles, ApplyingPatches, ApplyingOps, Ready, Failed
    static bool Busy()
    {
        if (!looked)
        {
            looked = Time.frameCount > 5;      // by then every mod is loaded
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.IsDynamic ? null : a.GetType("Blueprinter.Api", false); if (t == null) continue;
                state = t.GetProperty("CurrentState", BindingFlags.Public | BindingFlags.Static); break;
            }
        }
        if (state == null) return false;      // not installed, or too old to say
        string now = Convert.ToString(state.GetValue(null, null));
        if (now == "Ready" || now == "Failed") return false;
        return now != "NotStarted" || SceneManager.GetActiveScene().name != "GameWorld";      // a mission is running and it never started: do not wait for ever
    }

    /// true: not now, and "later" is called once Blueprinter is done and the mods that listen for that have had a moment too
    public static bool Hold(MonoBehaviour owner, ManualLogSource log, Action later)
    {
        if (!Busy()) return false;
        if (!waiting) { waiting = true; log.LogInfo("Waiting for Blueprinter to finish loading"); owner.StartCoroutine(Wait(later)); }
        return true;
    }
    static IEnumerator Wait(Action later)
    {
        while (Busy()) yield return new WaitForSecondsRealtime(0.5f);
        yield return new WaitForSecondsRealtime(3f);
        waiting = false; later();
    }
}
