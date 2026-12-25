// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HoldToRemind
{
    // A spot of blue light in the glass, the flash of an idea: how strong, how wide, and how long its rays are (0 to 1)
    struct Light
    {
        public float Strength, Radius, Rays;
        public Light(float strength, float radius, float rays) { Strength = strength; Radius = radius; Rays = rays; }
    }

    // Moves the light through a few states, fast at first and then slower
    class Flash
    {
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        Light[] steps = { new Light() };
        double milliseconds;

        public void Go(double time, params Light[] next)
        {
            Light start = Now;
            steps = new Light[next.Length + 1];
            steps[0] = start;
            next.CopyTo(steps, 1);
            milliseconds = Native.AnimationsOn ? time : 0;
            clock.Restart();
        }

        public bool Done { get { return clock.ElapsedMilliseconds >= milliseconds; } }

        public Light Now
        {
            get
            {
                if (Done) return steps[steps.Length - 1];
                double t = 1 - clock.Elapsed.TotalMilliseconds / milliseconds;
                double at = (1 - t * t * t) * (steps.Length - 1);
                int i = Math.Max(0, Math.Min(steps.Length - 2, (int)at));
                float k = (float)(at - i);
                Light a = steps[i], b = steps[i + 1];
                return new Light(a.Strength + (b.Strength - a.Strength) * k, a.Radius + (b.Radius - a.Radius) * k, a.Rays + (b.Rays - a.Rays) * k);
            }
        }
    }

    // Draws a sheet of glass in blue and white. Of the screen behind it only a wide blur of light and dark is left, without colours.
    static class Glass
    {
        // How much of the screen can be seen
        const float White = 0.60f, Hint = 0.8f;
        public const float Wide = 50, Near = 11;    // blurs, in units of the design
        const float Bend = 44, Band = 26;     // how the edge bends the light
        const float Shadow = 0.36f, ShadowBlur = 14, ShadowDown = 9;
        const float WashStrength = 0.32f, EdgeStrength = 0.3f, FullRim = 0.16f;
        static readonly float[] Dim = { 238, 245, 253 };    // a dark screen makes the glass only a trace bluer: it looks the same everywhere
        static readonly float[] Wash = { 126, 180, 248 }, Edge = { 127, 178, 230 }, ShadowColor = { 24, 48, 92 };

        // False when the user has turned transparency off, or needs high contrast
        public static bool Wanted
        {
            get
            {
                if (SystemInformation.HighContrast) return false;
                object on = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
                return !(on is int) || (int)on != 0;
            }
        }

        // Distance to the outline, negative inside, and the direction that points out
        static float Distance(float px, float py, float w, float h, float r, out float nx, out float ny)
        {
            float qx = Math.Abs(px) - (w / 2 - r), qy = Math.Abs(py) - (h / 2 - r);
            float sx = Math.Sign(px), sy = Math.Sign(py);
            if (qx > 0 && qy > 0)
            {
                float l = (float)Math.Sqrt(qx * qx + qy * qy);
                nx = sx * qx / l;
                ny = sy * qy / l;
                return l - r;
            }
            nx = qx > qy ? sx : 0;
            ny = qx > qy ? 0 : sy;
            return Math.Max(qx, qy) - r;
        }

        static float ShadowAt(float px, float py, float w, float h, float r, float s)
        {
            float nx, ny;
            float d = Distance(px, py - ShadowDown * s, w, h, r, out nx, out ny);
            return Shadow / (1 + (float)Math.Exp(1.7 * d / (ShadowBlur * s)));
        }

        // Lets .NET compile this code before the first window needs it
        public static void WarmUp()
        {
            Task.Factory.StartNew(delegate
            {
                using (Bitmap b = new Bitmap(64, 64))
                {
                    int[] face = Face(new Backdrop(b, 1), Point.Empty, 64, 64, 20, 1, 0);
                    Shine(face, face, 64, 64, 20, 1, new PointF(20, 20), new Light(1, 20, 1));
                    int[] shadow = ShadowOf(32, 32, 16, 1, 16);
                    Picture p = new Picture(shadow, shadow, 32, 32, 16);
                    Picture.Blend(p, p, 0.5f, 0.5f, 0.5f, new int[64 * 64], 64, 64, 30, 30, 0);
                }
            });
        }

        // Windows of the same size come again and again, and these pictures take time
        static readonly Dictionary<string, Array> kept = new Dictionary<string, Array>();

        static T Keep<T>(string name, Func<T> make) where T : class
        {
            Array found;
            lock (kept) if (kept.TryGetValue(name, out found)) return found as T;
            T made = make();
            lock (kept)
            {
                if (kept.Count >= 16) kept.Clear();
                kept[name] = made as Array;
            }
            return made;
        }

        // The window's own picture. "at" is where the window is in the picture of the screen, which can be missing. "phase" moves the washes of blue.
        public static int[] Face(Backdrop screen, Point at, int w, int h, float r, float s, float phase)
        {
            int[] result = new int[w * h];
            float dw = w / s, dh = h / s, wave = Math.Min(dw, dh * 1.6f) / 190;
            // The washes of blue are soft, so inside every fourth point is enough
            int cells = w / 4 + 2;
            float[] washes = Keep("wash " + w + " " + h + " " + s + " " + phase, delegate
            {
                float[] points = new float[cells * (h / 4 + 2)];
                Parallel.For(0, h / 4 + 2, delegate(int y) { for (int x = 0; x < cells; x++) points[y * cells + x] = WashAt((4 * x + 0.5f) / s, (4 * y + 0.5f) / s, dw, dh, wave, phase); });
                return points;
            });
            Parallel.For(0, h, delegate(int y)
            {
                float[] color = new float[3];
                for (int x = 0; x < w; x++)
                {
                    float nx, ny;
                    float d = Distance(x + 0.5f - w / 2f, y + 0.5f - h / 2f, w, h, r, out nx, out ny), e = -d / s;
                    float t = Math.Max(0, Math.Min(1, 1 - e / Band));
                    t *= t;
                    float light = 1;
                    if (screen != null)
                    {
                        float bx = at.X + x - nx * t * Bend * s, by = at.Y + y - ny * t * Bend * s, wide = screen.Far.At(bx, by);
                        light = 1 - (1 - wide) * 1.05f + Hint * Math.Max(-0.1f, Math.Min(0.1f, screen.Close.At(bx, by) - wide));
                        light = Math.Max(0, Math.Min(1, light));
                    }
                    float wash;
                    if (t > 0) wash = WashAt(x / s - nx * t * 30, y / s - ny * t * 30, dw, dh, wave, phase);
                    else
                    {
                        int p = (y >> 2) * cells + (x >> 2);
                        float fx = (x & 3) / 4f, fy = (y & 3) / 4f;
                        wash = (washes[p] * (1 - fx) + washes[p + 1] * fx) * (1 - fy) + (washes[p + cells] * (1 - fx) + washes[p + cells + 1] * fx) * fy;
                    }
                    float slope = nx * 0.55f + ny * 0.83f, lit = Math.Max(0, Math.Min(1, -slope)), low = Math.Max(0, Math.Min(1, slope));
                    float edge = e > 40 ? 0 : EdgeStrength * (float)Math.Exp(-Math.Max(0, e) / 5.5) * (0.4f + 0.6f * low);
                    float outer = e > 12 ? 0 : 0.95f * (float)Math.Exp(-Square((e - 1) / 0.9f)) * (0.5f + 0.5f * Math.Max(lit, low));
                    float second = e > 12 ? 0 : 0.8f * Math.Max((float)Math.Pow(lit, 1.2), 0.7f * low * low);
                    for (int c = 0; c < 3; c++)
                    {
                        float k = Dim[c] + (255 - Dim[c]) * light;
                        k += (255 - k) * White;
                        k += (Wash[c] - k) * wash;
                        k += (Edge[c] - k) * edge;
                        // Two bright lines along the outline; the colours separate a little
                        if (e <= 12) k += (255 - k) * Math.Min(1, outer + second * (float)Math.Exp(-Square((e - 5.5f - 0.6f * (c - 1)) / 1.3f)));
                        color[c] = k;
                    }
                    float cover = Math.Max(0, Math.Min(1, 0.5f - d));
                    if (cover < 1 && screen != null)
                    {
                        int behind = screen.Pixel(at.X + x, at.Y + y);
                        float shadow = ShadowAt(x + 0.5f - w / 2f, y + 0.5f - h / 2f, w, h, r, s);
                        for (int c = 0; c < 3; c++)
                        {
                            float b = behind >> (16 - 8 * c) & 255;
                            b += (ShadowColor[c] - b) * shadow;
                            color[c] = b + (color[c] - b) * cover;
                        }
                    }
                    result[y * w + x] = 255 << 24 | (int)(color[0] + 0.5f) << 16 | (int)(color[1] + 0.5f) << 8 | (int)(color[2] + 0.5f);
                }
            });
            return result;
        }

        // Uneven washes of blue that run into the white, denser low down and at the sides
        static float WashAt(float px, float py, float dw, float dh, float wave, float phase)
        {
            double u = px / (95 * wave) + 0.9 * Math.Sin(py / (70 * wave) + phase), v = py / (60 * wave) + 0.8 * Math.Sin(px / (120 * wave) + phase * 1.7);
            double n = 0.5 + 0.5 * Math.Sin(u + phase) * Math.Cos(v * 0.8 + 0.6 * Math.Sin(u * 0.7));
            float down = Math.Max(0, Math.Min(1, py / dh)), across = Math.Max(0, Math.Min(1, px / dw));
            return WashStrength * (float)(Math.Pow(Math.Max(0, n), 1.6) * (0.12 + 0.30 * Math.Pow(down, 1.5) + 0.16 * Math.Abs(across - 0.45)));
        }

        static float Square(float v) { return v * v; }

        // Mixes the light into the finished glass. It is a mix and not a sum, or it would not show on white.
        public static void Shine(int[] face, int[] result, int w, int h, float r, float s, PointF at, Light light)
        {
            const int Steps = 256;      // the curves below, for a distance of 0 to 4 radii
            float[] halo = new float[Steps + 1], core = new float[Steps + 1], far = new float[Steps + 1];
            for (int i = 0; i < Steps; i++)
            {
                double q = i * 4.0 / Steps;
                halo[i] = light.Strength * (float)Math.Exp(-1.6 * Math.Pow(q, 1.25));
                core[i] = Math.Min(1, 1.2f * light.Strength) * (float)Math.Exp(-17.64 * q * q);
                far[i] = 0.55f * Math.Min(1, light.Strength / FullRim) * (float)Math.Exp(-0.3025 * q * q);
            }
            float scale = Steps / (4 * Math.Max(1, light.Radius * s)), near = 5 * s;
            Parallel.For(0, h, delegate(int y)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = face[y * w + x];
                    float dx = x + 0.5f - at.X * s, dy = y + 0.5f - at.Y * s;
                    int i = Math.Min(Steps, (int)(Math.Sqrt(dx * dx + dy * dy) * scale));
                    float tint = halo[i], white = core[i];
                    float px = Math.Abs(x + 0.5f - w / 2f), py = Math.Abs(y + 0.5f - h / 2f);
                    if (far[i] > 0.004f && (px > w / 2f - near || py > h / 2f - near || px > w / 2f - r && py > h / 2f - r))
                    {
                        float nx, ny;
                        float d = Distance(x + 0.5f - w / 2f, y + 0.5f - h / 2f, w, h, r, out nx, out ny);
                        float rim = (d + s) / (1.6f * s);
                        tint += (1 - tint) * far[i] * (float)Math.Exp(-rim * rim);
                        float cover = Math.Max(0, Math.Min(1, 0.5f - d));
                        tint *= cover;
                        white *= cover;
                    }
                    if (tint < 0.004f && white < 0.004f) { result[y * w + x] = p; continue; }
                    float red = p >> 16 & 255, green = p >> 8 & 255, blue = p & 255;
                    red += (104 - red) * tint;
                    green += (176 - green) * tint;
                    blue += (255 - blue) * tint;
                    red += (250 - red) * white;
                    green += (253 - green) * white;
                    blue += (255 - blue) * white;
                    result[y * w + x] = 255 << 24 | (int)red << 16 | (int)green << 8 | (int)blue;
                }
            });
        }

        // How much of every pixel is inside the outline, 0 to 1
        public static float[] Cover(int w, int h, float r) { return Keep("cover " + w + " " + h + " " + r, delegate { return MakeCover(w, h, r); }); }

        static float[] MakeCover(int w, int h, float r)
        {
            float[] cover = new float[w * h];
            Parallel.For(0, h, delegate(int y)
            {
                float nx, ny;
                for (int x = 0; x < w; x++) cover[y * w + x] = Math.Max(0, Math.Min(1, 0.5f - Distance(x + 0.5f - w / 2f, y + 0.5f - h / 2f, w, h, r, out nx, out ny)));
            });
            return cover;
        }

        // The soft shadow around the window, "pad" wider on every side
        public static int[] ShadowOf(int w, int h, float r, float s, int pad) { return Keep("shadow " + w + " " + h + " " + r + " " + s + " " + pad, delegate { return MakeShadow(w, h, r, s, pad); }); }

        static int[] MakeShadow(int w, int h, float r, float s, int pad)
        {
            int fw = w + 2 * pad, fh = h + 2 * pad;
            int[] pixels = new int[fw * fh];
            Parallel.For(0, fh, delegate(int y)
            {
                for (int x = 0; x < fw; x++)
                {
                    // Fades out before the end of the picture
                    float rest = Math.Min(Math.Min(x, fw - 1 - x), Math.Min(y, fh - 1 - y)) / (12 * s);
                    float a = ShadowAt(x + 0.5f - fw / 2f, y + 0.5f - fh / 2f, w, h, r, s) * Math.Min(1, rest);
                    pixels[y * fw + x] = (int)(a * 255 + 0.5f) << 24 | (int)(a * ShadowColor[0] + 0.5f) << 16 | (int)(a * ShadowColor[1] + 0.5f) << 8 | (int)(a * ShadowColor[2] + 0.5f);
                }
            });
            return pixels;
        }

        public static void Fill(Bitmap b, int[] pixels)
        {
            int w = b.Width, h = b.Height;
            BitmapData data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            b.UnlockBits(data);
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // A window as it looks, with its shadow "Pad" wide around it. Alpha is multiplied into the colours.
    class Picture
    {
        public readonly int[] Pixels, Bare;         // everything, and only the glass and the shadow
        public readonly int Width, Height, Pad;     // of the window without the shadow

        public Picture(int[] pixels, int[] bare, int width, int height, int pad)
        {
            Pixels = pixels;
            Bare = bare;
            Width = width;
            Height = height;
            Pad = pad;
        }

        // Draws the glass of both stretched to one size, "share" of the second one. The shadow is not stretched.
        // Letters and buttons are never stretched, or they would look broken: they only fade, "first" and "second" say how visible they are.
        public static void Blend(Picture a, Picture b, float share, float first, float second, int[] to, int w, int h, float width, float height, int down)
        {
            // Exactly the place where the window itself will be
            float x = w / 2 - b.Width / 2 + b.Width / 2f, y = h / 2 - b.Height / 2 + b.Height / 2f + down;
            float[] ax = Map(w, x, width, a.Width, a.Pad), ay = Map(h, y, height, a.Height, a.Pad), bx = Map(w, x, width, b.Width, b.Pad), by = Map(h, y, height, b.Height, b.Pad);
            int two = (int)(256 * share), one = 256 - two;
            Parallel.For(0, h, delegate(int row)
            {
                for (int i = 0; i < w; i++)
                {
                    int p = one == 0 ? 0 : a.At(ax[i], ay[row]), q = two == 0 ? 0 : b.At(bx[i], by[row]);
                    to[row * w + i] = two == 0 ? p : one == 0 ? q : Mix(p, q, one, two);
                }
                a.AddContent(to, w, h, row, down, (int)(256 * first));
                b.AddContent(to, w, h, row, down, (int)(256 * second));
            });
        }

        // What is on the glass, as the difference to the bare glass. Only where there is glass now.
        void AddContent(int[] to, int w, int h, int row, int down, int strength)
        {
            int y = row - down - (h / 2 - Height / 2);
            if (strength <= 0 || y < 0 || y >= Height) return;
            int left = w / 2 - Width / 2, line = (y + Pad) * (Width + 2 * Pad) + Pad;
            for (int x = Math.Max(0, -left); x < Width && left + x < w; x++)
            {
                int full = Pixels[line + x], bare = Bare[line + x];
                if (full == bare) continue;
                int i = row * w + left + x, p = to[i], alpha = p >> 24 & 255, k = Math.Min(155, alpha - 100) * strength;    // the shadow alone is below 100
                if (k <= 0) continue;
                int result = alpha << 24;
                for (int shift = 0; shift < 24; shift += 8)
                {
                    int c = (p >> shift & 255) + ((full >> shift & 255) - (bare >> shift & 255)) * k / (155 * 256);
                    result |= Math.Max(0, Math.Min(alpha, c)) << shift;
                }
                to[i] = result;
            }
        }

        // Where the pixels of a line come from
        static float[] Map(int n, float middle, float size, int original, int pad)
        {
            float[] map = new float[n];
            for (int i = 0; i < n; i++)
            {
                float d = i + 0.5f - middle, far = Math.Abs(d) - size / 2;
                map[i] = pad + original / 2f + (far > 0 ? Math.Sign(d) * (original / 2f + far) : d * original / size) - 0.5f;
            }
            return map;
        }

        static int Mix(int p, int q, int first, int second)
        {
            uint a = (uint)p, b = (uint)q, f = (uint)first, s = (uint)second;
            return (int)(((a >> 8 & 0xFF00FF) * f + (b >> 8 & 0xFF00FF) * s & 0xFF00FF00) | ((a & 0xFF00FF) * f + (b & 0xFF00FF) * s >> 8 & 0xFF00FF));
        }

        int At(float x, float y)
        {
            int w = Width + 2 * Pad, h = Height + 2 * Pad;
            if (x < 0 || y < 0 || x >= w - 1 || y >= h - 1) return 0;
            int ix = (int)x, iy = (int)y, i = iy * w + ix, fx = (int)((x - ix) * 256), fy = (int)((y - iy) * 256);
            if ((fx | fy) == 0) return Bare[i];
            return Mix(Mix(Bare[i], Bare[i + 1], 256 - fx, fx), Mix(Bare[i + w], Bare[i + w + 1], 256 - fx, fx), 256 - fy, fy);
        }
    }

    // A picture of the screen, and two blurs of how bright it is
    class Backdrop
    {
        readonly int[] all;
        readonly int width, height;
        public readonly Blur Far, Close;

        public Backdrop(Bitmap b, float s)
        {
            width = b.Width;
            height = b.Height;
            all = new int[width * height];
            BitmapData data = b.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(data.Scan0, all, 0, all.Length);
            b.UnlockBits(data);
            Far = new Blur(all, width, height, Math.Max(1, (int)Math.Round(4 * s)), Glass.Wide * s);
            Close = new Blur(all, width, height, Math.Max(1, (int)Math.Round(2 * s)), Glass.Near * s);
        }

        public int Pixel(int x, int y) { return all[Math.Max(0, Math.Min(height - 1, y)) * width + Math.Max(0, Math.Min(width - 1, x))]; }
    }

    // Brightness from 0 to 1, blurred in a smaller picture: that looks the same and is quick
    class Blur
    {
        readonly int step, w, h;
        readonly float[] light;

        public Blur(int[] pixels, int width, int height, int step, float sigma)
        {
            this.step = step;
            w = (width + step - 1) / step;
            h = (height + step - 1) / step;
            light = new float[w * h];
            Parallel.For(0, h, delegate(int y)
            {
                for (int x = 0; x < w; x++)
                {
                    long sum = 0;
                    int right = Math.Min(width, (x + 1) * step), bottom = Math.Min(height, (y + 1) * step);
                    for (int j = y * step; j < bottom; j++)
                        for (int i = x * step; i < right; i++)
                        {
                            int p = pixels[j * width + i];
                            sum += (p >> 16 & 255) * 30 + (p >> 8 & 255) * 59 + (p & 255) * 11;
                        }
                    light[y * w + x] = sum / (25500f * (right - x * step) * (bottom - y * step));
                }
            });
            // Three box blurs come close to a Gaussian one
            sigma /= step;
            int radius = Math.Max(1, (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
            float[] other = new float[light.Length];
            for (int i = 0; i < 3; i++)
            {
                for (int y = 0; y < h; y++) Box(light, other, y * w, 1, w, radius);
                for (int x = 0; x < w; x++) Box(other, light, x, w, h, radius);
            }
        }

        static void Box(float[] from, float[] to, int start, int step, int n, int radius)
        {
            int last = start + (n - 1) * step;
            double sum = 0;
            for (int i = -radius; i <= radius; i++) sum += from[start + Math.Max(0, Math.Min(n - 1, i)) * step];
            for (int i = 0, p = start; i < n; i++, p += step)
            {
                to[p] = (float)(sum / (2 * radius + 1));
                sum += from[i + radius + 1 < n ? p + (radius + 1) * step : last] - from[i >= radius ? p - radius * step : start];
            }
        }

        // At a place in the large picture
        public float At(float x, float y)
        {
            x = Math.Max(0, Math.Min(w - 1.001f, (x + 0.5f) / step - 0.5f));
            y = Math.Max(0, Math.Min(h - 1.001f, (y + 0.5f) / step - 0.5f));
            int ix = (int)x, iy = (int)y, p = iy * w + ix;
            float fx = x - ix, fy = y - iy;
            return (light[p] * (1 - fx) + light[p + 1] * fx) * (1 - fy) + (light[p + w] * (1 - fx) + light[p + w + 1] * fx) * fy;
        }
    }

    // A window of glass without a frame. It keeps the picture of the screen from when it appeared,
    // and takes a new one after it was dragged to another place.
    // While it appears, changes its shape or goes away, a picture of it moves in front and the window itself cannot be seen.
    class GlassForm : Form
    {
        const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, Around = 56;
        const double AppearMs = 360, ChangeMs = 340;
        protected readonly float S;     // pixels per unit of the design
        protected Point Middle;         // on the screen
        readonly SoftShadow shadow = new SoftShadow();
        protected readonly Flash Flash = new Flash();
        protected PointF Spot;          // the middle of the light
        protected bool Lit;             // whether this shape has a light
        readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        Picture before, picture;        // while it moves: the old shape, if there is one, and this one
        SizeF from;
        int frame, settling;
        bool moving, minimized;
        int[] around;                   // the shadow
        float[] cover;
        Bitmap face;
        Backdrop screen;
        int[] glass, shining;
        Point screenAt;
        Size largest, shape;
        float radius, phase;
        Glow glow;
        Control hovered;

        // The largest size that this window will take, in units of the design
        protected GlassForm(int width, int height)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96;
            largest = new Size(Px(width), Px(height));
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.White;
            Icon = Ui.AppIcon;
            Text = "松手记";
            motion.Interval = 10;
            motion.Tick += delegate { Step(); };
        }

        // On top of other windows
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80008; return p; }   // LAYERED, TOPMOST
        }

        // Of the whole screen, also with the taskbar at one side; only from top to bottom the taskbar counts
        protected static Point Centre()
        {
            Rectangle all = Screen.PrimaryScreen.Bounds, free = Screen.PrimaryScreen.WorkingArea;
            return new Point(all.X + all.Width / 2, free.Y + free.Height / 2);
        }

        protected int Px(float units) { return (int)Math.Round(units * S); }
        protected Rectangle Px(float x, float y, float w, float h) { return new Rectangle(Px(x), Px(y), Px(w), Px(h)); }

        protected Font TextFont(string text, float size, bool bold)
        {
            return Fonts.For(text, size * S, bold);
        }

        // Size and corner, in units of the design
        protected void Shape(int width, int height, int corner, float phaseOfBlue)
        {
            shape = new Size(Px(width), Px(height));
            radius = Math.Min(corner * S, shape.Height / 2f);
            phase = phaseOfBlue;
            if (screen == null && Glass.Wanted && SeesBehind) LookBehind();
            Draw();
        }

        // Not for a sheet that lies on another window of this program: it is clearer and there sooner without
        protected virtual bool SeesBehind { get { return true; } }

        // A list right above a button: it does not grow, or its corners would push their shadow outwards over the window behind. Its shadow is lighter too.
        protected virtual bool KeepsSize { get { return false; } }

        void LookBehind()
        {
            Rectangle area = new Rectangle(Middle.X - largest.Width / 2, Middle.Y - largest.Height / 2, largest.Width, largest.Height);
            area.Inflate(Px(100), Px(100));     // for the blur
            area.Intersect(SystemInformation.VirtualScreen);
            if (area.Width <= 0 || area.Height <= 0) return;
            using (Bitmap picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            {
                try
                {
                    using (Graphics g = Graphics.FromImage(picture)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                }
                catch (Win32Exception) { return; }   // the screen is locked, for example
                screen = new Backdrop(picture, S);
            }
            screenAt = area.Location;
        }

        void Draw()
        {
            Rectangle place = new Rectangle(Middle.X - shape.Width / 2, Middle.Y - shape.Height / 2, shape.Width, shape.Height);
            if (face != null) face.Dispose();
            face = new Bitmap(place.Width, place.Height, PixelFormat.Format32bppRgb);
            shining = new int[place.Width * place.Height];
            glass = Glass.Face(screen, new Point(place.X - screenAt.X, place.Y - screenAt.Y), place.Width, place.Height, radius, S, phase);
            // One pixel wider than the glass, so that its smooth edge stays
            Region old = Region;
            using (GraphicsPath p = Glass.Rounded(new RectangleF(-1, -1, place.Width + 2, place.Height + 2), radius + 1)) Region = new Region(p);
            if (old != null) old.Dispose();
            Bounds = place;
            around = Glass.ShadowOf(place.Width, place.Height, radius, S, Px(Around));
            if (KeepsSize) around = Lighter(around, 0.55f);
            cover = Glass.Cover(place.Width, place.Height, radius);
            if (!moving) Rest();
            Shine();
        }

        static int[] Lighter(int[] shadow, float share)
        {
            int[] result = new int[shadow.Length];
            for (int i = 0; i < shadow.Length; i++)
                for (int shift = 0; shift <= 24; shift += 8) result[i] |= (int)((shadow[i] >> shift & 255) * share + 0.5f) << shift;
            return result;
        }

        // The window itself, with only its shadow behind it
        void Rest()
        {
            motion.Stop();
            moving = false;
            before = picture = null;
            if (IsHandleCreated && Visible) Native.SetAlpha(Handle, 255);
            // Nothing of it under the glass, so that it does no harm if another program changes the order of the windows
            int pad = Px(Around), wide = shape.Width + 2 * pad;
            int[] ring = (int[])around.Clone();
            for (int y = 0; y < shape.Height; y++)
                for (int x = 0; x < shape.Width; x++) if (cover[y * shape.Width + x] > 0) ring[(y + pad) * wide + x + pad] = 0;
            shadow.SetPicture(new Picture(ring, ring, shape.Width, shape.Height, pad));
            if (IsHandleCreated && Visible) Native.PutInFront(Handle);
            shadow.Place(this);
        }

        // Draws everything once without showing it, so that the window later opens at once
        public void Rehearse() { Look(true); }

        // Draws it before it is needed
        protected void MakeReady() { picture = Look(true); }

        Picture Look() { return Look(false); }

        Picture Look(bool rehearsal)
        {
            int w = shape.Width, h = shape.Height;
            Rectangle all = new Rectangle(0, 0, w, h);
            int[] pixels;
            // Not in a Bitmap: there Windows mixes the edges of the letters with black, and they get thick and ragged
            using (Native.Canvas canvas = new Native.Canvas(w, h))
            {
                using (Graphics g = canvas.Draw())
                using (PaintEventArgs e = new PaintEventArgs(g, all)) { OnPaintBackground(e); OnPaint(e); }
                pixels = canvas.Read();
            }
            foreach (Control c in Controls)
            {
                Rectangle seen = Rectangle.Intersect(all, c.Bounds);
                if (rehearsal ? c is TextBoxBase : !c.Visible || seen.Width <= 0 || seen.Height <= 0) continue;
                int[] part;
                if (!(c is TextBoxBase))
                    using (Native.Canvas canvas = new Native.Canvas(c.Width, c.Height))
                    {
                        using (Graphics g = canvas.Draw())
                        using (PaintEventArgs e = new PaintEventArgs(g, c.ClientRectangle)) InvokePaint(c, e);
                        part = canvas.Read();
                    }
                else
                    using (Bitmap b = new Bitmap(c.Width, c.Height, PixelFormat.Format32bppRgb))    // Windows draws this one, letters and background at once
                    {
                        c.DrawToBitmap(b, c.ClientRectangle);
                        BitmapData data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        part = new int[b.Width * b.Height];
                        Marshal.Copy(data.Scan0, part, 0, part.Length);
                        b.UnlockBits(data);
                    }
                for (int y = seen.Top; y < seen.Bottom; y++) Array.Copy(part, (y - c.Top) * c.Width + seen.Left - c.Left, pixels, y * w + seen.Left, seen.Width);
            }
            return new Picture(OnShadow(pixels), OnShadow(Lit ? shining : glass), w, h, Px(Around));
        }

        // The window's pixels with the shadow around them
        int[] OnShadow(int[] pixels)
        {
            int w = shape.Width, h = shape.Height, pad = Px(Around), wide = w + 2 * pad;
            int[] all = (int[])around.Clone();
            Parallel.For(0, h, delegate(int y)
            {
                for (int x = 0; x < w; x++)
                {
                    float c = cover[y * w + x];
                    if (c <= 0) continue;
                    int i = (y + pad) * wide + x + pad, p = pixels[y * w + x], under = all[i];
                    if (c >= 1) { all[i] = p | 255 << 24; continue; }
                    int result = 0;
                    for (int shift = 0; shift <= 24; shift += 8) result |= (int)((shift == 24 ? 255 : p >> shift & 255) * c + (under >> shift & 255) * (1 - c) + 0.5f) << shift;
                    all[i] = result;
                }
            });
            return all;
        }

        // Call this before the window changes: it then moves from how it looks now to its new shape
        protected void Remember()
        {
            if (!Visible || !Native.AnimationsOn || moving && before != null && picture == null) return;      // the last: already done
            Picture now = Look();
            from = moving ? shadow.Shown : new SizeF(shape.Width, shape.Height);
            moving = true;      // the old picture stays until the first step
            shadow.Show(now, now, 0, 1, 0, Middle, largest, from, 0, 1);
            Native.SetAlpha(Handle, 1);
            before = now;
            picture = null;
            Start();
        }

        void Start()
        {
            frame = settling = 0;
            clock.Restart();
            motion.Start();
        }

        void Step()
        {
            if (!moving || IsDisposed) return;
            double t = clock.Elapsed.TotalMilliseconds / (before != null ? ChangeMs : AppearMs);
            if (t >= 1)
            {
                // The window needs a moment until it can be seen, so its picture stays in front a little longer
                if (settling++ == 0)
                {
                    picture = Look();
                    shadow.Show(picture, picture, 0, 1, 0, Middle, largest, new SizeF(shape.Width, shape.Height), 0, 1);
                    shadow.Raise();
                    Native.SetAlpha(Handle, 255);
                    Refresh();
                }
                else if (settling > 4) Rest();
                return;
            }
            // The light and the voice go on while it moves; other windows stay as they are
            if (picture == null || Lit) picture = Look();
            if (frame++ == 0) { clock.Restart(); t = 0.02; }    // the first picture takes longest
            // A soft spring
            float spring = (float)(1 - Math.Exp(-6.5 * t) * (Math.Cos(5.5 * t) + 6.5 / 5.5 * Math.Sin(5.5 * t)));
            float w = shape.Width, h = shape.Height;
            if (before == null)
            {
                float size = KeepsSize ? 1 : 0.94f + 0.06f * spring;
                shadow.Show(picture, picture, 0, 1, 0, Middle, largest, new SizeF(w * size, h * size), (KeepsSize ? 6 : 12) * S * (1 - spring), (float)Math.Min(1, t * 2.6));
            }
            else
            {
                // The old text goes first, then the new one appears
                shadow.Show(before, picture, Soft(t * 3), 1 - Soft(t * 3.5), Soft((t - 0.25) * 2), Middle, largest, new SizeF(from.Width + (w - from.Width) * spring, from.Height + (h - from.Height) * spring), 0, 1);
            }
        }

        // From 0 to 1, slow at both ends
        static float Soft(double t)
        {
            float k = (float)Math.Max(0, Math.Min(1, t));
            return k * k * (3 - 2 * k);
        }

        // The next picture of the light
        protected void Shine()
        {
            if (Lit) Glass.Shine(glass, shining, face.Width, face.Height, radius, S, Spot, LightNow());
            Glass.Fill(face, Lit ? shining : glass);
            Invalidate(true);
        }

        protected virtual Light LightNow() { return Flash.Now; }

        // The sign in the light: a spot with rays to the upper right. The size is the radius of the spot.
        protected void DrawSpark(Graphics g, float size, float from, float to, bool large)
        {
            float rays = LightNow().Rays;
            using (Pen p = new Pen(Ui.Sign, (large ? 5 : 3.2f) * S))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                if (rays > 0.05f)
                    for (int i = 0; i < (large ? 5 : 3); i++)
                    {
                        double angle = (45 + (i == 0 ? 0 : i == 1 ? 33 : i == 2 ? -33 : i == 3 ? 66 : -66)) * Math.PI / 180;
                        float end = from + (to - from) * rays * (i == 0 ? 1 : i < 3 ? 0.62f : 0.4f), x = (float)Math.Cos(angle), y = -(float)Math.Sin(angle);
                        g.DrawLine(p, (Spot.X + x * from) * S, (Spot.Y + y * from) * S, (Spot.X + x * end) * S, (Spot.Y + y * end) * S);
                    }
            }
            RectangleF spot = new RectangleF((Spot.X - size) * S, (Spot.Y - size) * S, 2 * size * S, 2 * size * S);
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, spot);
            using (Pen p = new Pen(Ui.Ring, (large ? 4.2f : 3) * S)) g.DrawEllipse(p, spot);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { DrawFace(e.Graphics, e.ClipRectangle, e.ClipRectangle); }

        // The glass behind a control
        public void DrawFace(Graphics g, Rectangle to, Rectangle from)
        {
            if (face != null) g.DrawImage(face, to, from, GraphicsUnit.Pixel);
            if (glow != null) glow.Draw(g, to.X - from.X, to.Y - from.Y);
        }

        // The mouse is over one of several choices: the glow moves there. "area" is in this window.
        public void Hover(Control c, RectangleF area, float corner, Color color, Color line)
        {
            if (glow == null) glow = new Glow(delegate(Rectangle changed)
            {
                if (IsDisposed) return;
                Invalidate(changed, true);
                // All at once, or pieces of it would be seen for a moment
                Update();
                foreach (Control part in Controls) if (part.Bounds.IntersectsWith(changed)) part.Update();
            });
            hovered = c;
            glow.GoTo(area, corner, color, line);
        }

        public void Unhover(Control c) { if (hovered == c) { hovered = null; glow.Leave(); } }

        // The same as a veil over something, to make it pale
        public void DrawVeil(Graphics g, Rectangle to, Rectangle from, float strength)
        {
            if (face == null) return;
            using (ImageAttributes look = new ImageAttributes())
            {
                ColorMatrix m = new ColorMatrix();
                m.Matrix33 = strength;
                look.SetColorMatrix(m);
                g.DrawImage(face, to, from.X, from.Y, from.Width, from.Height, GraphicsUnit.Pixel, look);
            }
        }

        protected void Write(Graphics g, string text, float size, bool bold, Color color, float x, float y, float w, float h)
        {
            using (Font f = TextFont(text, size, bold)) Fonts.Write(g, text, f, Px(x, y, w, h), color, Lines | TextFormatFlags.EndEllipsis);
        }

        // Height that the text needs, in units of the design
        protected float Measure(string text, float size, bool bold, float w)
        {
            using (Font f = TextFont(text, size, bold)) return Fonts.Measure(text, f, Px(w), Lines).Height / S;
        }

        protected float WidthOf(string text, float size, bool bold)
        {
            using (Font f = TextFont(text, size, bold)) return Fonts.Measure(text, f, int.MaxValue, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width / S;
        }

        public const TextFormatFlags Lines = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        protected GlassButton Button(string text, bool primary, EventHandler click)
        {
            GlassButton b = new GlassButton(primary);
            b.Font = TextFont(text, 15, true);
            b.Text = text;
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Point before = Location;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);   // returns when the window is dropped
            if (IsDisposed || Location == before) return;
            Middle = new Point(Left + shape.Width / 2, Top + shape.Height / 2);
            if (screen == null) return;
            // Hidden from the picture, not from the user. Before Windows 10 2004 this is not possible: then the old picture stays.
            if (Native.HideFromCapture(Handle, true) && shadow.HideFromCapture(true)) { LookBehind(); Draw(); }
            Native.HideFromCapture(Handle, false);
            shadow.HideFromCapture(false);
        }

        // "Show desktop" and other programs can minimize this window too, although it has no button for that.
        // When it comes back, Windows paints the buttons but leaves the glass black.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            const int WM_SIZE = 5;
            if (m.Msg != WM_SIZE || face == null || !IsHandleCreated) return;
            bool now = m.WParam == new IntPtr(1);       // SIZE_MINIMIZED
            if (now == minimized) return;
            minimized = now;
            Rest();
            if (!now) BeginInvoke(new MethodInvoker(delegate { if (IsDisposed) return; Rest(); Invalidate(true); }));
        }

        protected override void OnMove(EventArgs e) { base.OnMove(e); if (!moving && !shadow.Leaving) shadow.Place(this); }
        // The windows of this program, the one used last at the end. A window that is closed gives way to the one before.
        static readonly List<GlassForm> used = new List<GlassForm>();
        protected virtual bool Stays { get { return true; } }

        void GiveWay()
        {
            if (Form.ActiveForm != this) return;
            for (int i = used.Count - 1; i >= 0; i--)
                if (used[i] != this && used[i].Visible && used[i].WindowState != FormWindowState.Minimized) { used[i].Activate(); return; }
        }

        // A list that belongs to this window is open. This window must stay behind it, or the list disappears for a moment.
        bool Covered { get { foreach (Form f in OwnedForms) if (f.Visible) return true; return false; } }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (shadow.Leaving) return; if (Stays) { used.Remove(this); used.Add(this); if (!moving && !Covered) Native.PutInFront(Handle); } if (!moving) shadow.Place(this); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetAlpha(Handle, (byte)(Native.AnimationsOn ? 1 : 255));     // 1 and not 0: clicks do not go to the window behind
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) { if (!shadow.Leaving) shadow.Place(this); return; }
            if (!Native.AnimationsOn) { if (Owner != null) shadow.Belong(Owner.Handle); shadow.Place(this); return; }
            moving = true;
            before = null;
            // Without this, the window behind covers the shadow for a moment each time it comes to the front
            if (Owner != null) shadow.Belong(Owner.Handle);
            Start();
            Step();
        }

        // The window closes at once, and its picture fades away
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || !Visible) return;
            if (e.CloseReason != CloseReason.WindowsShutDown) GiveWay();    // before the picture of this one fades away in front
            if (!Native.AnimationsOn || e.CloseReason == CloseReason.WindowsShutDown) return;
            shadow.Leave(Look(), Middle, largest, S, KeepsSize, null);
            motion.Stop();
        }

        // The same, but the picture moves first and the window is closed after it: closing takes time, and the movement would begin with a pause
        protected void FadeAway()
        {
            if (!Visible || !Native.AnimationsOn) { Close(); return; }
            motion.Stop();
            shadow.Leave(Look(), Middle, largest, S, KeepsSize, delegate { if (!IsDisposed) Close(); });
            Native.SetAlpha(Handle, 1);     // a second click still ends here, and not on what is behind
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                used.Remove(this);
                motion.Dispose();
                if (!shadow.Leaving) shadow.Close();
                if (face != null) face.Dispose();
                face = null;
            }
            base.Dispose(disposing);
        }
    }

    // A layered window that belongs to a sheet of glass. Clicks go through it.
    // It holds the shadow behind the glass, or in front the picture of the whole window while that moves.
    class SoftShadow : NativeWindow
    {
        const double LeaveMs = 220;
        Native.Canvas canvas;
        int[] pixels;
        Picture rest;       // the shadow
        int pad;
        float alpha;
        bool front;
        System.Windows.Forms.Timer leaving;

        public SizeF Shown;                 // the size of the window in the picture
        public bool Leaving { get { return leaving != null; } }

        // Never a frame or a title around the picture, not even after it was minimized
        protected override void WndProc(ref Message m)
        {
            const int WM_NCPAINT = 0x85, WM_NCACTIVATE = 0x86;
            if (m.Msg == WM_NCPAINT) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == WM_NCACTIVATE) { m.Result = new IntPtr(1); return; }
            base.WndProc(ref m);
        }

        void Prepare(int w, int h)
        {
            if (Handle == IntPtr.Zero)
            {
                CreateParams p = new CreateParams();
                p.Style = unchecked((int)0x80000000);                               // WS_POPUP
                p.ExStyle = 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8;               // LAYERED, TRANSPARENT, NOACTIVATE, TOOLWINDOW, TOPMOST
                CreateHandle(p);
            }
            if (canvas != null && canvas.Width == w && canvas.Height == h) return;
            if (canvas != null) canvas.Dispose();
            canvas = new Native.Canvas(w, h);
            pixels = new int[w * h];
        }

        public void SetPicture(Picture shadow)
        {
            pad = shadow.Pad;
            rest = shadow;
            Prepare(shadow.Width + 2 * pad, shadow.Height + 2 * pad);
        }

        // Right behind its owner
        public void Place(Form owner)
        {
            if (rest == null || !owner.IsHandleCreated) return;
            bool seen = owner.Visible && owner.WindowState != FormWindowState.Minimized;
            if (seen) Native.Restore(Handle);
            alpha = 1;
            Shown = new SizeF(rest.Width, rest.Height);
            canvas.Show(Handle, owner.Left - pad, owner.Top - pad, rest.Pixels, 1);
            Native.PutBehind(Handle, owner.Handle, owner.Left - pad, owner.Top - pad, seen);
            front = false;
        }

        // In front: two pictures of the window, their glass stretched to the same size
        public void Show(Picture a, Picture b, float share, float first, float second, Point middle, Size largest, SizeF size, float down, float solid)
        {
            int around = a.Pad, w = largest.Width + 2 * around, h = largest.Height + 2 * around;
            Prepare(w, h);
            Shown = size;
            alpha = solid;
            Picture.Blend(a, b, share, first, second, pixels, w, h, size.Width, size.Height, (int)Math.Round(down));
            canvas.Show(Handle, middle.X - w / 2, middle.Y - h / 2, pixels, solid);
            // Only once: a window that fades away must not come back over a newer one
            if (!front) Native.PutInFront(Handle);
            front = true;
        }

        public void Belong(IntPtr owner) { if (Handle != IntPtr.Zero) Native.SetOwner(Handle, owner); }

        public void Raise() { if (Handle != IntPtr.Zero) Native.PutInFront(Handle); }

        // Fades away on its own, after the window is gone
        public void Leave(Picture last, Point middle, Size largest, float s, bool keepsSize, Action then)
        {
            if (Leaving) return;
            float first = alpha == 0 ? 1 : alpha;
            Show(last, last, 0, 1, 0, middle, largest, new SizeF(last.Width, last.Height), 0, first);
            System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
            leaving = new System.Windows.Forms.Timer();
            leaving.Interval = 10;
            leaving.Tick += delegate
            {
                // Windows closes it together with the window that it belongs to
                if (Handle == IntPtr.Zero) { leaving.Dispose(); Close(); if (then != null) then(); return; }
                clock.Start();
                float t = (float)(clock.Elapsed.TotalMilliseconds / LeaveMs);
                if (t >= 1) { leaving.Dispose(); Close(); if (then != null) then(); return; }
                float k = t * t * (3 - 2 * t), size = keepsSize ? 1 : 1 - 0.05f * k;
                Show(last, last, 0, 1, 0, middle, largest, new SizeF(last.Width * size, last.Height * size), 6 * s * k, first * (1 - k));
            };
            leaving.Start();
        }

        public bool HideFromCapture(bool hide) { return Native.HideFromCapture(Handle, hide); }

        public void Close()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
            if (canvas != null) canvas.Dispose();
            canvas = null;
            rest = null;
        }
    }

    // Moves to a value like jelly: a little too far, and back
    class Spring
    {
        readonly float force, drag;
        float speed;
        public float Now, To;

        public Spring(float force, float drag) { this.force = force; this.drag = drag; }

        public void Push(float more) { speed += more; }
        public void Jump(float to) { Now = To = to; speed = 0; }

        // False once it has come to rest. "beyond" is how far it may go too far.
        public bool Step(float seconds, float beyond)
        {
            if (!Native.AnimationsOn) { Jump(To); return false; }
            float side = Math.Sign(To - Now);
            for (float left = seconds; left > 0; left -= 0.004f)
            {
                float dt = Math.Min(left, 0.004f);
                speed += ((To - Now) * force - speed * drag) * dt;
                Now += speed * dt;
            }
            if (side != 0 && (Now - To) * side > beyond) { Now = To + side * beyond; speed = 0; }
            if (Math.Abs(To - Now) > beyond / 100 || Math.Abs(speed) > beyond / 5) return true;
            Jump(To);
            return false;
        }
    }

    // One clock for everything that moves under the mouse. It only runs while something does.
    static class Motion
    {
        static readonly List<Func<float, bool>> steps = new List<Func<float, bool>>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        static System.Windows.Forms.Timer timer;

        // Calls "step" with the seconds since the last time until it returns false
        public static void Run(Func<float, bool> step)
        {
            if (steps.Contains(step)) return;
            steps.Add(step);
            if (timer == null)
            {
                timer = new System.Windows.Forms.Timer();
                timer.Interval = 10;
                timer.Tick += delegate { Tick(); };
            }
            if (!timer.Enabled) { clock.Restart(); timer.Start(); }
        }

        static void Tick()
        {
            float seconds = Math.Min(0.05f, (float)clock.Elapsed.TotalSeconds);
            clock.Restart();
            foreach (Func<float, bool> step in steps.ToArray()) if (!step(seconds)) steps.Remove(step);
            if (steps.Count == 0) timer.Stop();
        }
    }

    // A light patch behind the choice under the mouse. It flows from one to the next: the side in front is quicker than the one behind.
    class Glow
    {
        readonly Spring[] quick = new Spring[4], slow = new Spring[4];     // left, top, right, bottom
        readonly bool[] first = new bool[4];
        readonly Action<Rectangle> changed;
        readonly Func<float, bool> step;
        RectangleF area;
        float strength, goal, corner;
        Color color, line;

        public Glow(Action<Rectangle> changed)
        {
            this.changed = changed;
            step = Step;
            for (int i = 0; i < 4; i++) { quick[i] = new Spring(4500, 100); slow[i] = new Spring(2400, 66); }
        }

        public void GoTo(RectangleF place, float corner, Color color, Color line)
        {
            this.line = line;
            this.corner = corner;
            this.color = color;
            bool fresh = strength < 0.1f;
            if (fresh) area = RectangleF.Inflate(place, -place.Height * 0.12f, -place.Height * 0.12f);
            float[] from = { area.Left, area.Top, area.Right, area.Bottom }, to = { place.Left, place.Top, place.Right, place.Bottom };
            for (int i = 0; i < 4; i++)
            {
                bool ahead = i < 2 ? to[i] < from[i] : to[i] > from[i];
                Spring next = ahead ? quick[i] : slow[i];
                if (fresh || ahead != first[i]) next.Jump(from[i]);
                first[i] = ahead;
                next.To = to[i];
            }
            goal = 1;
            Motion.Run(step);
            Step(0.012f);       // it answers at once and not only with the next tick
        }

        public void Leave() { goal = 0; Motion.Run(step); }

        bool Step(float seconds)
        {
            Rectangle before = Outside;
            bool moving = false;
            float[] now = new float[4];
            for (int i = 0; i < 4; i++)
            {
                Spring s = first[i] ? quick[i] : slow[i];
                moving |= s.Step(seconds, 5);
                now[i] = s.Now;
            }
            area = RectangleF.FromLTRB(now[0], now[1], Math.Max(now[0] + 1, now[2]), Math.Max(now[1] + 1, now[3]));
            strength = Native.AnimationsOn ? strength + (goal - strength) * (1 - (float)Math.Exp(-34 * seconds)) : goal;
            if (Math.Abs(goal - strength) < 0.01f) strength = goal; else moving = true;
            changed(Rectangle.Union(before, Outside));
            return moving;
        }

        Rectangle Outside { get { return Rectangle.Inflate(Rectangle.Round(area), 3, 3); } }

        public void Draw(Graphics g, float dx, float dy)
        {
            if (strength <= 0.01f) return;
            SmoothingMode mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Glass.Rounded(new RectangleF(area.X + dx, area.Y + dy, area.Width, area.Height), corner))
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(color.A * strength), color)))
            using (Pen edge = new Pen(Color.FromArgb((int)(line.A * strength), line), 1.2f)) { g.FillPath(b, p); g.DrawPath(edge, p); }
            g.SmoothingMode = mode;
        }
    }

    // Lets the body of a button swell under the mouse and give way when it is pressed. The letters stay as they are.
    class Bulge
    {
        public const int Room = 6;          // around the button, in units of the design
        readonly Control owner;
        readonly Spring wide = new Spring(620, 20), high = new Spring(470, 17);
        readonly Func<float, bool> step;
        public Rectangle Place;             // of the button inside its control
        bool over;
        float tint, press;

        public Bulge(Control owner) { this.owner = owner; step = Step; }

        // "place" is where the button is seen
        public void Put(Rectangle place, float s)
        {
            int room = (int)Math.Round(Room * s);
            owner.Bounds = Rectangle.Inflate(place, room, room);
            Place = new Rectangle(room, room, place.Width, place.Height);
        }

        public void Enter() { over = true; Go(1, 5); }
        public void Leave() { over = false; Go(0, 0); }
        public void Down() { Go(-0.7f, 0); }
        public void Up() { Go(over ? 1 : 0, 7); }

        void Go(float to, float push)
        {
            if (!owner.Enabled) to = push = 0;
            wide.To = high.To = to;
            wide.Push(push);
            high.Push(-push / 2);           // wider first, then higher
            Motion.Run(step);
        }

        bool Step(float seconds)
        {
            if (owner.IsDisposed) return false;
            bool moving = wide.Step(seconds, 0.45f) | high.Step(seconds, 0.45f);
            float goal = over && owner.Enabled ? 1 : 0;
            tint = Native.AnimationsOn ? tint + (goal - tint) * (1 - (float)Math.Exp(-16 * seconds)) : goal;
            if (Math.Abs(goal - tint) < 0.01f) tint = goal; else moving = true;
            float down = Pressed ? 1 : 0;
            press = Native.AnimationsOn ? press + (down - press) * (1 - (float)Math.Exp(-22 * seconds)) : down;
            if (Math.Abs(down - press) < 0.01f) press = down; else moving = true;
            owner.Invalidate();
            return moving;
        }

        // How much of the colour for the mouse, 0 to 1. Not from the springs: after a click they pass 0, and the button would flash white.
        public float Share { get { return tint; } }
        bool Pressed { get { return wide.To < 0; } }
        // "a" with as much of the colour for a pressed button as it has now. It comes and goes softly.
        public Color Press(Color a, Color pressed) { return Mix(a, pressed, press); }

        public RectangleF Around(RectangleF body, float s) { return RectangleF.Inflate(body, 3.6f * s * wide.Now, 2.6f * s * high.Now); }

        public static Color Mix(Color a, Color b, float share)
        {
            return Color.FromArgb((int)(a.A + (b.A - a.A) * share), (int)(a.R + (b.R - a.R) * share), (int)(a.G + (b.G - a.G) * share), (int)(a.B + (b.B - a.B) * share));
        }
    }

    abstract class JellyButton : Button
    {
        protected readonly Bulge Bulge;

        protected JellyButton() { Bulge = new Bulge(this); }

        public void Put(Rectangle place) { Bulge.Put(place, place.Height / 44f); }

        // Where it is seen, in the window
        public Rectangle Seen { get { return new Rectangle(Left + Bulge.Place.X, Top + Bulge.Place.Y, Bulge.Place.Width, Bulge.Place.Height); } }

        protected override void OnMouseEnter(EventArgs e) { Bulge.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Bulge.Leave(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Bulge.Down(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Bulge.Up(); base.OnMouseUp(e); }
    }

    // A round button on glass
    class GlassButton : JellyButton
    {
        readonly bool primary;

        public GlassButton(bool isPrimary) { primary = isPrimary; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle place = Bulge.Place;
            float s = place.Height / 44f;
            RectangleF still = new RectangleF(place.X + 1, place.Y + 1, place.Width - 2, place.Height - 2 - 2 * s), body = Bulge.Around(still, s);
            float r = body.Height / 2;
            Color back = Bulge.Mix(primary ? Ui.Main : Color.White, primary ? Color.FromArgb(190, 215, 250) : Ui.Over, Bulge.Share);
            back = Bulge.Press(back, primary ? Color.FromArgb(172, 203, 246) : Color.FromArgb(200, 221, 249));
            if (!Enabled) back = Color.FromArgb(primary ? 90 : 110, back);
            for (int i = 1; i <= 2; i++)
                using (GraphicsPath p = Glass.Rounded(new RectangleF(body.X, body.Y + i * s, body.Width, body.Height), r))
                using (SolidBrush soft = new SolidBrush(Color.FromArgb(Enabled ? 18 : 8, 24, 48, 92))) g.FillPath(soft, p);
            using (GraphicsPath p = Glass.Rounded(body, r))
            using (SolidBrush b = new SolidBrush(back))
            {
                g.FillPath(b, p);
                using (Pen line = new Pen(Color.FromArgb(Enabled ? 255 : 120, Bulge.Mix(primary ? Ui.MainLine : Ui.ButtonLine, Ui.Ring, Enabled ? Bulge.Share : 0)), s)) g.DrawPath(line, p);
                if (Focused && ShowFocusCues) using (Pen ring = new Pen(primary ? Ui.MainText : Ui.Accent, 2 * s)) using (GraphicsPath q = Glass.Rounded(RectangleF.Inflate(body, -3 * s, -3 * s), r)) g.DrawPath(ring, q);
            }
            Fonts.Write(g, Text, Font, Rectangle.Round(still), !Enabled ? Color.FromArgb(71, 85, 105) : primary ? Ui.MainText : Ui.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}
