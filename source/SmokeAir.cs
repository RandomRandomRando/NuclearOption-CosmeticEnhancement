using System;
using System.Threading.Tasks;
using UnityEngine;

// The air at a launch site, simulated live on a 3D grid (216 x 63 x 216 m, 4.5 m cells). It knows nothing about launches. Whatever moves air pushes on it: rocket exhaust, blasts, rotors, the smoke's own speed and
// heat. The air is kept from piling up (it has to flow around and away), it cannot enter the ground or buildings, and all smoke is carried by it. So clouds roll into each other, part and combine by themselves.
// The heavy part runs on another thread; the picture always uses the last finished state.
public class SmokeAir
{
    public const int NX = 48, NY = 14, NZ = 48, N = NX * NY * NZ; public const float H = 4.5f; const float Mass = 1.2f * H * H * H, Tick = 0.05f;
    float[] u = new float[N], v = new float[N], w = new float[N], nu = new float[N], nv = new float[N], nw = new float[N], fx = new float[N], fy = new float[N], fz = new float[N], gx = new float[N], gy = new float[N], gz = new float[N], p = new float[N], q = new float[N], div = new float[N]; readonly bool[] solid = new bool[N]; readonly float[] height = new float[NX * NZ];
    Vector3 low; Vector3 wind, working; float clock, since; Task task; int probe, probed; bool ready; public Func<Vector3, float> Ground; public bool Ready { get { return ready; } } public double LastMs; public Vector3 Middle { get { return low + new Vector3(NX, 6f, NZ) * (H * 0.5f); } }

    static int I(int x, int y, int z) { return (z * NY + y) * NX + x; }
    Vector3 Far(int y) { float k = 0.30f + 0.70f * Mathf.Clamp01((y + 0.5f) * H / 40f); return wind * k; }
    public bool Holds(Vector3 at) { Vector3 g = (at - low) / H; return ready && g.x > 1f && g.y > -1f && g.z > 1f && g.x < NX - 1 && g.y < NY - 1 && g.z < NZ - 1; }

    public void Begin(Vector3 centre, float ground, Vector3 blowing)
    {
        if (task != null) { try { task.Wait(); } catch (Exception) { } task = null; } wind = blowing; low = new Vector3(Mathf.Round(centre.x / H - NX / 2) * H, ground - 1.5f * H, Mathf.Round(centre.z / H - NZ / 2) * H); probe = 0; probed = 0; Array.Clear(p, 0, N); Array.Clear(fx, 0, N); Array.Clear(fy, 0, N); Array.Clear(fz, 0, N); Array.Clear(solid, 0, N);
        for (int z = 0; z < NZ; z++) for (int y = 0; y < NY; y++) for (int x = 0; x < NX; x++) { Vector3 f = Far(y); int i = I(x, y, z); u[i] = f.x; v[i] = 0f; w[i] = f.z; if ((y + 0.5f) * H + low.y < ground) solid[i] = true; } for (int i = 0; i < height.Length; i++) height[i] = ground; ready = true;
    }

    // an impulse on the air, in newton seconds, shared by the eight nearest cells
    public void Push(Vector3 at, Vector3 impulse)
    {
        if (!ready) return; Vector3 g = (at - low) / H - Vector3.one * 0.5f; int x = Mathf.FloorToInt(g.x), y = Mathf.FloorToInt(g.y), z = Mathf.FloorToInt(g.z); if (y < 0) { y = 0; g.y = 0f; } if (x < 1 || z < 1 || x >= NX - 2 || y >= NY - 2 || z >= NZ - 2) return; float a = g.x - x, b = g.y - y, c = g.z - z; impulse /= Mass;
        for (int k = 0; k < 8; k++) { int i = I(x + (k & 1), y + ((k >> 1) & 1), z + (k >> 2)); float s = ((k & 1) == 1 ? a : 1f - a) * ((k & 2) == 2 ? b : 1f - b) * ((k & 4) == 4 ? c : 1f - c); fx[i] += impulse.x * s; fy[i] += impulse.y * s; fz[i] += impulse.z * s; }
    }

    // a jet: air is driven along it and drawn in from the sides by itself. thrust in newtons
    public void Jet(Vector3 from, Vector3 way, float reach, float thrust, float dt) { int n = Mathf.Max(2, (int)(reach / (H * 0.6f))); for (int i = 0; i < n; i++) { float t = (i + 0.5f) / n; Push(from + way * (reach * t), way * (thrust * dt * 2f * (1f - t) / n)); } }

    // a blast: everything is thrown outwards
    public void Blast(Vector3 at, float impulse, float reach)
    {
        int r = Mathf.CeilToInt(reach / H); for (int z = -r; z <= r; z++) for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) { Vector3 d = new Vector3(x, y, z) * H; float m = d.magnitude; if (m > reach || m < 0.1f) continue; Push(at + d, d / m * (impulse * (1f - m / reach) / (4f * r * r + 1f))); }
    }

    public Vector3 At(Vector3 at)
    {
        Vector3 g = (at - low) / H - Vector3.one * 0.5f; if (g.y < 0f) g.y = 0f; int x = (int)g.x, y = (int)g.y, z = (int)g.z; if (!ready || g.x < 0f || g.z < 0f || x >= NX - 1 || y >= NY - 1 || z >= NZ - 1) return wind * (0.30f + 0.70f * Mathf.Clamp01((at.y - low.y - 1.5f * H) / 40f)); float a = g.x - x, b = g.y - y, c = g.z - z; int i = I(x, y, z); return new Vector3(Mix(u, i, a, b, c), Mix(v, i, a, b, c), Mix(w, i, a, b, c));
    }
    static float Mix(float[] f, int i, float a, float b, float c)
    {
        const int Y = NX, Z = NX * NY; float l = (f[i] + (f[i + 1] - f[i]) * a), m = (f[i + Y] + (f[i + Y + 1] - f[i + Y]) * a), n = (f[i + Z] + (f[i + Z + 1] - f[i + Z]) * a), o = (f[i + Z + Y] + (f[i + Z + Y + 1] - f[i + Z + Y]) * a); l += (m - l) * b; n += (o - n) * b; return l + (n - l) * c;
    }

    // once a picture, on the main thread. centre: middle of the smoke
    public void Step(float dt, Vector3 blowing, Vector3 centre)
    {
        if (!ready) return; clock += dt; since = Mathf.Min(since + dt, 0.2f);
        if (task != null) { if (!task.IsCompleted) return; if (task.IsFaulted) { var e = task.Exception; task = null; ready = false; throw e; } task = null; Swap(ref u, ref nu); Swap(ref v, ref nv); Swap(ref w, ref nw); }
        wind = blowing; if (probed < NX * NZ && Ground != null) for (int n = 0; n < 160 && probed < NX * NZ; n++, probed++, probe = (probe + 1) % (NX * NZ)) Column(probe);
        Vector3 off = (centre - low) / H; int sx = (int)(off.x - NX / 2), sz = (int)(off.z - NZ / 2); if (Mathf.Abs(sx) > NX / 6 || Mathf.Abs(sz) > NZ / 6) Move(sx, sz);
        if (since < Tick) return; float step = since; since = 0f; working = wind; Swap(ref fx, ref gx); Swap(ref fy, ref gy); Swap(ref fz, ref gz); Array.Clear(fx, 0, N); Array.Clear(fy, 0, N); Array.Clear(fz, 0, N); task = Task.Run(() => Work(step));
    }
    static void Swap(ref float[] a, ref float[] b) { float[] t = a; a = b; b = t; }

    void Column(int c) { int x = c % NX, z = c / NX; float h = Ground(new Vector3(low.x + (x + 0.5f) * H, low.y + NY * H, low.z + (z + 0.5f) * H)); height[c] = h; for (int y = 0; y < NY; y++) solid[I(x, y, z)] = low.y + (y + 0.5f) * H < h; }

    void Move(int sx, int sz)
    {
        low += new Vector3(sx * H, 0f, sz * H); foreach (float[] f in new[] { u, v, w, p, fx, fy, fz }) { Array.Clear(q, 0, N); for (int z = 0; z < NZ; z++) { int a = z + sz; for (int y = 0; y < NY; y++) for (int x = 0; x < NX; x++) { int b = x + sx; q[I(x, y, z)] = a >= 0 && a < NZ && b >= 0 && b < NX ? f[I(b, y, a)] : f == u ? Far(y).x : f == w ? Far(y).z : 0f; } } Array.Copy(q, f, N); } probed = 0; probe = 0;
    }

    void Work(float dt)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew(); const int Y = NX, Z = NX * NY; float back = dt / H, calm = 1f - Mathf.Exp(-dt / 30f);
        for (int i = 0; i < N; i++) { if (solid[i]) continue; gx[i] = u[i] + Mathf.Clamp(gx[i], -45f, 45f); gy[i] = v[i] + Mathf.Clamp(gy[i], -45f, 45f); gz[i] = w[i] + Mathf.Clamp(gz[i], -45f, 45f); }
        for (int i = 0; i < N; i++) if (solid[i]) gx[i] = gy[i] = gz[i] = 0f;
        for (int z = 0; z < NZ; z++) for (int y = 0; y < NY; y++)
        {
            float k = 0.30f + 0.70f * Mathf.Clamp01((y + 0.5f) * H / 40f), wx = working.x * k, wz = working.z * k; bool rim = z == 0 || z == NZ - 1 || y == NY - 1;
            for (int x = 0; x < NX; x++)
            {
                int i = (z * NY + y) * NX + x; if (solid[i]) { nu[i] = nv[i] = nw[i] = 0f; continue; } if (rim || x == 0 || x == NX - 1) { nu[i] = wx; nv[i] = y == NY - 1 ? gy[i] : 0f; nw[i] = wz; continue; }
                float a = Mathf.Clamp(x - gx[i] * back, 0f, NX - 1.001f), b = Mathf.Clamp(y - gy[i] * back, 0f, NY - 1.001f), c = Mathf.Clamp(z - gz[i] * back, 0f, NZ - 1.001f); int xa = (int)a, ya = (int)b, za = (int)c, j = (za * NY + ya) * NX + xa; a -= xa; b -= ya; c -= za;
                nu[i] = Mix(gx, j, a, b, c); nv[i] = Mix(gy, j, a, b, c); nw[i] = Mix(gz, j, a, b, c); nu[i] += (wx - nu[i]) * calm; nv[i] -= nv[i] * calm; nw[i] += (wz - nw[i]) * calm;
            }
        }
        // no air may pile up anywhere: find the pressure that evens it out and let it push
        for (int z = 1; z < NZ - 1; z++) for (int y = 0; y < NY - 1; y++) for (int x = 1; x < NX - 1; x++) { int i = (z * NY + y) * NX + x; if (solid[i]) { div[i] = 0f; continue; } float d = y > 0 ? nv[i - Y] : 0f; div[i] = 0.5f * (nu[i + 1] - nu[i - 1] + nv[i + Y] - d + nw[i + Z] - nw[i - Z]); }
        for (int r = 0; r < 16; r++)
        {
            for (int z = 1; z < NZ - 1; z++) for (int y = 0; y < NY - 1; y++) for (int x = 1; x < NX - 1; x++)
            {
                int i = (z * NY + y) * NX + x; if (solid[i]) continue; float m = p[i];
                q[i] = ((solid[i + 1] ? m : p[i + 1]) + (solid[i - 1] ? m : p[i - 1]) + (solid[i + Y] ? m : p[i + Y]) + (y == 0 || solid[i - Y] ? m : p[i - Y]) + (solid[i + Z] ? m : p[i + Z]) + (solid[i - Z] ? m : p[i - Z]) - div[i]) / 6f;
            }
            Swap(ref p, ref q);
        }
        for (int z = 1; z < NZ - 1; z++) for (int y = 0; y < NY - 1; y++) for (int x = 1; x < NX - 1; x++)
        {
            int i = (z * NY + y) * NX + x; if (solid[i]) continue; float m = p[i]; nu[i] -= 0.5f * ((solid[i + 1] ? m : p[i + 1]) - (solid[i - 1] ? m : p[i - 1])); nv[i] -= 0.5f * ((solid[i + Y] ? m : p[i + Y]) - (y == 0 || solid[i - Y] ? m : p[i - Y])); nw[i] -= 0.5f * ((solid[i + Z] ? m : p[i + Z]) - (solid[i - Z] ? m : p[i - Z]));
            if (y == 0 || solid[i - Y]) { if (nv[i] < 0f) nv[i] = 0f; nu[i] *= 1f - 0.5f * calm; nw[i] *= 1f - 0.5f * calm; } if (solid[i + 1] && nu[i] > 0f || solid[i - 1] && nu[i] < 0f) nu[i] = 0f; if (solid[i + Z] && nw[i] > 0f || solid[i - Z] && nw[i] < 0f) nw[i] = 0f;
        }
        LastMs = watch.Elapsed.TotalMilliseconds;
    }
}
