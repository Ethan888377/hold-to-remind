// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HoldToRemind
{
    // The rounded letters that come with the program. They are only used in here and not installed in Windows.
    // A text with a character that they do not have is shown in Microsoft YaHei, as a whole.
    static class Fonts
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class LogFont
        {
            public int Height, Width, Escapement, Orientation, Weight;
            public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
        }
        [DllImport("gdi32.dll")]
        static extern IntPtr AddFontMemResourceEx(IntPtr font, int size, IntPtr reserved, out int count);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFontIndirect([In] LogFont font);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr o);

        public const string Spare = "Microsoft YaHei UI";
        static readonly PrivateFontCollection own = new PrivateFontCollection();    // must live as long as the fonts are used
        static readonly FontFamily family;
        static readonly BitArray known = new BitArray(65536);

        static Fonts()
        {
            try
            {
                foreach (string name in new string[] { "SongRound-Regular.ttf", "SongRound-Bold.ttf" })
                {
                    byte[] file = Resource(name);
                    IntPtr memory = Marshal.AllocHGlobal(file.Length);      // stays in use
                    Marshal.Copy(file, 0, memory, file.Length);
                    int count;
                    if (AddFontMemResourceEx(memory, file.Length, IntPtr.Zero, out count) == IntPtr.Zero) return;   // for GDI, which writes the text
                    own.AddMemoryFont(memory, file.Length);                 // for .NET
                    if (name == "SongRound-Regular.ttf") ReadCharacters(file);
                }
                if (own.Families.Length > 0) family = own.Families[0];
            }
            catch (Exception e) { Program.Log(e); }     // everything is then in YaHei
        }

        public static byte[] Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        // The table "cmap" of the font file, format 4: ranges of characters
        static void ReadCharacters(byte[] f)
        {
            int cmap = 0;
            for (int i = 0; i < Word(f, 4); i++)
                if (Word(f, 12 + 16 * i) == 0x636D && Word(f, 14 + 16 * i) == 0x6170) cmap = Word(f, 20 + 16 * i) << 16 | Word(f, 22 + 16 * i);
            for (int i = 0; i < Word(f, cmap + 2); i++)
            {
                int table = cmap + (Word(f, cmap + 8 + 8 * i) << 16 | Word(f, cmap + 10 + 8 * i));
                if (Word(f, table) != 4) continue;
                int ends = table + 14, twice = Word(f, table + 6), starts = ends + twice + 2;
                for (int s = 0; s < twice; s += 2)
                    for (int c = Word(f, starts + s); c <= Word(f, ends + s) && c < 65535; c++)
                    {
                        int offset = Word(f, starts + 2 * twice + s), delta = Word(f, starts + twice + s);
                        int glyph = offset == 0 ? c : Word(f, starts + 2 * twice + s + offset + 2 * (c - Word(f, starts + s)));
                        known[c] = glyph != 0 && (glyph + delta & 0xFFFF) != 0;
                    }
                return;
            }
        }

        static int Word(byte[] f, int at) { return f[at] << 8 | f[at + 1]; }

        static bool Has(string text)
        {
            foreach (char c in text) if (c >= ' ' && !known[c]) return false;
            return true;
        }

        public static Font For(string text, float pixels, bool bold)
        {
            FontStyle style = bold ? FontStyle.Bold : FontStyle.Regular;
            return family != null && Has(text) ? new Font(family, pixels, style, GraphicsUnit.Pixel) : new Font(Spare, pixels, style, GraphicsUnit.Pixel);
        }

        // Windows draws small letters with few shades, and the strokes get uneven. So they are written four times as large
        // and made smaller here: every pixel is then exactly as dark as the part of it that is covered.
        const int Finer = 4;
        static readonly Dictionary<string, Bitmap> written = new Dictionary<string, Bitmap>();

        public static void Write(Graphics g, string text, Font font, Rectangle place, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || place.Width <= 0 || place.Height <= 0) return;
            string name = text + "\n" + font.Size + (font.Bold ? "b" : "") + place.Width + "x" + place.Height + " " + color.ToArgb() + " " + (int)flags;
            lock (written)
            {
                Bitmap b;
                if (!written.TryGetValue(name, out b))
                {
                    if (written.Count > 250) { foreach (Bitmap old in written.Values) old.Dispose(); written.Clear(); }
                    written[name] = b = Written(text, font, place.Size, color, flags);
                }
                g.DrawImage(b, place, 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
            }
        }

        static Bitmap Written(string text, Font font, Size size, Color color, TextFormatFlags flags)
        {
            int w = size.Width, h = size.Height, wide = w * Finer;
            int[] large;
            using (Native.Canvas canvas = new Native.Canvas(wide, h * Finer))
            {
                using (Graphics g = canvas.Draw())
                using (Font f = For(text, font.Size * Finer, font.Bold))
                {
                    g.Clear(Color.White);
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    TextRenderer.DrawText(g, text, f, new Rectangle(0, 0, wide, h * Finer), Color.Black, flags);
                }
                large = canvas.Read();
            }
            int[] pixels = new int[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int white = 0;
                    for (int j = 0; j < Finer; j++)
                        for (int i = 0; i < Finer; i++) white += large[(y * Finer + j) * wide + x * Finer + i] >> 8 & 255;
                    double dark = 1 - white / (255.0 * Finer * Finer);
                    if (dark > 0) pixels[y * w + x] = (int)(255 * Math.Pow(dark, 0.95) + 0.5) << 24 | color.ToArgb() & 0xFFFFFF;
                }
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Glass.Fill(b, pixels);
            return b;
        }

        // The size in pixels
        public static SizeF Measure(string text, Font font, int width, TextFormatFlags flags)
        {
            using (Font f = For(text, font.Size * Finer, font.Bold))
            {
                Size s = TextRenderer.MeasureText(text, f, new Size(Math.Min(width, 100000) * Finer, int.MaxValue), flags);
                return new SizeF((float)s.Width / Finer, (float)s.Height / Finer);
            }
        }

        // For a text box: it does not ask for a smoothing itself
        public static IntPtr ForBox(Font f)
        {
            LogFont l = new LogFont();
            l.Height = -(int)Math.Round(f.Size);
            l.Weight = f.Bold ? 700 : 400;
            l.Charset = 1;      // DEFAULT_CHARSET
            l.Quality = 5;      // CLEARTYPE_QUALITY: many shades, while the older smoothing has only a few
            l.Name = f.Name;
            return CreateFontIndirect(l);
        }

        public static void Free(IntPtr font) { if (font != IntPtr.Zero) DeleteObject(font); }
    }

    // Windows writes the text in here, and would draw the rounded letters uneven. Its own font is made for this, and is on every PC.
    class LetterBox : TextBox
    {
        const int WM_SETFONT = 0x30;
        IntPtr used;

        public LetterBox(float pixels) { Font = new Font(Fonts.Spare, pixels, GraphicsUnit.Pixel); }

        // Windows does not offer this in a box of several lines
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k != (Keys.Control | Keys.A)) return base.ProcessCmdKey(ref m, k);
            SelectAll();
            return true;
        }

        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UseSmooth(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UseSmooth(); }

        void UseSmooth()
        {
            if (!IsHandleCreated) return;
            IntPtr old = used;
            used = Fonts.ForBox(Font);
            Native.SendMessage(Handle, WM_SETFONT, used, new IntPtr(1));
            Fonts.Free(old);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Fonts.Free(used);
            used = IntPtr.Zero;
        }
    }
}
