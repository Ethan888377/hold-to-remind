// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace HoldToRemind
{
    // The sounds, and the key to hold. Every change counts at once, so there is nothing to save or to cancel.
    class SettingsForm : GlassForm
    {
        readonly SoundCard[] cards = new SoundCard[Sounds.Sets.Length];
        readonly Switch sound = new Switch();
        readonly KeyButton key;
        readonly Action<Keys> change;
        KeyList keys, next;     // the one opened last, and the one for the next time
        readonly System.Windows.Forms.Timer soon = new System.Windows.Forms.Timer();     // when everything has come to rest: making a list takes a moment
        Keys used;
        DateTime listClosed;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        SoundCard playing;

        public SettingsForm(Keys usedKey, Action<Keys> change, EventHandler list, EventHandler create) : base(540, 496)
        {
            used = usedKey;
            this.change = change;
            Text = "松手记 设置";
            Middle = Centre();
            sound.Put(Px(464, 80, 48, 28));
            sound.AccessibleName = "播放提示音";
            sound.Checked = Sounds.On;
            sound.Click += delegate { Sounds.On = sound.Checked; if (!Sounds.On) StopTrial(); ShowSounds(); };
            sound.Moved += delegate { foreach (SoundCard c in cards) if (c.Pale != 1 - sound.Share) { c.Pale = 1 - sound.Share; c.Invalidate(); } };
            Controls.Add(sound);
            for (int i = 0; i < cards.Length; i++)
            {
                SoundCard card = new SoundCard(Sounds.Sets[i], Sounds.Names[i], TextFont(Sounds.Names[i], 17, false));
                card.Put(Px(28 + i % 2 * 248, 131 + i / 2 * 104, 236, 92));
                card.Checked = card.Set == Sounds.Chosen;
                card.Click += delegate { Try(card); };
                cards[i] = card;
                Controls.Add(card);
            }
            key = new KeyButton();
            key.Font = TextFont("", 15, true);
            key.Text = Ui.KeyName(used);
            key.Put(Px(374, 351, 138, 44));
            // Already when it is pressed, like other lists. When the list is open, pressing the button only closes it.
            key.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left && (DateTime.Now - listClosed).TotalMilliseconds > 200) OpenKeys(); };
            key.Click += delegate(object sender, EventArgs e) { if (!(e is MouseEventArgs)) OpenKeys(); };
            Controls.Add(key);
            GlassButton done = Button("完成", true, delegate { Close(); });
            done.Put(Px(414, 426, 98, 44));
            CancelButton = done;
            // Some taskbar tools show a menu of their own for the icon. Then this is the way to the reminders.
            AddLink("查看提醒", Sign.List, 28, list);
            AddLink("新建提醒", Sign.Plus, 168, create);

            foreach (SoundCard c in cards) c.Pale = Sounds.On ? 0 : 1;

            timer.Interval = 30;
            timer.Tick += delegate { Follow(); };
            ShowSounds();
            Shape(540, 496, 36, 5);
        }

        void AddLink(string text, Sign sign, int x, EventHandler action)
        {
            SignButton b = new SignButton(sign);
            b.Text = text;
            b.Font = TextFont(text, 15, true);
            b.Put(Px(x, 426, 130, 44));
            b.Click += delegate { StopTrial(); action(this, EventArgs.Empty); };      // this window stays, and is there again afterwards
            Controls.Add(b);
        }

        // Chosen, saved and played with one click. On a card that is grey because of the silence, this turns the sounds on again.
        void Try(SoundCard card)
        {
            Sounds.Chosen = card.Set;
            Sounds.On = sound.Checked = true;
            StopTrial();
            playing = card;
            Sounds.Try(card.Set);
            timer.Start();
            card.Clock.Restart();
            ShowSounds();
        }

        void StopTrial()
        {
            Sounds.EndTrial();
            timer.Stop();
            if (playing != null) { playing.Clock.Reset(); playing.Invalidate(); }
            playing = null;
        }

        void Follow()
        {
            if (playing == null) return;
            if (playing.Clock.Elapsed.TotalSeconds > playing.Seconds) { playing.Clock.Reset(); timer.Stop(); }
            playing.Invalidate();
        }

        void ShowSounds()
        {
            foreach (SoundCard c in cards) { c.Checked = c.Set == Sounds.Chosen; c.Invalidate(); }
            Invalidate();
        }

        void OpenKeys()
        {
            if (keys != null && !keys.IsDisposed && !keys.Going) return;
            Prepare();
            keys = next;
            next = null;
            keys.Open(this, RectangleToScreen(key.Seen));
        }

        // Made before it is needed, so that it is there at once
        void Prepare()
        {
            if (next != null || IsDisposed) return;
            next = new KeyList(used, delegate(Keys k)
            {
                used = k;
                key.Text = Ui.KeyName(k);
                change(k);
            });
            next.Deactivate += delegate { listClosed = DateTime.Now; };
            next.FormClosed += delegate { if (!IsDisposed) soon.Start(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            soon.Interval = 500;
            soon.Tick += delegate { soon.Stop(); Prepare(); };
            soon.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Write(g, "设置", 21, true, Ui.Ink, 28, 26, 200, 31);
            Write(g, "提示音", 17, true, Ui.Ink, 28, 72, 300, 25);
            Write(g, Sounds.On ? "点一下就能试听，选中的马上生效" : "已静音，到时间仍然会弹窗提醒", 14, false, Ui.Muted, 28, 97, 400, 21);
            Write(g, "按住说话的键", 17, true, Ui.Ink, 28, 351, 300, 25);
            Write(g, "按住说，松开自动保存", 14, false, Ui.Muted, 28, 376, 300, 21);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopTrial();
            timer.Dispose();
            soon.Dispose();
            if (next != null) next.Dispose();
            base.OnFormClosed(e);
        }
    }

    // A small sheet of glass that goes away with a choice, with Escape, or with a click elsewhere
    class ChoiceSheet : GlassForm
    {
        bool going;
        protected override bool Stays { get { return false; } }

        protected ChoiceSheet(int width, int height) : base(width, height)
        {
            ShowInTaskbar = false;
            KeyPreview = true;
        }

        // The window behind gets the keyboard before this one is gone
        protected void GoBack()
        {
            if (going) return;
            going = true;
            if (Owner != null) Owner.Activate();
            FadeAway();         // after that, or the window behind would come in front of the picture
        }

        public bool Going { get { return going; } }

        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) GoBack(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!going) { going = true; BeginInvoke(new MethodInvoker(FadeAway)); } }
        protected override void OnMouseDown(MouseEventArgs e) { }       // it stays at its place
    }

    // All keys at once, above the button and as wide as the settings, so that the buttons below stay free
    class KeyList : ChoiceSheet
    {
        const int Wide = 484, High = 214;

        readonly KeyPad pad;

        public KeyList(Keys used, Action<Keys> pick) : base(Wide, High)
        {
            Text = "按住说话的键";
            pad = new KeyPad(used, S);
            pad.Bounds = Px(12, 12, Wide - 24, High - 24);
            pad.Picked += delegate(Keys k) { if (Going) return; GoBack(); pick(k); };
            Controls.Add(pad);
            ActiveControl = pad;
            Shape(Wide, High, 24, 5);
            MakeReady();
        }

        // "from": the button on the screen
        public void Open(Form owner, Rectangle from)
        {
            Middle = new Point(from.Right - Px(Wide) + Px(Wide) / 2, from.Top - Px(6) - Px(High) + Px(High) / 2);
            Location = new Point(from.Right - Px(Wide), from.Top - Px(6) - Px(High));
            Show(owner);
        }

        protected override bool SeesBehind { get { return false; } }
        protected override bool KeepsSize { get { return true; } }
    }

    // The keys to choose from. One control and not twenty, so that the glow is drawn in one go.
    class KeyPad : Control
    {
        const int Columns = 4;
        static readonly int Rows = (Tray.Choices.Length + Columns - 1) / Columns;
        readonly float s;
        readonly int used;
        readonly Glow glow;
        int over = -1, pressed = -1;
        public event Action<Keys> Picked;

        public KeyPad(Keys usedKey, float scale)
        {
            s = scale;
            used = Array.IndexOf(Tray.Choices, usedKey);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.Selectable, true);
            glow = new Glow(delegate(Rectangle changed) { if (IsDisposed) return; Invalidate(changed); Update(); });
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "按住说话的键";
        }

        Rectangle CellOf(int i)
        {
            int c = i % Columns, r = i / Columns, x = Width * c / Columns, y = Height * r / Rows;
            return new Rectangle(x, y, Width * (c + 1) / Columns - x, Height * (r + 1) / Rows - y);
        }

        RectangleF BodyOf(int i) { return RectangleF.Inflate(CellOf(i), -3 * s, -2 * s); }

        int At(Point p)
        {
            if (!ClientRectangle.Contains(p)) return -1;
            int i = p.Y * Rows / Height * Columns + p.X * Columns / Width;
            return i < Tray.Choices.Length ? i : -1;
        }

        void Hover(int i)
        {
            if (i == over) return;
            if (over >= 0) Invalidate(CellOf(over));
            over = i;
            AccessibleDescription = i < 0 ? "" : Ui.KeyName(Tray.Choices[i]);
            if (i < 0) { glow.Leave(); return; }
            Invalidate(CellOf(i));
            glow.GoTo(BodyOf(i), 13 * s, Color.FromArgb(60, Ui.Ring), Color.FromArgb(190, Ui.Ring));
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Hover(At(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed = e.Button == MouseButtons.Left ? At(e.Location) : -1;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = pressed;
            pressed = -1;
            Invalidate();
            if (i >= 0 && i == At(e.Location)) Pick(i);
        }

        void Pick(int i) { if (Picked != null) Picked(Tray.Choices[i]); }

        protected override bool IsInputKey(Keys k)
        {
            k &= Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int at = over >= 0 ? over : used;
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { if (at >= 0) Pick(at); return; }
            int by = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -Columns : e.KeyCode == Keys.Down ? Columns : 0;
            if (by != 0 && at + by >= 0 && at + by < Tray.Choices.Length) Hover(at + by);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (used >= 0) Fill(g, used, Ui.Main);
            if (over >= 0) Fill(g, over, Color.FromArgb(pressed == over ? 90 : 35, Ui.Ring));      // the key under the mouse at once, the glow follows
            glow.Draw(g, 0, 0);
            for (int i = 0; i < Tray.Choices.Length; i++)
            {
                string name = Ui.KeyName(Tray.Choices[i]);
                using (Font f = Fonts.For(name, 15 * s, i == used))
                    Fonts.Write(g, name, f, CellOf(i), i == used || i == over ? Ui.MainText : Ui.Ink,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }

        void Fill(Graphics g, int i, Color c)
        {
            using (GraphicsPath p = Glass.Rounded(BodyOf(i), 13 * s))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
    }

    // The menu of the icon at the bottom right of the screen
    class TrayMenu : ChoiceSheet
    {
        const int Wide = 206, Row = 40, Edge = 8, Gap = 11, High = 4 * Row + Gap + 2 * Edge;

        public TrayMenu(Point mouse, EventHandler create, EventHandler list, EventHandler settings, EventHandler quit) : base(Wide, High)
        {
            Text = "松手记 菜单";
            // Beside the mouse, on the side where there is room
            Rectangle area = Screen.FromPoint(mouse).WorkingArea;
            int left = mouse.X + Px(Wide) <= area.Right ? mouse.X : mouse.X - Px(Wide), top = mouse.Y + Px(High) <= area.Bottom ? mouse.Y : mouse.Y - Px(High);
            left = Math.Max(area.Left, Math.Min(area.Right - Px(Wide), left));
            top = Math.Max(area.Top, Math.Min(area.Bottom - Px(High), top));
            Middle = new Point(left + Px(Wide) / 2, top + Px(High) / 2);
            Add("新建提醒", Sign.Plus, 0, create);
            Add("查看提醒", Sign.List, Row, list);
            Add("设置", Sign.Sliders, 2 * Row, settings);
            Add("退出（不再提醒）", Sign.Power, 3 * Row + Gap, quit);
            Shape(Wide, High, 22, 5);
        }

        void Add(string text, Sign sign, int y, EventHandler action)
        {
            Choice b = new Choice(sign, Row);
            b.Text = text;
            b.Font = TextFont(text, 15, false);
            b.Bounds = Px(Edge, Edge + y, Wide - 2 * Edge, Row);
            b.Click += delegate { GoBack(); action(this, EventArgs.Empty); };
            Controls.Add(b);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float y = (Edge + 3 * Row + Gap / 2f) * S;
            using (Pen p = new Pen(Color.FromArgb(150, Ui.Line), S)) e.Graphics.DrawLine(p, 20 * S, y, (Wide - 20) * S, y);
        }
    }

    enum Sign { Plus, List, Sliders, Power }

    // One line of a menu
    class Choice : Button
    {
        readonly Sign sign;
        readonly float row;

        public Choice(Sign itsSign, float height) { sign = itsSign; row = height; }

        RectangleF Body
        {
            get
            {
                float s = Height / row;
                return new RectangleF(2 * s, 2 * s, Width - 4 * s, Height - 4 * s);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            RectangleF area = Body;
            area.Offset(Location);
            ((GlassForm)Parent).Hover(this, area, 13 * Height / row, Color.FromArgb(75, Ui.Ring), Color.FromArgb(150, Ui.Ring));
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e) { ((GlassForm)Parent).Unhover(this); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Height / row;
            if (Focused && ShowFocusCues) using (GraphicsPath p = Glass.Rounded(Body, 13 * s)) using (Pen ring = new Pen(Ui.MainText, 2 * s)) g.DrawPath(ring, p);
            DrawSign(g, sign, 13 * s, (Height - 20 * s) / 2, s);
            int left = (int)(43 * s);
            Fonts.Write(g, Text, Font, new Rectangle(left, 0, Width - left, Height), Ui.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        // In a square of 20
        public static void DrawSign(Graphics g, Sign sign, float x, float y, float s)
        {
            using (Pen p = new Pen(Ui.MainText, 1.8f * s))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                float[][] lines = sign == Sign.Plus ? new float[][] { new float[] { 10, 4, 10, 16 }, new float[] { 4, 10, 16, 10 } }
                    : sign == Sign.List ? new float[][] { new float[] { 7.5f, 5, 17, 5 }, new float[] { 7.5f, 10, 17, 10 }, new float[] { 7.5f, 15, 17, 15 },
                        new float[] { 3.4f, 5, 3.6f, 5 }, new float[] { 3.4f, 10, 3.6f, 10 }, new float[] { 3.4f, 15, 3.6f, 15 } }
                    : sign == Sign.Sliders ? new float[][] { new float[] { 3, 6, 10, 6 }, new float[] { 15, 6, 17, 6 }, new float[] { 3, 14, 5, 14 }, new float[] { 10, 14, 17, 14 } }
                    : new float[][] { new float[] { 10, 3, 10, 9.5f } };
                foreach (float[] l in lines) g.DrawLine(p, x + l[0] * s, y + l[1] * s, x + l[2] * s, y + l[3] * s);
                if (sign == Sign.Power) g.DrawArc(p, x + 3.5f * s, y + 4 * s, 13 * s, 13 * s, -55, 290);
                if (sign != Sign.Sliders) return;
                g.DrawEllipse(p, x + 10.2f * s, y + 3.7f * s, 4.6f * s, 4.6f * s);
                g.DrawEllipse(p, x + 5.2f * s, y + 11.7f * s, 4.6f * s, 4.6f * s);
            }
        }
    }

    // One set of sounds, with the shape of its starting sound
    class SoundCard : RadioButton
    {
        const int Bars = 26;
        public readonly string Set;
        public readonly Stopwatch Clock = new Stopwatch();
        public readonly double Seconds;
        public float Pale;          // 0 to 1, without sounds
        readonly Bulge bulge;
        readonly float[] heights;
        Bitmap wave;
        static readonly Dictionary<string, float[]> shapes = new Dictionary<string, float[]>();

        public SoundCard(string set, string name, Font font)
        {
            Set = set;
            Text = name;
            Font = font;
            AccessibleName = name + "，点一下试听";
            bulge = new Bulge(this);
            float[] shape;
            lock (shapes) if (!shapes.TryGetValue(set, out shape)) shapes[set] = shape = ShapeOf(set);
            heights = shape;
            Seconds = shape[Bars];
        }

        // The heights of the bars, and after them the length in seconds
        static float[] ShapeOf(string set)
        {
            float[] heights = new float[Bars + 1];
            byte[] wav = Sounds.File(set, Sounds.Start);
            int n = Sounds.Length(wav) / 4;       // 16 bits, two channels
            heights[Bars] = n / 44100f;
            float largest = 0;
            for (int i = 0; i < Bars; i++)
            {
                double sum = 0;
                int from = n / Bars * i, to = n / Bars * (i + 1);
                for (int j = from; j < to; j++)
                {
                    double v = Math.Max(Math.Abs((int)BitConverter.ToInt16(wav, Sounds.FileHeader + 4 * j)), Math.Abs((int)BitConverter.ToInt16(wav, Sounds.FileHeader + 4 * j + 2)));
                    sum += v * v;
                }
                heights[i] = (float)Math.Sqrt(sum / (to - from));
                largest = Math.Max(largest, heights[i]);
            }
            for (int i = 0; i < Bars; i++) heights[i] = Math.Max(4, 26 * (float)Math.Pow(heights[i] / Math.Max(1, largest), 0.6));
            return heights;
        }

        public void Put(Rectangle place) { bulge.Put(place, place.Height / 92f); }

        protected override void OnMouseEnter(EventArgs e)
        {
            bulge.Enter();
            float s = bulge.Place.Height / 92f;
            RectangleF halo = RectangleF.Inflate(bulge.Place, 3.5f * s, 3.5f * s);
            halo.Offset(Location);
            ((GlassForm)Parent).Hover(this, halo, 24 * s, Color.FromArgb(105, Ui.Ring), Color.Transparent);
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e) { bulge.Leave(); ((GlassForm)Parent).Unhover(this); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) bulge.Down(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { bulge.Up(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            GlassForm glass = (GlassForm)Parent;
            glass.DrawFace(e.Graphics, ClientRectangle, Bounds);
            DrawCard(e.Graphics);
            if (Pale > 0) glass.DrawVeil(e.Graphics, ClientRectangle, Bounds, 0.55f * Pale);
        }

        void DrawCard(Graphics g)
        {
            int wide = bulge.Place.Width, high = bulge.Place.Height;
            float s = high / 92f;
            g.TranslateTransform(bulge.Place.X, bulge.Place.Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Glass.Rounded(bulge.Around(new RectangleF(1.5f * s, 1.5f * s, wide - 3 * s, high - 3 * s), s), 20 * s))
            using (SolidBrush b = new SolidBrush(Checked ? Color.FromArgb(227, 238, 252) : Bulge.Mix(Color.FromArgb(199, 255, 255, 255), Color.FromArgb(245, 236, 244, 254), bulge.Share)))
            using (Pen line = new Pen(Checked ? Ui.Ring : Ui.ButtonLine, (Checked ? 2 : 1) * s))
            {
                g.FillPath(b, p);
                g.DrawPath(line, p);
                if (Focused && ShowFocusCues) using (Pen ring = new Pen(Ui.MainText, 2 * s)) g.DrawPath(ring, p);
            }
            Fonts.Write(g, Text, Font, new Rectangle((int)(14 * s), (int)(11 * s), wide / 2, (int)(25 * s)), Ui.Ink, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            RectangleF mark = new RectangleF(200 * s, 12 * s, 22 * s, 22 * s);
            if (Checked)
            {
                using (SolidBrush b = new SolidBrush(Ui.Sign)) g.FillEllipse(b, mark);
                Tick(g, Color.White, mark.X + 11 * s, mark.Y + 11 * s, s);
            }
            else
            {
                g.FillEllipse(Brushes.White, mark);
                using (Pen p = new Pen(Color.FromArgb(185, 207, 232), 1.5f * s)) g.DrawEllipse(p, mark);
            }
            if (Clock.IsRunning) DrawWave(g, s, Clock.Elapsed.TotalSeconds / Seconds * Bars);
            else
            {
                // Kept as a picture, so that nothing but the glass is new while the card moves under the mouse
                if (wave == null)
                {
                    wave = new Bitmap(wide, high, PixelFormat.Format32bppPArgb);
                    using (Graphics w = Graphics.FromImage(wave)) { w.SmoothingMode = SmoothingMode.AntiAlias; DrawWave(w, s, 0); }
                }
                g.DrawImage(wave, new Rectangle(0, 0, wide, high), 0, 0, wide, high, GraphicsUnit.Pixel);
            }
            g.ResetTransform();
        }

        // The sign for playing, and the shape of the sound
        void DrawWave(Graphics g, float s, double played)
        {
            using (SolidBrush b = new SolidBrush(Ui.Main)) g.FillEllipse(b, 14 * s, 50 * s, 30 * s, 30 * s);
            using (SolidBrush b = new SolidBrush(Ui.MainText)) g.FillPolygon(b, new PointF[] { new PointF(25.5f * s, 59.5f * s), new PointF(25.5f * s, 70.5f * s), new PointF(35 * s, 65 * s) });
            for (int i = 0; i < Bars; i++)
                using (SolidBrush b = new SolidBrush(i < played ? Ui.FirstBar : Color.FromArgb(195, 214, 236)))
                using (GraphicsPath p = Glass.Rounded(new RectangleF((56 + 6 * i) * s, (65 - heights[i] / 2) * s, 3 * s, heights[i] * s), 1.5f * s)) g.FillPath(b, p);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && wave != null) wave.Dispose();
            wave = null;
            base.Dispose(disposing);
        }

        static void Tick(Graphics g, Color color, float x, float y, float s)
        {
            using (Pen p = new Pen(color, 2.2f * s))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(x - 3.6f * s, y + 0.3f * s), new PointF(x - 1.1f * s, y + 2.8f * s), new PointF(x + 3.7f * s, y - 2.5f * s) });
            }
        }
    }

    // Opens a list
    class KeyButton : GlassButton
    {
        public KeyButton() : base(false) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle place = Bulge.Place;
            float s = place.Height / 44f, x = place.Right - 24 * s, y = place.Y + 21 * s;
            using (Pen p = new Pen(Color.FromArgb(51, 65, 85), 2 * s))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                e.Graphics.DrawLines(p, new PointF[] { new PointF(x - 4.5f * s, y - 2.2f * s), new PointF(x, y + 2.3f * s), new PointF(x + 4.5f * s, y - 2.2f * s) });
            }
        }
    }

    // A round button with a microphone, to be held down while speaking. Rings around it follow the voice.
    class TalkButton : JellyButton
    {
        const int Around = 13;          // room for the rings, in units of the design
        readonly Spring on = new Spring(260, 24), loud = new Spring(420, 24);
        readonly Func<float, bool> step;
        public Action<Graphics> Field;  // draws what is behind

        public TalkButton()
        {
            step = Step;
            SetStyle(ControlStyles.Selectable, false);      // the keyboard stays with the text
            AccessibleName = "按住说话";
            TabStop = false;
        }

        public void PutRound(Rectangle place)
        {
            int room = place.Height * Around / 40;
            Bounds = Rectangle.Inflate(place, room, room);
            Bulge.Place = new Rectangle(room, room, place.Width, place.Height);
        }

        // Loudness from 0 to 1
        public void Hear(float level)
        {
            if (on.To == 0) Bulge.Up();     // it swells again under the finger once it listens
            on.To = 1;
            loud.To = level;
            Motion.Run(step);
        }

        public void Rest()
        {
            if (on.To == 0 && loud.To == 0) return;
            on.To = loud.To = 0;
            Motion.Run(step);
        }

        bool Step(float seconds)
        {
            if (IsDisposed) return false;
            bool moving = on.Step(seconds, 0.1f) | loud.Step(seconds, 0.15f);
            Invalidate();
            return moving;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            GraphicsState state = g.Save();
            g.TranslateTransform(-Left, -Top);
            Field(g);
            g.Restore(state);
            Rectangle place = Bulge.Place;
            float s = place.Height / 40f, share = Math.Max(0, Math.Min(1, on.Now)), voice = Math.Max(0, loud.Now);
            float x = place.X + place.Width / 2f, y = place.Y + place.Height / 2f;
            Ring(g, x, y, (17 + 14.5f * Math.Min(1, voice)) * s, (int)(42 * share));
            Ring(g, x, y, (17 + 8 * Math.Min(1, voice)) * s, (int)(74 * share));
            RectangleF body = Bulge.Around(new RectangleF(x - 17 * s, y - 17 * s, 34 * s, 34 * s), 0.8f * s);
            Color back = Bulge.Mix(Color.FromArgb(234, 243, 254), Color.FromArgb(204, 224, 251), Bulge.Share);
            back = Bulge.Press(back, Color.FromArgb(184, 211, 248));
            using (SolidBrush b = new SolidBrush(Bulge.Mix(back, Ui.Sign, share))) g.FillEllipse(b, body);
            using (Pen line = new Pen(Bulge.Mix(Ui.MainLine, Ui.Sign, share), s)) g.DrawEllipse(line, body);
            Color sign = Bulge.Mix(Ui.MainText, Color.White, share);
            float u = s * (1 + 0.08f * Math.Min(1, voice));
            using (SolidBrush b = new SolidBrush(sign))
            using (GraphicsPath p = Glass.Rounded(new RectangleF(x - 3 * u, y - 8.5f * u, 6 * u, 10.5f * u), 3 * u)) g.FillPath(b, p);
            using (Pen p = new Pen(sign, 1.7f * u))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawArc(p, x - 5.8f * u, y - 6.6f * u, 11.6f * u, 11.6f * u, 12, 156);
                g.DrawLine(p, x, y + 5.2f * u, x, y + 8 * u);
            }
        }

        static void Ring(Graphics g, float x, float y, float r, int strength)
        {
            if (strength > 0) using (SolidBrush b = new SolidBrush(Color.FromArgb(strength, Ui.Sign))) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }
    }

    // A pale button with a sign and a word
    class SignButton : JellyButton
    {
        readonly Sign sign;

        public SignButton(Sign itsSign) { sign = itsSign; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle place = Bulge.Place;
            float s = place.Height / 44f, x = place.X + 16 * s, y = place.Y + 11 * s;
            RectangleF body = Bulge.Around(new RectangleF(place.X + 1, place.Y + 1, place.Width - 2, place.Height - 2 - 2 * s), s);       // as high as the buttons with a shadow
            using (GraphicsPath p = Glass.Rounded(body, body.Height / 2))
            using (SolidBrush b = new SolidBrush(Bulge.Press(Bulge.Mix(Color.FromArgb(234, 243, 254), Color.FromArgb(204, 224, 251), Bulge.Share), Color.FromArgb(184, 211, 248))))
            using (Pen line = new Pen(Bulge.Mix(Color.FromArgb(205, 222, 243), Ui.Ring, Bulge.Share), s))
            {
                g.FillPath(b, p);
                g.DrawPath(line, p);
                if (Focused && ShowFocusCues) using (Pen ring = new Pen(Ui.MainText, 2 * s)) g.DrawPath(ring, p);
            }
            Choice.DrawSign(g, sign, x, y, s);
            Fonts.Write(g, Text, Font, new Rectangle(place.X + (int)(44 * s), place.Y, place.Width - (int)(44 * s), place.Height - (int)(2 * s)), Ui.MainText, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
