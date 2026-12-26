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

// Visual only: gives the AAM-29, IRM-S1, IRM-S2 and MMR-S3 new meshes and materials on this PC.
// Steering command, motor state and target are only read, to move the parts you see. Colliders, mass, seeker, stats and networking are never changed.
[BepInPlugin("local.nuclearoption.missileshd", "Missiles HD", "0.1.1")]
public class MissilesHD : BaseUnityPlugin
{
    public class Kind
    {
        public string oldMesh, oldMat, file; public bool failed;      // failed: a file was missing or damaged, so this one keeps the game's model
        public float hinge, maxAngle, rollShare;     // steering fins: hinge position along the missile (m), travel (deg), how much they fight roll
        public bool bomb;                            // no engine: no nozzle, no glow texture, and steering fins are optional
        public bool coated;                          // clear glass with a violet lens coating
        public bool clear;                           // plain clear nose glass instead of the tinted infrared window
        public float seekerZ, look;                  // infrared seeker: pivot (m) and how far off the nose it can look (deg); 0 = none
        public float push, push2, pace = 500f, haze = 1f, linger = 1f;      // linger: how long that trail hangs in the air, as a share of ordinary smoke. Smoke trail: thrust of the first and the second motor (N), typical speed (m/s), and how dense a low-smoke motor's trail is (1 = ordinary smoke)
        public bool sideMotors;                      // R9: ring of one-shot steering motors behind the nose
        public float exit, jet, thin;                      // engine: nozzle exit radius and length of the flame at full thrust (m), and how much further it spreads in the thin air high up
        public Vector2 fold, tailFold;               // S1: corner each fin springs out from (distance from the axis, position along the missile)
        public float wingRoot, jetZ;                 // RAM-45: how far out its folding wings are hinged, and where the launch gas jets sit (m)
        public Mesh low;                             // the IRM-S1 in the triple rack's lower tube, drawn where that tube now sits
        public string oldStow; public Mesh stockStow; public Material[] stowMats;      // the game's own folded model of this missile, shown on racks
        public float lipZ;                           // nozzle exit, where it sits inside an open tube (m)
        public string oldFins; public Mesh stow, stockFins; public float pop, rocketAbove = 100f;     // Scimitar: its fins are a mesh of their own in the game and are hidden on aircraft; how far they spring out (m); below this thrust (N) the engine is no rocket
        public Mesh block, wing;                     // RAM-45: tail ring, fixed to the body, and one of its wings
        public string[] kids; public Mesh[] kid, kidStock; public Material[][] kidMats;      // cruise missiles: folding wings, tail and launch motor are objects of their own that the game moves itself (game's mesh, our file, ...)
        public bool square; public Mesh spread;      // AT-145: its four fins stand upright and level instead of in an X, and its fixed wings spring out of the body
        public float seekerY;                        // how far above the axis the seeker sits (m)
        public Mesh hd, stock, body, fin, noz, vane, tab, wheel, tail, gimbal, head, can, sus;
        public Material stockMat, hdMat, nozMat; public Material[] mats, stockMats;
    }
    public static readonly Kind[] Kinds =
    {
        new Kind { oldMesh = "AAM2", oldMat = "Weapons4", file = "scythe", push = 30000f, push2 = 14000f, haze = 0.10f, linger = 0.55f, exit = 0.0555f, jet = 3.4f, hinge = -1.600f, maxAngle = 20f, rollShare = 0.5f },     // AAM-29 Scythe, steers with its tail
        new Kind { oldMesh = "SAM_IR1", oldMat = "Missiles1", file = "irm_s1", push = 2750f, exit = 0.0265f, jet = 1.1f, hinge = 0.541f, maxAngle = 15f, seekerZ = 0.6375f, look = 40f,
                   fold = new Vector2(0.036f, 0.5620f), tailFold = new Vector2(0.0295f, -0.5830f) },                               // IRM-S1
        new Kind { oldMesh = "AAM3", oldMat = "Missiles3", file = "irm_s2", push = 18000f, haze = 0.10f, linger = 0.55f, exit = 0.0448f, jet = 2.4f, hinge = 0.900f, maxAngle = 22f, rollShare = 0.5f, seekerZ = 1.3110f, look = 60f },   // IRM-S2
        new Kind { oldMesh = "AAM1", oldMat = "Missiles1", file = "mmr_s3", push = 21000f, haze = 0.12f, linger = 0.60f, exit = 0.0412f, jet = 2.6f, hinge = 0.990f, maxAngle = 20f, seekerZ = 1.4730f, look = 50f },   // MMR-S3, rollerons handle roll
        new Kind { oldMesh = "SAM_Radar2", oldMat = "Weapons4", file = "r9", push = 47000f, pace = 1000f, exit = 0.0950f, jet = 5.6f, hinge = -2.115f, maxAngle = 20f, rollShare = 0.5f, sideMotors = true },   // R9 Stratolance, steers with its tail
        new Kind { oldMesh = "missile_radar1", oldMat = "Weapons3", file = "ram45", push = 22000f, exit = 0.0610f, jet = 2.9f, hinge = 1.115f, maxAngle = 20f, rollShare = 0.5f, wingRoot = 0.1175f, jetZ = 1.098f },   // RAM-45, after the Tor's 9M331
        new Kind { oldMesh = "ARM1", oldMat = "Missiles2", file = "arad116", push = 50000f, push2 = 23000f, haze = 0.10f, linger = 0.60f, exit = 0.0660f, jet = 4.4f, hinge = 0.002f, maxAngle = 18f, rollShare = 0.5f },   // ARAD-116, steers with its mid-body wings like a HARM
        new Kind { oldMesh = "AAM4", oldMat = "Missiles3", oldFins = "AAM4_fins", file = "scimitar", push = 15000f, push2 = 8500f, haze = 0.10f, linger = 0.55f, exit = 0.0590f, jet = 3.4f, hinge = -1.110f, maxAngle = 18f, rollShare = 0.5f, pop = 0.165f, rocketAbove = 11000f },   // AAM-36 Scimitar: rocket boost, then the game's own ramjet flame
        new Kind { oldMesh = "ARH_missile1", oldMat = "Weapons5", file = "nl98", push = 30000f, push2 = 19500f, haze = 0.20f, linger = 0.75f, exit = 0.0570f, jet = 3.9f, hinge = -1.665f, maxAngle = 20f, rollShare = 0.5f },   // NL-98, steers with its tail
        new Kind { oldMesh = "AGM1", oldMat = "Missiles1", file = "agm48", push = 4000f, pace = 300f, haze = 0.06f, linger = 0.35f, exit = 0.0580f, jet = 1.7f, hinge = -0.6585f, maxAngle = 20f, rollShare = 0.5f, seekerZ = 0.7500f, look = 30f, clear = true },   // AGM-48, steers with flaps behind its tail fins
        new Kind { oldMesh = "AGM_heavy", oldMat = "Missiles1", file = "agm68", push = 22000f, pace = 300f, haze = 0.09f, linger = 0.55f, exit = 0.0865f, jet = 3.8f, lipZ = -1.1270f, hinge = -0.9925f, maxAngle = 20f, rollShare = 0.5f, seekerZ = 1.2000f, look = 30f, clear = true },   // AGM-68, steers with flaps on its wings' rear edge
        new Kind { oldMesh = "AGM2", oldStow = "AGM2_folded", oldMat = "Missiles4", file = "atp1", push = 5000f, pace = 250f, haze = 0.07f, linger = 0.40f, exit = 0.0495f, jet = 1.9f, hinge = -0.5750f, maxAngle = 20f, rollShare = 0.5f, seekerZ = 0.6550f, look = 25f, coated = true },   // ATP-1, all-moving tail fins
        new Kind { oldMesh = "AShM3", oldMat = "Missiles3", file = "tuskob", push = 22000f, exit = 0.0960f, jet = 4.6f, hinge = 1.235f, maxAngle = 15f, rollShare = 0.5f, seekerZ = 1.9000f, look = 20f },   // Tusko-B, steers with its nose fins
        new Kind { oldMesh = "ATGM1", oldStow = "ATGM1_folded", oldMat = "Weapons4", file = "at145", push = 2000f, push2 = 400f, pace = 250f, haze = 0.07f, linger = 0.40f, exit = 0.0412f, jet = 1.0f, hinge = -0.5945f, maxAngle = 20f, rollShare = 0.5f, pop = 0.103f, square = true, seekerZ = 0.5700f, look = 40f, clear = true },   // AT-145, sized like an Akeron MP; six sprung wings, steers with its tail fins
        // on hold, files in scripts/mlrs/ready: new Kind { oldMesh = "rocket_MLRS1", oldMat = "MLRS1", file = "mlrs", push = 100000f, pace = 700f, exit = 0.0585f, jet = 5.4f, hinge = 1.5430f, maxAngle = 15f, rollShare = 0.5f, pop = 0.100f },   // MLRS rocket, after the guided MLRS round: small nose fins steer, the tail fins spring out as it leaves the tube
        new Kind { oldMesh = "AShM1", oldMat = "Missiles2", file = "ashm300", seekerZ = 1.8000f, seekerY = 0.012f, look = 20f, clear = true, kids = new[] { "AShM1_wing", "kidwing", "AShM1_fin_upper", "kidfinu", "AShM1_fin_lower", "kidfinl", "AShM1_booster", "kidboost" } },
        new Kind { oldMesh = "ASHM2", oldMat = "Missiles3", file = "agm99", seekerZ = 1.8300f, look = 25f, kids = new[] { "AShM2.Fin", "kidfin", "AShM2_booster", "kidboost" } },
        new Kind { oldMesh = "cruiseMissile2", oldMat = "Missiles2", file = "almc450", seekerZ = 1.7440f, look = 1f, kids = new[] { "cruiseMissile2_wings", "kidwing", "cruiseMissile2_fins", "kidfin" } },
        new Kind { oldMesh = "cruiseMissile1", oldMat = "Missiles2", file = "alnd4", seekerZ = 2.840f, seekerY = 0.149f, look = 1f, clear = true, kids = new[] { "cruiseMissile1_fins_L", "kidfinL", "cruiseMissile1_fins_R", "kidfinR" } },
        new Kind { bomb = true, oldMesh = "bomb_125_1", oldMat = "Bombs1", file = "pab125", seekerZ = 0.7950f, look = 25f, clear = true },   // PAB-125
        new Kind { bomb = true, oldMesh = "bomb_125_HD.body", oldStow = "bomb_125_HD.folded", oldMat = "Bombs1", file = "pab125hd", seekerZ = 0.7950f, look = 25f, clear = true, kids = new[] { "bomb_125_HD.tail.", "petal" } },   // PAB-125HD
        new Kind { bomb = true, oldMesh = "bomb_250_1", oldMat = "Bombs1", file = "pab250", seekerZ = 1.0600f, look = 25f, clear = true },   // PAB-250
        new Kind { bomb = true, oldMesh = "bomb_250_glide", oldMat = "Bombs1", file = "pab250lr", seekerZ = 1.0600f, look = 25f, clear = true, kids = new[] { "bomb_250_glide.wingsL", "wingL", "bomb_250_glide.wingsR", "wingR" } },   // PAB-250LR
        new Kind { bomb = true, oldMesh = "bomb_glide1", oldMat = "Bombs1", file = "pab80lr", seekerZ = 0.8440f, look = 25f, clear = true, kids = new[] { "bomb_glide1.wingsL", "wingL", "bomb_glide1.wingsR", "wingR", "bomb_glide1.fin", "kidfin" } },   // PAB-80LR
        new Kind { bomb = true, oldMesh = "bomb_500_1", oldStow = "bomb_500_1_folded", oldMat = "Bombs1", file = "gpo500", seekerZ = 1.3030f, look = 25f, clear = true },   // GPO-500
        new Kind { bomb = true, oldMesh = "bomb_penetrator1", oldStow = "bomb_penetrator1_folded", oldMat = "Bombs1", file = "gpo2p", seekerZ = 2.2635f, look = 25f, clear = true },   // GPO-2P Auger
        new Kind { bomb = true, oldMesh = "nuclearBomb1", oldMat = "Weapons3", file = "gpon" },   // GPO-N, both yields
        new Kind { bomb = true, oldMesh = "demolitionBomb", oldMat = "Weapons2", file = "demo" },   // Demolition Bomb
        new Kind { bomb = true, oldMesh = "bomb_cluster1.tail", oldMat = "Bombs1", file = "cbo400", kids = new[] { "bomb_cluster1.fin", "kidfin", "bomb_cluster1.casingtop", "casingtop", "bomb_cluster1.casing@casing (2)", "casingB", "bomb_cluster1.casing@casing (3)", "casingR", "bomb_cluster1.casing", "casing" } },   // CBO-400
        new Kind { bomb = true, oldMesh = "bomb_glide_500kg1", oldStow = "bomb_glide_500kg1_folded", oldMat = "Weapons5", file = "gbm500lr", kids = new[] { "bomb_glide_500kg1_wing_L", "wingL", "bomb_glide_500kg1_wing_R", "wingR", "bomb_glide_500kg1_casing_L", "casingL", "bomb_glide_500kg1_casing_R", "casingR" } },   // GBM-500LR
    };
    static Material seekerMat, glassMat, clearMat, coatMat;
    ManualLogSource log;
    ConfigEntry<bool> enabledCfg;
    ConfigEntry<KeyboardShortcut> toggle;
    ConfigEntry<bool> finsCfg;
    public static bool FinsOn = true, ReflectOn = true, FlamesOn = true, SideOn = true, SmokeOn = true; public static float FlameLight = 1f; public static string Folder; public static Texture2D FlameTex;
    internal static ManualLogSource slog;
    internal static bool on; bool broken;

    void Awake()
    {
        log = Logger; PlayersCopy.PlayersGame.say = t => log.LogInfo(t);
        enabledCfg = Config.Bind("General", "Enabled", true, "Use the high-fidelity missiles and bombs.");
        toggle = Config.Bind("General", "CompareKey", new KeyboardShortcut(KeyCode.F10, KeyCode.LeftControl), "Switch between original and high-fidelity missiles and bombs in flight.");
        finsCfg = Config.Bind("General", "AnimateParts", true, "Move the fins, vanes, rollerons and seeker of missiles in flight, and make the nozzle glow while it is hot.");
        FinsOn = finsCfg.Value; slog = Logger;
        ReflectOn = Config.Bind("General", "LocalReflections", true, "Close to a missile, reflect the sky and land around it instead of the game's stock reflection picture. Costs a little performance while you are close.").Value;
        FlamesOn = Config.Bind("Flames", "NewFlames", true, "Use the remade engine flames on the high-fidelity missiles.").Value;
        SideOn = Config.Bind("Flames", "SteeringMotors", true, "Show the R9's ring of small steering motors firing just before impact, and the RAM-45's gas jets tipping it over after launch. Needs NewFlames.").Value;
        Folder = Path.GetDirectoryName(Info.Location); MotorSound.Volume = Mathf.Clamp01(Config.Bind("Sounds", "SteeringMotors", 1f, "How loud the R9's steering motors and the RAM-45's gas jets are, from 0 (silent) to 1. Follows the game's effects volume.").Value);
        FlameLight = Mathf.Clamp(Config.Bind("Flames", "Brightness", 1f, "How bright the flames are. 1 = normal.").Value, 0.05f, 10f);
        on = enabledCfg.Value; Trails.Live = () => on;
        var start = AccessTools.Method(typeof(Missile), "StartMissile");
        Reentry.On = Config.Bind("General", "ReentryEffects", true, "Piledriver TBM: the nose tip and fin edges glow when the dive heats them, the flame spreads in thin air, and its small thrusters puff near the top.").Value;
        SmokeOn = Config.Bind("Smoke", "BehindNozzle", true, "Keep the engine smoke of the high-fidelity missiles behind the nozzle, with a trail that starts narrow.").Value;
        PuffTrail.Dir = Path.GetDirectoryName(Info.Location); PuffTrail.On = Config.Bind("Smoke", "PuffTrails", true, "Draw missile smoke trails as soft puffs that billow, drift and thin out. Off: one flat ribbon, as in the game.").Value; PuffTrail.Amount = Config.Bind("Smoke", "TrailPuffs", 1f, new ConfigDescription("How many puffs a trail is made of. Lower this if many missiles in the air cost frame rate.", new AcceptableValueRange<float>(0.3f, 1.5f))).Value;
        RearSmoke.Thin = Config.Bind("Smoke", "LowSmokeMotors", true, "Give each weapon the trail its real counterpart leaves: low-smoke motors (AIM-120, AIM-9M, HARM, JAGM, Maverick, Meteor, Spike, 70 mm rockets) only a faint, short one that thickens in cold air high up, and guided gun shells none. Off: the same white trail behind everything.").Value;
        Backblast.On = Config.Bind("Smoke", "Backblast", true, "Flash, smoke and dust out of the back of IRM-S1 launch tubes.").Value;
        if (Backblast.On) try { var h = new Harmony("local.nuclearoption.missileshd.backblast"); foreach (Type t in typeof(Backblast).GetNestedTypes(System.Reflection.BindingFlags.NonPublic)) if (t.Name == "Tube" || t.Name == "Mounted") h.CreateClassProcessor(t).Patch(); } catch (Exception e) { log.LogError(e); }
        if (start != null) new Harmony("local.nuclearoption.missileshd").Patch(start, postfix: new HarmonyMethod(typeof(MissilesHD), nameof(AfterStart)));
        else log.LogWarning("Game code changed; missile parts will not move.");
        HighBlast.On = Config.Bind("General", "HighAltitudeBlasts", true, "Warheads that go off above about 15 km make a fast round bubble of gas without smoke, as thin air cannot hold a smoke cloud together. Nuclear warheads are not changed.").Value;
        try { PodCovers.Patch(new Harmony("local.nuclearoption.missileshd.pods")); } catch (Exception e) { log.LogError(e); }
        try { FlareLight.Patch(new Harmony("local.nuclearoption.missileshd.flarelight")); } catch (Exception e) { log.LogError(e); }
        if (HighBlast.On) try { HighBlast.Patch(new Harmony("local.nuclearoption.missileshd.highblast")); } catch (Exception e) { log.LogError(e); }
        if (FinsOn) try { ServerTurn.Patch(new Harmony("local.nuclearoption.missileshd.turn")); } catch (Exception e) { log.LogError(e); }
        SceneManager.sceneLoaded += OnScene;
        StartCoroutine(Later());
        log.LogInfo("Ready");
    }

    void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }
    void OnScene(Scene s, LoadSceneMode m) { if (on) { Scan(true); StartCoroutine(Later()); } }
    static void AfterStart(Missile __instance)
    {
        try
        {
            if (Trails.Live != null && Trails.Live() && RearSmoke.Thin) Trails.Trim(__instance);
            if (!FinsOn || __instance.GetComponent<MissileParts>() != null || __instance.name.StartsWith("missile_ufo")) return;
            MeshFilter f = __instance.GetComponent<MeshFilter>(); MeshRenderer r = __instance.GetComponent<MeshRenderer>();
            if (f == null || r == null || f.sharedMesh == null) return;
            foreach (Paint p in Paints) if (p.glows && p.hd != null && r.sharedMaterial == p.hd) { Reentry.Make(__instance); return; }
            foreach (Kind k in Kinds)
                if (f.sharedMesh == k.hd || f.sharedMesh.name == k.oldMesh) { __instance.gameObject.AddComponent<MissileParts>().Init(__instance, k, f, r); return; }
        }
        catch (Exception e) { slog.LogError(e); }
    }

    IEnumerator Later() { yield return new WaitForSecondsRealtime(3f); if (on) Scan(true); }

    void Update()
    {
        if (!toggle.Value.IsDown()) return;
        on = !on;
        Scan(on);
        log.LogInfo(on ? "High-fidelity missiles and bombs on" : "Original missiles on");
    }

    // Launch containers: one still model each, so all that changes is the mesh and its paint. The missile inside stays a child of its own.
    class Tube { public bool off, keep, covers; public string oldMesh, oldMat, file, skin, child, parent, self, under; public Mesh hd, stock; public Material[] mats, stockMats; }
    static readonly Tube[] Tubes = { new Tube { oldMesh = "rocketpod1", oldMat = "Weapons3", file = "agr18_pod1", skin = "agr18_pod", under = "RocketPod1_single", covers = true }, new Tube { oldMesh = "rocketpod1", oldMat = "Weapons3", file = "agr18_pod", covers = true },      // AGR-18 pod, closed low observable shell
        new Tube { oldMesh = "rocketpodMount2", oldMat = "Weapons3", file = "agr18_single", skin = "agr18_rack", self = "RocketPod1_single" }, new Tube { oldMesh = "rocketpodMount1", oldMat = "Weapons3", file = "agr18_triple", skin = "agr18_rack", self = "RocketPod1_triple" },      // its pylon and three-pod rack; the IRM-S1 racks use the same mesh and keep it
        new Tube { oldMesh = "launcher_IRM-S1", oldMat = "Weapons3", file = "irm_s1_tube_low", skin = "irm_s1_tube", child = "launcher3", parent = "IRMS1_triple" },      // tucked up between the other two, close under the rack
        new Tube { oldMesh = "launcher_IRM-S1", oldMat = "Weapons3", file = "irm_s1_tube" },
        new Tube { oldMesh = "emplacement1_MANPADS_base", oldMat = "Emplacements1", file = "irm_s1_spares", skin = "irm_s1_tube", keep = true },      // the spare tubes lying beside it
        new Tube { oldMesh = "emplacement1_manpads_launcher", oldMat = "Emplacements1", file = "irm_s1_ground", skin = "irm_s1_tube", keep = true } };      // the ground launcher keeps its own frame and paint and gets two of the same tubes
    bool Container(MeshFilter f, Mesh m, bool toHd)
    {
        foreach (Tube t in Tubes)
        {
            if (t.off || (toHd ? m.name != t.oldMesh : (t.hd == null || m != t.hd))) continue;
            if (toHd && t.under != null && !(f.transform.parent != null && f.transform.parent.name.StartsWith(t.under, StringComparison.Ordinal))) continue;
            if (toHd && t.self != null && !f.name.StartsWith(t.self, StringComparison.Ordinal)) continue;
            if (toHd && t.child != null && !Raised()) continue;
            if (toHd && t.child != null && !(f.name == t.child && f.transform.parent != null && f.transform.parent.name.StartsWith(t.parent))) continue;
            MeshRenderer r = f.GetComponent<MeshRenderer>(); if (r == null) return true;
            if (!toHd) { f.sharedMesh = t.stock; r.sharedMaterials = t.stockMats; return true; }
            Material mat = r.sharedMaterial;
            if (mat == null || mat.name != t.oldMat || !Plain(mat)) return true;      // someone else changed it: leave it alone
            if (t.hd == null)
            {
                string dir = Path.GetDirectoryName(Info.Location); Mesh hd = ReadMesh(dir, t.file, "");
                if (hd == null) { t.off = true; log.LogWarning("Missing mesh file for " + t.file); return true; }
                try
                {
                    string name = t.skin ?? t.file; Material paint = null;
                    foreach (Tube o in Tubes) if (o.mats != null && (o.skin ?? o.file) == name) paint = o.mats[o.mats.Length - 1];
                    if (paint == null) paint = Skin(mat, dir, name);
                    var all = new List<Material>(); if (t.keep) all.AddRange(r.sharedMaterials); all.Add(paint); t.mats = all.ToArray();
                }
                catch (IOException e) { t.off = true; log.LogWarning(e.Message); return true; } t.stock = m; t.stockMats = r.sharedMaterials; t.hd = hd; log.LogInfo("Loaded " + t.file); if (t.covers) { Mesh lids = ReadMesh(dir, t.file.Replace("pod", "covers"), "", true); if (lids != null) PodCovers.Prepare(t.hd.name, lids, t.mats[t.mats.Length - 1]); }
            }
            f.sharedMesh = t.hd; r.sharedMaterials = t.mats; if (t.covers && PodCovers.Has(t.hd.name) && f.GetComponent<PodCovers>() == null) f.gameObject.AddComponent<PodCovers>(); return true;
        }
        return false;
    }

    // Weapons whose shape is already good: the game's own model stays as it is and only gets finer paint.
    class Paint { public bool off, glows; public string mesh, mat, file; public Material hd, stock; }
    static readonly Paint[] Paints = { new Paint { mesh = "ballisticMissile1_", mat = "ballisticMissile1", file = "tbm", glows = true }, new Paint { mesh = "atgm_launcher1_quad", mat = "Weapons5", file = "at145_quad" } };      // Piledriver TBM: both warheads and the tail fins share one set of pictures. Then the Ibis's four-tube AT-145 launcher
    bool Repainted(MeshFilter f, Mesh m, bool toHd)
    {
        foreach (Paint p in Paints)
        {
            if (p.off || !m.name.StartsWith(p.mesh, StringComparison.Ordinal)) continue;
            MeshRenderer r = f.GetComponent<MeshRenderer>(); if (r == null) return true; Material mat = r.sharedMaterial;
            if (!toHd) { if (p.hd != null && mat == p.hd) r.sharedMaterial = p.stock; return true; }
            if (mat == null || mat.name != p.mat) return true;      // someone else changed it: leave it alone
            Material plain = p.hd == null ? Lit(mat) : null; if (p.hd == null && plain == null) return true;      // no ordinary paint loaded yet to copy from: the next scan will do it
            if (p.hd == null) try { p.hd = Skin(plain, Path.GetDirectoryName(Info.Location), p.file); p.stock = mat; foreach (string t in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap" }) p.hd.GetTexture(t).wrapMode = TextureWrapMode.Repeat; if (p.glows) { Texture2D hot = Tex(Path.GetDirectoryName(Info.Location), p.file + "_e"); hot.wrapMode = TextureWrapMode.Repeat; p.hd.SetTexture("_EmissionMap", hot); p.hd.SetColor("_EmissionColor", Color.black); p.hd.EnableKeyword("_EMISSION"); p.hd.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; } if (FlamesOn && FlameTex == null) FlameTex = Tex(Path.GetDirectoryName(Info.Location), "flame_e"); log.LogInfo("Loaded paint " + p.file); } catch (Exception e) { p.off = true; log.LogWarning(e.Message); return true; }
            r.sharedMaterial = p.hd; return true;
        }
        return false;
    }

    // Changes the loaded prefabs too, so every missile created afterwards already has the new look.
    void Scan(bool toHd)
    {
        if (broken) return;
        if (toHd && BlueprinterWait.Hold(this, log, () => { if (on) Scan(true); })) return;
        try
        {
            int n = 0; var loose = new List<MeshFilter>();
            foreach (MeshFilter f in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                Mesh m = f.sharedMesh;
                if (m == null) continue;
                if (Container(f, m, toHd) || Repainted(f, m, toHd)) { n++; continue; }
                Kind k = null;
                foreach (Kind c in Kinds) if (toHd ? m.name == c.oldMesh || m.name == c.oldStow : (c.hd != null && (m == c.hd || m == c.body || m == c.stow || m == c.low))) { k = c; break; }
                if (k == null) { loose.Add(f); continue; }
                if (f.name.StartsWith("missile_ufo")) continue;      // the game's joke object borrows the AGM-48's model: leave it
                MeshRenderer r = f.GetComponent<MeshRenderer>();
                if (r == null) continue;
                if (toHd)
                {
                    Material mat = r.sharedMaterial;
                    if (mat == null || mat.name != k.oldMat) continue;    // someone else changed it: leave it alone
                    if (Lit(mat) == null) continue;                         // no ordinary missile paint loaded yet to copy from: the next scan will do it
                    bool folded = m.name == k.oldStow;
                    if (folded) { if (k.stockStow == null) { k.stockStow = m; k.stowMats = r.sharedMaterials; } } else if (k.stock == null) { k.stock = m; k.stockMats = r.sharedMaterials; }
                    if (k.failed) continue; if (k.hd == null) { k.stockMat = mat; try { Load(k); } catch (Exception e) { k.failed = true; log.LogError(e); continue; } }
                    f.sharedMesh = k.oldStow != null ? (folded ? k.stow : k.hd) : k.stow != null && f.GetComponent<Missile>() == null ? (k.low != null && Raised() && LowerOne(f) ? k.low : k.stow) : k.hd; r.sharedMaterials = k.mats;
                }
                else if (k.oldStow != null && m == k.stow) { f.sharedMesh = k.stockStow; r.sharedMaterials = k.stowMats; }
                else { f.sharedMesh = k.stock; r.sharedMaterials = k.stockMats; }
                n++;
            }
            foreach (MeshFilter f in loose) if (!Kids(f, f.sharedMesh, toHd)) Fins(f, f.sharedMesh, toHd);      // after the bodies, so nothing is hidden if a file was missing
            if (n > 0) log.LogInfo((toHd ? "High-fidelity models applied: " : "Original models restored: ") + n);
        }
        catch (Exception e) { broken = true; log.LogError(e); }
    }

    // The Scimitar's flight fins are a second mesh under the missile. The new model brings its own, so the old ones are emptied, only where the body was replaced too.
    // The triple rack's lower tube and its missile move up together or not at all, so every file either of them needs must be there.
    static int raised = -1;
    static bool Raised()
    {
        if (raised < 0) { raised = 1; foreach (string n in new[] { "irm_s1_tube_low.vhm", "irm_s1_stowlow.vhm", "irm_s1_stow.vhm", "irm_s1_tube_b.vhd", "irm_s1_tube_n.vhd", "irm_s1_tube_m.vhd", "irm_s1.vhm", "irm_s1_body.vhm", "irm_s1_fin.vhm", "irm_s1_noz.vhm", "irm_s1_b.vhd", "irm_s1_n.vhd", "irm_s1_m.vhd", "irm_s1_e.vhd", "seeker_b.vhd", "seeker_n.vhd", "seeker_m.vhd", "flame_e.vhd" }) if ((FlamesOn || n != "flame_e.vhd") && !File.Exists(Path.Combine(Folder, n))) { raised = 0; slog.LogWarning("Missing " + n + ": the triple rack keeps its lower tube where it was"); break; } }
        return raised == 1;
    }
    static bool LowerOne(MeshFilter f)
    {
        Transform t = f.transform.parent;
        return t != null && t.name == "launcher3" && t.parent != null && t.parent.name.StartsWith("IRMS1_triple");
    }
    // The wings, tail and launch motor of a cruise missile: only where the body above them was replaced too, and always put back.
    static bool Kids(MeshFilter f, Mesh m, bool toHd)
    {
        foreach (Kind k in Kinds)
        {
            if (k.kid == null) continue;
            for (int i = 0; i < k.kid.Length; i++)
            {
                string want = k.kids[2 * i]; int cut = want.IndexOf('@');      // "mesh@object": the CBO-400 uses one mesh for three panels, told apart by the object's name
                if (toHd ? (cut < 0 ? m.name != want : string.CompareOrdinal(m.name, 0, want, 0, cut) != 0 || m.name.Length != cut || f.name != want.Substring(cut + 1)) : m != k.kid[i]) continue;
                MeshRenderer r = f.GetComponent<MeshRenderer>(); if (r == null) return true;
                if (!toHd) { f.sharedMesh = k.kidStock[i]; r.sharedMaterials = k.kidMats[i]; return true; }
                if (r.sharedMaterial == null || r.sharedMaterial.name != k.oldMat) return true;      // someone else changed it: leave it alone
                bool ours = false; for (Transform t = f.transform.parent; t != null && !ours; t = t.parent) { MeshFilter hull = t.GetComponent<MeshFilter>(); ours = hull != null && hull.sharedMesh != null && (hull.sharedMesh == k.hd || hull.sharedMesh == k.body); }
                if (!ours) return true;
                if (k.kidStock[i] == null) { k.kidStock[i] = m; k.kidMats[i] = r.sharedMaterials; }
                f.sharedMesh = k.kid[i]; r.sharedMaterials = new[] { k.hdMat }; return true;
            }
        }
        return false;
    }
    static Mesh nothing;
    static void Fins(MeshFilter f, Mesh m, bool toHd)
    {
        foreach (Kind k in Kinds)
        {
            if (k.oldFins == null || (toHd ? m.name != k.oldFins : m != nothing) || f.transform.parent == null) continue;
            MeshFilter hull = f.transform.parent.GetComponent<MeshFilter>(); MeshRenderer r = f.transform.parent.GetComponent<MeshRenderer>(); if (hull == null || r == null || hull.sharedMesh == null) continue;
            if (!toHd) { if (k.stockFins != null) f.sharedMesh = k.stockFins; return; }
            if (k.hd == null) return;      // our missile is not loaded, so the game's keeps its fins
            bool ours = hull.sharedMesh == k.hd || hull.sharedMesh == k.body || (hull.sharedMesh.name == k.oldMesh && r.sharedMaterial != null && r.sharedMaterial.name == k.oldMat); if (!ours) return;
            if (nothing == null) nothing = new Mesh { name = "no_fins", hideFlags = HideFlags.HideAndDontSave };
            k.stockFins = m; f.sharedMesh = nothing; return;
        }
    }

    // A few missiles wear a recolourable paint shader that has no slots for these textures: start from an ordinary missile's material instead.
    static Material lit;
    static bool Plain(Material m) { return m != null && m.HasProperty("_BaseMap") && m.HasProperty("_BumpMap") && m.HasProperty("_MetallicGlossMap") && m.HasProperty("_OcclusionMap"); }
    static Material Lit(Material m)
    {
        if (Plain(m)) return m;
        if (lit == null) foreach (Material x in Resources.FindObjectsOfTypeAll<Material>()) if ((x.name == "Missiles1" || x.name == "Missiles2" || x.name == "Missiles3" || x.name == "Weapons4") && Plain(x)) { lit = x; break; }
        return lit;
    }

    void Load(Kind k)
    {
        Material paint = Lit(k.stockMat);
        string dir = Path.GetDirectoryName(Info.Location);
        Mesh whole = ReadMesh(dir, k.file, "");
        k.body = ReadMesh(dir, k.file, "_body"); k.fin = ReadMesh(dir, k.file, "_fin"); k.noz = ReadMesh(dir, k.file, "_noz");
        k.vane = ReadMesh(dir, k.file, "_vane"); k.tab = ReadMesh(dir, k.file, "_tab"); k.wheel = ReadMesh(dir, k.file, "_wheel");
        k.tail = ReadMesh(dir, k.file, "_tail"); k.gimbal = ReadMesh(dir, k.file, "_gimbal"); k.head = ReadMesh(dir, k.file, "_head");
        k.can = ReadMesh(dir, k.file, "_can"); k.sus = ReadMesh(dir, k.file, "_sus");      // S1: launch motor that drops off, and the nozzle it hides
        k.block = ReadMesh(dir, k.file, "_block"); k.wing = ReadMesh(dir, k.file, "_wing"); k.stow = ReadMesh(dir, k.file, "_stow"); k.spread = ReadMesh(dir, k.file, "_spread"); k.low = k.stow != null ? ReadMesh(dir, k.file, "_stowlow") : null;
        Mesh[] kid = k.kids != null ? new Mesh[k.kids.Length / 2] : null; for (int i = 0; kid != null && i < kid.Length; i++) if ((kid[i] = ReadMesh(dir, k.file, "_" + k.kids[2 * i + 1])) == null) throw new FileNotFoundException("Missing " + k.kids[2 * i + 1] + " mesh for " + k.file);
        if (whole == null || (k.body == null && (!k.bomb || k.head != null)) || (!k.bomb && ((k.fin == null && kid == null) || k.noz == null)) || (k.oldStow != null && k.stow == null)) throw new FileNotFoundException("Missing mesh files for " + k.file);
        if (k.body == null) k.body = whole;
        k.hdMat = Skin(paint, dir, k.file);
        // the nozzle liner: same paint, plus a glow that stays black until the motor heats it
        if (!k.bomb)
        {
        k.nozMat = new Material(paint.shader) { name = k.file + "_nozzle", hideFlags = HideFlags.HideAndDontSave };
        k.nozMat.SetTexture("_BaseMap", k.hdMat.GetTexture("_BaseMap")); k.nozMat.SetColor("_BaseColor", Color.white);
        k.nozMat.SetFloat("_Metallic", 0f); k.nozMat.SetFloat("_Smoothness", 0.25f);
        k.nozMat.SetTexture("_EmissionMap", Tex(dir, k.file + "_e")); k.nozMat.SetColor("_EmissionColor", Color.black);
        k.nozMat.EnableKeyword("_EMISSION"); k.nozMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        if (k.look > 0f)
        {
            if (seekerMat == null) { seekerMat = Skin(paint, dir, "seeker"); glassMat = Glass(paint.shader); clearMat = Glass(paint.shader); clearMat.SetColor("_BaseColor", new Color(0.02f, 0.025f, 0.03f, 0.14f)); coatMat = Glass(paint.shader); coatMat.SetColor("_BaseColor", new Color(0.03f, 0.018f, 0.11f, 0.14f)); }
            k.mats = new[] { k.hdMat, seekerMat, k.coated ? coatMat : k.clear ? clearMat : glassMat };
        }
        else k.mats = new[] { k.hdMat };
        if (!k.bomb && FlamesOn && FlameTex == null) FlameTex = Tex(dir, "flame_e");
        if (kid != null) { k.kidStock = new Mesh[kid.Length]; k.kidMats = new Material[kid.Length][]; k.kid = kid; }
        k.hd = whole;
        log.LogInfo("Loaded " + k.file);
    }

    static Material Skin(Material from, string dir, string file)
    {
        Texture2D b = Tex(dir, file + "_b"), n = Tex(dir, file + "_n"), p = Tex(dir, file + "_m");
        var mat = new Material(from) { name = file + "_HD", hideFlags = HideFlags.HideAndDontSave };
        mat.SetTexture("_BaseMap", b); mat.SetTexture("_MainTex", b); mat.SetTexture("_BumpMap", n);
        mat.SetTexture("_MetallicGlossMap", p); mat.SetTexture("_OcclusionMap", p);      // metal in R, shading in G, smoothness in A
        return mat;
    }

    // Smoke-tinted seeker window. Uses a see-through variant the game itself ships, which keeps reflections at full strength.
    static Material Glass(Shader shader)
    {
        var g = new Material(shader) { name = "seeker_glass", hideFlags = HideFlags.HideAndDontSave };
        g.SetColor("_BaseColor", new Color(0.045f, 0.075f, 0.080f, 0.42f)); g.SetFloat("_Metallic", 0f); g.SetFloat("_Smoothness", 0.95f);
        g.SetFloat("_Surface", 1f); g.SetFloat("_Blend", 0f); g.SetFloat("_ZWrite", 0f);
        g.SetFloat("_SrcBlend", (float)BlendMode.One); g.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        g.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); g.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        g.SetOverrideTag("RenderType", "Transparent"); g.renderQueue = (int)RenderQueue.Transparent;
        g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); g.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        g.SetShaderPassEnabled("ShadowCaster", false); g.SetShaderPassEnabled("DepthOnly", false);
        return g;
    }

    // Returns null when this missile has no such part.
    static Mesh ReadMesh(string dir, string missile, string part, bool keep = false)
    {
        string name = missile + "_HD" + part; byte[] all = PlayersCopy.PlayersGame.Mesh(dir, missile + part, ".vhm");
        if (all == null) return null;
        using (var r = new BinaryReader(new MemoryStream(all)))
        {
            if (new string(r.ReadChars(4)) != "VHM2") throw new InvalidDataException("Bad mesh file");
            int nv = r.ReadInt32(); var count = new int[r.ReadInt32()];
            for (int i = 0; i < count.Length; i++) count[i] = r.ReadInt32() * 3;
            var v = new Vector3[nv]; var n = new Vector3[nv]; var u = new Vector2[nv];
            for (int i = 0; i < nv; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int i = 0; i < nv; i++) u[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt16 };
            m.vertices = v; m.normals = n; m.uv = u; m.subMeshCount = count.Length;
            for (int k = 0; k < count.Length; k++) { var t = new int[count[k]]; for (int i = 0; i < t.Length; i++) t[i] = r.ReadInt32(); m.SetTriangles(t, k); }
            m.RecalculateTangents(); m.RecalculateBounds(); m.UploadMeshData(!keep);
            return m;
        }
    }

    static Texture2D Tex(string dir, string name)
    {
        byte[] b = File.ReadAllBytes(Path.Combine(dir, name + ".vhd"));
        if (b.Length < 16 || b[0] != 'V' || b[1] != 'H' || b[2] != 'D' || b[3] != '1') throw new InvalidDataException("Bad file: " + name);
        int size = BitConverter.ToInt32(b, 4), mips = BitConverter.ToInt32(b, 8); bool srgb = BitConverter.ToInt32(b, 12) != 0;
        byte[] raw = new byte[b.Length - 16];
        Buffer.BlockCopy(b, 16, raw, 0, raw.Length);
        var t = new Texture2D(size, size, TextureFormat.BC7, mips, !srgb);
        t.LoadRawTextureData(raw); t.Apply(false, true);
        t.name = name; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.HideAndDontSave;
        return t;
    }
}

// Sits on a missile in flight and moves the parts you can see. Pure decoration: it never moves the missile itself.
public class MissileParts : MonoBehaviour
{
    static readonly System.Reflection.FieldInfo InputField = AccessTools.Field(typeof(Missile), "inputs"), TargetField = AccessTools.Field(typeof(Missile), "target");
    static readonly AccessTools.FieldRef<Missile, Vector3> Inputs = InputField != null && InputField.FieldType == typeof(Vector3) ? AccessTools.FieldRefAccess<Missile, Vector3>("inputs") : null;
    static readonly AccessTools.FieldRef<Missile, Unit> Target = TargetField != null && TargetField.FieldType == typeof(Unit) ? AccessTools.FieldRefAccess<Missile, Unit>("target") : null;
    public static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    const float ServoSpeed = 250f, SeekerSpeed = 90f;      // degrees per second
    const float DropTime = 0.25f, CanZ = -0.73f;           // S1: launch motor falls away this long after launch (s), and its middle (m)
    const float ViewRange = 1500f;                         // beyond this the parts are far smaller than a pixel, so the one-piece model is used

    Missile missile; MissilesHD.Kind kind; MeshFilter hull; MeshRenderer hullRenderer; readonly List<MeshRenderer> shown = new List<MeshRenderer>();
    Transform[] fins, finFold, vanes, tabs, wheels, tails; Transform gimbal, head; Transform spread; readonly List<MeshRenderer> hot = new List<MeshRenderer>(); MaterialPropertyBlock block;
    readonly float[] angle = new float[4]; float vaneShare, tabAngle, wheelSpeed, wheelTurn, heat = 290f, age, yaw, pitch;
    Quaternion lastRotation, lastFrame; Vector3 spin, lastSpin, accel, demand; float sinceSample; bool built;
    Transform booster; MeshRenderer flightNozzle; bool dropped; EngineFlame flame; SideMotors side; Transform ring; Transform[] wings; TiltJets tilt; RearSmoke rearSmoke; bool noSmoke; float wingFold = 86f;

    public bool TipsOver { get { return kind != null && kind.jetZ > 0f; } }          // leaves its launcher cold and turns before the motor lights
    public void Init(Missile m, MissilesHD.Kind k, MeshFilter f, MeshRenderer r) { missile = m; kind = k; hull = f; hullRenderer = r; lastRotation = lastFrame = transform.rotation; }

    Transform Add(string name, Mesh mesh, Material mat, Transform parent, Vector3 at)
    {
        var g = new GameObject(name) { layer = gameObject.layer };
        g.transform.SetParent(parent, false); g.transform.localPosition = at;
        if (mesh == null) return g.transform;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = hullRenderer.shadowCastingMode; r.receiveShadows = hullRenderer.receiveShadows;
        shown.Add(r); return g.transform;
    }

    Transform[] Four(string name, Mesh mesh, Material mat, float z)
    {
        if (mesh == null) return null;
        var t = new Transform[4]; for (int i = 0; i < 4; i++) t[i] = Add(name + i, mesh, mat, transform, new Vector3(0f, 0f, z)); return t;
    }

    void Build()
    {
        built = true; block = new MaterialPropertyBlock();
        if (MissilesHD.FlamesOn && MissilesHD.FlameTex != null && kind.exit > 0f) try { flame = EngineFlame.Make(missile, kind, kind.lipZ != 0f ? kind.lipZ : kind.noz.bounds.min.z); } catch (Exception e) { MissilesHD.slog.LogError(e); }
        if (kind.sideMotors && MissilesHD.SideOn && flame != null) try { side = SideMotors.Make(missile, kind, Add("spent ports", new Mesh(), SideMotors.Soot(kind), transform, Vector3.zero)); } catch (Exception e) { MissilesHD.slog.LogError(e); }
        bool drops = kind.can != null && kind.sus != null;
        if (drops) booster = Add("launch motor", null, null, transform, new Vector3(0f, 0f, CanZ));
        if (kind.noz != null) { MeshRenderer nozzle = Add("nozzle", kind.noz, kind.nozMat, drops ? booster : transform, drops ? new Vector3(0f, 0f, -CanZ) : Vector3.zero).GetComponent<MeshRenderer>(); hot.Add(nozzle); }
        if (drops)
        {
            Add("can", kind.can, kind.hdMat, booster, new Vector3(0f, 0f, -CanZ)).GetComponent<MeshRenderer>().sharedMaterials = new[] { kind.hdMat, kind.hdMat };
            flightNozzle = Add("flight nozzle", kind.sus, kind.nozMat, transform, Vector3.zero).GetComponent<MeshRenderer>(); hot.Add(flightNozzle);
        }
        if (kind.fold != Vector2.zero)                      // S1: each fin hangs from a steering shaft, then from the corner it springs out of
        {
            fins = Four("shaft", kind.fin, kind.hdMat, kind.hinge); finFold = fins; tails = Four("tail", kind.tail, kind.hdMat, kind.tailFold.y);
        }
        else fins = Four("fin", kind.fin, kind.hdMat, kind.hinge);
        if (kind.block != null && kind.wing != null)          // RAM-45: tail ring with four folding wings
        {
            ring = Add("tail ring", kind.block, kind.hdMat, transform, Vector3.zero); wings = new Transform[4];
            for (int i = 0; i < 4; i++) { float a = (45f + 90f * i) * Mathf.Deg2Rad; wings[i] = Add("wing" + i, kind.wing, kind.hdMat, ring, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * kind.wingRoot); }
            if (EngineFlame.Burning(missile) || age > 2f) wingFold = 0f;
        }
        if (kind.jetZ > 0f && MissilesHD.SideOn && flame != null) try { tilt = TiltJets.Make(missile, kind.jetZ, kind.hinge, gameObject.layer); } catch (Exception e) { MissilesHD.slog.LogError(e); }
        vanes = Four("vane", kind.vane, kind.nozMat, -1.165f);
        if (vanes != null) foreach (Transform v in vanes) hot.Add(v.GetComponent<MeshRenderer>());
        tabs = Four("tab", kind.tab, kind.hdMat, -1.205f);
        if (tabs != null) { wheels = new Transform[4]; for (int i = 0; i < 4; i++) wheels[i] = Add("wheel" + i, kind.wheel, kind.hdMat, tabs[i], new Vector3(0.208f, 0f, -0.031f)); }
        if (kind.spread != null) spread = Add("wings", kind.spread, kind.hdMat, transform, Vector3.zero);
        if (kind.head != null)
        {
            gimbal = Add("gimbal", kind.gimbal, kind.mats[1], transform, new Vector3(0f, kind.seekerY, kind.seekerZ));
            head = Add("seeker", kind.head, kind.mats[1], gimbal, Vector3.zero);
        }
    }

    // Fin deflection for a wanted turn. Turning a fin about its shaft swings its leading edge along (uy, -ux) and the air pushes it that way,
    // so nose fins and tail fins need opposite signs for the same turn. Result is -1..1 of full travel.
    public static float Deflect(Vector3 want, float finDegrees, bool nose, float rollShare)
    {
        float a = finDegrees * Mathf.Deg2Rad;
        float turn = want.x * Mathf.Cos(a) + want.y * Mathf.Sin(a);
        return Mathf.Clamp((nose ? turn : -turn) - want.z * rollShare, -1f, 1f);
    }

    // S1: the spent launch motor falls away and the flight-motor nozzle behind it shows. Only the picture changes: the game gives this missile
    // one motor and one weight, and those are left alone.
    void Drop(bool seen)
    {
        dropped = true;
        foreach (MeshRenderer r in booster.GetComponentsInChildren<MeshRenderer>(true)) { shown.Remove(r); hot.Remove(r); r.enabled = seen; }
        if (seen && Datum.origin != null)
        {
            booster.SetParent(Datum.origin, true);           // moves with the world when the game shifts its origin
            var spent = booster.gameObject.AddComponent<SpentMotor>();
            spent.velocity = transform.forward * Mathf.Max(missile.speed - 4f, 0f); spent.heat = heat; spent.nozzles = booster.Find("nozzle")?.GetComponent<MeshRenderer>();
        }
        else Destroy(booster.gameObject);
        booster = null;
        Transform fire = transform.Find("FireParticles");
        if (fire != null) fire.localPosition += new Vector3(0f, 0f, 0.125f);         // the flame now leaves the new nozzle
        if (flame != null) flame.rear = kind.sus.bounds.min.z;
    }

    static Quaternion Shaft(float at, float turn) { return Quaternion.AngleAxis(at, Vector3.forward) * Quaternion.AngleAxis(turn, Vector3.right); }

    // Turns a fin about its shaft, after swinging it back into the body about one corner.
    static void Place(Transform t, float at, float turn, float folded, float hinge, Vector2 corner)
    {
        Quaternion shaft = Shaft(at, turn), swing = Quaternion.AngleAxis(folded, Vector3.up);
        var pivot = new Vector3(corner.x, 0f, corner.y - hinge);
        t.localPosition = new Vector3(0f, 0f, hinge) + shaft * (pivot - swing * pivot); t.localRotation = shaft * swing;
    }

    // Colour of hot metal and ceramic: nothing below about 800 K, dull red, orange, then yellow-white.
    public static Color Glow(float kelvin)
    {
        float t = Mathf.Clamp01((kelvin - 800f) / 1400f);
        return new Color(1f, 0.02f + 0.29f * t * t, 0.02f * t * t * t) * (7f * t * t * t);
    }

    void LateUpdate()
    {
        if (missile == null || hull == null || hullRenderer == null) return;
        Camera cam = Camera.main;
        bool near = cam == null || (cam.transform.position - transform.position).sqrMagnitude < ViewRange * ViewRange;
        if (near && hull.sharedMesh == kind.hd) { hull.sharedMesh = kind.body; if (!built) try { Build(); } catch (Exception e) { built = true; MissilesHD.slog.LogError(e); } }        // swap to the hull with separate parts
        else if (!near && !dropped && hull.sharedMesh == kind.body) hull.sharedMesh = kind.hd;
        bool show = built && hullRenderer.enabled && hull.sharedMesh == kind.body;
        if (MissilesHD.SmokeOn && !noSmoke && kind.noz != null && kind.push > 0f) try
        {
            bool ours = hull.sharedMesh == kind.body || hull.sharedMesh == kind.hd; if (rearSmoke == null && ours) rearSmoke = RearSmoke.Make(missile, kind);
            if (rearSmoke != null) rearSmoke.Step(ours, dropped && kind.sus != null ? kind.sus.bounds.min.z : kind.noz.bounds.min.z);
        }
        catch (Exception e) { MissilesHD.slog.LogError(e); noSmoke = true; try { if (rearSmoke != null) rearSmoke.Restore(); } catch (Exception) { } }
        for (int i = 0; i < shown.Count; i++) if (shown[i].enabled != show) shown[i].enabled = show;
        if (MissilesHD.ReflectOn && show && cam != null && age > 1f) LocalReflection.Offer(transform, kind.seekerZ, (cam.transform.position - transform.position).sqrMagnitude);

        float dt = Time.deltaTime;
        if (flame != null) try
        {
            bool lit = show && cam != null && flame.Close((cam.transform.position - transform.position).sqrMagnitude); flame.Show(lit, show); flame.Veil(cam, show);
            if (lit) { if (dt > 0f) flame.Step(dt, age); flame.Face(cam); }
        }
        catch (Exception e) { MissilesHD.slog.LogError(e); EngineFlame f = flame; flame = null; try { f.Show(false, false); } catch (Exception) { } }      // give the game its own flame back
        if (tilt != null) try { tilt.Face(cam, show); } catch (Exception e) { MissilesHD.slog.LogError(e); tilt.Close(); tilt = null; }
        if (side != null) try { side.Face(cam, show); } catch (Exception e) { MissilesHD.slog.LogError(e); side.Close(); side = null; }
        if (dt <= 0f) return;
        age += dt;
        if (booster != null && !dropped && age >= DropTime) Drop(show && age < DropTime + 0.5f);
        // nozzle: heats in under a second while the motor burns, then cools quickly at first and slowly later, as radiated heat does
        if (EngineFlame.Burning(missile) && !missile.disabled) heat += ((kind.exit > 0f ? 2050f : 760f) - heat) * (1f - Mathf.Exp(-dt / 0.35f));
        else heat = Mathf.Max(290f, heat - dt * (6.0e-11f * heat * heat * heat * heat + 0.02f * (heat - 290f)));
        // how the missile is really rotating, in its own axes. Measured between two poses at least 0.12 s apart, and only on a frame where the
        // missile has just moved, so network or physics steps do not make the fins shake
        sinceSample += dt;
        Quaternion q = transform.rotation;
        bool moved = q.x != lastFrame.x || q.y != lastFrame.y || q.z != lastFrame.z || q.w != lastFrame.w; lastFrame = q;
        if ((sinceSample >= 0.12f && moved) || sinceSample > 0.3f)
        {
            Quaternion d = Quaternion.Inverse(lastRotation) * q;
            if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            Vector3 rate = new Vector3(d.x, d.y, d.z) * (2f / sinceSample);
            accel = (rate - lastSpin) / sinceSample; lastSpin = rate; lastRotation = q; sinceSample = 0f;
        }
        spin = Vector3.Lerp(spin, lastSpin, 1f - Mathf.Exp(-dt / 0.10f));
        if (!show && tilt != null && age > 1.6f) { tilt.Close(); tilt = null; }       // the gas is long gone: no late puff when it comes back into view
        if (!show) { if (ring != null && (EngineFlame.Burning(missile) || age > 2f)) wingFold = 0f; return; }

        Color glow = Glow(heat); block.SetVector(EmissionColor, new Vector4(glow.r, glow.g, glow.b, 1f));      // already linear light, so no colour conversion
        for (int i = 0; i < hot.Count; i++) hot[i].SetPropertyBlock(block);

        Vector3 want;
        if (Inputs != null && missile.LocalSim) want = Inputs(missile);                          // single-player or host: the game's own command
        else want = new Vector3(spin.x / 0.7f + Mathf.Clamp(accel.x / 6f, -0.3f, 0.3f), spin.y / 0.7f + Mathf.Clamp(accel.y / 6f, -0.3f, 0.3f), 0f);     // someone else's server: read it from the motion
        if (float.IsNaN(want.x + want.y + want.z)) want = Vector3.zero;
        want = new Vector3(Mathf.Clamp(want.x, -1f, 1f), Mathf.Clamp(want.y, -1f, 1f), Mathf.Clamp(want.z, -1f, 1f));
        want *= Mathf.Clamp01((age - 0.25f) / 0.25f);                                              // fins stay locked until clear of the aircraft
        demand = Vector3.Lerp(demand, want, 1f - Mathf.Exp(-dt / 0.05f));
        vaneShare = Mathf.MoveTowards(vaneShare, EngineFlame.Burning(missile) ? 1f : 0f, dt * 4f);           // jet vanes only work while there is a jet
        float folded = 90f * (1f - Mathf.SmoothStep(0f, 1f, (age - 0.05f) / 0.15f));
        tabAngle = Mathf.MoveTowards(tabAngle, Mathf.Clamp(spin.z * 12f, -18f, 18f), 120f * dt);    // a rolling missile tips the spinning wheels, which push the tabs against the roll
        wheelSpeed = Mathf.MoveTowards(wheelSpeed, Mathf.Min(missile.speed * 6f, 2600f), 1800f * dt); wheelTurn = Mathf.Repeat(wheelTurn + wheelSpeed * dt, 360f);
        if (spread != null) { float s = Mathf.Lerp(1f, 0.38f, folded / 90f); spread.localScale = new Vector3(s, s, 1f); }      // drawn in until they are hidden inside the body
        if (fins != null) for (int i = 0; i < 4; i++)
        {
            float at = (kind.square ? 0f : 45f) + 90f * i;
            float push = Deflect(demand, at, kind.hinge > 0f, kind.rollShare); if (tilt != null) push = tilt.Swing(i, push);
            angle[i] = Mathf.MoveTowards(angle[i], push * kind.maxAngle, ServoSpeed * dt);
            if (finFold != null) Place(fins[i], at, angle[i], folded, kind.hinge, kind.fold); else fins[i].localRotation = Shaft(at, kind.pop > 0f && folded > 0f ? 0f : angle[i]);
            if (kind.pop > 0f) { float a = at * Mathf.Deg2Rad, inside = kind.pop * folded / 90f; fins[i].localPosition = new Vector3(-Mathf.Cos(a) * inside, -Mathf.Sin(a) * inside, kind.hinge); }      // Scimitar: springs straight out of its slot
            if (tails != null) Place(tails[i], at, 0f, Mathf.Min(folded, 60f), kind.tailFold.y, new Vector2(kind.tailFold.x, kind.tailFold.y));
            if (vanes != null) vanes[i].localRotation = Shaft(90f * i, Deflect(demand, 90f * i, false, 0.5f) * 12f * vaneShare);
            if (tabs != null) { tabs[i].localRotation = Shaft(at, tabAngle); wheels[i].localRotation = Quaternion.AngleAxis(wheelTurn, Vector3.up); }
        }
        if (side != null) try { side.Step(dt, Target != null ? Target(missile) : null, spin, demand); side.Face(cam, show); } catch (Exception e) { MissilesHD.slog.LogError(e); side.Close(); side = null; }
        if (ring != null)
        {
            // the wings are released as the motor lights. The ring stays fixed to the body: turning freely on a bearing, as on the real missile, it looked broken in flight
            if (EngineFlame.Burning(missile) || age > 2f) wingFold = Mathf.MoveTowards(wingFold, 0f, 86f / 0.18f * dt);
            for (int i = 0; i < 4; i++) wings[i].localRotation = Quaternion.AngleAxis(45f + 90f * i + wingFold, Vector3.forward);
        }
        if (tilt != null) try { if (missile.disabled || age > 3f || !tilt.Step(dt, age, EngineFlame.Burning(missile), angle, kind.maxAngle, fins)) { tilt.Close(); tilt = null; } else tilt.Face(cam, show); } catch (Exception e) { MissilesHD.slog.LogError(e); if (tilt != null) tilt.Close(); tilt = null; }
        if (head != null) Seek(dt);
    }

    void OnDestroy() { if (side != null) side.Close(); if (tilt != null) tilt.Close(); }

    void Seek(float dt)
    {
        float y = 0f, p = 0f;
        Unit t = Target != null ? Target(missile) : null;
        if (t != null && age > 0.1f)
        {
            Vector3 to = transform.InverseTransformPoint(t.transform.position) - new Vector3(0f, kind.seekerY, kind.seekerZ);
            float off = Vector3.Angle(Vector3.forward, to);
            if (off < kind.look * 1.5f)                      // further off than that it has lost sight of the target and re-centres
            {
                if (off > kind.look) to = Vector3.RotateTowards(Vector3.forward, to, kind.look * Mathf.Deg2Rad, 0f);
                to.Normalize(); y = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; p = -Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
        }
        yaw = Mathf.MoveTowards(yaw, y, SeekerSpeed * dt); pitch = Mathf.MoveTowards(pitch, p, SeekerSpeed * dt);
        gimbal.localRotation = Quaternion.AngleAxis(yaw, Vector3.up); head.localRotation = Quaternion.AngleAxis(pitch, Vector3.right);
    }
}

// The remade engine flame. The game's own particles keep running for smoke and light; only the picture of the flame is swapped, and it is swapped
// back whenever the original missiles are shown. Drawn with the game's own flame material, so it glows and sorts against clouds the same way.
public class EngineFlame
{
    const float Near = 600f, Peak = 40f, FrameTime = 0.04f;             // brightness of the texture's white, and time each picture of the flame lasts (s)
    internal static readonly AccessTools.FieldRef<Missile, float> Thrust = AccessTools.Field(typeof(Missile), "engineCurrentThrust")?.FieldType == typeof(float) ? AccessTools.FieldRefAccess<Missile, float>("engineCurrentThrust") : null;
    // The game also calls the RAM-45's dummy first stage (0.1 N for one step) an engine that is on.
    public static bool Burning(Missile m, float above = 100f) { return m.EngineOn() && (Thrust == null || Thrust(m) > above); }
    static readonly System.Random Dice = new System.Random();
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
    static readonly float[] DiscAt = { 0.02f, 0.14f, 0.30f, 0.48f, 0.68f }, DiscSize = { 1.0f, 1.25f, 1.45f, 1.35f, 0.95f }, DiscLight = { 0.55f, 0.40f, 0.28f, 0.18f, 0.10f };
    internal static readonly Mesh[] frames = new Mesh[4]; internal static Mesh disc; internal static Material mat;

    public float rear;                                     // where the nozzle ends (m along the missile)
    Missile missile; MissilesHD.Kind kind; Transform root;
    readonly MeshRenderer[] side = new MeshRenderer[4]; readonly MeshFilter[] sideMesh = new MeshFilter[4]; readonly MeshRenderer[] ends = new MeshRenderer[5];
    readonly List<ParticleSystemRenderer> stock = new List<ParticleSystemRenderer>(); readonly List<Light> lights = new List<Light>(); readonly List<Color> lightColor = new List<Color>(); readonly List<float> lightPower = new List<float>(); readonly List<bool> lent = new List<bool>(); readonly List<Behaviour> clouds = new List<Behaviour>();
    static readonly Type CloudLight = AccessTools.TypeByName("NuclearOption.Effects.VolumetricClouds.VolumetricCloudLocalLight");      // looked up by name: if a game update removes it, only this is lost
    static readonly System.Reflection.FieldInfo CloudShare = CloudLight == null ? null : FloatField(CloudLight, "cloudInfluence");      // the R9's motor light is set 100 times stronger than the others', far too much for a cloud
    static System.Reflection.FieldInfo FloatField(Type t, string name) { var f = AccessTools.Field(t, name); return f != null && f.FieldType == typeof(float) ? f : null; }
    ParticleSystem smoke; MaterialPropertyBlock block = new MaterialPropertyBlock();
    float level, flash, burning, peak, power = 1f, blend, clock, seed, length, width, light; int frameA, frameB = 1; bool shown, wasOn;

    public static EngineFlame Make(Missile m, MissilesHD.Kind k, float rear)
    {
        var e = new EngineFlame { missile = m, kind = k, rear = rear, seed = (float)Dice.NextDouble() * 100f };
        Material from = null;
        foreach (ParticleSystem p in m.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (p.name == "smokeParticles" && e.smoke == null) e.smoke = p;      // the first is the launch motor's
            if (p.name.IndexOf("fireparticles", StringComparison.OrdinalIgnoreCase) < 0 && !(k.pop > 0f && p.name == "Blue")) continue;      // the Scimitar's rocket flame has a second, blue part
            var r = p.GetComponent<ParticleSystemRenderer>();
            if (r == null) continue;
            e.stock.Add(r); if (from == null) from = r.sharedMaterial;
            Light l = p.name == "Blue" ? null : p.GetComponent<Light>(); if (l != null) e.Take(l);      // the game never lights the blue part
        }
        if (e.lights.Count == 0 && e.smoke != null) { Light l = e.smoke.GetComponent<Light>(); if (l != null) e.Take(l); }      // some missiles carry the motor's light on the smoke
        if (mat == null)
        {
            if (from == null || !from.HasProperty("_BaseMap") || !from.HasProperty("_EmissionMap") || !from.HasProperty("_EmissionColor") || !from.HasProperty("_BaseColor")) return null;     // not the material this was made for: keep the game's flame
            mat = new Material(from) { name = "engine_flame", hideFlags = HideFlags.HideAndDontSave };
            mat.SetTexture("_BaseMap", MissilesHD.FlameTex); mat.SetTexture("_EmissionMap", MissilesHD.FlameTex); mat.SetFloat("_Cull", 0f);
            mat.SetVector("_SoftParticleFadeParams", new Vector4(0f, 12f, 0f, 0f));      // blends into surfaces over 8 cm instead of 1 m
            for (int i = 0; i < 4; i++) frames[i] = Quad(new Vector3(-1f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, 0f, -1f), 0f, 1f, 1f - (i * 192f + 1f) / 1024f, 1f - (i * 192f + 191f) / 1024f);
            disc = Quad(new Vector3(-1f, -1f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, 2f, 0f), 0.001f, 0.249f, 0.001f, 0.249f);
        }
        e.root = new GameObject("engine flame").transform; e.root.SetParent(m.transform, false);
        if (CloudLight != null) foreach (Light l in e.lights) if (l.GetComponent(CloudLight) == null) { var c = l.gameObject.AddComponent(CloudLight) as Behaviour; if (c != null) { c.enabled = false; if (CloudShare != null) CloudShare.SetValue(c, Mathf.Min(0.5f, 5f / Mathf.Max(l.intensity, 0.01f))); e.clouds.Add(c); } }      // lets the motor light up a cloud from inside
        int layer = e.stock.Count > 0 ? e.stock[0].gameObject.layer : m.gameObject.layer;
        for (int i = 0; i < 4; i++) { e.side[i] = e.Part("jet", frames[i % 2], layer); e.sideMesh[i] = e.side[i].GetComponent<MeshFilter>(); }
        for (int i = 0; i < 5; i++) e.ends[i] = e.Part("jet end", disc, layer);
        return e;
    }

    void Take(Light l) { lights.Add(l); lightColor.Add(l.color); lightPower.Add(l.intensity); lent.Add(false); }

    // u runs along b, v runs along a
    static Mesh Quad(Vector3 o, Vector3 a, Vector3 b, float u0, float u1, float v0, float v1)
    {
        var m = new Mesh { name = "engine_flame", hideFlags = HideFlags.HideAndDontSave };
        m.vertices = new[] { o, o + a, o + a + b, o + b }; m.uv = new[] { new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0) };
        m.colors = new[] { Color.white, Color.white, Color.white, Color.white }; Vector3 n = Vector3.Cross(b, a).normalized; m.normals = new[] { n, n, n, n };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.RecalculateBounds(); m.UploadMeshData(true); return m;
    }

    MeshRenderer Part(string name, Mesh mesh, int layer)
    {
        var g = new GameObject(name) { layer = layer }; g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.enabled = false; return r;
    }

    // smoke between the eye and the flame dims it, whichever picture of the flame is shown
    float veil = 1f, veilWant = 1f, veilAt; bool veiled; public float Seen { get { return veil; } }
    public void Veil(Camera cam, bool on)
    {
        if (cam == null || !PuffTrail.On) veilWant = 1f; else if (Time.time > veilAt || Time.time < veilAt - 1f) { veilAt = Time.time + 0.08f + 0.04f * (seed % 1f); veilWant = level > 0.001f || !shown ? PuffTrail.Clear(cam.transform.position, missile.transform.TransformPoint(0f, 0f, rear)) : 1f; }
        veil = Mathf.MoveTowards(veil, veilWant, Time.deltaTime * 6f); bool now = veil < 0.99f && !shown; if (!now && !veiled) return; veiled = now;
        foreach (ParticleSystemRenderer r in stock)
        {
            if (r == null) continue; Material m = r.sharedMaterial; if (!now || m == null) { r.SetPropertyBlock(null); continue; } block.Clear();
            if (m.HasProperty(BaseColor)) block.SetVector(BaseColor, (Vector4)m.GetColor(BaseColor).linear * veil); if (m.HasProperty(Emission)) block.SetVector(Emission, (Vector4)m.GetColor(Emission) * veil);          // an HDR colour is linear already: converting it again made it hundreds of times brighter
            r.SetPropertyBlock(block);
        }
        block.Clear();
    }

    // One flame picture close by, the game's own far away, with a gap between the two distances so it cannot flicker.
    public bool Close(float sqrDistance) { float r = shown ? Near * 1.08f : Near; return sqrDistance < r * r; }

    public void Show(bool show, bool highDetail)
    {
        foreach (Behaviour c in clouds) if (c != null && c.enabled != highDetail) c.enabled = highDetail;
        Lend(highDetail);
        if (show == shown) return;
        shown = show;
        foreach (ParticleSystemRenderer r in stock) if (r != null) r.enabled = !show;
        for (int i = 0; i < lights.Count; i++) if (lights[i] != null) { lights[i].color = show ? new Color(1f, 0.70f, 0.38f) : lightColor[i]; if (!show) { lights[i].intensity = lightPower[i]; } }
        if (!show) { foreach (MeshRenderer r in side) r.enabled = false; foreach (MeshRenderer r in ends) r.enabled = false; }
    }

    // The game gives the Scythe's second burn no light: lend it the first one's, at any distance the high-fidelity model is shown.
    void Lend(bool highDetail)
    {
        bool on = highDetail && Burning(missile, kind.rocketAbove) && !missile.disabled; burning = on ? burning + Time.deltaTime : Mathf.Max(0f, Mathf.Min(burning, 0.2f) - Time.deltaTime);      // a one-step gap between two burns is no reason to wait again
        for (int i = 0; i < lights.Count; i++)
        {
            if (lights[i] == null) continue;
            if (on && burning > 0.2f && !lights[i].enabled) { lights[i].enabled = true; lent[i] = true; }
            else if (!on && lent[i]) { lights[i].enabled = false; lent[i] = false; }
        }
    }

    public void Step(float dt, float age)
    {
        bool on = Burning(missile, kind.rocketAbove) && !missile.disabled; clock += dt;
        if (on && !wasOn && age < (kind.jetZ > 0f ? 2f : 1f)) { flash = 1f; if (smoke != null) smoke.Emit(8); }      // ignition: a flash and a burst of smoke
        wasOn = on; flash *= Mathf.Exp(-dt / 0.07f);
        if (on && Thrust != null) { float t = Thrust(missile); peak = Mathf.Max(peak, t); float want = peak > 0f ? Mathf.Clamp(t / peak, 0.2f, 1f) : 1f; power = Mathf.MoveTowards(power, want, dt * 4f); }     // weaker second burn, shorter flame
        level = Mathf.MoveTowards(level, on ? 1f : 0f, dt / (on ? 0.06f : 0.35f));
        float a = Mathf.PerlinNoise(seed + clock * 19f, 0.3f) - 0.5f, b = Mathf.PerlinNoise(0.7f, seed + clock * 27f) - 0.5f, dying = on ? 0f : 1f;
        float high = Mathf.Clamp01((missile.transform.position.y - Datum.LocalSeaY) / 12000f);                  // thinner air lets the jet spread
        length = kind.jet * (0.35f + 0.65f * Mathf.Pow(power, 0.6f)) * (0.25f + 0.75f * level) * (1f + 0.14f * a + 0.15f * flash) * (1f + 0.25f * high);
        width = kind.exit * 4f * (0.85f + 0.15f * power) * (0.65f + 0.35f * level) * (1f + 0.08f * b + 0.45f * flash) * (1f + 0.6f * high);
        if (kind.thin > 0f) { float up = Mathf.Clamp01((missile.transform.position.y - Datum.LocalSeaY - 7000f) / 15000f); up *= up; width *= 1f + kind.thin * up; length *= 1f + 0.45f * kind.thin * up; }
        light = level * (0.75f + 0.25f * power) * (1f + 0.25f * a + 1.2f * flash) * (1f - dying * Mathf.Clamp01(0.9f * (0.5f + b * 1.6f)));        // sputters as it burns out
        blend += dt / FrameTime;                             // fades from one picture to the next, so slow motion stays smooth
        if (blend >= 1f) { blend = Mathf.Repeat(blend, 1f); frameA = frameB; frameB = (frameB + 1 + Dice.Next(3)) % 4; for (int i = 0; i < 4; i++) sideMesh[i].sharedMesh = frames[i % 2 == 0 ? frameA : frameB]; }
        for (int i = 0; i < lights.Count; i++) if (lights[i] != null) lights[i].intensity = lightPower[i] * (0.8f + 0.2f * power) * (1f + 0.35f * a + 0.8f * flash);
    }

    void Set(MeshRenderer r, float cover)
    {
        bool see = cover > 0.004f; if (r.enabled != see) r.enabled = see;
        if (!see) return;
        cover *= veil; float p = Peak * MissilesHD.FlameLight * light * veil; block.SetVector(BaseColor, new Vector4(0f, 0f, 0f, cover)); block.SetVector(Emission, new Vector4(p, p, p, 1f)); r.SetPropertyBlock(block);
    }

    // A flat picture that always turns its face to the camera about the missile's axis. Looking up the jet it hands over to round glows.
    public void Face(Camera cam)
    {
        if (level <= 0.001f || cam == null) { foreach (MeshRenderer r in side) r.enabled = false; foreach (MeshRenderer r in ends) r.enabled = false; return; }
        root.localPosition = new Vector3(0f, 0f, rear + 0.004f);
        Vector3 c = root.InverseTransformPoint(cam.transform.position), mid = c + new Vector3(0f, 0f, length * 0.3f);
        float across = Mathf.Sqrt(c.x * c.x + c.y * c.y) / Mathf.Max(mid.magnitude, 0.01f), flat = Mathf.SmoothStep(0f, 1f, (across - 0.12f) / 0.40f);
        Quaternion turn = Quaternion.AngleAxis(Mathf.Atan2(c.x, -c.y) * Mathf.Rad2Deg, Vector3.forward);
        for (int i = 0; i < 4; i++)                          // the second pair stands edge-on to this camera, unseen by it, and gives any other camera a flame to look at
        {
            Transform t = side[i].transform; t.localRotation = i < 2 ? turn : turn * Quaternion.AngleAxis(90f, Vector3.forward); t.localScale = new Vector3(width, 1f, length);
            Set(side[i], flat * (i % 2 == 0 ? 1f - blend : blend));
        }
        for (int i = 0; i < 5; i++)
        {
            Transform t = ends[i].transform; t.localPosition = new Vector3(0f, 0f, -length * DiscAt[i]); float s = width * DiscSize[i]; t.localScale = new Vector3(s, s, s);
            Vector3 to = cam.transform.position - t.position; if (to.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(to, cam.transform.up);
            Set(ends[i], (1f - flat) * DiscLight[i]);
        }
    }
}

// The R9's side-thrust motors: short jets from the ring behind the nose in the last second before impact, each port used once.
// The game does not simulate them and flies the missile exactly as before; this only draws them, in step with the turn it is already making.
public class SideMotors
{
    const int Jets = 12; const float Burn = 0.045f, Fade = 0.035f, Length = 1.15f, Width = 0.13f, Peak = 34f, Skin = 0.1500f, Range = 600f;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor"); static Material soot; static int seeds;
    class Jet { public Transform at; public MeshRenderer flame, glow; public float age = 9f, size; public Vector3 dir; }
    Missile missile; Transform root; readonly Jet[] jets = new Jet[Jets]; PortRing ring; Mesh spent; Light light; ParticleSystem smoke; readonly List<int> fired = new List<int>();
    readonly List<Vector3> verts = new List<Vector3>(), normals = new List<Vector3>(); readonly List<int> tris = new List<int>(); MaterialPropertyBlock block = new MaterialPropertyBlock();
    float range = -1f, closing; Unit last; int next; bool seen; MotorSound sound;

    public static Material Soot(MissilesHD.Kind k)
    {
        if (soot == null) { soot = new Material(k.stockMat.shader) { name = "spent_port", hideFlags = HideFlags.HideAndDontSave }; soot.SetColor("_BaseColor", new Color(0.018f, 0.016f, 0.015f, 1f)); soot.SetFloat("_Metallic", 0f); soot.SetFloat("_Smoothness", 0.08f); }
        return soot;
    }

    public static SideMotors Make(Missile m, MissilesHD.Kind k, Transform holes)
    {
        if (EngineFlame.mat == null || EngineFlame.frames[0] == null) return null;
        var s = new SideMotors { missile = m, ring = new PortRing(++seeds * 7919), spent = holes.GetComponent<MeshFilter>().sharedMesh }; s.spent.name = "spent_ports"; s.spent.MarkDynamic();
        s.root = new GameObject("steering motors").transform; s.root.SetParent(m.transform, false);
        try { s.Fill(m); s.sound = MotorSound.Make(m, false); return s; } catch (Exception) { s.Close(); throw; }
    }

    void Fill(Missile m)
    {
        SideMotors s = this;
        for (int i = 0; i < Jets; i++)
        {
            var j = new Jet { at = new GameObject("side jet").transform }; j.at.SetParent(s.root, false);
            j.flame = Part(j.at, EngineFlame.frames[i % 4], m.gameObject.layer); j.glow = Part(j.at, EngineFlame.disc, m.gameObject.layer); s.jets[i] = j;
        }
        var g = new GameObject("side light"); g.transform.SetParent(s.root, false); s.light = g.AddComponent<Light>();
        s.light.type = LightType.Point; s.light.range = 45f; s.light.color = new Color(1f, 0.78f, 0.50f); s.light.shadows = LightShadows.None; s.light.enabled = false;
        foreach (ParticleSystem p in m.GetComponentsInChildren<ParticleSystem>(true)) if (p.name == "smokeParticles") { try { s.smoke = Puffs(p); } catch (Exception e) { MissilesHD.slog.LogError(e); if (making != null) UnityEngine.Object.Destroy(making); } making = null; break; }
    }

    static MeshRenderer Part(Transform parent, Mesh mesh, int layer)
    {
        var g = new GameObject("jet") { layer = layer }; g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = EngineFlame.mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.enabled = false; return r;
    }

    // Its own little smoke system in the look of the missile's trail. Never emits by itself, and hangs on the world so puffs outlive the missile.
    static GameObject making;
    public static ParticleSystem PuffsLike(Missile m)
    {
        foreach (ParticleSystem p in m.GetComponentsInChildren<ParticleSystem>(true)) if (p.name == "smokeParticles") { ParticleSystem made = null; try { made = Puffs(p); } catch (Exception e) { MissilesHD.slog.LogError(e); if (making != null) UnityEngine.Object.Destroy(making); } making = null; return made; }
        return null;
    }
    static ParticleSystem Puffs(ParticleSystem like)
    {
        var from = like.GetComponent<ParticleSystemRenderer>(); if (from == null || from.sharedMaterial == null || Datum.origin == null) return null;
        var g = new GameObject("steering motor smoke") { layer = like.gameObject.layer }; making = g; g.SetActive(false); g.transform.SetParent(Datum.origin, false);
        ParticleSystem p = g.AddComponent<ParticleSystem>(); var main = p.main; main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.Local; main.maxParticles = 128; main.startSpeed = 0f; main.gravityModifier = 0f;
        var e = p.emission; e.enabled = false; var sh = p.shape; sh.enabled = false;
        var drag = p.limitVelocityOverLifetime; drag.enabled = true; drag.limit = 0f; drag.dampen = 0.12f;
        var grow = p.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.15f, 0.65f), new Keyframe(1f, 1f)));
        var col = p.colorOverLifetime; col.enabled = true; var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0.35f, 0.3f), new GradientAlphaKey(0f, 1f) }); col.color = gr;
        var a = like.textureSheetAnimation; if (a.enabled) { var b = p.textureSheetAnimation; b.enabled = true; b.numTilesX = a.numTilesX; b.numTilesY = a.numTilesY; b.frameOverTime = 0f; b.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f); }
        var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = from.sharedMaterial; r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = ShadowCastingMode.Off; r.maxParticleSize = 2f;
        var streams = new List<ParticleSystemVertexStream>(); from.GetActiveVertexStreams(streams); r.SetActiveVertexStreams(streams);      // the smoke material needs tangents to be lit right
        main.loop = true; g.SetActive(true); p.Play(); return p;
    }

    public void Step(float dt, Unit target, Vector3 spin, Vector3 demand)
    {
        // distance and closing speed, from positions only, so it is the same as a guest on a server
        if (target == null || target != last) { last = target; range = -1f; closing = 0f; }
        float effort = 0f; Vector3 turn = spin;
        if (target != null && !missile.disabled)
        {
            float now = (target.transform.position - missile.transform.position).magnitude;
            if (range >= 0f) closing = Mathf.Lerp(closing, Mathf.Clamp((range - now) / dt, -6000f, 6000f), 1f - Mathf.Exp(-dt / 0.15f));
            range = now;
            float g = new Vector2(spin.x, spin.y).magnitude * missile.speed / 9.81f; effort = PortRing.Effort(range, closing, g);
            if (new Vector2(demand.x, demand.y).sqrMagnitude > 0.01f) turn = demand;
        }
        foreach (Jet j in jets) j.age += dt;                 // before firing, so a new jet is always drawn at least once
        ring.Step(dt, turn.y, -turn.x, effort, fired);       // turning about x lowers the nose, about y swings it to the right
        foreach (int p in fired) Fire(p);
        if (fired.Count > 0 && sound != null) sound.Pop(fired.Count);
        if (fired.Count > 0) { spent.Clear(); spent.SetVertices(verts); spent.SetNormals(normals); spent.SetTriangles(tris, 0); spent.RecalculateBounds(); }
        float glow = 0f; foreach (Jet j in jets) glow += Level(j);
        bool lit = seen && glow > 0.01f; if (light.enabled != lit) light.enabled = lit;
        if (lit) light.intensity = 60f * Mathf.Min(glow, 3f) * MissilesHD.FlameLight;
    }

    static float Level(Jet j) { return j.age < Burn ? 1f : Mathf.Clamp01(1f - (j.age - Burn) / Fade); }

    void Fire(int port)
    {
        float a = PortRing.Angle(port) * Mathf.Deg2Rad, z = PortRing.Z(port); var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
        Jet j = jets[next]; next = (next + 1) % Jets; j.age = 0f; j.dir = d; j.size = 0.85f + 0.3f * Mathf.PerlinNoise(port * 0.37f, 0.5f); j.at.localPosition = d * (Skin + 0.004f) + new Vector3(0f, 0f, z);
        light.transform.localPosition = d * 0.7f + new Vector3(0f, 0f, z);
        // the cover is gone: a black hole with soot swept back from it by the air
        int c = verts.Count; verts.Add(d * (Skin + 0.0009f) + new Vector3(0f, 0f, z)); normals.Add(d);
        for (int i = 0; i < 14; i++)
        {
            float t = i * Mathf.PI / 7f, r = PortRing.CoverRadius, x = Mathf.Cos(t) * r, y = Mathf.Sin(t) * r; if (y < 0f) { x *= 1f - 0.35f * (y / r) * (y / r); y *= 1.5f; }
            float b = a + x / Skin; var n = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f); verts.Add(n * (Skin + 0.0009f) + new Vector3(0f, 0f, z + y)); normals.Add(n);
            tris.Add(c); tris.Add(c + 1 + i); tris.Add(c + 1 + (i + 1) % 14);
        }
        if (smoke == null || !seen) return;
        Transform w = missile.transform; Vector3 from = w.TransformPoint(j.at.localPosition + d * 0.25f), go = w.forward * (missile.speed * 0.15f) + w.TransformDirection(d) * 30f;
        for (int i = 0; i < 2; i++)
        {
            var e = new ParticleSystem.EmitParams { position = smoke.transform.InverseTransformPoint(from + w.TransformDirection(d) * (0.5f * i)), velocity = smoke.transform.InverseTransformDirection(go * (1f + 0.4f * i)), startSize = 0.9f + 0.7f * i, startLifetime = 1.1f + 0.5f * i, startColor = new Color(0.86f, 0.85f, 0.83f, 1f), rotation = port * 47f + 90f * i };
            smoke.Emit(e, 1);
        }
    }

    // Every frame, also while paused: turn each jet's picture to the camera.
    public void Face(Camera cam, bool show)
    {
        seen = show && cam != null && (cam.transform.position - root.position).sqrMagnitude < Range * Range;
        if (!show) { range = -1f; closing = 0f; }            // not stepped while hidden: forget the old distance
        if (sound != null) sound.Follow(root.TransformPoint(0f, 0f, 1.6f), show);
        if (!seen && light.enabled) light.enabled = false;
        foreach (Jet j in jets)
        {
            float l = seen ? Level(j) : 0f; bool on = l > 0.01f; if (j.flame.enabled != on) j.flame.enabled = on; if (j.glow.enabled != on) j.glow.enabled = on;
            if (!on) continue;
            Vector3 to = cam.transform.position - j.at.position, d = root.TransformDirection(new Vector3(j.dir.x, j.dir.y, -Mathf.Min(missile.speed / 2200f, 0.55f)).normalized); float grow = Mathf.Clamp01(0.45f + j.age / 0.012f), len = Length * j.size * grow * (0.55f + 0.45f * l);
            float end = to.sqrMagnitude > 1e-6f ? Mathf.Abs(Vector3.Dot(to.normalized, d)) : 1f;
            if (end < 0.999f) j.flame.transform.rotation = Quaternion.LookRotation(-d, to);
            j.flame.transform.localScale = new Vector3(Width * j.size, 1f, len); j.glow.transform.rotation = Quaternion.LookRotation(to, cam.transform.up); j.glow.transform.localScale = Vector3.one * (Width * 0.9f * j.size);
            Set(j.flame, 1f - Mathf.SmoothStep(0f, 1f, (end - 0.80f) / 0.18f), l); Set(j.glow, 0.35f + 0.5f * end * end, l);
        }
    }

    void Set(MeshRenderer r, float cover, float level)
    {
        float p = Peak * MissilesHD.FlameLight * level; block.SetVector(BaseColor, new Vector4(0f, 0f, 0f, cover)); block.SetVector(Emission, new Vector4(p, p, p, 1f)); r.SetPropertyBlock(block);
    }

    public void Close()
    {
        if (smoke != null) UnityEngine.Object.Destroy(smoke.gameObject, 3f);        // lets the last puffs fade
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        if (spent != null) UnityEngine.Object.Destroy(spent); smoke = null; spent = null;
        if (sound != null) sound.Close(); sound = null;
    }
}

// RAM-45: from about 0.3 s after it leaves the launcher, gas jets in the front fins tip it over, and they go on until shortly after the engine lights.
// Each fin carries two nozzles facing opposite ways, and the fin's own angle shares the gas between them, as on the 9M331. Timing, the brown first
// puff and the restless movement follow film of a Tor launch. Only drawn; the game turns the missile as always.
public class TiltJets
{
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor"); static int seeds;
    const float Bright = 9f, Range = 400f, Start = 0.27f, Linger = 0.36f, Out = 0.1306f, Lip = 0.0058f, Full = 0.6f;      // when they start (s), how long they go on after ignition (s), where the nozzles sit on each fin (m), and the share of full fin travel that sends all the gas one way
    readonly MeshRenderer[] jets = new MeshRenderer[8]; readonly float[] level = new float[8], uneven = new float[8], sway = new float[8], jog = new float[4], left = new float[4]; readonly Vector3[] way = new Vector3[8];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock(); readonly System.Random dice = new System.Random(++seeds * 104729); Missile missile; Transform root; readonly Light[] lamps = new Light[2]; readonly Vector3[] lampAt = new Vector3[2]; ParticleSystem smoke; float back, ending; bool started, seen; MotorSound sound;

    public static TiltJets Make(Missile m, float z, float hinge, int layer)
    {
        if (EngineFlame.mat == null || EngineFlame.frames[0] == null) return null;
        var t = new TiltJets { missile = m, back = z - hinge, root = new GameObject("tilt jets").transform }; t.root.SetParent(m.transform, false);
        for (int i = 0; i < 8; i++)
        {
            var g = new GameObject("tilt jet") { layer = layer }; g.transform.SetParent(t.root, false);
            g.AddComponent<MeshFilter>().sharedMesh = EngineFlame.frames[(i + i / 4) % 4]; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = EngineFlame.mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.enabled = false; t.jets[i] = r;
        }
        for (int i = 0; i < 2; i++)          // the jets' own light, one lamp for the strongest jet and one for the strongest on the far side
        {
            var g = new GameObject("tilt jet light") { layer = layer }; g.transform.SetParent(t.root, false); var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 13f; l.color = new Color(1f, 0.70f, 0.42f); l.shadows = LightShadows.None; l.intensity = 0f; l.enabled = false; t.lamps[i] = l;
        }
        t.smoke = SideMotors.PuffsLike(m); t.sound = MotorSound.Make(m, true); return t;
    }

    float Roll() { return (float)dice.NextDouble(); }

    // The fin motors hunt quickly back and forth while the gas is steering, which is what makes the jets swing; the harder the turn, the less they stray from it.
    public float Swing(int fin, float push) { return started ? Mathf.Clamp(push + jog[fin] * (1f - 0.6f * Mathf.Abs(push)), -1f, 1f) : push; }

    // False once the gas is used up.
    public bool Step(float dt, float age, bool burning, float[] angle, float maxAngle, Transform[] fins)
    {
        if (burning) ending += dt;
        if (ending >= Linger) return false;
        if (age < Start) return true;
        if (!started) { started = true; if (age < Start + 0.3f && sound != null) sound.Light(); if (age < Start + 0.3f) for (int i = 0; i < 12; i++) Puff(i * 30f, 1.0f + 0.9f * Roll(), 1.0f + 0.7f * Roll(), 5f + 6f * Roll(), new Color(0.50f, 0.38f, 0.29f, 0.75f)); }
        float fade = Mathf.Clamp01((Linger - ending) / 0.08f);
        for (int i = 0; i < 4; i++)
        {
            float share = Mathf.Clamp01(0.5f + 0.5f * angle[i] / (maxAngle * Full)); left[i] -= dt; bool fresh = left[i] <= 0f;
            if (fresh)
            {
                left[i] = 0.045f + 0.055f * Roll(); jog[i] = 1.8f * Roll() - 0.9f;
                Puff(45f + 90f * i + (share > 0.5f ? 25f : -25f), 0.5f, 0.7f, 6f, new Color(0.78f, 0.77f, 0.76f, 0.16f));
            }
            Quaternion q = fins[i].localRotation;
            for (int k = 0; k < 2; k++)                      // the nozzles are part of the fin, so the jets start and point where the fin has turned them
            {
                int j = i + 4 * k; float side = k == 0 ? 1f : -1f, gas = k == 0 ? share : 1f - share; if (fresh) { uneven[j] = 0.75f + 0.25f * Roll(); sway[j] = 0.5f * Roll() - 0.25f; }
                way[j] = q * new Vector3(0f, side, sway[j]).normalized; jets[j].transform.localPosition = fins[i].localPosition + q * new Vector3(Out, side * Lip, back);
                level[j] = Mathf.MoveTowards(level[j], gas < 0.12f ? 0f : gas * uneven[j] * fade, dt / 0.018f);
            }
        }
        if (sound != null) { float all = 0f; foreach (float l in level) all += l; sound.Hiss(all / 4f); }      // louder and softer with the jets you see
        return true;
    }

    void Puff(float degrees, float size, float life, float speed, Color color)
    {
        if (smoke == null || !seen) return;
        float a = degrees * Mathf.Deg2Rad; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f); Transform w = root; Vector3 at = w.TransformPoint(d * 0.3f + new Vector3(0f, 0f, 1.06f)), go = w.TransformDirection(d) * speed + w.forward * (missile.speed * 0.2f);
        smoke.Emit(new ParticleSystem.EmitParams { position = smoke.transform.InverseTransformPoint(at), velocity = smoke.transform.InverseTransformDirection(go), startSize = size, startLifetime = life, startColor = color, rotation = 360f * Roll() }, 1);
    }

    public void Face(Camera cam, bool show)
    {
        seen = show && cam != null && (cam.transform.position - root.position).sqrMagnitude < Range * Range;
        if (sound != null) sound.Follow(root.TransformPoint(0f, 0f, 1.06f), show);
        Glow();
        for (int i = 0; i < 8; i++)
        {
            bool on = seen && level[i] > 0.02f && way[i] != Vector3.zero; if (jets[i].enabled != on) jets[i].enabled = on;
            if (!on) continue;
            Transform t = jets[i].transform; Vector3 to = cam.transform.position - t.position, d = root.TransformDirection(way[i]); float end = to.sqrMagnitude > 1e-6f ? Mathf.Abs(Vector3.Dot(to.normalized, d)) : 1f;
            if (end < 0.999f) t.rotation = Quaternion.LookRotation(-d, to);
            t.localScale = new Vector3(0.075f * (0.6f + 0.4f * level[i]), 1f, 0.46f * level[i]); float p = 20f * level[i] * MissilesHD.FlameLight;
            block.SetVector(BaseColor, new Vector4(0f, 0f, 0f, 1f - 0.8f * Mathf.SmoothStep(0f, 1f, (end - 0.80f) / 0.18f))); block.SetVector(Emission, new Vector4(p, p, p, 1f)); jets[i].SetPropertyBlock(block);
        }
    }

    // Each lamp hangs just outside its jet, as a light inside the body could not fall on the body. It follows the strength of the jets and flickers with them.
    void Glow()
    {
        int first = -1, other = -1; for (int i = 0; i < 8; i++) if (level[i] > 0.02f && (first < 0 || level[i] > level[first])) first = i;
        if (first >= 0) { Vector3 a = jets[first].transform.localPosition; for (int i = 0; i < 8; i++) if (level[i] > 0.02f && jets[i].transform.localPosition.x * a.x + jets[i].transform.localPosition.y * a.y < 0f && (other < 0 || level[i] > level[other])) other = i; }
        for (int k = 0; k < 2; k++)
        {
            int j = k == 0 ? first : other; bool on = seen && j >= 0; if (lamps[k].enabled != on) lamps[k].enabled = on; if (!on) { lampAt[k] = Vector3.zero; continue; }
            Vector3 p = jets[j].transform.localPosition, to = p + way[j] * 0.22f + new Vector3(p.x, p.y, 0f).normalized * 0.16f; lampAt[k] = lampAt[k] == Vector3.zero ? to : Vector3.Lerp(lampAt[k], to, 1f - Mathf.Exp(-Time.deltaTime / 0.02f)); lamps[k].transform.localPosition = lampAt[k];
            lamps[k].intensity = Bright * MissilesHD.FlameLight * level[j] * (0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 38f, k * 7.3f));
        }
    }

    public void Close()
    {
        if (smoke != null) UnityEngine.Object.Destroy(smoke.gameObject, 3f);        // lets the last puffs fade
        if (root != null) UnityEngine.Object.Destroy(root.gameObject); smoke = null; root = null;
        if (sound != null) sound.Close(); sound = null;
    }
}

// The sound of those small motors, in 3D and on the same mixer channel as the missile's own launch sound, so the game's volume slider, cockpit
// muffling and pause all apply. It hangs on the world and follows the missile, so the last bang can ring out after the missile is gone.
public class MotorSound
{
    public static float Volume = 1f; static AudioClip[] pops; static AudioClip light, jet; static bool loaded; static readonly System.Random Dice = new System.Random();
    AudioSource bang, hiss; GameObject at; float level, loud, popped = -1f;

    public static MotorSound Make(Missile m, bool jets)
    {
        GameObject made = null;
        try
        {
            if (Volume <= 0f || Datum.origin == null) return null;
            if (!loaded) { loaded = true; pops = new[] { Read("pop0"), Read("pop1"), Read("pop2"), Read("pop3") }; light = Read("light"); jet = Read("jet"); }
            if (jets ? jet == null || light == null : Array.IndexOf(pops, null) >= 0) return null;
            AudioSource like = null; foreach (AudioSource a in m.GetComponentsInChildren<AudioSource>(true)) if (a.outputAudioMixerGroup != null && (like == null || !a.loop)) like = a;
            if (like == null) return null;                     // without the game's channel it would ignore the volume slider
            made = new GameObject("steering motor sound"); made.transform.SetParent(Datum.origin, false); made.transform.position = m.transform.position;
            var s = new MotorSound { at = made }; s.bang = jets ? Source(made, like, 100f, 2000f) : Source(made, like, 200f, 2500f); s.bang.pitch = Roll(0.94f, 1.08f); if (jets) { s.hiss = Source(made, like, 150f, 2000f); s.hiss.clip = jet; s.hiss.loop = true; s.hiss.volume = 0f; }
            return s;
        }
        catch (Exception e) { MissilesHD.slog.LogError(e); if (made != null) UnityEngine.Object.Destroy(made); return null; }      // no sound, but the jets still show
    }

    static AudioSource Source(GameObject g, AudioSource like, float near, float far)
    {
        var s = g.AddComponent<AudioSource>(); s.playOnAwake = false; s.outputAudioMixerGroup = like.outputAudioMixerGroup; s.spatialBlend = 1f; s.dopplerLevel = 0f; s.priority = 100;      // carries as far as the game's own launch sounds, and is not dropped for them in a big fight
        s.minDistance = near; s.maxDistance = far; s.rolloffMode = AudioRolloffMode.Custom;
        s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(near / far, 1f), new Keyframe(2f * near / far, 0.5f), new Keyframe(4f * near / far, 0.25f), new Keyframe(8f * near / far, 0.1f), new Keyframe(1f, 0f))); return s;
    }

    static float Roll(float from, float to) { return from + (to - from) * (float)Dice.NextDouble(); }
    // A fault in the sound must never take the jets with it.
    void Safely(Action a) { if (at == null) return; try { a(); } catch (Exception e) { MissilesHD.slog.LogError(e); GameObject g = at; at = null; if (g != null) UnityEngine.Object.Destroy(g); } }
    public void Pop(int motors) { if (Time.unscaledTime - popped < 0.045f) return; popped = Time.unscaledTime; Safely(() => bang.PlayOneShot(pops[Dice.Next(pops.Length)], 0.25f * Volume * Mathf.Min(1f, 0.80f * Mathf.Sqrt(motors)) * Roll(0.85f, 1f))); }
    public void Light() { Safely(() => bang.PlayOneShot(light, 0.24f * Volume)); }
    public void Hiss(float amount) { level = Mathf.Clamp01(amount); }

    // Every frame, also while paused.
    public void Follow(Vector3 where, bool on) { if (at != null) try { Move(where, on && Time.timeScale > 0f); } catch (Exception e) { MissilesHD.slog.LogError(e); GameObject g = at; at = null; if (g != null) UnityEngine.Object.Destroy(g); } }
    void Move(Vector3 where, bool on)
    {
        at.transform.position = where;
        if (hiss == null) return;
        loud = level > loud ? level : Mathf.MoveTowards(loud, level, Time.unscaledDeltaTime * 2.5f);      // swells at once, dies away over a moment
        // about 7 dB(A) under the missile's main motor, which is many times stronger
        float v = on ? 0.15f * Volume * loud : 0f; hiss.volume = v; hiss.pitch = 0.92f + 0.16f * loud;
        if (v > 0.001f) { if (!hiss.isPlaying) { hiss.time = Roll(0f, 1.9f); hiss.Play(); } } else if (hiss.isPlaying) hiss.Stop();
    }

    public void Close() { if (at == null) return; if (hiss != null && hiss.isPlaying) at.AddComponent<FadeOut>().source = hiss; UnityEngine.Object.Destroy(at, 1f); at = null; }
    // the gas dies away instead of being cut off
    class FadeOut : MonoBehaviour { public AudioSource source; void Update() { if (source == null) return; source.volume = Mathf.MoveTowards(source.volume, 0f, Time.unscaledDeltaTime * 2.5f); if (source.volume <= 0f) source.Stop(); } }

    // A plain 16-bit mono .wav, as made for this mod; swap the files to change the sound.
    static AudioClip Read(string name) { try { return Wav(name); } catch (Exception e) { MissilesHD.slog.LogError(e); return null; } }
    static AudioClip Wav(string name)
    {
        string f = Path.Combine(MissilesHD.Folder, "sound_" + name + ".wav"); if (!File.Exists(f)) { MissilesHD.slog.LogWarning("missing " + f); return null; }
        byte[] b = File.ReadAllBytes(f); int rate = 0, channels = 0, bits = 0;
        for (int p = 12; p + 8 <= b.Length; )
        {
            string id = System.Text.Encoding.ASCII.GetString(b, p, 4); int n = BitConverter.ToInt32(b, p + 4); p += 8; if (n < 0 || n > b.Length - p) n = b.Length - p;
            if (id == "fmt ") { channels = BitConverter.ToInt16(b, p + 2); rate = BitConverter.ToInt32(b, p + 4); bits = BitConverter.ToInt16(b, p + 14); }
            if (id == "data")
            {
                if (bits != 16 || channels != 1 || rate <= 0 || n < 2) break;
                var x = new float[n / 2]; for (int i = 0; i < x.Length; i++) x[i] = BitConverter.ToInt16(b, p + 2 * i) / 32768f;
                AudioClip c = AudioClip.Create("steering motor " + name, x.Length, 1, rate, false); c.SetData(x, 0); c.hideFlags = HideFlags.HideAndDontSave; return c;
            }
            p += n + (n & 1);
        }
        MissilesHD.slog.LogWarning(f + " is not a 16-bit mono wav"); return null;
    }
}

// The dropped launch motor: tumbles, slows, falls, and is removed after a few seconds. It has no collider and nothing in the game can touch it.
public class SpentMotor : MonoBehaviour
{
    static readonly System.Random Dice = new System.Random();          // own dice, so the game's shared random numbers are not disturbed
    public Vector3 velocity; public float heat; public MeshRenderer nozzles; Vector3 axis; float age; bool landed; MaterialPropertyBlock block;
    static float Roll() { return (float)Dice.NextDouble() * 0.8f - 0.4f; }
    void Start() { block = new MaterialPropertyBlock(); axis = (transform.right + transform.up * Roll() + transform.forward * Roll()).normalized; }
    void Update()
    {
        float dt = Time.deltaTime; age += dt;
        if (age > 6f || transform.position.y < Datum.LocalSeaY) { Destroy(gameObject); return; }
        if (dt <= 0f) return;
        heat = Mathf.Max(290f, heat - dt * (6.0e-11f * heat * heat * heat * heat + 0.02f * (heat - 290f)));       // same cooling as the missile's own nozzle
        if (nozzles != null) { Color g = MissileParts.Glow(heat); block.SetVector(MissileParts.EmissionColor, new Vector4(g.r, g.g, g.b, 1f)); nozzles.SetPropertyBlock(block); }
        if (landed) return;
        velocity += (Physics.gravity - velocity * (velocity.magnitude * 0.006f)) * dt;
        Vector3 from = transform.position, to = from + velocity * dt; RaycastHit hit;
        if (Physics.Linecast(from, to, out hit, PhysicsLayers.StaticsMask)) { transform.position = hit.point + hit.normal * 0.04f; landed = true; return; }
        transform.position = to; transform.Rotate(axis, 700f * dt, Space.World);
    }
}

// The game reflects one small model landscape in every shiny surface. For the missile nearest the camera this takes a picture of the real
// surroundings instead. One picture, small, drawn one face per frame, and only while you are close to a missile.
public class LocalReflection : MonoBehaviour
{
    const float Range = 40f, Every = 2f;                   // only this close to the camera (m), and at most this often (real seconds)
    const int World = 1 << 0 | 1 << 4 | 1 << 6 | 1 << 11;  // default, water, scenery, ships: no missile smoke, displays or the model landscape
    static LocalReflection one; static Transform best; static float bestDistance, bestZ;
    ReflectionProbe probe; Transform target; float z, lastOffer = -9f, lastShot = -9f; int shot = -1; bool ready;

    public static void Offer(Transform missile, float seekerZ, float sqrDistance)
    {
        if (sqrDistance > Range * Range || !QualitySettings.realtimeReflectionProbes) return;
        if (one == null) one = new GameObject("MissilesHD reflection").AddComponent<LocalReflection>();
        if (best == null || sqrDistance < bestDistance) { best = missile; bestDistance = sqrDistance; bestZ = seekerZ; }
    }

    void Awake()
    {
        probe = gameObject.AddComponent<ReflectionProbe>(); probe.enabled = false;
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 128; probe.hdr = true; probe.boxProjection = false; probe.blendDistance = 0f; probe.clearFlags = ReflectionProbeClearFlags.Skybox;
        probe.cullingMask = World; probe.nearClipPlane = 1f; probe.farClipPlane = 6000f; probe.shadowDistance = 0f; probe.intensity = 1f;
        Hide();
    }

    // Until the first picture is finished the probe covers nothing, so the missile never flashes black.
    void Hide() { ready = false; shot = -1; probe.importance = 0; probe.size = Vector3.one * 0.01f; probe.center = new Vector3(0f, -1000f, 0f); }

    void Update()                                          // offers were made at the end of the last frame
    {
        float now = Time.unscaledTime;
        if (best != null) { target = best; z = bestZ; lastOffer = now; best = null; }
        if (target == null || now - lastOffer > 0.5f)
        {
            if (probe.enabled) { probe.enabled = false; Hide(); }
            target = null; return;
        }
        transform.position = target.TransformPoint(0f, 0f, z);
        if (!probe.enabled) { probe.enabled = true; lastShot = -9f; }
        if (shot >= 0 && probe.IsFinishedRendering(shot))
        {
            shot = -1;
            if (!ready) { ready = true; probe.importance = 10; probe.center = Vector3.zero; probe.size = Vector3.one * 4f; }
        }
        if (shot < 0 && now - lastShot > Every) { lastShot = now; shot = probe.RenderProbe(); }
        else if (shot >= 0 && now - lastShot > 5f) shot = -1;            // never finished: try again
    }

    void LateUpdate() { if (target != null) transform.position = target.TransformPoint(0f, 0f, z); }
}
