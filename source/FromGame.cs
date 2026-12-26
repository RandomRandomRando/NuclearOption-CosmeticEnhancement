// Builds the finished pictures and meshes on the player's own PC, from the player's own copy of the game.
// Pictures (.own): a tone table and sharpness factors for the player's own picture, our small variations where the game's picture is plain, and our own lines, letters and
// repainted places. Meshes (.mrc): our own corners, and pointers for every corner that is the game's or lies on one of its surfaces.
// This code was written for this mod and holds no code of the game or of another mod. No Unity types in this file, so it can be tested on its own.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;

namespace PlayersCopy
{
    public sealed class GameMesh { public float[] p, n, u; public byte[] c; public int[] t; }

    public static class FromGame
    {
        // ---------------------------------------------------------------------------------------- meshes
        public static byte[] Mesh(byte[] f, Func<string, GameMesh> find)
        {
            if (f.Length < 24 || f[0] != 'M' || f[1] != 'R' || f[2] != 'C' || f[3] != '2') throw new InvalidDataException("not a mesh recipe");
            int ns = I(f, 4), nv = I(f, 8), nt = I(f, 12), at = I(f, 16), o = 24; bool col = I(f, 20) != 0; var src = new GameMesh[ns]; var m = new double[ns][];
            for (int s = 0; s < ns; s++)
            {
                int l = I(f, o); string name = Encoding.UTF8.GetString(f, o + 4, l); o += 4 + l; m[s] = new double[12]; for (int i = 0; i < 12; i++) m[s][i] = BitConverter.ToDouble(f, o + 8 * i); o += 96; int tris = I(f, o); o += 4;
                int bar = name.LastIndexOf('|'), corners = int.Parse(name.Substring(bar + 1)); src[s] = find(name); if (src[s] == null) throw new InvalidDataException("the game has no mesh " + name);
                if (src[s].p.Length != corners * 3 || src[s].t.Length != tris * 3) throw new InvalidDataException("the game's mesh " + name + " has changed");
            }
            int size = I(f, o), body = I(f, o + 4); byte[] b = Inflate(f, o + 8, f.Length - o - 8, body); int a = 0, aFlag = nv, aIdx = 2 * nv, aTs = 6 * nv, aTr = 6 * nv + nt, aWt = 6 * nv + 5 * nt, aOut = 14 * nv + 5 * nt; if (aOut + size != body) throw new InvalidDataException("bad recipe");
            var r = new byte[size]; Buffer.BlockCopy(b, aOut, r, 0, size); int pn = at + 12 * nv, pu = at + 24 * nv, pc = at + 32 * nv, pt = size - 12 * nt; var first = new int[ns][]; for (int s = 0; s < ns; s++) { first[s] = new int[src[s].p.Length / 3]; for (int i = 0; i < first[s].Length; i++) first[s][i] = -1; }
            for (int i = 0; i < nv; i++)
            {
                int s = (sbyte)b[a + i]; if (s < 0) continue; int fl = b[aFlag + i], k = I(b, aIdx + 4 * i); GameMesh g = src[s]; double[] q = m[s];
                if ((fl & 16) != 0)      // lies on one of the game's surfaces: triangle k, shares of its corners
                {
                    double w1 = BitConverter.ToSingle(b, aWt + 8 * i), w2 = BitConverter.ToSingle(b, aWt + 8 * i + 4), w0 = 1 - w1 - w2; int ka = g.t[3 * k], kb = g.t[3 * k + 1], kc = g.t[3 * k + 2]; double sx = w0 * g.p[3 * ka] + w1 * g.p[3 * kb] + w2 * g.p[3 * kc], sy = w0 * g.p[3 * ka + 1] + w1 * g.p[3 * kb + 1] + w2 * g.p[3 * kc + 1], sz = w0 * g.p[3 * ka + 2] + w1 * g.p[3 * kb + 2] + w2 * g.p[3 * kc + 2];
                    for (int j = 0; j < 3; j++) F(r, at + 12 * i + 4 * j, (float)(q[4 * j] * sx + q[4 * j + 1] * sy + q[4 * j + 2] * sz + q[4 * j + 3]));
                    if ((fl & 2) != 0) { sx = w0 * g.n[3 * ka] + w1 * g.n[3 * kb] + w2 * g.n[3 * kc]; sy = w0 * g.n[3 * ka + 1] + w1 * g.n[3 * kb + 1] + w2 * g.n[3 * kc + 1]; sz = w0 * g.n[3 * ka + 2] + w1 * g.n[3 * kb + 2] + w2 * g.n[3 * kc + 2]; double l = (Math.Sqrt(sx * sx + sy * sy + sz * sz) + 1e-12) * Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2]); for (int j = 0; j < 3; j++) F(r, pn + 12 * i + 4 * j, (float)((q[4 * j] * sx + q[4 * j + 1] * sy + q[4 * j + 2] * sz) / l)); }
                    if ((fl & 4) != 0) for (int j = 0; j < 2; j++) F(r, pu + 8 * i + 4 * j, (float)(w0 * g.u[2 * ka + j] + w1 * g.u[2 * kb + j] + w2 * g.u[2 * kc + j]));
                    continue;
                }
                if (first[s][k] < 0) first[s][k] = i; double zoom = Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2]); if (Math.Abs(zoom - 1) < 1e-6) zoom = 1;
                double x = g.p[3 * k], y = g.p[3 * k + 1], z = g.p[3 * k + 2]; F(r, at + 12 * i, (float)(q[0] * x + q[1] * y + q[2] * z + q[3])); F(r, at + 12 * i + 4, (float)(q[4] * x + q[5] * y + q[6] * z + q[7])); F(r, at + 12 * i + 8, (float)(q[8] * x + q[9] * y + q[10] * z + q[11]));
                if ((fl & 2) != 0) { x = g.n[3 * k] / zoom; y = g.n[3 * k + 1] / zoom; z = g.n[3 * k + 2] / zoom; F(r, pn + 12 * i, (float)(q[0] * x + q[1] * y + q[2] * z)); F(r, pn + 12 * i + 4, (float)(q[4] * x + q[5] * y + q[6] * z)); F(r, pn + 12 * i + 8, (float)(q[8] * x + q[9] * y + q[10] * z)); }
                if ((fl & 4) != 0) { F(r, pu + 8 * i, g.u[2 * k]); F(r, pu + 8 * i + 4, g.u[2 * k + 1]); }
                if (col && (fl & 8) != 0) for (int j = 0; j < 4; j++) r[pc + 4 * i + j] = g.c[4 * k + j];
            }
            for (int i = 0; i < nt; i++) { int k = I(b, aTr + 4 * i); if (k < 0) continue; int s = b[aTs + i] & 31, turn = b[aTs + i] >> 5; for (int j = 0; j < 3; j++) { int at3 = turn == 1 ? 2 - j : turn == 2 ? (3 - j) % 3 : turn == 3 ? (j == 2 ? 2 : 1 - j) : j, v = first[s][src[s].t[3 * k + at3]]; if (v < 0) throw new InvalidDataException("bad triangle"); W(r, pt + 12 * i + 4 * j, v); } }
            return r;
        }

        // ---------------------------------------------------------------------------------------- pictures
        // 192 yes/no answers about the game's picture that a file was made for (is this eighth brighter than the middle?): how many differ now
        public static int Unlike(byte[] own, byte[] game, int gw)
        {
            int e = 0, b = gw / 8, bh = game.Length / 4 / gw / 8, st = Math.Min(b, bh) >= 128 ? 4 : 1; var v = new double[3][]; for (int c = 0; c < 3; c++) v[c] = new double[64];
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) { long r = 0, g = 0, l = 0; int n = 0; for (int j = 0; j < bh; j += st) for (int i = 0; i < b; i += st) { int a = ((y * bh + j) * gw + x * b + i) * 4; r += game[a]; g += game[a + 1]; l += game[a + 2]; n++; } int k = y * 8 + x; v[0][k] = (double)r / n; v[1][k] = (double)g / n; v[2][k] = (double)l / n; }
            for (int c = 0; c < 3; c++) { var q = (double[])v[c].Clone(); Array.Sort(q); double mid = (q[31] + q[32]) / 2; for (int k = 0; k < 64; k++) if (Math.Abs(v[c][k] - mid) > 1.5 && (v[c][k] > mid ? 1 : 0) != own[36 + 3 * k + c]) e++; }
            return e;
        }
        public static int SourceWidth(byte[] own) { return I(own, 4) / (I(own, 8) & 65535); }
        public static int SourceHeight(byte[] own) { int k = I(own, 8), y = k >> 16; return I(own, 4) / (y == 0 ? k : y); }

        // own: our file. game: the game's picture, 4 bytes a pixel, bottom row first. Writes a finished .vhd.
        public static void Paint(byte[] own, byte[] game, int gw, string file, int threads)
        {
            if (own.Length < 1316 || own[0] != 'O' || own[1] != 'W' || own[2] != 'N' || own[3] != '3') throw new InvalidDataException("not one of our pictures");
            int w = I(own, 4), k = I(own, 8) & 65535, ky = I(own, 8) >> 16, mips = I(own, 12), srgb = I(own, 16), type = I(own, 20), st = I(own, 24), n = I(own, 28); if (ky == 0) ky = k; int gh = w / ky; if (gw * k != w || game.Length != gw * gh * 4) throw new InvalidDataException("the game's picture has another size");
            var po = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threads) }; var off = new int[n]; for (int i = 0, o = 36 + 256 + 1024; i < n; i++) { off[i] = o; o += 12 + I(own, o) + I(own, o + 4); }
            // the player's own picture through our tone table: one curve for each channel
            var toned = new byte[game.Length]; for (int i = 0; i < game.Length; i++) toned[i] = own[292 + (i & 3) * 256 + game[i]]; game = toned;
            // for a relief picture: how strong the strongest line around each point is, kept in the unused blue. With it a soft line can be drawn thin again
            if (type == 1) { var g2 = game; Parallel.For(0, gh, po, y => { for (int x = 0; x < gw; x++) { double m = 0; for (int j = -1; j < 2; j++) for (int i = -1; i < 2; i++) { int p = (C(y + j, gh) * gw + C(x + i, gw)) * 4; double u = g2[p + 1] - 128, v = g2[p + 3] - 128; m = Math.Max(m, u * u + v * v); } g2[(y * gw + x) * 4 + 2] = (byte)Math.Min(255, Math.Sqrt(m) + .5); } }); }
            var top = new byte[w * w]; var half = new byte[(w / 2) * (w / 2) * 4]; float[] wa = Kernel(k, false), wb = Kernel(k, true), va = Kernel(ky, false), vb = Kernel(ky, true);
            Parallel.For(0, n, po, i => Strip(own, off[i], game, gw, gh, w, k, ky, type, st, i, wa, wb, va, vb, top, half));
            string tmp = file + ".part"; using (var fs = File.Create(tmp))
            {
                fs.Write(Encoding.ASCII.GetBytes("VHD1"), 0, 4); foreach (int v in new[] { w, mips, srgb }) fs.Write(BitConverter.GetBytes(v), 0, 4); fs.Write(top, 0, top.Length); top = null; byte[] cur = half; int s = w / 2;
                for (int l = 1; l < mips; l++)
                {
                    if (s >= 4)
                    {
                        var bl = new byte[s * s]; int cs = s; byte[] cp = cur; Parallel.For(0, s / 4, po, by => { var px = new float[64]; var e = new Coder(); for (int bx = 0; bx < cs / 4; bx++) { for (int y = 0; y < 4; y++) for (int x = 0; x < 16; x++) px[y * 16 + x] = cp[((by * 4 + y) * cs + bx * 4) * 4 + x]; e.Encode(px, type != 0, bl, (by * (cs / 4) + bx) * 16); } });
                        fs.Write(bl, 0, bl.Length);
                    }
                    else { var px = new float[64]; for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) for (int c = 0; c < 4; c++) px[(y * 4 + x) * 4 + c] = cur[((y * s / 4) * s + x * s / 4) * 4 + c]; var bl = new byte[16]; new Coder().Encode(px, type != 0, bl, 0); fs.Write(bl, 0, 16); }
                    if (s > 1) { cur = Halve(cur, s); s /= 2; }
                }
            }
            if (File.Exists(file)) File.Delete(file); File.Move(tmp, file);
        }

        static float[] Kernel(int k, bool sharp)
        {
            var r = new float[k * 4]; for (int i = 0; i < k; i++) { float f = (i + .5f) / k - .5f; if (f < 0) f += 1; float a = f * f, b = a * f; if (sharp) { r[4 * i] = -.5f * f + a - .5f * b; r[4 * i + 1] = 1 - 2.5f * a + 1.5f * b; r[4 * i + 2] = .5f * f + 2 * a - 1.5f * b; r[4 * i + 3] = -.5f * a + .5f * b; } else { float g = 1 - f; r[4 * i] = g * g * g / 6; r[4 * i + 1] = (3 * b - 6 * a + 4) / 6; r[4 * i + 2] = (-3 * b + 3 * a + 3 * f + 1) / 6; r[4 * i + 3] = b / 6; } } return r;
        }
        static byte[] Halve(byte[] a, int s) { int h = s / 2; var r = new byte[h * h * 4]; for (int y = 0; y < h; y++) for (int x = 0; x < h; x++) for (int c = 0; c < 4; c++) { int p = (2 * y * s + 2 * x) * 4 + c; r[(y * h + x) * 4 + c] = (byte)((a[p] + a[p + 4] + a[p + 4 * s] + a[p + 4 * s + 4] + 2) >> 2); } return r; }

        static void Strip(byte[] own, int o, byte[] game, int gw, int gh, int w, int k, int ky, int type, int st, int strip, float[] wa, float[] wb, float[] va, float[] vb, byte[] top, byte[] half)
        {
            int zl = I(own, o), ol = I(own, o + 4), on = I(own, o + 8), bw = w / 4, bh = st / 4, bits = (bw * bh * 2 + 7) / 8, y0 = strip * st; int[] ch = type == 1 ? new[] { 1, 3 } : type >= 2 ? new[] { 0, 1, 2, 3 } : new[] { 0, 1, 2 }; int nc = ch.Length, area = w * st;
            int tw = w / 32, gains = st / 32 * tw * nc, sharp = bits, shade = bits + gains, shift = shade + gains; bits += type == 1 ? gains : gains * 4; byte[] raw = Inflate(own, o + 12, zl, bits + (type == 0 ? area + area / 2 : type == 3 ? area * 2 + area / 2 : area * nc)), ours = Inflate(own, o + 12 + zl, ol, on); var px = new byte[area * 4]; var block = new float[64]; var code = new Coder(); var dec = new byte[64]; int next = 0; var ra = new float[gw * nc]; var rb = new float[gw * nc]; var ea = new float[w * nc]; var eb = new float[w * nc]; var mode = new byte[bw]; var rp = type == 1 ? new float[gw] : null; var ep = type == 1 ? new float[w] : null; var blue = new[] { 2 };
            for (int by = 0; by < bh; by++)
            {
                bool any = false; for (int bx = 0; bx < bw; bx++) { int q = by * bw + bx; int m = raw[q >> 2] >> (6 - 2 * (q & 3)) & 3; mode[bx] = (byte)m; any |= m == 0; }
                for (int yy = 0; yy < 4; yy++)
                {
                    int ly = by * 4 + yy, gy = y0 + ly; float t = (gy + .5f) / ky - .5f; int iy = (int)Math.Floor(t), ph = gy % ky; if (any) { Rows(game, gw, gh, iy, va, ph, ch, ra); Wide(ra, gw, k, wa, nc, ea, w); Rows(game, gw, gh, iy, vb, ph, ch, rb); Wide(rb, gw, k, wb, nc, eb, w); int gr = sharp + (ly >> 5) * tw * nc; 
                        if (type == 1) { Rows(game, gw, gh, iy, va, ph, blue, rp); Wide(rp, gw, k, wa, 1, ep, w); }
                        for (int tile = 0; tile < tw; tile++)
                        {
                            int kt = gr + tile * nc, x0 = tile * 32, x1 = x0 + 32;
                            if (type == 1 && raw[kt] >= 128) { float gain = (raw[kt] - 128) * 0.03125f, power = raw[kt + 1] * 0.0625f; for (int x = x0; x < x1; x++) { int i = x * 2; float u = ea[i] - 128, v = ea[i + 1] - 128, m = (float)Math.Sqrt(u * u + v * v), a = m < .25f ? 0 : gain * (float)Math.Pow(m / (ep[x] + 2), power); ea[i] = 128 + u * a; ea[i + 1] = 128 + v * a; } }
                            else for (int x = x0; x < x1; x++) for (int c = 0; c < nc; c++) { int i = x * nc + c; ea[i] += (eb[i] - ea[i]) * raw[kt + c] * 0.03125f; }
                            if (type != 1) for (int c = 0; c < nc; c++) { int kc = (ly >> 5) * tw * nc + tile * nc + c; float mul = raw[shade + kc] * 0.015625f, add = BitConverter.ToInt16(raw, shift + 2 * kc) + 128f; for (int x = x0; x < x1; x++) { int i = x * nc + c; float v = 0, u = ea[i]; v = (u - 128) * mul + add; ea[i] = v < 0 ? 0 : v > 255 ? 255 : v; } }
                        } }
                    int row = ly * w, pr = row * 4;
                    for (int bx = 0; bx < bw; bx++)
                    {
                        if (mode[bx] == 2) continue; float[] e = ea;
                        for (int x = bx * 4; x < bx * 4 + 4; x++)
                        {
                            int d = pr + x * 4, i = row + x, s = x * nc;
                            if (type == 0 || type == 3) { int h = (ly >> 1) * (w / 2) + (x >> 1); float Y = (sbyte)raw[bits + i] * 2f, co = (sbyte)raw[bits + area + h] * 4f, cg = (sbyte)raw[bits + area + area / 4 + h] * 4f; px[d] = B(e[s] + Y - cg / 2 + co / 2); px[d + 1] = B(e[s + 1] + Y + cg / 2); px[d + 2] = B(e[s + 2] + Y - cg / 2 - co / 2); px[d + 3] = type == 0 ? (byte)255 : B(e[s + 3] + (sbyte)raw[bits + area + area / 2 + i] * 2f); }
                            else if (nc == 2) { byte g = B(e[s] + (sbyte)raw[bits + i] * 2f); px[d] = 255; px[d + 1] = px[d + 2] = g; px[d + 3] = B(e[s + 1] + (sbyte)raw[bits + area + i] * 2f); }
                            else for (int c = 0; c < 4; c++) px[d + c] = B(e[s + c] + (sbyte)raw[bits + c * area + i] * 2f);
                        }
                    }
                }
                for (int bx = 0; bx < bw; bx++)
                {
                    int at = ((y0 / 4 + by) * bw + bx) * 16, d = (by * 4 * w + bx * 4) * 4;
                    if (mode[bx] == 2) { Buffer.BlockCopy(ours, next, top, at, 16); Decode(ours, next, dec); next += 16; for (int y = 0; y < 4; y++) Buffer.BlockCopy(dec, y * 16, px, d + y * w * 4, 16); }
                    else { for (int y = 0; y < 4; y++) for (int x = 0; x < 16; x++) block[y * 16 + x] = px[d + y * w * 4 + x]; code.Encode(block, type != 0, top, at); }
                }
            }
            int hw = w / 2; for (int y = 0; y < st / 2; y++) for (int x = 0; x < hw; x++) for (int c = 0; c < 4; c++) { int p = (2 * y * w + 2 * x) * 4 + c; half[((y0 / 2 + y) * hw + x) * 4 + c] = (byte)((px[p] + px[p + 4] + px[p + 4 * w] + px[p + 4 * w + 4] + 2) >> 2); }
        }
        static void Rows(byte[] g, int gw, int gh, int iy, float[] wt, int ph, int[] ch, float[] r)
        {
            int nc = ch.Length; float a = wt[4 * ph], b = wt[4 * ph + 1], c = wt[4 * ph + 2], d = wt[4 * ph + 3]; int y0 = C(iy - 1, gh) * gw * 4, y1 = C(iy, gh) * gw * 4, y2 = C(iy + 1, gh) * gw * 4, y3 = C(iy + 2, gh) * gw * 4;
            for (int j = 0; j < nc; j++) { int q = ch[j]; for (int x = 0; x < gw; x++) { int p = x * 4 + q; r[x * nc + j] = a * g[y0 + p] + b * g[y1 + p] + c * g[y2 + p] + d * g[y3 + p]; } }
        }
        static void Wide(float[] r, int gw, int k, float[] wt, int nc, float[] e, int w)
        {
            for (int x = 0; x < w; x++) { int ix = (int)Math.Floor((x + .5f) / k - .5f), ph = (x % k) * 4; int a = C(ix - 1, gw) * nc, b = C(ix, gw) * nc, c = C(ix + 1, gw) * nc, d = C(ix + 2, gw) * nc; float p = wt[ph], q = wt[ph + 1], s = wt[ph + 2], t = wt[ph + 3]; for (int j = 0; j < nc; j++) e[x * nc + j] = p * r[a + j] + q * r[b + j] + s * r[c + j] + t * r[d + j]; }
        }
        static int C(int i, int n) { return i < 0 ? 0 : i >= n ? n - 1 : i; }
        static byte B(float v) { return v <= 0 ? (byte)0 : v >= 254.5f ? (byte)255 : (byte)(v + .5f); }

        // ---------------------------------------------------------------------------------------- the BC7 picture format (public specification)
        static readonly int[] W2 = { 0, 21, 43, 64 }, W3 = { 0, 9, 18, 27, 37, 46, 55, 64 }, W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };
        static readonly int[] Parts = { 0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80, 0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000, 0xF710, 0x8E, 0x7100, 0x8CE, 0x8C, 0x7310, 0x3100, 0x8CCE, 0x88C, 0x3110, 0x6666, 0x366C, 0x17E8, 0xFF0, 0x718E, 0x399C, 0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A, 0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x660, 0x272, 0x4E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C, 0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0xFCC, 0x7744, 0xEE22 };
        static readonly int[] Fix = { 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2, 15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15 };

        struct Bits
        {
            ulong a, b; int at; public Bits(byte[] f, int o) { a = BitConverter.ToUInt64(f, o); b = BitConverter.ToUInt64(f, o + 8); at = 0; }
            public int Get(int n) { if (n == 0) return 0; ulong v = at >= 64 ? b >> (at - 64) : at == 0 ? a : (a >> at) | (b << (64 - at)); at += n; return (int)(v & ((1UL << n) - 1)); }
        }
        public static void Decode(byte[] f, int o, byte[] r)
        {
            int m = 0; while (m < 8 && (f[o] >> m & 1) == 0) m++; var s = new Bits(f, o); s.Get(m + 1); var e = new int[4, 4];
            if (m == 6)
            {
                for (int c = 0; c < 4; c++) for (int i = 0; i < 2; i++) e[i, c] = s.Get(7) << 1; int p0 = s.Get(1), p1 = s.Get(1); for (int c = 0; c < 4; c++) { e[0, c] |= p0; e[1, c] |= p1; }
                for (int i = 0; i < 16; i++) { int w = W4[s.Get(i == 0 ? 3 : 4)]; for (int c = 0; c < 4; c++) r[i * 4 + c] = (byte)(((64 - w) * e[0, c] + w * e[1, c] + 32) >> 6); }
            }
            else if (m == 5)
            {
                int rot = s.Get(2); for (int c = 0; c < 3; c++) for (int i = 0; i < 2; i++) { int v = s.Get(7); e[i, c] = v << 1 | v >> 6; } e[0, 3] = s.Get(8); e[1, 3] = s.Get(8);
                for (int i = 0; i < 16; i++) { int w = W2[s.Get(i == 0 ? 1 : 2)]; for (int c = 0; c < 3; c++) r[i * 4 + c] = (byte)(((64 - w) * e[0, c] + w * e[1, c] + 32) >> 6); }
                for (int i = 0; i < 16; i++) { int w = W2[s.Get(i == 0 ? 1 : 2)]; r[i * 4 + 3] = (byte)(((64 - w) * e[0, 3] + w * e[1, 3] + 32) >> 6); }
                if (rot != 0) for (int i = 0; i < 16; i++) { byte t = r[i * 4 + 3]; r[i * 4 + 3] = r[i * 4 + rot - 1]; r[i * 4 + rot - 1] = t; }
            }
            else if (m == 1 || m == 7)
            {
                int part = s.Get(6), nc = m == 1 ? 3 : 4, eb = m == 1 ? 6 : 5; for (int c = 0; c < nc; c++) for (int i = 0; i < 4; i++) e[i, c] = s.Get(eb); var p = new int[4]; if (m == 1) { p[0] = p[1] = s.Get(1); p[2] = p[3] = s.Get(1); } else for (int i = 0; i < 4; i++) p[i] = s.Get(1);
                for (int i = 0; i < 4; i++) for (int c = 0; c < 4; c++) { if (c >= nc) { e[i, c] = 255; continue; } int v = e[i, c] << 1 | p[i]; e[i, c] = m == 1 ? v << 1 | v >> 6 : v << 2 | v >> 4; }
                int ib = m == 1 ? 3 : 2; int[] tab = m == 1 ? W3 : W2; for (int i = 0; i < 16; i++) { int q = Parts[part] >> i & 1, w = tab[s.Get(i == 0 || i == Fix[part] ? ib - 1 : ib)]; for (int c = 0; c < 4; c++) r[i * 4 + c] = (byte)(((64 - w) * e[2 * q, c] + w * e[2 * q + 1, c] + 32) >> 6); }
            }
            else throw new InvalidDataException("picture block of kind " + m);
        }

        // writes one 4 x 4 block, one straight line of colours (kind 6), or colour and alpha apart (kind 5) where that is better
        sealed class Coder
        {
            readonly float[] mean = new float[4], ax = new float[4], ea = new float[4], eb = new float[4], cov = new float[16], t4 = new float[4]; readonly int[] q0 = new int[4], q1 = new int[4], b0 = new int[4], b1 = new int[4], ix = new int[16], bx = new int[16]; ulong lo, hi; int at;
            void Put(int v, int n) { ulong u = (ulong)(uint)v; if (at < 64) { lo |= u << at; if (at + n > 64) hi |= u >> (64 - at); } else hi |= u << (at - 64); at += n; }
            public void Encode(float[] p, bool alpha, byte[] f, int o)
            {
                float best = Line(p, alpha); lo = hi = 0; at = 0;
                if (alpha && best > 24) { float five = Apart(p, best); if (five < best) { Store(f, o); return; } lo = hi = 0; at = 0; }
                if ((bx[0] & 8) != 0) { for (int c = 0; c < 4; c++) { int v = b0[c]; b0[c] = b1[c]; b1[c] = v; } for (int i = 0; i < 16; i++) bx[i] = 15 - bx[i]; }
                Put(64, 7); for (int c = 0; c < 4; c++) { Put(b0[c] >> 1, 7); Put(b1[c] >> 1, 7); } Put(b0[0] & 1, 1); Put(b1[0] & 1, 1); for (int i = 0; i < 16; i++) Put(bx[i], i == 0 ? 3 : 4); Store(f, o);
            }
            void Store(byte[] f, int o) { for (int i = 0; i < 8; i++) { f[o + i] = (byte)(lo >> (8 * i)); f[o + 8 + i] = (byte)(hi >> (8 * i)); } }

            float Line(float[] p, bool alpha)
            {
                int nc = alpha ? 4 : 3; for (int c = 0; c < 4; c++) { float s = 0; for (int i = 0; i < 16; i++) s += p[i * 4 + c]; mean[c] = s / 16; }
                for (int a = 0; a < nc; a++) for (int b = a; b < nc; b++) { float s = 0; for (int i = 0; i < 16; i++) s += (p[i * 4 + a] - mean[a]) * (p[i * 4 + b] - mean[b]); cov[a * 4 + b] = cov[b * 4 + a] = s; }
                int big = 0; for (int c = 1; c < nc; c++) if (cov[c * 5] > cov[big * 5]) big = c; for (int c = 0; c < 4; c++) ax[c] = c < nc ? cov[big * 4 + c] : 0; float len = 0;
                for (int n = 0; n < 5; n++) { len = 0; for (int a = 0; a < nc; a++) { float s = 0; for (int b = 0; b < nc; b++) s += cov[a * 4 + b] * ax[b]; t4[a] = s; len = Math.Max(len, Math.Abs(s)); } if (len < 1e-6f) break; for (int a = 0; a < nc; a++) ax[a] = t4[a] / len; }
                float l2 = 0; for (int a = 0; a < nc; a++) l2 += ax[a] * ax[a]; float mn = 0, mx = 0; if (len >= 1e-6f && l2 > 0) { mn = 1e9f; mx = -1e9f; for (int i = 0; i < 16; i++) { float d = 0; for (int a = 0; a < nc; a++) d += (p[i * 4 + a] - mean[a]) * ax[a]; d /= l2; mn = Math.Min(mn, d); mx = Math.Max(mx, d); } }
                for (int c = 0; c < 4; c++) { ea[c] = mean[c] + (c < nc ? ax[c] * mn : 0); eb[c] = mean[c] + (c < nc ? ax[c] * mx : 0); }
                float best = 1e30f;
                for (int turn = 0; turn < 3; turn++)
                {
                    Round(ea, q0, alpha); Round(eb, q1, alpha); float e = Fit(p, alpha); if (e < best) { best = e; for (int c = 0; c < 4; c++) { b0[c] = q0[c]; b1[c] = q1[c]; } for (int i = 0; i < 16; i++) bx[i] = ix[i]; } else if (turn > 0) break; if (best < 6) break;
                    float aa = 0, ab = 0, bb = 0; for (int i = 0; i < 16; i++) { float w = W4[ix[i]] / 64f, v = 1 - w; aa += v * v; ab += v * w; bb += w * w; } float det = aa * bb - ab * ab; if (det < 1e-4f) break;
                    for (int c = 0; c < nc; c++) { float x = 0, y = 0; for (int i = 0; i < 16; i++) { float w = W4[ix[i]] / 64f; x += (1 - w) * p[i * 4 + c]; y += w * p[i * 4 + c]; } ea[c] = Lim((x * bb - y * ab) / det); eb[c] = Lim((y * aa - x * ab) / det); }
                }
                return best;
            }
            static float Lim(float v) { return v < 0 ? 0 : v > 255 ? 255 : v; }
            static void Round(float[] e, int[] q, bool alpha)
            {
                float best = 1e30f; int keep = 1; for (int pb = alpha ? 0 : 1; pb < 2; pb++) { float s = 0; for (int c = 0; c < 4; c++) { float d = Quant(e[c], pb) - e[c]; s += d * d; } if (s < best) { best = s; keep = pb; } } for (int c = 0; c < 4; c++) q[c] = Quant(e[c], keep);
            }
            static int Quant(float v, int pb) { int i = (int)Math.Floor((v - pb) / 2 + .5f); return (i < 0 ? 0 : i > 127 ? 127 : i) * 2 + pb; }
            float Fit(float[] p, bool alpha)
            {
                float d0 = q1[0] - q0[0], d1 = q1[1] - q0[1], d2 = q1[2] - q0[2], d3 = q1[3] - q0[3], l = d0 * d0 + d1 * d1 + d2 * d2 + d3 * d3, sum = 0;
                for (int i = 0; i < 16; i++)
                {
                    int o = i * 4; float t = l > 0 ? ((p[o] - q0[0]) * d0 + (p[o + 1] - q0[1]) * d1 + (p[o + 2] - q0[2]) * d2 + (p[o + 3] - q0[3]) * d3) / l : 0; int k = (int)(t * 15 + .5f); k = k < 0 ? 0 : k > 15 ? 15 : k; ix[i] = k; int w = W4[k];
                    for (int c = 0; c < 4; c++) { float d = (((64 - w) * q0[c] + w * q1[c] + 32) >> 6) - p[o + c]; sum += d * d; }
                }
                return sum;
            }
            float Apart(float[] p, float limit)
            {
                // colour along its own line, alpha on its own
                float mn3 = 1e9f, mx3 = -1e9f; for (int i = 0; i < 16; i++) { mn3 = Math.Min(mn3, p[i * 4 + 3]); mx3 = Math.Max(mx3, p[i * 4 + 3]); }
                for (int a = 0; a < 3; a++) for (int b = a; b < 3; b++) { float s = 0; for (int i = 0; i < 16; i++) s += (p[i * 4 + a] - mean[a]) * (p[i * 4 + b] - mean[b]); cov[a * 4 + b] = cov[b * 4 + a] = s; } int big = 0; for (int c = 1; c < 3; c++) if (cov[c * 5] > cov[big * 5]) big = c; for (int c = 0; c < 3; c++) ax[c] = cov[big * 4 + c]; float len = 0;
                for (int n = 0; n < 4; n++) { len = 0; for (int a = 0; a < 3; a++) { t4[a] = cov[a * 4] * ax[0] + cov[a * 4 + 1] * ax[1] + cov[a * 4 + 2] * ax[2]; len = Math.Max(len, Math.Abs(t4[a])); } if (len < 1e-6f) break; for (int a = 0; a < 3; a++) ax[a] = t4[a] / len; }
                float l2 = ax[0] * ax[0] + ax[1] * ax[1] + ax[2] * ax[2], mn = 0, mx = 0; if (len >= 1e-6f) { mn = 1e9f; mx = -1e9f; for (int i = 0; i < 16; i++) { float d = ((p[i * 4] - mean[0]) * ax[0] + (p[i * 4 + 1] - mean[1]) * ax[1] + (p[i * 4 + 2] - mean[2]) * ax[2]) / l2; mn = Math.Min(mn, d); mx = Math.Max(mx, d); } }
                var c0 = new int[4]; var c1 = new int[4]; for (int c = 0; c < 3; c++) { c0[c] = Seven(mean[c] + (len >= 1e-6f ? ax[c] * mn : 0)); c1[c] = Seven(mean[c] + (len >= 1e-6f ? ax[c] * mx : 0)); } c0[3] = (int)(mn3 + .5f); c1[3] = (int)(mx3 + .5f); var ci = new int[16]; var ai = new int[16]; float sum = 0;
                for (int i = 0; i < 16; i++)
                {
                    float b = 1e30f, g = 1e30f; for (int k = 0; k < 4; k++) { int w = W2[k]; float e = 0; for (int c = 0; c < 3; c++) { float d = (((64 - w) * X(c0[c]) + w * X(c1[c]) + 32) >> 6) - p[i * 4 + c]; e += d * d; } if (e < b) { b = e; ci[i] = k; } float h = (((64 - w) * c0[3] + w * c1[3] + 32) >> 6) - p[i * 4 + 3]; h *= h; if (h < g) { g = h; ai[i] = k; } } sum += b + g;
                }
                if (sum >= limit) return sum; if ((ci[0] & 2) != 0) { for (int c = 0; c < 3; c++) { int v = c0[c]; c0[c] = c1[c]; c1[c] = v; } for (int i = 0; i < 16; i++) ci[i] = 3 - ci[i]; } if ((ai[0] & 2) != 0) { int v = c0[3]; c0[3] = c1[3]; c1[3] = v; for (int i = 0; i < 16; i++) ai[i] = 3 - ai[i]; }
                Put(32, 6); Put(0, 2); for (int c = 0; c < 3; c++) { Put(c0[c], 7); Put(c1[c], 7); } Put(c0[3], 8); Put(c1[3], 8); for (int i = 0; i < 16; i++) Put(ci[i], i == 0 ? 1 : 2); for (int i = 0; i < 16; i++) Put(ai[i], i == 0 ? 1 : 2); return sum;
            }
            static int Seven(float v) { int i = (int)(Lim(v) * 127f / 255f + .5f); return i > 127 ? 127 : i; }
            static int X(int v) { return v << 1 | v >> 6; }
        }

        // ---------------------------------------------------------------------------------------- small things
        static int I(byte[] b, int o) { return BitConverter.ToInt32(b, o); }
        static void W(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static void F(byte[] b, int o, float v) { byte[] q = BitConverter.GetBytes(v); b[o] = q[0]; b[o + 1] = q[1]; b[o + 2] = q[2]; b[o + 3] = q[3]; }
        static byte[] Inflate(byte[] f, int o, int n, int size)
        {
            var r = new byte[size]; using (var d = new DeflateStream(new MemoryStream(f, o, n), CompressionMode.Decompress)) { int a = 0; while (a < size) { int g = d.Read(r, a, size - a); if (g <= 0) throw new InvalidDataException("a file is cut short"); a += g; } } return r;
        }
    }
}
