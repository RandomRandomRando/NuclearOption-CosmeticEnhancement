using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// AGR-18 launcher: the covers over its seven tubes. A rocket breaks its own cover, front and rear, as it leaves; reloading brings it back.
// One mesh per pod; when a rocket goes, its cover's triangles are taken out. Nothing about the rockets themselves is touched.
public class PodCovers : MonoBehaviour
{
    static readonly Vector2[] Tubes = { new Vector2(0f, 0f), new Vector2(.08f, 0f), new Vector2(.04f, .07f), new Vector2(-.04f, .07f), new Vector2(-.08f, 0f), new Vector2(-.04f, -.07f), new Vector2(.04f, -.07f) };
    static readonly AccessTools.FieldRef<MountedMissile, bool> Fired = AccessTools.FieldRefAccess<MountedMissile, bool>("fired");
    class Set { public Mesh whole; public int[][] parts; } static readonly Dictionary<string, Set> sets = new Dictionary<string, Set>(); internal static Material paint;      // the single launcher's pod hangs turned and has a shell and covers of its own
    internal static bool Has(string pod) { return sets.ContainsKey(pod); }
    readonly MountedMissile[] rounds = new MountedMissile[7]; GameObject o; MeshFilter shown; Mesh own, whole; int[][] parts; int gone;

    internal static void Prepare(string pod, Mesh covers, Material skin)
    {
        paint = skin; Vector3[] v = covers.vertices; int[] t = covers.triangles; var lists = new List<int>[7]; for (int i = 0; i < 7; i++) lists[i] = new List<int>();
        for (int i = 0; i < t.Length; i += 3) { Vector3 c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f; int k = Nearest(c); lists[k].Add(t[i]); lists[k].Add(t[i + 1]); lists[k].Add(t[i + 2]); }
        var s = new Set { whole = covers, parts = new int[7][] }; for (int i = 0; i < 7; i++) s.parts[i] = lists[i].ToArray(); sets[pod] = s;
    }
    static int Nearest(Vector2 p) { int k = 0; for (int i = 1; i < 7; i++) if ((Tubes[i] - p).sqrMagnitude < (Tubes[k] - p).sqrMagnitude) k = i; return k; }

        static Material soot;
    bool single;
    void Scorch(int mask){
        var v=new List<Vector3>(whole.vertices);var normals=new List<Vector3>(whole.normals);var uv=new List<Vector2>(whole.uv);
        var tri=new List<int>();
        for(int j=0;j<7;j++)if((mask&(1<<j))!=0){
            int start=v.Count;
            for(int i=0;i<=36;i++){
                float a=(i%36)*Mathf.PI/18f;
                float d=Mathf.Cos(Mathf.DeltaAngle((i%6)*10f, i%6>3?60:0)*Mathf.Deg2Rad);
                for(int h=0;h<2;h++){
                    float radius=(h==0?.03705f:.0388f+.00075f*Mathf.Sin(i*2.094395f+j))/d;
                    Vector2 q=Tubes[j]+radius*new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    v.Add(new Vector3(q.x,q.y,-1.235f+.1f*(single?.5f*q.x+.8660254f*q.y:q.y)));
                    normals.Add(new Vector3(single?.05f:0,single?.0866f:.1f,-1).normalized);uv.Add(Vector2.zero);
                }
                if(i>0){int k=start+2*i;tri.AddRange(new[]{k-2,k,k-1,k-1,k,k+1});}
            }
        }
        own.subMeshCount=1;own.SetVertices(v);own.SetNormals(normals);own.SetUVs(0,uv);own.subMeshCount=2;own.SetTriangles(tri,1);
    }
    void Start()
    {
        Mesh hull = GetComponent<MeshFilter>().sharedMesh; Set s; if (hull == null || !sets.TryGetValue(hull.name, out s)) { enabled = false; return; } single=hull.name.Contains("pod1"); whole = s.whole; parts = s.parts;
        foreach (MountedMissile m in GetComponentsInChildren<MountedMissile>(true)) rounds[Nearest(transform.InverseTransformPoint(m.transform.position))] = m;
        MeshRenderer body = GetComponent<MeshRenderer>(); o = new GameObject("agr18_covers"); o.layer = gameObject.layer; o.transform.SetParent(transform, false); shown = o.AddComponent<MeshFilter>(); shown.sharedMesh = whole; MeshRenderer r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = paint; if(soot==null){soot=new Material(paint);foreach(string prop in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap"})soot.SetTexture(prop,null);soot.SetColor("_BaseColor",new Color(.012f,.009f,.007f));soot.SetFloat("_Smoothness",.08f);soot.DisableKeyword("_NORMALMAP");}
        if (body != null) r.shadowCastingMode = body.shadowCastingMode;
        LODGroup g = GetComponentInParent<LODGroup>();      // drawn as far as the pod itself is
        if (g != null && body != null) { LOD[] l = g.GetLODs(); bool any = false; for (int i = 0; i < l.Length; i++) if (Array.IndexOf(l[i].renderers, body) >= 0) { Array.Resize(ref l[i].renderers, l[i].renderers.Length + 1); l[i].renderers[l[i].renderers.Length - 1] = r; any = true; } if (any) g.SetLODs(l); }
        Check(false); InvokeRepeating("Slow", .5f, .5f);      // catches anything that changes the load without firing it
    }
    void Slow() { Check(false); }
    void OnDestroy() { if (own != null) Destroy(own); }

    internal void Check(bool burst)
    {
        if (o == null) return; if (o.activeSelf != MissilesHD.on) o.SetActive(MissilesHD.on);
        int now = 0; for (int i = 0; i < 7; i++) if (rounds[i] != null && (Fired(rounds[i]) || !rounds[i].gameObject.activeSelf)) now |= 1 << i;
        if (now == gone) return; int fresh = now & ~gone; gone = now;
        if (now == 0) { shown.sharedMesh = whole; shown.GetComponent<Renderer>().sharedMaterials=new[]{paint}; return; }
        if (own == null) { own = Instantiate(whole); own.name = "agr18_covers_left"; }
        var t = new List<int>(); for (int i = 0; i < 7; i++) if ((now & 1 << i) == 0) t.AddRange(parts[i]); own.SetTriangles(t, 0, false); Scorch(now);shown.sharedMesh = own;shown.GetComponent<Renderer>().sharedMaterials=new[]{paint,soot};
        if (burst && MissilesHD.on) for (int i = 0; i < 7; i++) if ((fresh & 1 << i) != 0) PodBits.Break(transform, Tubes[i], rounds[i]);
    }

    internal static void Patch(Harmony h)
    {
        var after = new HarmonyMethod(typeof(PodCovers), nameof(After)); h.Patch(AccessTools.Method(typeof(MountedMissile), "Fire"), postfix: after); h.Patch(AccessTools.Method(typeof(MountedMissile), "Rearm"), postfix: after);
    }
    static void After(MountedMissile __instance) { try { PodCovers p = __instance.GetComponentInParent<PodCovers>(true); if (p != null) p.Check(true); } catch (Exception e) { Debug.LogException(e); } }
}

// The pieces a cover splits into: three petals each, thrown aside, gone after a second. A small fixed set is used over and over.
class PodBits : MonoBehaviour
{
    class Bit { public GameObject o; public Vector3 v, axis; public float spin, age; public bool used; }
    static PodBits it; readonly Bit[] bits = new Bit[42]; int next, alive;
    static Mesh Petal()
    {
        const float a = .0360f; float s = a / Mathf.Cos(Mathf.PI / 6f); var p = new[] { Vector3.zero, new Vector3(s * .5f, -a, 0f), new Vector3(s, 0f, 0f), new Vector3(s * .5f, a, 0f) };      // a third of the six-sided cover
        var v = new Vector3[8]; var n = new Vector3[8]; for (int i = 0; i < 4; i++) { v[i] = v[i + 4] = p[i]; n[i] = Vector3.forward; n[i + 4] = Vector3.back; }
        return new Mesh { name = "agr18_petal", vertices = v, normals = n, uv = new Vector2[8], triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 } };
    }
    internal static void Break(Transform pod, Vector2 tube, MountedMissile round)
    {
        Camera cam = Camera.main; if (cam == null || (cam.transform.position - pod.position).sqrMagnitude > 250f * 250f) return;
        if (it == null)
        {
            var host = new GameObject("agr18_bits"); host.transform.SetParent(Datum.origin, false); it = host.AddComponent<PodBits>(); Mesh m = Petal(); var mat = new Material(PodCovers.paint) { name = "agr18_petal" }; mat.SetTexture("_BaseMap", null); mat.SetTexture("_BumpMap", null); mat.SetTexture("_MetallicGlossMap", null); mat.SetTexture("_OcclusionMap", null); mat.SetColor("_BaseColor", new Color(.035f, .035f, .035f)); mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", .22f); mat.DisableKeyword("_NORMALMAP"); mat.DisableKeyword("_METALLICSPECGLOSSMAP"); mat.DisableKeyword("_METALLICGLOSSMAP");
            for (int i = 0; i < it.bits.Length; i++) { var o = new GameObject("petal"); o.transform.SetParent(host.transform, false); o.AddComponent<MeshFilter>().sharedMesh = m; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; o.SetActive(false); it.bits[i] = new Bit { o = o }; }
        }
        Rigidbody rb = pod.GetComponentInParent<Rigidbody>(); Vector3 carried = rb != null ? rb.linearVelocity : Vector3.zero;
        for (int end = 0; end < 2; end++)
            for (int k = 0; k < 3; k++)
            {
                Bit b = it.bits[it.next]; it.next = (it.next + 1) % it.bits.Length; if (!b.used) it.alive++; b.used = true; b.age = 0f; float turn = 120f * k + 90f; Vector3 side = pod.rotation * (Quaternion.Euler(0f, 0f, turn) * Vector3.right); float z = end == 0 ? .854f - 1.0f * tube.magnitude : -1.235f + .1f*(pod.GetComponent<MeshFilter>().sharedMesh.name.Contains("pod1")?.5f*tube.x+.8660254f*tube.y:tube.y);
                b.o.transform.SetPositionAndRotation(pod.TransformPoint(tube.x, tube.y, z), pod.rotation * Quaternion.Euler(0f, 0f, turn)); b.v = carried + pod.forward * (end == 0 ? UnityEngine.Random.Range(6f, 14f) : -UnityEngine.Random.Range(18f, 35f)) + side * UnityEngine.Random.Range(4f, 9f); b.axis = UnityEngine.Random.onUnitSphere; b.spin = UnityEngine.Random.Range(900f, 2400f); b.o.SetActive(true);
            }
        it.enabled = true;
    }
    void Update()
    {
        float dt = Time.deltaTime; Vector3 g = Physics.gravity;
        foreach (Bit b in bits)
        {
            if (!b.used) continue; b.age += dt; if (b.age > 1.2f) { b.used = false; b.o.SetActive(false); alive--; continue; }
            b.v += g * dt; b.v /= 1f + .045f * b.v.magnitude * dt; b.o.transform.position += b.v * dt; b.o.transform.Rotate(b.axis, b.spin * dt, Space.World);      // light plates: the air stops them quickly
        }
        if (alive <= 0) enabled = false;
    }
}


