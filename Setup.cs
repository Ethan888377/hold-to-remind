// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace HoldToRemind
{
    // The window of the installer and of the uninstaller. The work is done by installer/setup.nsi, which has no window of its own.
    // Both talk through empty files in one folder:
    //   this window: "alive" exists while it is open, "forget" and "go" when the user starts
    //   the installer: "begin", "last" and "done" for its steps, "running" or "failed" when it has to stop
    class SetupForm : GlassForm
    {
        enum Page { Start, Work, Finish, Message }
        const float Side = 236, Wide = 404;
        static FileStream alive;        // Windows deletes the file when this program ends, in whatever way
        readonly string folder, target = Program.Folder;
        readonly bool removing;
        readonly long total;            // bytes to install, or bytes there before uninstalling
        readonly Process installer;
        readonly GlassButton main, cancel;
        readonly CloseButton close;
        readonly Switch keep;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Image logo;
        Page page;
        float shown;                    // the progress bar follows a little slower
        bool last, forgotten;
        string[] message = { "", "", "", "" };

        // Arguments: /setup, /uninstall or /message, then the folder or the message, the installer's process and the size
        public static bool Asked(string[] args) { return args.Length > 1 && (args[0] == "/setup" || args[0] == "/uninstall" || args[0] == "/message"); }

        public static void Start(string[] args)
        {
            if (args[0] == "/message") { Application.Run(new SetupForm(args[1])); return; }
            alive = new FileStream(Path.Combine(args[1], "alive"), FileMode.Create, FileAccess.Write, FileShare.Delete, 1, FileOptions.DeleteOnClose);
            Application.Run(new SetupForm(args[0] == "/uninstall", args[1], int.Parse(args[2]), long.Parse(args[3])));
        }

        SetupForm() : base(680, 480)
        {
            Text = "松手记 HoldToRemind";
            Middle = Centre();
            logo = Image.FromStream(new MemoryStream(Fonts.Resource("logo.png")));
            main = Button("", true, delegate { Next(); });
            cancel = Button("取消 Cancel", false, delegate { Close(); });
            close = new CloseButton();
            close.Put(Px(624, 18, 32, 32));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            keep = new Switch();
            keep.Put(Px(572, 247, 48, 28));
            keep.Checked = keep.OnCard = true;
            keep.AccessibleName = "保留已保存的提醒 Keep my reminders";
            Controls.Add(keep);
            AcceptButton = main;
            CancelButton = cancel;
            timer.Interval = 15;
            timer.Tick += delegate { Tick(); };
        }

        SetupForm(string what) : this()
        {
            SayWhy(what);
            Show(Page.Message);
        }

        SetupForm(bool uninstall, string files, int process, long size) : this()
        {
            removing = uninstall;
            folder = files;
            total = removing ? SizeOf(target) : size;
            Text = removing ? "卸载松手记 Uninstall HoldToRemind" : "安装松手记 Install HoldToRemind";
            try { installer = Process.GetProcessById(process); }
            catch (ArgumentException) { }
            Show(Page.Start);
            timer.Start();
        }

        void SayWhy(string what)
        {
            if (what == "open") message = new string[] { "安装程序已经打开了", "Setup is already open", "请在已经打开的窗口里继续。", "Please go on in the window that is already open." };
            else if (what == "space") message = new string[] { "硬盘空间不足", "Not enough disk space", "需要约 320 MB。清理出空间后，再运行安装程序。", "About 320 MB is needed. Free some space, then run setup again." };
            else if (what == "running") message = new string[] { "松手记还在运行", "HoldToRemind is still running", "请右键右下角的松手记图标，点“退出”，再重新运行。", "Exit it from its icon at the bottom right of the screen, then run this again." };
            else if (removing) message = new string[] { "卸载没有完成", "Not uninstalled", "请重新运行卸载程序。", "Please run the uninstaller again." };
            else message = new string[] { "安装没有完成", "Not installed", "请重新运行安装程序。", "Please run the installer again." };
        }

        void Show(Page p)
        {
            Remember();
            page = p;
            Flash.Go(0, new Light(0.22f, 120, 0));
            Spot = new PointF(118, 176);
            Lit = !removing;
            cancel.Visible = p == Page.Start;
            keep.Visible = p == Page.Start && removing;
            close.Visible = main.Visible = p != Page.Work;
            main.Text = p == Page.Start ? removing ? "卸载 Uninstall" : "安装 Install" : p == Page.Finish && !removing ? "完成 Finish" : "关闭 Close";
            int width = p == Page.Start && removing ? 148 : p == Page.Start ? 142 : 144;
            main.Put(Px(640 - width, 408, width, 44));
            cancel.Put(Px(640 - width - 12 - 136, 408, 136, 44));
            Shape(680, 480, 36, removing ? 0 : 4);
            if (main.Visible) main.Focus();
        }

        void Next()
        {
            if (page != Page.Start) { Close(); return; }
            forgotten = removing && !keep.Checked;
            if (forgotten) Tell("forget");
            Native.RemoveIcons("hold-to-remind");       // the installer ends the program
            Tell("go");
            Show(Page.Work);
        }

        void Tell(string name) { File.WriteAllText(Path.Combine(folder, name), ""); }
        bool Said(string name) { return File.Exists(Path.Combine(folder, name)); }

        // While installing or uninstalling there is no way back
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (page == Page.Work && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.ToForeground(Handle);
            Activate();
        }

        void Tick()
        {
            if (page != Page.Work && page != Page.Start) { timer.Stop(); return; }
            bool done = Said("done"), gone = !done && (installer == null || installer.HasExited);
            string problem = Said("running") ? "running" : Said("failed") || gone ? "failed" : null;
            if (problem != null) { SayWhy(problem); Show(Page.Message); return; }
            if (page != Page.Work) return;
            last = Said("last");
            float now = done ? 1 : last ? 0.99f : Said("begin") ? Math.Min(0.99f, Share()) : 0;
            shown += (now - shown) * 0.12f;
            if (done && shown > 0.995f) { shown = 1; Show(Page.Finish); return; }
            Invalidate(Px(Side - 4, 130, Wide + 8, 90));
        }

        // How much of the work is done, by the size of the files that are there
        float Share()
        {
            if (total <= 0) return 0;
            float part = (float)SizeOf(target) / total;
            return removing ? 1 - part : part;
        }

        // Reminders and settings are small, and count too little to be seen
        static long SizeOf(string folder)
        {
            long sum = 0;
            try
            {
                foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    try { sum += new FileInfo(f).Length; } catch (IOException) { }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return sum;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawSide(g);
            if (page == Page.Start && !removing) DrawInstall(g);
            if (page == Page.Start && removing) DrawUninstall(g);
            if (page == Page.Work) DrawWork(g);
            if (page == Page.Finish && !removing) DrawInstalled(g);
            if (page == Page.Finish && removing)
            {
                Head(g, "已卸载", "Uninstalled");
                Two(g, 118, "松手记已经从这台电脑上删除。", "HoldToRemind has been removed from this computer.");
                if (forgotten) Two(g, 188, "已保存的提醒也已删除。", "Your reminders were removed too.");
                else Two(g, 188, "你的提醒还留着，重新安装就能接着用。", "Your reminders are kept. Install again to use them.");
            }
            if (page == Page.Message)
            {
                Head(g, message[0], message[1]);
                Two(g, 118, message[2], message[3]);
            }
        }

        void DrawSide(Graphics g)
        {
            bool gone = page == Page.Finish && removing;
            for (int i = 4; i >= 1 && !gone; i--)
                using (GraphicsPath p = Glass.Rounded(new RectangleF((60 - i) * S, (127 - i) * S, (116 + 2 * i) * S, (116 + 2 * i) * S), (31 + i) * S))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(11, 40, 84, 150))) g.FillPath(b, p);
            using (ImageAttributes look = new ImageAttributes())
            {
                ColorMatrix pale = new ColorMatrix();       // once the program is gone
                pale.Matrix33 = 0.55f;
                if (gone) look.SetColorMatrix(pale);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(logo, Px(56, 119, 124, 124), 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, look);
                g.PixelOffsetMode = PixelOffsetMode.Default;
            }
            Centred(g, "松手记", 31, true, Ui.Ink, 265, 45);
            Centred(g, "HoldToRemind", 17, false, Ui.Muted, 310, 25);
        }

        void Centred(Graphics g, string text, float size, bool bold, Color color, float y, float h)
        {
            float w = WidthOf(text, size, bold);
            Write(g, text, size, bold, color, Side / 2 - w / 2, y, w + 4, h);
        }

        void Head(Graphics g, string title, string english)
        {
            Write(g, title, 27, true, Ui.Ink, Side, 36, Wide - 24, 40);
            Write(g, english, 16, false, Ui.Muted, Side, 75, Wide - 24, 24);
        }

        // Chinese, and the same in English below it. Returns where it ends.
        float Two(Graphics g, float y, string text, string english)
        {
            float h = Measure(text, 16, false, Wide);
            Write(g, text, 16, false, Ui.Ink, Side, y, Wide, h + 2);
            float below = Measure(english, 14, false, Wide);
            Write(g, english, 14, false, Ui.Muted, Side, y + h + 3, Wide, below + 2);
            return y + h + 3 + below;
        }

        void DrawInstall(Graphics g)
        {
            Version v = typeof(SetupForm).Assembly.GetName().Version;
            string version = v.Major + "." + v.Minor;
            Head(g, "安装松手记 " + version, "Install HoldToRemind " + version);
            float y = Two(g, 118, "按住左侧 Alt 说出时间和事情，松开自动保存，提前 10 分钟弹窗提醒。",
                "Hold left Alt, say what and when in Chinese, release. A popup reminds you 10 minutes before.") + 24;
            string[] points = {
                "不需要联网，不需要管理员权限", "No internet or administrator rights needed",
                "开机自动启动，需要约 280 MB 硬盘空间", "Starts with Windows, uses about 280 MB",
                "旧版本会被更新，已保存的提醒会保留", "Updates an older version, keeps your reminders"
            };
            for (int i = 0; i < points.Length; i += 2, y += 52)
            {
                using (SolidBrush b = new SolidBrush(Ui.Ring)) g.FillEllipse(b, Side * S, (y + 7) * S, 8 * S, 8 * S);
                Write(g, points[i], 15, true, Ui.Ink, Side + 20, y, Wide - 20, 22);
                Write(g, points[i + 1], 14, false, Ui.Muted, Side + 20, y + 21, Wide - 20, 21);
            }
        }

        void DrawUninstall(Graphics g)
        {
            Head(g, "卸载松手记", "Uninstall HoldToRemind");
            Two(g, 118, "删除松手记和语音模型，腾出约 280 MB。", "Removes HoldToRemind and its speech model, frees about 280 MB.");
            Card(g, 209, 104);
            Write(g, "保留已保存的提醒", 16, true, Ui.Ink, Side + 20, 227, 290, 24);
            Write(g, "以后重新安装，提醒还在。", 15, false, Ui.Ink, Side + 20, 251, 290, 22);
            Write(g, "Keep my reminders for a later install.", 14, false, Ui.Muted, Side + 20, 273, 290, 21);
        }

        void Card(Graphics g, float y, float h)
        {
            using (GraphicsPath p = Glass.Rounded(new RectangleF(Side * S, y * S, Wide * S, h * S), 22 * S))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(184, 255, 255, 255)))
            using (Pen line = new Pen(Color.FromArgb(195, 214, 236), S)) { g.FillPath(b, p); g.DrawPath(line, p); }
        }

        void DrawWork(Graphics g)
        {
            Head(g, removing ? "正在卸载" : "正在安装", removing ? "Uninstalling" : "Installing");
            RectangleF bar = new RectangleF(Side * S, 142 * S, Wide * S, 14 * S);
            using (GraphicsPath p = Glass.Rounded(bar, 7 * S))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(217, 255, 255, 255))) g.FillPath(b, p);
                if (shown * Wide > 1)
                {
                    RectangleF full = new RectangleF(bar.X, bar.Y, Math.Max(14, shown * Wide) * S, bar.Height);
                    using (GraphicsPath q = Glass.Rounded(full, 7 * S))
                    using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(full.X - 1, full.Y, full.Width + 2, full.Height), Color.FromArgb(185, 214, 248), Color.FromArgb(111, 166, 236), 0f)) g.FillPath(b, q);
                }
                using (Pen line = new Pen(Color.FromArgb(195, 214, 236), S)) g.DrawPath(line, p);
            }
            Write(g, last ? removing ? "正在收尾" : "正在创建快捷方式" : removing ? "正在删除语音模型" : "正在安装语音模型", 16, true, Ui.Ink, Side, 170, 300, 24);
            Write(g, last ? removing ? "Finishing" : "Creating shortcuts" : removing ? "Removing the speech model" : "Installing the speech model", 14, false, Ui.Muted, Side, 194, 300, 21);
            string percent = (int)(shown * 100 + 0.5f) + "%";
            float w = WidthOf(percent, 16, true);
            Write(g, percent, 16, true, Ui.Ink, Side + Wide - w, 170, w + 4, 24);
            if (removing) return;
            Write(g, "语音模型较大，请稍等。", 15, false, Ui.Ink, Side, 248, Wide, 22);
            Write(g, "The speech model is large, please wait.", 14, false, Ui.Muted, Side, 270, Wide, 21);
        }

        void DrawInstalled(Graphics g)
        {
            Head(g, "安装完成", "Installed");
            Two(g, 118, "松手记已经在运行，图标在屏幕右下角。", "It is running now, see the icon at the bottom right of the screen.");
            Card(g, 206, 172);
            float x = Side + 20, y = 255;
            Write(g, "现在就试试", 16, true, Ui.Ink, x, 224, 300, 24);
            Keys used = Tray.SavedKey();
            string key = Ui.KeyName(used);
            Write(g, "按住", 16, false, Ui.Ink, x, y + 2, 60, 24);
            x += WidthOf("按住", 16, false) + 8;
            float w = WidthOf(key, 16, true) + 24;
            using (GraphicsPath under = Glass.Rounded(new RectangleF(x * S, (y + 2) * S, w * S, 26 * S), 9 * S))
            using (GraphicsPath top = Glass.Rounded(new RectangleF(x * S, y * S, w * S, 26 * S), 9 * S))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(185, 207, 232)))
            using (Pen line = new Pen(Color.FromArgb(185, 207, 232), S)) { g.FillPath(b, under); g.FillPath(Brushes.White, top); g.DrawPath(line, top); }
            Write(g, key, 16, true, Ui.Ink, x + 12, y + 2, w, 24);
            Write(g, "，看到“正在听”后说", 16, false, Ui.Ink, x + w + 4, y + 2, 240, 24);
            Write(g, "“明天下午三点开会”，然后松开。", 16, false, Ui.Ink, Side + 20, y + 31, Wide - 40, 24);
            Write(g, (used == Keys.LMenu ? "Hold left Alt" : "Hold this key") + ", say the time and the task in Chinese, then release.", 14, false, Ui.Muted, Side + 20, 317, Wide - 40, 44);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); logo.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // A round cross at the top right of a sheet of glass
    class CloseButton : Button
    {
        readonly Bulge bulge;

        public CloseButton() { bulge = new Bulge(this); AccessibleName = "关闭 Close"; TabStop = false; }

        public void Put(Rectangle place) { bulge.Put(place, place.Height / 32f); }

        protected override void OnMouseEnter(EventArgs e) { bulge.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { bulge.Leave(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) bulge.Down(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { bulge.Up(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle place = bulge.Place;
            float s = place.Width / 32f, a = 11.5f * s, b = 20.5f * s;
            RectangleF body = bulge.Around(new RectangleF(place.X + 0.5f, place.Y + 0.5f, place.Width - 1.5f, place.Height - 1.5f), 0.8f * s);
            using (SolidBrush back = new SolidBrush(bulge.Press(Bulge.Mix(Color.FromArgb(191, 255, 255, 255), Ui.Over, bulge.Share), Color.FromArgb(200, 221, 249)))) g.FillEllipse(back, body);
            using (Pen p = new Pen(Ui.Muted, 1.7f * s))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawLine(p, place.X + a, place.Y + a, place.X + b, place.Y + b);
                g.DrawLine(p, place.X + b, place.Y + a, place.X + a, place.Y + b);
            }
        }
    }

    class Switch : CheckBox
    {
        readonly Bulge bulge;
        readonly Spring quick = new Spring(1000, 38), slow = new Spring(420, 25);      // the side of the knob in front, and the one behind
        readonly Func<float, bool> step;
        bool right, pressed;
        public bool OnCard;     // it lies on a white card
        public event Action Moved;

        public Switch() { bulge = new Bulge(this); step = Step; }

        public void Put(Rectangle place) { bulge.Put(place, place.Height / 28f); }

        // 0 is off, 1 is on
        public float Share { get { return Math.Max(0, Math.Min(1, (quick.Now + slow.Now - 28) / 40)); } }

        // The knob stretches while it goes over to the other side, like a drop
        void Go()
        {
            if (Checked != right)
            {
                right = Checked;
                float ahead = slow.Now, behind = quick.Now;
                quick.Jump(ahead);
                slow.Jump(behind);
            }
            float more = pressed ? 5 : 0;
            quick.To = Checked ? 45 : 3;
            slow.To = Checked ? 23 - more : 25 + more;
            if (!IsHandleCreated || !Visible) { quick.Jump(quick.To); slow.Jump(slow.To); return; }      // also while rehearsing: the clock belongs to the main thread
            Motion.Run(step);
        }

        bool Step(float seconds)
        {
            if (IsDisposed) return false;
            bool moving = quick.Step(seconds, 2) | slow.Step(seconds, 2);
            Invalidate();
            if (Moved != null) Moved();
            return moving;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Go(); }
        protected override void OnCheckedChanged(EventArgs e) { Go(); base.OnCheckedChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { bulge.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { bulge.Leave(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Go(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Go(); bulge.Up(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ((GlassForm)Parent).DrawFace(g, ClientRectangle, Bounds);
            if (OnCard) using (SolidBrush card = new SolidBrush(Color.FromArgb(184, 255, 255, 255))) g.FillRectangle(card, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle place = bulge.Place;
            float s = place.Height / 28f, over = bulge.Share;
            RectangleF track = bulge.Around(new RectangleF(place.X + 0.5f, place.Y + 0.5f, place.Width - 1.5f, place.Height - 1.5f), 0.7f * s);
            Color back = Bulge.Mix(Bulge.Mix(Color.FromArgb(197, 208, 222), Color.FromArgb(182, 197, 216), over), Bulge.Mix(Color.FromArgb(111, 166, 236), Color.FromArgb(92, 153, 232), over), Share);
            using (GraphicsPath p = Glass.Rounded(track, track.Height / 2))
            using (SolidBrush b = new SolidBrush(back))
            {
                g.FillPath(b, p);
                if (Focused && ShowFocusCues) using (Pen ring = new Pen(Ui.MainText, 2 * s)) g.DrawPath(ring, p);
            }
            // Longer means flatter, as if it were always the same drop
            float from = Math.Min(quick.Now, slow.Now), wide = Math.Max(16, Math.Abs(quick.Now - slow.Now)), high = Math.Max(17, Math.Min(24, 22 - (wide - 22) * 0.22f)) + over;
            RectangleF knob = new RectangleF(place.X + (from - over / 2) * s, place.Y + (14 - high / 2) * s, (wide + over) * s, high * s);
            using (GraphicsPath p = Glass.Rounded(knob, Math.Min(knob.Width, knob.Height) / 2))
            {
                using (SolidBrush shade = new SolidBrush(Color.FromArgb(50, 20, 50, 100))) { g.TranslateTransform(0, s); g.FillPath(shade, p); g.TranslateTransform(0, -s); }
                g.FillPath(Brushes.White, p);
            }
        }
    }
}
