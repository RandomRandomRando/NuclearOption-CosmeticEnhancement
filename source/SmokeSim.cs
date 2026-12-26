using System;
using UnityEngine;

// Movement and shading of the launch smoke. Knows nothing about the game, so it can be run and measured on its own.
// Positions are metres in map space. Every puff carries its own speed and is slowed until it drifts with the wind.
public struct Puff
{
    public Vector3 p, v; public float wait, age, life, from, to, alpha, rot, spin, ground, tau, look, dust, haze, keep, fade, drag; public int launch; public Vector3 soil; public uint seed; public bool live, leaving;
    public float Size { get { float t = Mathf.Clamp01(age / life); return (Mathf.Lerp(from, to, 1f - Mathf.Exp(-age / 7f)) + (drag > 0f ? 1.5f * (1f - Mathf.Exp(-age * 6f)) : 0f)) * (1f + 0.5f * t) * (1f + haze); } }
    // Thick at first, thinning as it spreads and gone at the end of its life.
    public float Alpha { get { float t = Mathf.Clamp01(age / life), s = t * t * (3f - 2f * t); return wait > 0f ? 0f : keep * alpha * (1f - fade * (1f - Mathf.Exp(-age / 5f))) * Mathf.Clamp01(age / (drag > 0f ? 0.06f : 0.35f)) * (1f - s) / (1f + haze); } }
}

public class SmokeSim
{
    struct Jet { public Vector3 at, away; public float age; public int id; }
    public delegate bool Hit(Vector3 from, Vector3 dir, float distance, out Vector3 point, out Vector3 normal);

    const float JetTime = 1.3f, JetReach = 32f, Leave = 1.8f; const int DepthPerFrame = 50;
    public readonly Puff[] puffs; public int count; public Hit Cast; public Vector3 Wind, Sun = Vector3.up, Eye; public float SeaLevel = float.MinValue; public Vector3 Centre; public float Radius; public bool Any; public SmokeAir Air; const float Heft = 20f; public float Fine = 1f;            // more and smaller puffs from each launch, for the same amount of smoke
   
    readonly Jet[] jets = new Jet[16]; readonly float[] wide, thick; int nextJet, launches, turn, shade; float clock; System.Random dice;

    public SmokeSim(int max, int seed) { puffs = new Puff[max]; wide = new float[max]; thick = new float[max]; dice = new System.Random(seed); for (int i = 0; i < jets.Length; i++) jets[i].age = 99f; }

    float R(float a, float b) { return a + (b - a) * (float)dice.NextDouble(); }

    int Free()
    {
        int best = -1; float least = 0.02f;                // never take a puff that can still be seen
        for (int i = 0; i < puffs.Length; i++) { if (!puffs[i].live) return i; float a = puffs[i].Alpha; if (puffs[i].wait <= 0f && puffs[i].leaving && a < least) { least = a; best = i; } }
        return best;
    }

    void Add(Vector3 p, Vector3 v, float wait, float from, float to, float life, float alpha, float ground, float dust, int id)
    {
        int slot = Free(); if (slot < 0) return;
        puffs[slot] = new Puff { keep = 1f, p = p, v = v, wait = wait, from = from, to = to, life = life, alpha = alpha, ground = ground, dust = dust, rot = R(0f, 360f), spin = R(-9f, 9f), look = 1f, launch = id, seed = (uint)dice.Next(), live = true };
    }

    // muzzle: where the missile leaves the tube. forward: the way it goes. tube: length of the tube. amount: 1 = normal.
    public void Launch(Vector3 muzzle, Vector3 forward, float tube, float amount)
    {
        int id = ++launches; Vector3 rear = muzzle - forward * tube, hit, up; float ground;
        if (Cast != null && Cast(rear, -forward, 30f, out hit, out up)) ground = hit.y;
        else if (Cast != null && Cast(rear + Vector3.up * 2f, Vector3.down, 40f, out hit, out up)) { ground = hit.y; }
        else { hit = rear; up = Vector3.up; ground = rear.y - 2f; }
        Vector3 back = new Vector3(-forward.x, 0f, -forward.z); float slant = back.magnitude; if (slant > 0.01f) back /= slant;
        jets[nextJet] = new Jet { at = hit, away = back * slant, age = 0f, id = id }; nextJet = (nextJet + 1) % jets.Length;

        // a crowded sky gets fewer, bigger puffs from each launch, so the limit is not used up by the first few
        float full = Mathf.Clamp01((count / (float)puffs.Length - 0.25f) / 0.5f), few = amount * Mathf.Lerp(1f, 0.36f, full), big = Mathf.Lerp(1f, 1.38f, full);
        int blast = Mathf.RoundToInt(26 * few), low = Mathf.RoundToInt(16 * few), column = Mathf.RoundToInt(16 * few);
        for (int i = 0; i < blast; i++)                    // the exhaust hits the ground and is thrown out along it, mostly backwards
        {
            float a = R(0f, 6.2832f), wait = R(0f, 1.1f), s = R(9f, 34f) * (1f - 0.35f * wait);
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) + back * (1.15f * slant); d = d.normalized;
            Add(hit + d * R(0f, 2.5f) + Vector3.up * R(0.8f, 2f), d * s + Vector3.up * R(0f, 2.6f), wait, R(3.5f, 5.5f) * big, R(11f, 18f) * big, R(55f, 110f), R(0.50f, 0.72f), ground, R(0.1f, 0.5f), id);
        }
        for (int i = 0; i < low; i++)                      // slow smoke that wraps the launcher itself
            Add(Vector3.Lerp(rear, muzzle, R(0f, 1f)) + new Vector3(R(-2f, 2f), R(-1f, 1f), R(-2f, 2f)), new Vector3(R(-4.5f, 4.5f), R(-0.5f, 1.2f), R(-4.5f, 4.5f)), R(0.1f, 2.4f), R(3f, 5f) * big, R(10f, 16f) * big, R(55f, 100f), R(0.45f, 0.65f), ground, 0.05f, id);
        for (int i = 0; i < column; i++)                   // the start of the climb
        {
            float u = (i + R(0f, 1f)) / column, far = 48f * u;
            Add(muzzle + forward * far + new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)), -forward * R(2f, 9f), Mathf.Sqrt(u) * 1.0f, R(6f, 7.5f) * big, R(10f, 14f) * big, R(30f, 55f), R(0.28f, 0.42f), ground, 0f, id);
        }
    }

    // A burning rocket motor near something solid. Nothing here knows about launchers, sites or how many missiles there are: every picture, the exhaust jet is followed from the nozzle to whatever it strikes, at the
    // angle and distance of that moment. A free jet slows with distance (its speed falls as nozzle width over distance), widens at about a quarter of the way it has come, and where it strikes it is turned along the
    // surface: mostly onwards if it comes in flat, to all sides if it comes in square. What it tears off depends on what it hits. The smoke then belongs to the air.
    public struct Fire { public Vector3 at, colour; public float age, last, strength, reach; } public readonly Fire[] fires = new Fire[64]; public Vector3 Soil = new Vector3(0.86f, 0.72f, 0.56f); public System.Action<Vector3> Dig;          // Soil: colour of the dirt where the exhaust strikes now; Dig asks for it
    struct Source { public int id; public float owed, seen; } readonly Source[] sources = new Source[32];
    public delegate bool Struck(Vector3 from, Vector3 dir, float distance, out Vector3 point, out Vector3 normal, out bool ground); public Struck Strike;

    public void Exhaust(int id, Vector3 nozzle, Vector3 way, float thrust, float width, float amount, float dt)
    {
        int k = -1, old = 0; for (int i = 0; i < sources.Length; i++) { if (sources[i].id == id) { k = i; break; } if (sources[i].seen < sources[old].seen) old = i; } if (k < 0) { k = old; sources[k] = new Source { id = id }; fires[k].age = 99f; } sources[k].seen = clock;
        const float Reach = 55f; Vector3 hit, up; bool earth; if (Strike == null || !Strike(nozzle, way, Reach, out hit, out up, out earth)) return;
        float far = Mathf.Max(0.5f, (hit - nozzle).magnitude), core = 2400f * Mathf.Min(1f, 6.2f * width / far), near = Mathf.Clamp01(1f - far / Reach), square = Mathf.Clamp01(-Vector3.Dot(way, up)); Vector3 along = way + up * square;          // what is left of the jet's way, along the surface
        if (earth && Dig != null) Dig(hit); fires[k] = new Fire { at = hit + up * 0.8f - way * 0.6f, colour = new Vector3(1f, 0.40f, 0.10f), age = 0.05f, last = 0.30f, reach = 30f, strength = 900f * near * near * Mathf.Min(1.3f, thrust / 47000f) };
        sources[k].owed += amount * 430f * Mathf.Sqrt(thrust / 47000f) * near * dt; float wide = 0.23f * far + width; Vector3 hit2 = hit, up2 = up, along2 = along; float far2 = far; bool past = false;
        if (!earth) { Vector3 h, n; if (Cast != null && Cast(nozzle, way, Reach, out h, out n)) { past = true; hit2 = h; up2 = n; far2 = Mathf.Max(0.5f, (h - nozzle).magnitude); along2 = way + n * Mathf.Clamp01(-Vector3.Dot(way, n)); } }          // a vehicle in the way stops only part of the jet
        for (; sources[k].owed >= 1f; sources[k].owed -= 1f)
        {
            if (past && R(0f, 1f) < 0.84f) { Puffed(hit2, up2, along2, 0.23f * far2 + width, 2400f * Mathf.Min(1f, 6.2f * width / far2), Mathf.Clamp01(1f - far2 / Reach), Mathf.Clamp01(-Vector3.Dot(way, up2)), true, id); continue; }
            Puffed(hit, up, along, wide, core * (earth ? 1f : 0.18f), near, square, earth, id);
        }
    }

    // the motor itself, burning yellow-white: it lights all smoke around it, also after it has left the ground
    public void Glow(int id, Vector3 at, float thrust) { for (int i = 0; i < sources.Length; i++) if (sources[i].id == id) { fires[32 + i] = new Fire { at = at, colour = new Vector3(1f, 0.70f, 0.42f), age = 0.05f, last = 0.30f, reach = 75f, strength = 480f * Mathf.Min(1.5f, thrust / 47000f) }; return; } }

    void Puffed(Vector3 hit, Vector3 up, Vector3 along, float wide, float core, float near, float square, bool earth, int id)
    {
        {
            float a = R(0f, 6.2832f); Vector3 s1 = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized, s2 = Vector3.Cross(up, s1), d = along * 1.55f + (s1 * Mathf.Cos(a) + s2 * Mathf.Sin(a)) * R(0.04f, 0.26f + 0.60f * square); float m = Mathf.Max(0.05f, d.magnitude);
            float u = R(0f, 1f), speed = Mathf.Min(core * Mathf.Lerp(0.03f, 0.34f, u * u) * Mathf.Min(1f, m), 100f), size = R(2.6f, 4.8f) + 0.8f * wide * R(0.5f, 1f); Vector3 v = d / m * speed + up * (Mathf.Min(speed, 60f) * R(0f, 0.32f) * R(0.2f, 1f));
            Bank(hit + up * R(0.4f, 1.4f) + (s1 * R(-1f, 1f) + s2 * R(-1f, 1f)) * wide * 0.6f, v, 0f, size, size * R(1.7f, 2.6f) + 3f, R(38f, 115f), R(0.50f, 0.86f) * Mathf.Lerp(0.55f, 1f, near), 2.9f, earth ? hit.y : hit.y - 3f, earth ? R(0.35f, 0.9f) : R(0f, 0.2f), id);
        }
    }

    void Bank(Vector3 p, Vector3 v, float wait, float from, float to, float life, float alpha, float drag, float ground, float dust, int id)
    {
        int slot = Free(); if (slot < 0) return;
        puffs[slot] = new Puff { keep = 1f, p = p, v = v, wait = wait, from = from, to = to, life = life, alpha = alpha, drag = drag, fade = 0.10f, ground = ground, dust = dust, rot = R(0f, 360f), spin = R(-55f, 55f), look = 1f, launch = id, soil = Soil, seed = (uint)dice.Next(), live = true };
    }

    // One gun round. muzzle and port in map space; below = the ground, relative to the muzzle.
    // The game's guns fire about twice as fast as the real 35 mm ones, so only about every other round makes a full set of puffs.
    public void Shot(Vector3 muzzle, Vector3 port, Vector3 forward, Vector3 right, Vector3 carried, float amount, float below)
    {
        float full = Mathf.Clamp01((count / (float)puffs.Length - 0.25f) / 0.5f), few = amount * Mathf.Lerp(1f, 0.45f, full), big = Mathf.Lerp(1f, 1.3f, full), ground = muzzle.y + below; Vector3 up = Vector3.Cross(forward, right);
        if (R(0f, 1f) < 0.45f * few) Gas(muzzle + forward * R(0f, 0.4f), forward * R(8f, 34f) + (right * R(-1f, 1f) + up * R(-1f, 1f)) * 3.5f + carried * 0.4f, 0.55f, R(5f, 8.5f) * big, R(22f, 45f), R(0.42f, 0.58f), 5.5f, 0f, ground);
        if (R(0f, 1f) < 0.32f * few)                       // the muzzle head throws gas out to the sides in four lobes
        {
            float a = 0.7854f + 1.5708f * dice.Next(4) + R(-0.22f, 0.22f); Gas(muzzle, (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * R(7f, 15f) + forward * R(0f, 5f) + carried * 0.4f, 0.45f, R(4f, 7f) * big, R(18f, 38f), R(0.36f, 0.52f), 6f, 0f, ground);
        }
        if (R(0f, 1f) < 0.10f * few) Gas(port, right * (Vector3.Dot(port - muzzle, right) > 0f ? R(0.5f, 2f) : -R(0.5f, 2f)) + Vector3.up * R(0.2f, 0.9f) + carried * 0.7f, 0.35f, R(2.5f, 4.5f) * big, R(8f, 18f), R(0.12f, 0.20f), 3f, 1f, ground);   // thin haze at the breech
    }

    // Thin smoke curling out of a hot barrel.
    public void Wisp(Vector3 muzzle, Vector3 forward, Vector3 carried, float thin)
    {
        if (count > puffs.Length * 0.8f) return;
        Gas(muzzle, forward * R(0.2f, 0.9f) + Vector3.up * R(0.35f, 0.8f) + carried * 0.6f, 0.05f, R(1.1f, 2.0f), R(4f, 8f), R(0.16f, 0.26f) * Mathf.Clamp01(thin * 1.3f), 1.6f, 1f, muzzle.y - 3f);
    }

    void Gas(Vector3 p, Vector3 v, float from, float to, float life, float alpha, float drag, float pale, float ground)
    {
        int slot = Free(); if (slot < 0) return;
        puffs[slot] = new Puff { keep = 1f, p = p, v = v, from = from, to = to, life = life, alpha = alpha, ground = ground, dust = pale, fade = 0.62f, drag = drag, rot = R(0f, 360f), spin = R(-40f, 40f), look = 1f, seed = (uint)dice.Next(), live = true };
    }

    // A blast throws the smoke itself outwards, hardest close by; the smoke then drags the air along. (Air pushed evenly to all sides would only cancel out, as it cannot pile up.)
    public void Shock(Vector3 at, float speed, float reach)
    {
        for (int i = 0; i < puffs.Length; i++) { if (!puffs[i].live || puffs[i].wait > 0f) continue; Vector3 d = puffs[i].p - at; float m = d.magnitude; if (m > reach) continue; float k = 1f - m / reach; Vector3 way = m > 0.5f ? d / m : Vector3.up; way.y = Mathf.Max(way.y, -0.1f) + 0.12f; puffs[i].v += way.normalized * (speed * k * k); puffs[i].spin += ((puffs[i].seed & 1) == 0 ? 120f : -120f) * k; if (puffs[i].drag <= 0f) puffs[i].drag = 2.2f; }
    }

    // Something fast flying through: smoke is parted sideways, and some is dragged along behind it.
    public void Pass(Vector3 at, Vector3 velocity, float size, float dt)
    {
        float speed = velocity.magnitude; if (speed < 15f) return;
        Vector3 dir = velocity / speed; float reach = 10f + size * 1.8f, step = speed * dt, push = Mathf.Min(speed, 250f) * 0.16f;
        for (int i = 0; i < puffs.Length; i++)
        {
            if (!puffs[i].live || puffs[i].wait > 0f) continue;
            Vector3 d = puffs[i].p - at; float along = Vector3.Dot(d, dir), r = reach + puffs[i].Size * 0.3f;
            if (along > r * 0.4f || along < -step - r * 0.4f) continue;                                             // only what it swept past this frame
            Vector3 side = d - dir * along; float off = side.magnitude; if (off > r) continue;
            float k = 1f - off / r, near = Mathf.Clamp01((step + 0.001f) / (step + r * 0.8f)); k *= k * near;
            side = off > 0.1f ? side / off : Vector3.up;
            puffs[i].v += side * (push * k) + dir * (push * 0.7f * k); puffs[i].spin += (puffs[i].seed % 2 == 0 ? 60f : -60f) * k; puffs[i].haze = Mathf.Min(1.2f, puffs[i].haze + 0.35f * k);
        }
    }

    public void Step(float dt)
    {
        clock += dt; turn++;
        Any = false; Vector3 lo = Vector3.one * float.MaxValue, hi = -lo; int alive = 0;
        for (int j = 0; j < jets.Length; j++) jets[j].age += dt; for (int j = 0; j < fires.Length; j++) fires[j].age = Mathf.Min(99f, fires[j].age + dt);
        for (int i = 0; i < puffs.Length; i++)
        {
            if (!puffs[i].live) continue;
            Any = true; alive++;
            if (puffs[i].wait > 0f) { puffs[i].wait -= dt; thick[i] = 0f; lo = Vector3.Min(lo, puffs[i].p); hi = Vector3.Max(hi, puffs[i].p); continue; }
            Puff q = puffs[i]; q.age += dt; if (q.leaving) q.keep -= dt / Leave;
            if (q.age >= q.life || q.keep <= 0f) { puffs[i].live = false; continue; }
            float size = q.Size, floor = q.ground + size * 0.17f, above = Mathf.Max(0f, q.p.y - q.ground);
            // wind is slower near the ground, and gusts differ from place to place
            float f = (q.seed & 1023) * 0.0061f; Vector3 w = q.p * 0.045f;
            Vector3 swirl = new Vector3(Mathf.Sin(w.y * 1.7f + w.z + clock * 0.31f + f) , 0.45f * Mathf.Sin(w.x + w.z * 1.3f + clock * 0.37f + f), Mathf.Sin(w.x * 1.2f - w.y + clock * 0.27f - f));
            if (Air != null)                               // carried by the simulated air, and pushing on it in return
            {
                Vector3 blow = Air.At(q.p) + swirl * (0.30f + 0.05f * Wind.magnitude), was = q.v; float rush = (was - blow).magnitude; q.v = Vector3.Lerp(was, blow, 1f - Mathf.Exp(-(rush > 6f ? 2.9f : 4f) * dt)); if (Air.Holds(q.p)) { Air.Push(q.p, (was - q.v) * Heft + Vector3.up * (15f * Mathf.Exp(-q.age / 9f) * dt)); } q.spin += ((q.seed & 1) == 0 ? 1f : -1f) * Mathf.Min(rush, 20f) * 1.5f * dt;
            }
            Vector3 air = Wind * (0.30f + 0.70f * Mathf.Clamp01(above / 40f)) + swirl * (0.35f + 0.05f * Wind.magnitude) + Vector3.up * ((Fine > 1f ? 1.5f : 0.35f) * Mathf.Exp(-q.age / 12f) + 0.02f);           // hot smoke rises
            if (Air == null) for (int j = 0; j < jets.Length; j++)          // a newer launch blows the smoke that is already there away from its exhaust
            {
                if (jets[j].age > JetTime || jets[j].id == q.launch) continue;
                Vector3 d = q.p - jets[j].at; float r = d.magnitude; if (r > JetReach) continue;
                float k = 1f - r / JetReach, on = Mathf.Clamp01(jets[j].age / 0.1f) * (1f - jets[j].age / JetTime);
                Vector3 o = d / Mathf.Max(r, 0.5f) + jets[j].away * 0.8f; o.y = Mathf.Clamp(o.y, 0.05f, 0.30f);
                q.v += o.normalized * (75f * k * Mathf.Sqrt(k) * on * dt); q.haze = Mathf.Min(1.2f, q.haze + 0.7f * k * k * on * dt); q.spin += ((q.seed & 1) == 0 ? 70f : -70f) * k * k * on * dt;
            }
            float slow = q.v.magnitude > 4f ? (q.drag > 0f ? q.drag : 1.15f) : q.drag > 0f ? 1.1f : 0.55f; if (Air == null) q.v = Vector3.Lerp(q.v, air, 1f - Mathf.Exp(-slow * dt));
            Vector3 move = q.v * dt;
            if (Cast != null && (i + turn) % (Air != null ? 60 : 24) == 0)      // where is the ground now?
            {
                Vector3 h, n; if (Cast(q.p + Vector3.up * 3f, Vector3.down, 150f, out h, out n)) q.ground = Mathf.Max(h.y, SeaLevel); else if (SeaLevel > float.MinValue) q.ground = SeaLevel;
            }
            if (Cast != null && (i + turn) % (Air != null ? 8 : 4) == 0)       // walls and slopes: smoke runs along them, not through them
            {
                float fast = q.v.magnitude;
                if (fast > 0.8f) { Vector3 h, n; if (Cast(q.p, q.v / fast, size * 0.22f + fast * Mathf.Max(0.09f, dt * 5f), out h, out n)) { float into = Vector3.Dot(q.v, n); if (into < 0f) { q.v -= n * into; q.v += Vector3.up * (-into * 0.25f); move = q.v * dt; } } }
            }
            q.p += move;
            if (q.p.y < floor) { q.p.y = Mathf.Lerp(q.p.y, floor, 1f - Mathf.Exp(-6f * dt)); if (q.v.y < 0f) q.v.y = 0f; }
            q.rot += q.spin * dt; q.spin *= Mathf.Exp(-0.35f * dt) ; if (Mathf.Abs(q.spin) < 2f) q.spin = q.spin < 0f ? -2f : 2f;
            q.look = Mathf.Lerp(q.look, 0.30f + 0.70f * Mathf.Exp(-0.55f * q.tau), 1f - Mathf.Exp(-3f * dt));
            puffs[i] = q; wide[i] = size * 0.42f; thick[i] = q.Alpha; lo = Vector3.Min(lo, q.p); hi = Vector3.Max(hi, q.p);
        }
        count = alive; if (!Any) return;
        if (Air != null) Combine();
        Centre = (lo + hi) * 0.5f; Radius = (hi - lo).magnitude * 0.5f + 20f;
        if (Fine <= 1f) for (int n = Mathf.Min(DepthPerFrame, puffs.Length); n > 0; n--) { shade = (shade + 1) % puffs.Length; if (puffs[shade].live) puffs[shade].tau = Depth(shade); }
        Thin(dt);
    }

    // Smoke that has mixed is one cloud: two old puffs lying in each other become a single thicker, wider one. This happens everywhere, all the time, and faster where there is more smoke.
    void Combine()
    {
        float full = count / (float)puffs.Length; int tries = full < 0.45f ? ((turn & 7) == 0 ? 1 : 0) : Mathf.RoundToInt(40f * (full - 0.45f));
        for (; tries > 0; tries--)
        {
            int i = dice.Next(puffs.Length); if (!puffs[i].live || puffs[i].leaving || puffs[i].wait > 0f || puffs[i].age < 5f) continue; int best = -1; float r = puffs[i].Size * 0.24f, least = r * r, start = dice.Next(puffs.Length);
            for (int n = 0; n < 260; n++) { int j = ((int)start + n) % puffs.Length; if (j == i || !puffs[j].live || puffs[j].leaving || puffs[j].wait > 0f || puffs[j].age < 5f) continue; float d = (puffs[j].p - puffs[i].p).sqrMagnitude; if (d < least) { least = d; best = j; } }
            if (best < 0) continue; Puff a = puffs[i], b = puffs[best]; float ma = a.Alpha * a.Size, mb = b.Alpha * b.Size, k = mb / Mathf.Max(0.01f, ma + mb); if (k > 0.5f) { int s = i; i = best; best = s; Puff t = a; a = b; b = t; k = 1f - k; }
            a.v = Vector3.Lerp(a.v, b.v, k); a.dust = Mathf.Lerp(a.dust, b.dust, k); a.soil = Vector3.Lerp(a.soil, b.soil, k); a.alpha = Mathf.Min(0.94f, 1f - (1f - a.alpha) * (1f - 0.55f * b.alpha)); a.to *= 1f + 0.22f * k; a.life = Mathf.Max(a.life, Mathf.Lerp(a.life, b.life, 0.5f)); puffs[i] = a; puffs[best].leaving = true;
        }
    }

    // Near the limit, the oldest and farthest puffs are faded out early to make room, a few at a time.
    void Thin(float dt)
    {
        int gone = 0; for (int i = 0; i < puffs.Length; i++) if (puffs[i].live && puffs[i].leaving) gone++;
        int over = count - gone - (int)(puffs.Length * 0.70f);
        for (; over > 0; over--)
        {
            int best = -1; float most = 0.12f;
            for (int i = 0; i < puffs.Length; i++) { if (!puffs[i].live || puffs[i].leaving || puffs[i].wait > 0f) continue; float u = puffs[i].age / puffs[i].life + (puffs[i].p - Eye).magnitude / 4000f; if (u > most) { most = u; best = i; } }
            if (best < 0) return; puffs[best].leaving = true; if (over % 8 == 0) return;
        }
    }

    // How much smoke lies between this puff and the sun: this is what makes a thick cloud dark underneath and bright on top.
    float Depth(int i)
    {
        Vector3 p = puffs[i].p; float sum = 0f;
        for (int j = 0; j < puffs.Length; j++)
        {
            if (j == i || thick[j] < 0.01f || !puffs[j].live) continue;
            Vector3 d = puffs[j].p - p; float t = d.x * Sun.x + d.y * Sun.y + d.z * Sun.z; if (t <= 0f) continue;
            float r = wide[j], off = d.sqrMagnitude - t * t; if (off < r * r) sum += thick[j] * (1f - off / (r * r)) * Mathf.Clamp01(t / r);
        }
        return sum;
    }
}
