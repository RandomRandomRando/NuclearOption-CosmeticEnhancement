using System.Threading.Tasks;
using UnityEngine;

// Light inside a cloud of smoke. The puffs are poured into a 3D grid of density; from every puff the grid is walked towards the sun and towards the sky, and what is in the way decides how much light is left.
// So a thick cloud is bright on its sunny side, blue-grey in its own shade and darkest underneath and inside, and it changes as the smoke moves. Knows nothing about the game.
public class SmokeVolume
{
    const int NX = 56, NY = 20, NZ = 56; readonly float[] grid = new float[NX * NY * NZ]; Vector3 low; float cell = 2f; readonly Vector3[] light; static readonly Vector3[] Sky = { new Vector3(0f, 1f, 0f), new Vector3(0.8f, 0.6f, 0f), new Vector3(-0.8f, 0.6f, 0f), new Vector3(0f, 0.6f, 0.8f), new Vector3(0f, 0.6f, -0.8f) };
    Task task; readonly Puff[] copy; float since; public double LastMs; public float Sunlight = 0.6f;            // share of the daylight that comes straight from the sun: 0 at night, most of it at noon
               // worked out on another thread from a copy of the puffs; the picture uses the last finished light
    public SmokeVolume(int max) { light = new Vector3[max]; copy = new Puff[max]; for (int i = 0; i < max; i++) light[i] = Vector3.one * -1f; }
    public Color Of(int i) { Vector3 l = light[i].x < 0f ? Vector3.one * 0.9f : light[i]; return new Color(l.x, l.y, l.z); }
    public void Fresh(int i) { light[i] = Vector3.one * -1f; }

    public void Step(Puff[] p, Vector3 sun, Vector3 eye, float dt)
    {
        since += dt; for (int i = 0; i < p.Length; i++) if (!p[i].live) light[i].x = -1f; if (task != null) { if (!task.IsCompleted) return; if (task.IsFaulted) throw task.Exception; task = null; } if (since < 0.045f) return; float past = since; since = 0f; System.Array.Copy(p, copy, p.Length); task = Task.Run(() => Work(copy, sun, eye, past));
    }

    void Work(Puff[] p, Vector3 sun, Vector3 eye, float dt)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew(); Pour(p); float ease = 1f - Mathf.Exp(-dt / 0.18f);
        for (int i = 0; i < p.Length; i++)
        {
            if (!p[i].live) continue; if (p[i].wait > 0f) continue; Vector3 at = p[i].p; float r = p[i].Size * 0.30f;
            float t = Walk(at + sun * r, sun, 18, 1.15f), direct = 0.60f * Mathf.Exp(-0.65f * t) + 0.40f * Mathf.Exp(-0.14f * t), open = 0f; for (int k = 0; k < Sky.Length; k++) open += Mathf.Exp(-0.55f * Walk(at + Sky[k] * r, Sky[k], 7, 1.8f)) * (k == 0 ? 0.32f : 0.17f);
            Vector3 look = at - eye; float m = look.magnitude, ahead = m > 1f ? Mathf.Clamp01(Vector3.Dot(look / m, sun)) : 0f, rim = 0.16f * ahead * ahead * ahead * Mathf.Exp(-1.1f * t);          // thin smoke in front of the sun glows
            float day = Sunlight / 0.6f, s = (0.42f * direct + rim) * day, a = (0.26f * open + 0.27f) * Mathf.Lerp(1.62f, 1f, Mathf.Clamp01(day)); var want = new Vector3(s * 1.02f + a * 0.90f, s + a * 0.98f, s * 0.965f + a * 1.14f);
            // the game's own shading of each puff is added on top: bright seen from the sunny side, dark from the other. The grid has done that already, so it is evened out
            float seen = m > 1f ? Vector3.Dot(look / m, sun) : 0f; want *= seen > 0f ? Mathf.Lerp(1f, 1f + 0.30f * day, seen) : Mathf.Lerp(1f, 1f - 0.26f * Mathf.Min(1.2f, day), -seen);
            light[i] = light[i].x < 0f ? want : Vector3.Lerp(light[i], want, ease);
        }
        LastMs = watch.Elapsed.TotalMilliseconds;
    }

    void Pour(Puff[] p)
    {
        System.Array.Clear(grid, 0, grid.Length); Vector3 lo = Vector3.one * float.MaxValue, hi = -lo; bool any = false;
        for (int i = 0; i < p.Length; i++) { if (!p[i].live || p[i].wait > 0f) continue; Vector3 r = Vector3.one * (p[i].Size * 0.45f); lo = Vector3.Min(lo, p[i].p - r); hi = Vector3.Max(hi, p[i].p + r); any = true; }
        if (!any) return; Vector3 d = hi - lo; cell = Mathf.Max(1.4f, Mathf.Max(d.x / (NX - 2), Mathf.Max(d.y / (NY - 2), d.z / (NZ - 2)))); low = lo - Vector3.one * (cell * 0.5f);
        for (int i = 0; i < p.Length; i++)
        {
            if (!p[i].live || p[i].wait > 0f) continue; float alpha = Mathf.Min(0.93f, p[i].Alpha); if (alpha < 0.01f) continue; float r = Mathf.Max(p[i].Size * 0.42f, cell * 0.75f), thick = -Mathf.Log(1f - alpha) / (1.33f * r); Vector3 q = (p[i].p - low) / cell; float g = r / cell;
            int x0 = Mathf.Max(0, (int)(q.x - g)), x1 = Mathf.Min(NX - 1, (int)(q.x + g)), y0 = Mathf.Max(0, (int)(q.y - g)), y1 = Mathf.Min(NY - 1, (int)(q.y + g)), z0 = Mathf.Max(0, (int)(q.z - g)), z1 = Mathf.Min(NZ - 1, (int)(q.z + g));
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float dx = x + 0.5f - q.x, dy = y + 0.5f - q.y, dz = z + 0.5f - q.z, u = 1f - (dx * dx + dy * dy + dz * dz) / (g * g); if (u > 0f) grid[(z * NY + y) * NX + x] += thick * u * 1.6f; }
        }
    }

    // optical depth from here in one direction: how many times over the light is dimmed
    float Walk(Vector3 from, Vector3 way, int steps, float stride)
    {
        float s = 0f, step = cell * stride; Vector3 q = (from - low) / cell, d = way * stride;
        for (int i = 0; i < steps; i++) { q += d; int x = (int)q.x, y = (int)q.y, z = (int)q.z; if (q.x < 0f || q.y < 0f || q.z < 0f || x >= NX || y >= NY || z >= NZ) break; s += grid[(z * NY + y) * NX + x]; if (s * step > 9f) break; }
        return s * step;
    }
}
