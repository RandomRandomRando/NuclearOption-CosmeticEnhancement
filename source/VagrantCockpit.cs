using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Visual only: two new crew stations for the Vagrant on this PC, student in front, instructor behind.
// The game's tactical screen, warning lights, stick and throttle keep working as they are; only the meshes and paint around them change.
// Every warning and the nozzle angle come from the aircraft's real state; nothing here is random or sent to anyone else.
[BepInPlugin("local.nuclearoption.vagrantcockpit", "Vagrant Cockpit", "0.1.0")]
public class VagrantCockpit : BaseUnityPlugin
{
    class Part { public string on, mesh, file; public bool screen, grips, seat; public Vector3 panel, console; public Mesh hd, stock; public Material[] mats, stockMats; }
    // object, the game's mesh on it, ours. The two "simple" ones are what shows through the canopy from outside
    static readonly Part[] Parts = {
        new Part { on = "cockpit_F_int", mesh = "VTOLTrainer1_cockpit_int", file = "cv_front", seat = true },
        new Part { on = "tacscreen", mesh = "VTOLTrainer1_tacscreen", file = "cv_screen", screen = true },
        new Part { on = "cockpit_F_int_simple", mesh = "VTOLTrainer1_cockpit_int_simple", file = "cv_front_low", grips = true, seat = true },
        new Part { on = "cockpit_R_int_simple", mesh = "VTOLTrainer1_cockpit_R_int_simple", file = "cv_rear", grips = true, seat = true, panel = new Vector3(0,.160f,.4613f), console = new Vector3(0,.225f,.4613f) } };
    static ManualLogSource log; string dir; bool on, broken; ConfigEntry<KeyboardShortcut> toggle; ConfigEntry<bool> effectsOn; Material shell, panel, lit, grip, gripStock;

    void Awake()
    {
        log = Logger; PlayersCopy.PlayersGame.say = t => log.LogInfo(t); dir = Path.GetDirectoryName(Info.Location); on = Config.Bind("General", "Enabled", true, "Show the high-fidelity Vagrant cockpit.").Value;
        toggle = Config.Bind("General", "CompareKey", new KeyboardShortcut(KeyCode.F9, KeyCode.LeftControl), "Switch between the game's cockpit and the high-fidelity one (the same key as the Vagrant itself).");
        effectsOn = Config.Bind("General", "DamageEffects", true, "The panel lights flicker briefly when the aircraft is hit. Warnings always work.");
        SceneManager.sceneLoaded += (s, m) => { if (on) StartCoroutine(Later()); }; log.LogInfo("Ready.");
    }
        static VagrantCockpit instance;
    Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
    Mesh lever, nozzleLever; Material live;
    string[] marks;
    IEnumerator Start(){
        instance=this;
        foreach(string n in new[]{"cv_live_b","cv_shell_b","cv_shell_m","cv_shell_n","cv_panel_b","cv_panel_m","cv_panel_n","cv_panel_e","cv_grip_b","cv_grip_m","cv_grip_n"}){
            string path=Path.Combine(dir,n+".vhd");
            var job=System.Threading.Tasks.Task.Run(()=>File.ReadAllBytes(path));
            while(!job.IsCompleted) yield return null;
            textures[n]=Decode(n,job.Result); yield return null;
        }
        marks=File.ReadAllLines(Path.Combine(dir,"marks.txt")); lever=Read("cv_gear");nozzleLever=Read("cv_nozzle");Scan(on);
    }
    public class FlightDisplay:MonoBehaviour {
        Aircraft a; Renderer host;Transform handle,nozzle;DuctedThrustSystem lift;public Vector3 panelAt,consoleAt;public bool outside;Mesh mesh;MeshRenderer face;
        Dictionary<string,float[]> loc=new Dictionary<string,float[]>();
        List<Vector3> v=new List<Vector3>();List<Vector2> uv=new List<Vector2>();List<int> indices=new List<int>();
        static readonly HarmonyLib.AccessTools.FieldRef<UnitPart,List<DamageParticles>> effects=HarmonyLib.AccessTools.FieldRefAccess<UnitPart,List<DamageParticles>>("hostedParticles");
        static readonly HarmonyLib.AccessTools.FieldRef<DamageParticles,float> heat=HarmonyLib.AccessTools.FieldRefAccess<DamageParticles,float>("fireDamage");
        float next,travel;
        Vector3 Pos(string n){var m=loc[n];return new Vector3(m[0],m[1],m[2])+(n=="nozlever"?consoleAt:panelAt);}
        Transform Child(string n,Mesh shape,Material mat){
            var go=new GameObject(n);go.layer=gameObject.layer;go.transform.SetParent(transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=shape;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;return go.transform;
        }
        void Setup(){
            foreach(var line in instance.marks){var t=line.Split(' ');var m=new float[11];for(int i=0;i<11;i++)m[i]=float.Parse(t[i+1],System.Globalization.CultureInfo.InvariantCulture);loc[t[0]]=m;}
            host=GetComponent<Renderer>();mesh=new Mesh{name="cv_avionics"};mesh.MarkDynamic();
            face=Child("cv_instruments",mesh,instance.live).GetComponent<MeshRenderer>();handle=Child("cv_gear",instance.lever,instance.panel);travel=a.gearDeployed?1:0;nozzle=Child("cv_nozzle",instance.nozzleLever,instance.panel);nozzle.localPosition=Pos("nozlever");lift=a.GetComponentInChildren<DuctedThrustSystem>(true);loc["nozptr"]=(float[])loc["noztop"].Clone();log.LogInfo("Live instruments attached to "+a.name);
        }
        void Quad(string n,float x,float width,Vector2 center,Vector2 dx,Vector2 dy){
            float[] m=loc[n];int k=v.Count;
            for(int i=0;i<4;i++){
                float u=i==1||i==2?1:-1,w=i>=2?1:-1;
                v.Add(Pos(n)+new Vector3(m[3],m[4],m[5])*((x+u*width*.5f)*m[9])+new Vector3(m[6],m[7],m[8])*(w*.5f*m[10]));
                uv.Add(center+dx*u+dy*w);
            }
            indices.Add(k);indices.Add(k+2);indices.Add(k+1);indices.Add(k);indices.Add(k+3);indices.Add(k+2);
        }
        void Lamp(string n,int c){Quad(n,0,1,new Vector2(.53125f+c*.0625f,.37f),Vector2.zero,Vector2.zero);}
        void Label(string n,string s,int tone=0){
            for(int i=0;i<s.Length;i++){int j=" 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ.-/".IndexOf(s[i]);if(j<=0)continue;
                Quad(n,(i+.5f)/s.Length-.5f,1f/s.Length,new Vector2(.5f+(j%16+.5f)/32, .95f-tone*.25f-(j/16+.5f)/16),new Vector2(.0155f,0),new Vector2(0,.031f));}
        }
        readonly List<string> notes=new List<string>(); int fires; float nextScan,total=-1,hitAt=-9,cabin=100; MaterialPropertyBlock glow; bool dimmed;
        // in these names _R means rear for the body, right for everything else
        static string Area(string n){
            if(n.StartsWith("cockpit")||n.StartsWith("canopy"))return "COCKPIT"; if(n=="nozzle_main"||n.StartsWith("nozzle_main_"))return "REAR NOZZLE"; if(n.StartsWith("fuselage"))return "REAR FUSELAGE"; if(n.StartsWith("nose"))return "NOSE";
            if(n.StartsWith("vstab")||n.StartsWith("rudder"))return "FIN"; if(n.StartsWith("tail")||n.StartsWith("elevator"))return "TAIL"; string s=n.EndsWith("L")?" L":n.EndsWith("R")?" R":"";
            if(n.StartsWith("nozzle"))return "NOZZLE"+s; if(n.StartsWith("intake"))return "INTAKE"+s; if(n.StartsWith("wing")||n.StartsWith("aileron")||n.StartsWith("flap"))return "WING"+s; return "FUSELAGE";
        }
        void Condition(){
            notes.Clear();float sum=0;fires=0;
            foreach(var p in a.partLookup){if(p==null)continue;string n=p.name;sum+=Mathf.Max(0,p.hitPoints);if(n=="cockpit_F")cabin=p.hitPoints;string area=Area(n);bool burning=false;
                var list=effects(p);if(list!=null)foreach(var fx in list)if(fx!=null&&fx.gameObject.activeInHierarchy&&heat(fx)>0){burning=true;break;}
                if(burning){string s="FIRE "+area;if(!notes.Contains(s))notes.Insert(fires++,s);}else if(p.hitPoints<60){string s="DAMAGE "+area;if(!notes.Contains(s))notes.Add(s);}}
            if(total>=0&&sum<total-1)hitAt=Time.unscaledTime;total=sum;
        }
        // the panel's back lighting only: the standby instrument has its own supply and stays steady
        void Flicker(){
            float s=1,since=Time.unscaledTime-hitAt;
            if(instance.effectsOn.Value){if(since<.45f)s=Mathf.PerlinNoise(Time.unscaledTime*31f,.3f)>.45f?1f:.12f;else if(cabin<40)s=Mathf.PerlinNoise(Time.unscaledTime*3.1f,.7f)>.24f?.8f:.15f;}
            if(s>=1f&&!dimmed)return;if(glow==null)glow=new MaterialPropertyBlock();
            if(s>=1f){host.SetPropertyBlock(null,2);dimmed=false;return;}
            glow.SetColor("_EmissionColor",Color.white*(1.3f*s));host.SetPropertyBlock(glow,2);dimmed=true;
        }
        void OnDestroy(){if(mesh!=null)Destroy(mesh);}
        void LateUpdate(){
            if(a==null){var p=GetComponentInParent<UnitPart>();if(p==null||(a=p.parentUnit as Aircraft)==null)return;if(mesh==null)Setup();}
            bool show=instance.on&&host.enabled&&!host.forceRenderingOff;if(show&&outside){var cm=Camera.main;show=cm!=null&&(cm.transform.position-transform.position).sqrMagnitude<900f;}      // from outside only within 30 m
            face.enabled=show;handle.gameObject.SetActive(show);nozzle.gameObject.SetActive(show);if(!show&&dimmed){host.SetPropertyBlock(null,2);dimmed=false;}if(!show||Time.unscaledTime<next)return;next=Time.unscaledTime+.04f;
            v.Clear();uv.Clear();indices.Clear();
            var t=a.transform;float pitch=Mathf.Asin(Mathf.Clamp(t.forward.y,-1,1))*Mathf.Rad2Deg;
            Vector2 up=new Vector2(t.right.y,t.up.y).normalized;Vector2 right=new Vector2(up.y,-up.x);
            Quad("horizon",0,1,new Vector2(.2f,.5625f+pitch*.875f/230),new Vector2(right.x,up.x)*.087f,new Vector2(right.y,up.y)*.095f);
            string speed=Mathf.Clamp(Mathf.RoundToInt(a.speed*1.94384f),0,999).ToString("000"); Label("sbspeed",speed);
            string height=Mathf.Clamp(Mathf.RoundToInt((t.position.y-Datum.LocalSeaY)*3.28084f),0,99999).ToString("00000"); Label("sbalt",height);
            Label("ufc","HDG "+(Mathf.RoundToInt(t.eulerAngles.y)%360).ToString("000")+"  "+speed+" KT  "+height+" FT");
            bool down=a.gearState==LandingGear.GearState.LockedExtended, retracted=a.gearState==LandingGear.GearState.LockedRetracted;
            travel=Mathf.MoveTowards(travel,a.gearDeployed?1:0,.12f);handle.localPosition=Vector3.Lerp(Pos("gearup"),Pos("geardown"),travel);
            Label("gear",down?"DOWN":retracted?" UP ":a.gearState==LandingGear.GearState.Extending?"EXT":a.gearState==LandingGear.GearState.Retracting?"RET":"----");
            if(Time.unscaledTime>=nextScan){nextScan=Time.unscaledTime+.2f;Condition();}
            Lamp("fire",fires>0?2:3);
            float deg=lift!=null?Mathf.Abs(lift.GetNozzleAngle()):0,part=Mathf.Clamp(deg/90f,0,1.1f);Label("noz",Mathf.RoundToInt(deg).ToString("000"));
            float[] p0=loc["noztop"],p1=loc["nozbot"],pt=loc["nozptr"];for(int i=0;i<3;i++)pt[i]=p0[i]+(p1[i]-p0[i])*part;Quad("nozptr",0,1,new Vector2(.53125f,.37f),Vector2.zero,Vector2.zero);nozzle.localRotation=Quaternion.Euler(Mathf.Lerp(28f,-28f,part),0,0);
            Flicker();
            mesh.Clear();mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();
        }
    }

    IEnumerator Later() { yield return null; if (on) Scan(true); }
    void Update() { if (!toggle.Value.IsDown()) return; on = !on; Scan(on); log.LogInfo(on ? "High-fidelity cockpit on" : "The game's cockpit on"); }

    // Loaded prefabs are changed as well, so every Vagrant made afterwards has it from the start.
    void Scan(bool hd)
    {
        if (broken || lever==null) return;
        try
        {
            if (hd && grip == null) foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) if (m.name == "hotas") { gripStock = m; grip = Skin(m, "cv_grip"); break; }
            foreach (MeshFilter f in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                Mesh m = f.sharedMesh; if (m == null) continue;
                // stick and throttle keep the game's shapes and only wear new paint
                if (grip != null && (m.name.EndsWith("_joystick", StringComparison.OrdinalIgnoreCase) || m.name.EndsWith("_throttle", StringComparison.OrdinalIgnoreCase)) && m.name.StartsWith("VTOLTrainer1_", StringComparison.OrdinalIgnoreCase)) { var g = f.GetComponent<MeshRenderer>(); if (g != null && g.sharedMaterial == (hd ? gripStock : grip)) g.sharedMaterial = hd ? grip : gripStock; continue; }
                foreach (Part p in Parts)
                {
                    if (f.name != p.on || (hd ? m.name != p.mesh : p.hd == null || m != p.hd)) continue; MeshRenderer r = f.GetComponent<MeshRenderer>(); if (r == null) break;
                    if (!hd) { f.sharedMesh = p.stock; if (!p.screen) r.sharedMaterials = p.stockMats; break; }
                    if (p.hd == null)
                    {
                        if (shell == null && !Paint()) return; if (p.grips && grip == null) break;      // nothing to copy from yet: the next scene will do it
                       
                        p.stock = m; p.stockMats = r.sharedMaterials; Mesh hdMesh = Read(p.file); p.mats = p.grips ? new[] { shell, panel, lit, grip } : new[] { shell, panel, lit }; p.hd = hdMesh;
                    }
                    if(p.seat && f.GetComponent<FlightDisplay>()==null){var fd=f.gameObject.AddComponent<FlightDisplay>();fd.panelAt=p.panel;fd.consoleAt=p.console;fd.outside=p.grips;} f.sharedMesh = p.hd; if (!p.screen) r.sharedMaterials = p.mats; log.LogInfo("Swapped " + p.on); break;
                }
            }
        }
        catch (FileNotFoundException e) { log.LogInfo(e.Message + ": the game has not loaded that part yet, trying again later"); }
        catch (Exception e) { broken = true; log.LogError(e); }
    }

    bool Paint()
    {
        Material from = null; foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) if (m.name == "VTOLTrainer1_cockpit") { from = m; break; }
        if (from == null) return false; panel = Skin(from, "cv_panel"); shell = Skin(from, "cv_shell");
        // Faces that carry light: keys, legends, screens. The game only ships the glowing shader without relief and gloss maps, so they get a plain material of their own.
        lit = new Material(from.shader) { name = "cv_lit_HD", hideFlags = HideFlags.HideAndDontSave }; lit.shaderKeywords = new[] { "_EMISSION" }; lit.SetTexture("_BaseMap", panel.GetTexture("_BaseMap")); lit.SetTexture("_MainTex", panel.GetTexture("_BaseMap")); lit.SetFloat("_Metallic", 0f); lit.SetFloat("_Smoothness", .30f);
        lit.SetTexture("_EmissionMap", Tex("cv_panel_e")); lit.SetColor("_EmissionColor", Color.white * 1.3f); lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; live=new Material(lit);foreach(string key in new[]{"_BaseMap","_MainTex","_EmissionMap"})live.SetTexture(key,Tex("cv_live_b"));Glow(); return true;
    }
    // Panel faces are painted with relief and gloss like the rest. Their light is a second layer on top that only adds: black adds nothing.
    void Glow() { foreach (string key in new[] { "_BaseMap", "_MainTex" }) lit.SetTexture(key, null); foreach (string key in new[] { "_BaseColor", "_Color" }) if (lit.HasProperty(key)) lit.SetColor(key, Color.black); lit.SetFloat("_Metallic", 1f); lit.SetFloat("_Smoothness", 0f); foreach (string key in new[] { "_SrcBlend", "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha" }) if (lit.HasProperty(key)) lit.SetFloat(key, 1f); lit.SetFloat("_ZWrite", 0f); lit.SetOverrideTag("RenderType", "Transparent"); lit.renderQueue = 3000; }
    Material Skin(Material from, string file)
    {
        Texture2D b = Tex(file + "_b"), n = Tex(file + "_n"), p = Tex(file + "_m"); var m = new Material(from) { name = file + "_HD", hideFlags = HideFlags.HideAndDontSave };
        m.SetTexture("_BaseMap", b); m.SetTexture("_MainTex", b); m.SetTexture("_BumpMap", n); m.SetTexture("_MetallicGlossMap", p); m.SetTexture("_OcclusionMap", p); return m;
    }
    Texture2D Tex(string name)
    {
        return textures[name]; } Texture2D Decode(string name,byte[] b){ if (b.Length < 16 || b[0] != 'V' || b[1] != 'H' || b[2] != 'D' || b[3] != '1') throw new InvalidDataException("Bad file: " + name);
        int size = BitConverter.ToInt32(b, 4), mips = BitConverter.ToInt32(b, 8); bool srgb = BitConverter.ToInt32(b, 12) != 0; long need = 16; for (int i = 0; i < mips; i++) { long w = Math.Max(1, ((size >> i) + 3) / 4); need += w * w * 16; } if (b.Length != need) throw new InvalidDataException("Wrong size: " + name); var t = new Texture2D(size, size, TextureFormat.BC7, mips, !srgb); var raw = t.GetRawTextureData<byte>(); raw.CopyFrom(new ArraySegment<byte>(b, 16, b.Length - 16).ToArray());
        t.Apply(false, true); t.name = name; t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear; t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.HideAndDontSave; return t;
    }
    Mesh Read(string file)
    {
        byte[] all = PlayersCopy.PlayersGame.Mesh(dir, file, ".vhm"); if (all == null) throw new FileNotFoundException(file);
        using (var r = new BinaryReader(new MemoryStream(all)))
        {
            if (new string(r.ReadChars(4)) != "VHM2") throw new InvalidDataException("Bad file: " + file); int nv = r.ReadInt32(); var count = new int[r.ReadInt32()]; for (int i = 0; i < count.Length; i++) count[i] = r.ReadInt32() * 3;
            var v = new Vector3[nv]; var n = new Vector3[nv]; var u = new Vector2[nv];
            for (int i = 0; i < nv; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); for (int i = 0; i < nv; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); for (int i = 0; i < nv; i++) u[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var m = new Mesh { name = file + "_HD", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt16, vertices = v, normals = n, uv = u, subMeshCount = count.Length };
            for (int k = 0; k < count.Length; k++) { var t = new int[count[k]]; for (int i = 0; i < t.Length; i++) t[i] = r.ReadInt32(); m.SetTriangles(t, k); }
            m.RecalculateTangents(); m.RecalculateBounds(); m.UploadMeshData(true); return m;
        }
    }
}



