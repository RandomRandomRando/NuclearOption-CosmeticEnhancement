using System;
using System.Collections.Generic;

// Which of the R9's 180 one-shot steering motors fire, and when. No game or Unity code in here, so it can be tested on its own.
// Ports sit in 10 rings of 18, every other ring turned by half a gap, exactly as painted on the missile.
public class PortRing
{
    public const int Rows = 10, Cols = 18, Count = Rows * Cols; public const float First = 1.440f, Last = 1.790f, CoverRadius = 0.0145f;
    public const float LastSeconds = 1.0f, FinalSeconds = 0.35f, MinG = 1.8f, FullG = 18f;       // fires this long before impact, from this hard a turn, and flat out at this one (the game limits the R9 to 20 g)
    const float Gap = 0.07f, HalfWidth = 35f;                            // time between volleys (s), and how far round from the ideal side a port may sit (deg)
    public readonly bool[] Used = new bool[Count]; public int Spent;
    readonly Random dice; float wait;
    public PortRing(int seed) { dice = new Random(seed); }

    public static float Z(int port) { return First + (port / Cols) * (Last - First) / (Rows - 1); }
    public static float Angle(int port) { return (port / Cols % 2) * (180f / Cols) + (port % Cols) * (360f / Cols); }      // degrees, from +x towards +y

    // 0 = hold fire, up to 1. range: metres to the target, closing: metres per second
    public static float Effort(float range, float closing, float g)
    {
        if (!(closing > 100f) || !(range > 0f) || range > closing * LastSeconds || !(g >= 0f)) return 0f;
        if (g <= MinG) return range < closing * FinalSeconds ? 0.01f : 0f;      // the last corrections, as on the real missile: single shots even when nearly on target
        return Math.Min(1f, (g - MinG) / (FullG - MinG));
    }

    // noseX, noseY: the way the nose must swing. The ring is ahead of the balance point, so the jets point the opposite way.
    public void Step(float dt, float noseX, float noseY, float effort, List<int> fired)
    {
        fired.Clear(); wait = Math.Max(wait - dt, -Gap * 0.5f);      // carries the remainder over, so the rate is the same at any frame rate
        if (!(effort > 0f) || !(noseX * noseX + noseY * noseY > 1e-8f) || wait > 0f) return;
        wait += Gap; float aim = (float)(Math.Atan2(-noseY, -noseX) * 180.0 / Math.PI);
        for (int n = 1 + (int)(effort * 2.99f); n > 0; n--)
        {
            int best = -1; float score = 9f;
            for (int p = 0; p < Count; p++)
            {
                if (Used[p]) continue;
                float off = Math.Abs((Angle(p) - aim) % 360f); if (off > 180f) off = 360f - off;
                if (off > HalfWidth) continue;
                float s = off / HalfWidth + 0.6f * (float)dice.NextDouble(); if (s < score) { score = s; best = p; }
            }
            if (best < 0) return;                            // that side is used up
            Used[best] = true; Spent++; fired.Add(best);
        }
    }
}
