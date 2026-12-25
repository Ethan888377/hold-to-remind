// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("松手记")]
[assembly: AssemblyProduct("hold-to-remind")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Ethan, GNU GPL 3.0")]
[assembly: AssemblyVersion("2.0.0.0")]

namespace HoldToRemind
{
    static class Program
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hold-to-remind");

        [STAThread]
        static void Main(string[] args)
        {
            if (SetupForm.Asked(args))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                SetupForm.Start(args);
                return;
            }
            bool first;
            using (Mutex mutex = new Mutex(true, "Local\\hold-to-remind", out first))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\hold-to-remind-show"))
            {
                bool background = args.Length > 0 && args[0] == "--background";
                if (!first)
                {
                    // Already running: ask that instance to open the dialog
                    if (!background) { Native.AllowOthersToForeground(); show.Set(); }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log(e.Exception); };
                Directory.CreateDirectory(Folder);
                if (!background) show.Set();
                Application.Run(new Tray(show));
                GC.KeepAlive(mutex);
            }
        }

        // A setting that cannot be written counts until the program ends
        public static void Keep(string file, string text)
        {
            try { File.WriteAllText(file, text); }
            catch (IOException e) { Log(e); }
            catch (UnauthorizedAccessException e) { Log(e); }
        }

        public static void Log(Exception e)
        {
            try { File.WriteAllText(Path.Combine(Folder, "error.log"), DateTime.Now + "\r\n" + e, Encoding.UTF8); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    class Reminder
    {
        public DateTime When, RemindAt;
        public string Title;
        public bool Showing;
    }

    // One reminder per line: event time, reminder time, title
    class Store
    {
        const string Format = "yyyy-MM-dd HH:mm:ss";
        readonly string file;
        public readonly List<Reminder> Items = new List<Reminder>();
        public event EventHandler Changed;

        public Store(string path)
        {
            file = path;
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                string[] f = line.Split(new char[] { '\t' }, 3);
                Reminder r = new Reminder();
                if (f.Length == 3 && Read(f[0], out r.When) && Read(f[1], out r.RemindAt)) { r.Title = f[2]; Items.Add(r); }
            }
        }

        static bool Read(string s, out DateTime t)
        {
            return DateTime.TryParseExact(s, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        // A reminder that cannot be written is not there either: the window says so
        public void Add(Reminder r)
        {
            Items.Add(r);
            try { Write(); }
            catch (Exception) { Items.Remove(r); throw; }
            Tell();
        }

        public void Remove(Reminder r) { Items.Remove(r); Save(); }
        public void Add(List<Reminder> some) { Items.AddRange(some); Save(); }
        public void Remove(List<Reminder> some) { foreach (Reminder r in some) Items.Remove(r); Save(); }

        // When this fails, everything goes on in memory, and the next change writes all of it
        public void Save()
        {
            try { Write(); }
            catch (IOException e) { Program.Log(e); }
            catch (UnauthorizedAccessException e) { Program.Log(e); }
            Tell();
        }

        void Tell() { if (Changed != null) Changed(this, EventArgs.Empty); }

        void Write()
        {
            Items.Sort(delegate(Reminder a, Reminder b) { return a.When.CompareTo(b.When); });
            StringBuilder sb = new StringBuilder();
            foreach (Reminder r in Items)
                sb.Append(r.When.ToString(Format, CultureInfo.InvariantCulture)).Append('\t')
                  .Append(r.RemindAt.ToString(Format, CultureInfo.InvariantCulture)).Append('\t').Append(r.Title).Append("\r\n");
            // Write beside it first, so that a crash cannot leave half a file
            string temp = file + ".tmp";
            for (int tries = 1; ; tries++)
                try
                {
                    File.WriteAllText(temp, sb.ToString(), Encoding.UTF8);
                    if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
                    break;
                }
                catch (Exception e)
                {
                    // A virus scanner can hold the file for a moment
                    if (tries == 5 || !(e is IOException || e is UnauthorizedAccessException)) throw;
                    Thread.Sleep(50);
                }
        }
    }

    class Tray : ApplicationContext, IMessageFilter
    {
        public static readonly Keys[] Choices = {
            Keys.LMenu, Keys.RMenu, Keys.RControlKey, Keys.CapsLock, Keys.Apps, Keys.Insert, Keys.Scroll, Keys.Pause, Keys.F1, Keys.F2, Keys.F3, Keys.F4,
            Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12
        };
        readonly Store store = new Store(Path.Combine(Program.Folder, "reminders.txt"));
        static readonly string keyFile = Path.Combine(Program.Folder, "hold-key.txt");
        readonly NotifyIcon icon = NewIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(), keyTimer = new System.Windows.Forms.Timer();
        readonly EventWaitHandle show;
        readonly HoldKey holdKey = new HoldKey((int)Keys.LMenu);
        DateTime watched = DateTime.Now;
        Listener listener;
        InputForm input;
        ListForm list;
        SettingsForm settings;

        public Tray(EventWaitHandle showSignal)
        {
            show = showSignal;
            holdKey.Key = (int)SavedKey();

            icon.Icon = Ui.AppIcon;
            icon.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Input(true).Type(); };
            icon.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Right) OpenMenu(); };
            // Windows remembers the first text of an icon, and some programs show it for ever: so the key is not in it
            icon.Text = "松手记";
            icon.Visible = true;
            UseKey((Keys)holdKey.Key);
            Application.AddMessageFilter(this);
            Rehearse();

            holdKey.Prepare += delegate { listener = new Listener(); };
            holdKey.Started += delegate
            {
                Sounds.Play(Sounds.Start);
                Input(false).StartHold(Ui.KeyName((Keys)holdKey.Key), listener);
            };
            holdKey.Ended += delegate { listener.Stop(); if (input != null) input.EndHold(); };
            holdKey.Cancelled += delegate { listener.Cancel(); if (input != null) input.CancelHold(); };
            if (!Native.Watch(holdKey)) icon.ShowBalloonTip(10000, "松手记", "按住说话不可用，请双击这个图标新建提醒", ToolTipIcon.Warning);

            keyTimer.Interval = 30;
            keyTimer.Tick += delegate
            {
                holdKey.Tick();
                if (show.WaitOne(0)) Input(true).Type();
            };
            keyTimer.Start();
            timer.Interval = 500;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        // Draws every window once in the background. The first real one then opens as quickly as the others.
        static void Rehearse()
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    Glass.WarmUp();
                    Thread.Sleep(1000);         // Windows is busy enough when it starts
                    Store none = new Store("");
                    using (InputForm f = new InputForm(none, false)) f.RehearseAll();
                    using (SettingsForm f = new SettingsForm(SavedKey(), null, null, null)) f.Rehearse();
                    using (TrayMenu f = new TrayMenu(Point.Empty, null, null, null, null)) f.Rehearse();
                    using (KeyList f = new KeyList(SavedKey(), null)) f.Rehearse();
                    using (ListForm f = new ListForm(none)) f.Rehearse();
                }
                catch (Exception e) { Program.Log(e); }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        // Windows remembers icons by program and number. Number 1 was the microphone of version 1, so this one is number 2.
        static NotifyIcon NewIcon()
        {
            new NotifyIcon().Dispose();
            return new NotifyIcon();
        }

        // The taskbar replacement Lucent posts the same click for "Open" and "Settings" in its menu, with 0 as the number of the icon.
        // Windows itself never does: the icon is number 2.
        public bool PreFilterMessage(ref Message m)
        {
            const int TrayMouse = 0x400 + 1024, LeftUp = 0x202;
            if (m.Msg != TrayMouse || m.WParam != IntPtr.Zero || m.LParam != (IntPtr)LeftUp) return false;
            OpenSettings();
            return true;
        }

        public static Keys SavedKey()
        {
            int saved;
            try { if (int.TryParse(File.ReadAllText(keyFile), out saved) && Array.IndexOf(Choices, (Keys)saved) >= 0) return (Keys)saved; }
            catch (IOException) { }
            return Keys.LMenu;
        }

        void UseKey(Keys k)
        {
            holdKey.Key = (int)k;
            icon.Text = "松手记（按住 " + Ui.KeyName(k) + " 说话）";
        }

        void Tick()
        {
            // Compared with the clock every time, so sleep and shutdown only delay a reminder
            DateTime now = DateTime.Now;
            Speech.UnloadWhenIdle();
            if (holdKey.Idle && Math.Abs((now - watched).TotalMinutes) > 5) { Native.Watch(holdKey); watched = now; }
            if (input != null && input.Recording) return;       // the sound would get into the recording
            bool due = false;
            foreach (Reminder r in store.Items.ToArray())
            {
                if (r.Showing || r.RemindAt > now) continue;
                r.Showing = true;
                new AlertForm(r, store).Show();
                due = true;
            }
            if (due) Sounds.Play(Sounds.Remind);        // once, also for several
        }

        InputForm Input(bool activate)
        {
            if (input == null || input.IsDisposed) 
            {
                input = new InputForm(store, activate);
                input.SettingsWanted += delegate { OpenSettings(); };
                input.SettingsOpen = delegate { return settings != null && !settings.IsDisposed && settings.Visible && settings.WindowState != FormWindowState.Minimized; };
            }
            return input;
        }

        void OpenMenu()
        {
            TrayMenu menu = new TrayMenu(Cursor.Position, delegate { Input(true).Type(); }, delegate { OpenList(); }, delegate { OpenSettings(); }, delegate { Quit(); });
            menu.Show();
            Native.ToForeground(menu.Handle);       // so that it goes away with a click elsewhere
            menu.Activate();
        }

        void OpenList()
        {
            if (list == null || list.IsDisposed) { list = new ListForm(store); list.Show(); }
            Native.ToForeground(list.Handle);
            list.Activate();
        }

        void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm((Keys)holdKey.Key, delegate(Keys k) { UseKey(k); Program.Keep(keyFile, ((int)k).ToString()); },
                    delegate { OpenList(); }, delegate { Input(true).Type(); });
                settings.Show();
            }
            Native.ToForeground(settings.Handle);
            settings.Activate();
        }

        void Quit()
        {
            timer.Stop();
            keyTimer.Stop();
            Native.Unwatch();
            icon.Visible = false;
            ExitThread();
        }
    }

    static class Ui
    {
        public static readonly Color Ink = Color.FromArgb(15, 23, 42), Muted = Color.FromArgb(30, 41, 59), Accent = Color.FromArgb(29, 95, 208),
            Bad = Color.FromArgb(168, 32, 24);
        public static readonly Color Main = Color.FromArgb(214, 230, 251), MainText = Color.FromArgb(23, 78, 166), MainLine = Color.FromArgb(169, 200, 238),
            ButtonLine = Color.FromArgb(203, 218, 235), Line = Color.FromArgb(169, 196, 226), Sign = Color.FromArgb(91, 151, 230), Ring = Color.FromArgb(127, 176, 238),
            FirstBar = Color.FromArgb(111, 166, 236), LastBar = Color.FromArgb(180, 212, 247), Over = Color.FromArgb(220, 234, 253),  Result = Color.FromArgb(23, 78, 166);
        public static readonly Icon AppIcon = LoadIcon();

        static Icon LoadIcon()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) return new Icon(s, SystemInformation.SmallIconSize);
        }

        public static string KeyName(Keys k)
        {
            return k == Keys.LMenu ? "左 Alt" : k == Keys.RMenu ? "右 Alt" : k == Keys.CapsLock ? "CapsLock" : k == Keys.RControlKey ? "右 Ctrl" : k == Keys.Apps ? "菜单键"
                : k == Keys.Scroll ? "ScrollLock" : k.ToString();
        }
    }

    // Makes the loudness visible: the same height for a quiet and for a loud microphone, and nothing for steady noise
    class Meter
    {
        const float PerSecond = 20;
        float loudest = -24, noise = -50;   // decibels

        // Peak from 0 to 1, about 20 times a second
        public float Next(float peak)
        {
            float db = Math.Max(-70, 20 * (float)Math.Log10(Math.Max(1e-5f, peak)));
            loudest = Math.Max(db, loudest - 6 / PerSecond);
            noise = Math.Min(db, noise + 1.5f / PerSecond);
            float range = Math.Max(16, loudest - noise - 6);
            return Math.Max(0, Math.Min(1, (db - noise - 6) / range));
        }
    }

    // Three shapes: a pill while listening, a longer one after saving, and a sheet for typing or correcting
    class InputForm : GlassForm
    {
        enum View { Listen, Saved, Edit }
        const double DoneSeconds = 4, WarningSeconds = 10, FailedSeconds = 8;
        const string Prompt = "什么时间，做什么事", HowToTalk = "按住说话，松开自动保存", NotWritten = "写不进硬盘，还没有保存，请再点一次“保存”";
        const int ShortestTalk = 300, LongestTalk = 60000;      // milliseconds
        const float Quiet = 0.16f, Loud = 0.32f;
        static readonly Light Hidden = new Light(0, 20, 0), Peak = new Light(0.32f, 70, 1), Listening = new Light(0.24f, 62, 1),
            Recognizing = new Light(0.32f, 36, 0.36f), Kept = new Light(0.16f, 42, 0);
        const int Longest = 380;    // width of the text after saving
        readonly Store store;
        readonly bool activate;
        readonly LetterBox box;
        readonly GlassButton save, cancel, undo;
        readonly TalkButton talk = new TalkButton();
        readonly SignButton settings = new SignButton(Sign.Sliders);
        public event EventHandler SettingsWanted;
        public Func<bool> SettingsOpen = delegate { return false; };       // then this sheet lies on them, and needs no way there
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly float[] levels = new float[12];
        Meter meter;
        View view;
        string heading = "", detail = "", preview = "", status = "";
        Color previewColor, statusColor;
        float previewHeight, loudness;
        int frame;
        bool stopped, quiet, flashing, fading;            // the light goes out before the sheet for correcting appears
        Listener listener;      // set while speaking and recognizing
        bool talking, held, cued;       // the words are added to the text in the sheet
        bool byKey, retry;              // with the key instead of the button; the sheet is there because the key's recording was not saved
        DateTime pressed;
        DateTime? done, failed;
        string keyName = "", heard = "";
        ParseResult result = new ParseResult();
        Reminder saved;

        public InputForm(Store s, bool takeFocus) : base(580, 306)
        {
            store = s;
            activate = takeFocus;
            Middle = Centre();
            box = new LetterBox(17 * S);
            box.BorderStyle = BorderStyle.None;
            box.Multiline = true;
            box.ForeColor = Ui.Ink;
            box.MaxLength = 200;
            box.Bounds = Px(44, 90, 358, 46);
            box.TextChanged += delegate { failed = null; Reparse(); };
            Controls.Add(box);
            save = Button("保存", true, delegate { SaveReminder(); });
            save.Put(Px(362, 236, 110, 44));
            cancel = Button("取消", false, delegate { Close(); });
            cancel.Put(Px(250, 236, 100, 44));
            undo = Button("撤销", false, delegate { Sounds.Play(Sounds.Undo); store.Remove(saved); Close(); });
            undo.Put(Px(482, 24, 74, 44));
            talk.PutRound(Px(418, 92, 40, 40));
            talk.Field = DrawField;
            talk.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left && listener == null) StartTalk(new Listener(), false); };
            talk.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EndTalk(); };
            talk.MouseCaptureChanged += delegate { if (!talk.Capture) EndTalk(); };
            talk.MouseEnter += delegate { if (listener == null && status == "" && (box.Text != "" || preview == "")) ShowHowToTalk(); };
            talk.MouseLeave += delegate { if (listener == null && (preview == HowToTalk || status == HowToTalk)) Reparse(); };
            Controls.Add(talk);
            settings.Text = "设置";
            settings.Font = TextFont(settings.Text, 15, true);
            settings.Put(Px(28, 236, 98, 44));
            settings.Click += delegate { if (SettingsWanted != null) SettingsWanted(this, EventArgs.Empty); };
            Controls.Add(settings);
            AcceptButton = save;
            CancelButton = cancel;
            timer.Interval = 15;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        // While speaking, the keyboard stays with the program that the user is working in
        protected override bool ShowWithoutActivation { get { return !activate; } }

        // From the tray icon or the start menu
        public void Type()
        {
            if (!Visible || view != View.Edit || box.Text == "" || failed != null)       // or what is written there would be lost
            {
                Restart();
                Switch(View.Edit);
                Reveal();
            }
            Native.ToForeground(Handle);
            Activate();
            box.Focus();
        }

        // The key is held down: listen until it is released
        public void StartHold(string key, Listener l)
        {
            keyName = key;
            if (talking) { l.Cancel(); return; }
            // What is typed there is not lost: the words are added to it, as with the button
            if (Visible && view == View.Edit && !retry && box.Text.Trim() != "") { StartTalk(l, true); return; }
            Restart();
            listener = l;
            Array.Clear(levels, 0, levels.Length);
            meter = new Meter();
            loudness = 0.5f;
            Describe();
            Flash.Go(0, Hidden);
            Flash.Go(300, Peak, Listening);
            Switch(View.Listen);
            Reveal();
        }

        // As it looks while listening and for typing
        public void RehearseAll()
        {
            timer.Stop();
            foreach (View v in new View[] { View.Listen, View.Edit })
            {
                heading = Prompt;
                Switch(v);
                Rehearse();
            }
            timer.Dispose();
        }

        // Shown only once the glass is drawn, or the window itself would be in the picture of the screen
        void Reveal() { if (!Visible) Show(); }

        // It was a key combination after all
        public void CancelHold()
        {
            if (listener == null || IsDisposed) return;
            if (!talking) { Close(); return; }
            if (!byKey) return;
            listener.Cancel();
            listener = null;
            talking = held = byKey = false;
            talk.Rest();
            Reparse();
        }

        public void EndHold() { if (byKey && !IsDisposed) EndTalk(); }

        public bool Recording { get { return listener != null && listener.Recording && !IsDisposed; } }

        void Restart()
        {
            if (listener != null) listener.Cancel();
            listener = null;
            done = failed = null;
            fading = stopped = quiet = talking = held = byKey = retry = false;
            talk.Rest();
            saved = null;
            heard = box.Text = "";
            heading = Prompt;
            Reparse();
        }

        void Switch(View v)
        {
            Remember();
            view = v;
            box.Visible = save.Visible = cancel.Visible = talk.Visible = v == View.Edit;
            OfferSettings();
            undo.Visible = v == View.Saved;
            Lit = v != View.Edit;
            if (v == View.Listen)
            {
                Spot = new PointF(44, 40);
                Shape(430, 80, 40, 13);
            }
            if (v == View.Edit) Shape(500, 306, 36, 2);
            if (v == View.Saved)
            {
                previewHeight = Math.Min(Measure(preview, 19, true, Longest), Measure("一", 19, true, Longest) * 2.1f);
                int height = (int)Math.Max(92, SavedText + 40);
                Spot = new PointF(46, height / 2f);
                Shape(580, height, 46, 8);
                undo.Put(Px(482, (height - 44) / 2f, 74, 44));
            }
        }

        void OfferSettings()
        {
            // Not compared with its own Visible: that is false as long as the sheet is not on the screen
            settings.Visible = view == View.Edit && !SettingsOpen();
        }

        // Height of the text after saving
        float SavedText { get { return previewHeight + 22 + (status == "" ? 0 : 22); } }

        // While speaking, the light follows the voice
        protected override Light LightNow()
        {
            Light l = Flash.Now;
            if (view == View.Listen && listener != null && listener.Recording && Flash.Done && Native.AnimationsOn) l.Strength = Quiet + (Loud - Quiet) * loudness;
            return l;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (view == View.Listen)
            {
                DrawSpark(g, 8.5f, 15, 26, false);
                Write(g, heading, 18, true, Ui.Ink, 86, 15, 190, 28);
                Write(g, detail, 14, false, Ui.Muted, 86, 42, 190, 22);
                double seconds = listener != null && listener.Recording && Native.AnimationsOn ? Environment.TickCount % 1000000 / 1000.0 : 0;
                for (int i = 0; i < levels.Length; i++)
                {
                    // A small wave runs through while it is quiet: it is recording
                    float wave = seconds == 0 ? 0 : 0.13f + 0.1f * (float)Math.Sin(seconds * 6 - i * 0.75);
                    float share = i / (levels.Length - 1f), h = 5 + 41 * Math.Max(levels[i], wave);
                    using (SolidBrush b = new SolidBrush(Mix(Ui.FirstBar, Ui.LastBar, share)))
                    using (GraphicsPath p = Glass.Rounded(new RectangleF((289 + i * 10) * S, (40 - h / 2) * S, 5 * S, h * S), 2.5f * S)) g.FillPath(b, p);
                }
            }
            if (view == View.Saved)
            {
                float y = (ClientSize.Height / S - SavedText) / 2;
                DrawTick(g, 15);
                Write(g, preview, 19, true, Ui.Ink, 88, y, Longest, previewHeight);
                Write(g, detail, 14, false, Ui.Muted, 88, y + previewHeight + 1, Longest, 21);
                if (status != "") Write(g, status, 14, false, Ui.Bad, 88, y + previewHeight + 23, Longest, 21);
            }
            if (view == View.Edit)
            {
                Write(g, heading, 19, true, Ui.Ink, 28, 19, 444, 28);
                Write(g, "例如“明天下午三点开会”“半小时后给客户打电话”", 13, false, Ui.Muted, 28, 49, 444, 20);
                DrawField(g);
                Write(g, preview, 18, true, previewColor, 28, 155, 444, 27);
                Write(g, detail, 14, false, Ui.Muted, 28, 184, 444, 21);
                Write(g, status, 13, false, statusColor, 28, detail == "" ? 186 : 208, 444, 20);
            }
        }

        // The white field with the text and the button for speaking
        void DrawField(Graphics g)
        {
            using (GraphicsPath p = Glass.Rounded(Px(28, 78, 444, 68), 18 * S))
            using (Pen line = new Pen(Ui.Line, S)) { g.FillPath(Brushes.White, p); g.DrawPath(line, p); }
        }

        static Color Mix(Color a, Color b, float share)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * share), (int)(a.G + (b.G - a.G) * share), (int)(a.B + (b.B - a.B) * share));
        }

        // The spot of light has become a tick
        void DrawTick(Graphics g, float size)
        {
            float grown = size * (Flash.Done ? 1 : 0.6f + 0.4f * (1 - Math.Min(1, Flash.Now.Rays / Recognizing.Rays)));
            using (SolidBrush b = new SolidBrush(Ui.Sign)) g.FillEllipse(b, (Spot.X - grown) * S, (Spot.Y - grown) * S, 2 * grown * S, 2 * grown * S);
            float u = grown / 15 * S, x = Spot.X * S, y = Spot.Y * S;
            using (Pen p = new Pen(Color.White, 3 * u))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(x - 6 * u, y + 0.5f * u), new PointF(x - 2 * u, y + 4.5f * u), new PointF(x + 6.5f * u, y - 4.5f * u) });
            }
        }

        void Reparse()
        {
            DateTime now = DateTime.Now;
            result = Parser.Parse(box.Text, now);
            bool ok = result.Error == null;
            save.Enabled = ok;
            statusColor = ok ? Ui.Bad : Ui.Muted;
            status = ok ? result.Warning ?? "" : "";
            bool typed = box.Text != heard;
            previewColor = ok ? Ui.Result : result.NoTime && typed ? Ui.MainText : Ui.Bad;
            preview = ok ? Parser.Describe(result.When.Value, now) + "　" + (result.Title == "" ? "什么事？" : result.Title)
                : !typed ? result.Error : result.NoTime ? "还差时间，请写上几点，比如 明天下午三点" : result.Error.Replace("请再说一遍", "请改一下");
            detail = ok ? RemindText(result.RemindAt(now), result.When.Value, now) : "";
            Invalidate();
        }

        static string RemindText(DateTime at, DateTime when, DateTime now)
        {
            string time = at.Date == when.Date ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : Parser.Describe(at, now);
            return "将在 " + time + " 弹窗提醒" + (at == when ? "（到点提醒）" : "");
        }

        void Describe()
        {
            if (listener == null) return;
            heading = listener.Recording ? "正在听" : listener.Stopped ? "正在识别…" : "正在打开麦克风…";
            detail = listener.Recording ? "说完松开" + keyName : listener.Stopped ? "识别后自动保存" : "稍等再说";
        }

        void Tick()
        {
            DateTime now = DateTime.Now;
            if (!Flash.Done || flashing) { flashing = !Flash.Done; if (Lit) Shine(); }
            if (Visible && view == View.Edit) OfferSettings();
            if (fading) { if (Flash.Done) { fading = false; Switch(View.Edit); } return; }
            if (done != null)
            {
                double limit = result.Warning == null ? DoneSeconds : WarningSeconds, gone = (now - done.Value).TotalSeconds;
                // Not away from under the mouse on its way to a click
                if (gone > limit - 1.5 && undo.ClientRectangle.Contains(undo.PointToClient(MousePosition))) done = now.AddSeconds(1.5 - limit);
                else if (gone > limit) Close();
                return;
            }
            // Nothing was heard, and the user is not typing either
            if (failed != null && box.Text == "" && !box.Focused && (now - failed.Value).TotalSeconds > FailedSeconds) { Close(); return; }
            if (listener == null) return;
            if (talking) { Talk(now); return; }
            if (listener.Text != null || listener.Error != null) { Finish(now); return; }
            if (listener.Stopped && !listener.Recording && !quiet) { quiet = true; Sounds.Play(Sounds.Stop); }
            if (listener.Stopped && !stopped) { stopped = true; Flash.Go(200, Recognizing); }
            if (frame++ % 3 != 0) return;     // about 20 pictures a second are enough for the voice
            float level = listener.Recording ? meter.Next(listener.Level) : 0;
            Array.Copy(levels, 1, levels, 0, levels.Length - 1);
            levels[levels.Length - 1] = level;
            loudness += (level - loudness) * 0.33f;
            Describe();
            Shine();
        }

        void ShowHowToTalk()
        {
            if (box.Text == "") { preview = HowToTalk; previewColor = Ui.MainText; detail = status = ""; }
            else { status = HowToTalk; statusColor = Ui.Muted; }
            Invalidate();
        }

        // The button is held down. The microphone opens at once, so that the first word is not lost.
        void StartTalk(Listener l, bool key)
        {
            if (listener != null || view != View.Edit || fading) { l.Cancel(); return; }
            failed = null;
            talking = held = true;
            stopped = false;
            byKey = cued = key;         // the key is known to be held, and has made its sound
            pressed = key ? DateTime.Now.AddMilliseconds(-ShortestTalk) : DateTime.Now;
            meter = new Meter();
            listener = l;
        }

        void EndTalk()
        {
            if (!held) return;
            held = false;
            talk.Rest();
            if ((DateTime.Now - pressed).TotalMilliseconds >= ShortestTalk) { listener.Stop(); return; }
            // Only a click
            listener.Cancel();
            listener = null;
            talking = false;
            Reparse();
            ShowHowToTalk();
        }

        void Talk(DateTime now)
        {
            if (listener.Text != null || listener.Error != null) { FinishTalk(); return; }
            double ms = (now - pressed).TotalMilliseconds;
            if (ms < ShortestTalk) return;
            if (!cued) { cued = true; Sounds.Play(Sounds.Start); heading = Prompt; }
            if (held && ms > LongestTalk) EndTalk();
            if (listener.Stopped && !listener.Recording && !stopped) { stopped = true; Sounds.Play(Sounds.Stop); }
            if (frame++ % 3 != 0) return;
            if (held && listener.Recording) talk.Hear(meter.Next(listener.Level));
            string was = preview;
            preview = !held ? "正在识别…" : listener.Recording ? "正在听…" : "正在打开麦克风…";
            previewColor = Ui.Result;
            detail = held ? "说完松开，自动保存" : "";
            status = "";
            save.Enabled = false;
            if (was != preview) Invalidate();
        }

        // What was written before stays: the words are added to it
        void FinishTalk()
        {
            string text = listener.Text, error = listener.Error, before = box.Text.Trim();
            listener = null;
            talking = held = byKey = false;
            talk.Rest();
            bool twice = false;
            if (text != null)
            {
                DateTime now = DateTime.Now;
                bool timeBefore = before != "" && !Parser.Parse(before, now).NoTime, time = !Parser.Parse(text, now).NoTime;
                twice = timeBefore && time;
                string words = text.Trim(" ，。,.".ToCharArray());
                heard = before == "" ? text : time && !timeBefore ? words + "，" + before : before + "，" + words;
                box.Text = heard;
            }
            Reparse();
            if (error == null && !twice && result.Error == null) { SaveReminder(); return; }       // says itself what is wrong
            Sounds.Play(Sounds.Check);
            if (error != null)
            {
                if (before == "") { preview = error; previewColor = Ui.Bad; }
                else { status = error; statusColor = Ui.Bad; }
            }
            else if (twice) { status = "前后有两个时间，请留下一个再保存"; statusColor = Ui.Bad; }
            Invalidate();
            box.Focus();
            box.SelectionStart = box.TextLength;
        }

        // The key was released and the speech is recognized: save without asking
        void Finish(DateTime now)
        {
            string text = listener.Text, error = listener.Error, shown = detail;
            listener = null;
            heard = text ?? "";
            box.Text = heard;
            if (error == null && result.Error == null) 
            {
                detail = shown;     // the old text fades away as it was
                if (SaveReminder()) return;
                error = NotWritten;
            }
            failed = now;
            retry = true;
            Sounds.Play(Sounds.Check);
            heading = "没有保存";
            if (error != null) { previewColor = Ui.Bad; preview = error; detail = ""; }
            statusColor = Ui.Muted;
            status = error == NotWritten ? "" : "按住" + keyName + (keyName[keyName.Length - 1] < 128 ? " " : "") + "重说一遍，或在上面改好文字后按回车";
            fading = true;
            Flash.Go(200, new Light(0, 40, 0));
        }

        bool SaveReminder()
        {
            if (done != null || listener != null) return false;
            if (view == View.Edit) Reparse();       // "in ten minutes" counts from now, and not from when it was typed
            if (result.Error != null) { Sounds.Play(Sounds.Check); return false; }
            DateTime now = DateTime.Now;
            saved = new Reminder();
            saved.When = result.When.Value;
            saved.RemindAt = result.RemindAt(now);
            saved.Title = result.Title == "" ? "提醒" : result.Title;
            try { store.Add(saved); }
            catch (Exception e)
            {
                Program.Log(e);
                saved = null;
                if (view != View.Edit) return false;
                status = NotWritten;
                statusColor = Ui.Bad;
                Sounds.Play(Sounds.Check);
                Invalidate();
                return false;
            }
            Sounds.Play(result.Warning == null ? Sounds.Saved : Sounds.Check);
            Remember();
            done = now;
            preview = Parser.Describe(saved.When, now) + "　" + saved.Title;
            detail = RemindText(saved.RemindAt, saved.When, now);
            status = result.Warning ?? "";
            if (view == View.Edit) Flash.Go(0, Hidden);
            Flash.Go(250, Kept);
            Switch(View.Saved);
            return true;
        }

        // The buttons of the sheet are gone by then
        protected override bool ProcessDialogKey(Keys k)
        {
            if (k != Keys.Escape || view != View.Saved) return base.ProcessDialogKey(k);
            Close();
            return true;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (listener != null) listener.Cancel();
            timer.Dispose();
            base.OnFormClosed(e);
        }
    }

    class AlertForm : GlassForm
    {
        const int TextWidth = 330, Side = 28, Below = 26, Above = 26;      // the light is to the right of it
        static readonly List<AlertForm> open = new List<AlertForm>();
        int place;                      // 0 is the uppermost
        static readonly Light Brightest = new Light(0.32f, 96, 1), Shining = new Light(0.24f, 84, 1);
        readonly Reminder item;
        readonly Store store;
        readonly GlassButton later;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly float titleSize, titleHeight;
        readonly System.Windows.Forms.Timer light = new System.Windows.Forms.Timer();
        string time = "";
        bool late, handled;

        public AlertForm(Reminder r, Store s) : base(470, 280)
        {
            item = r;
            store = s;
            Text = "提醒：" + r.Title;
            // A long title gets smaller letters and up to three lines
            titleSize = Measure(r.Title, 30, true, TextWidth) < 60 ? 30 : 21;
            float line = Measure("一", titleSize, true, TextWidth);
            titleHeight = Math.Min(Measure(r.Title, titleSize, true, TextWidth), line * 3.1f);
            int height = Math.Max(220, (int)(titleHeight + Above + 154));

            // The first one is in the upper part of the screen. Each further one lies lower and leaves the title and the time above it free.
            while (open.Exists(delegate(AlertForm f) { return f.place == place; })) place++;
            open.Add(this);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int top = area.Height * 3 / 20, step = Px(98), fit = Math.Max(1, (area.Height - top - Px(height)) / step + 1);
            Middle = new Point(Centre().X, area.Y + top + place % fit * step + place / fit * Px(24) + Px(height) / 2);
            Spot = new PointF(404, 70);
            Lit = true;
            Flash.Go(0, Native.AnimationsOn ? new Light(0, 25, 0) : Shining);
            Shape(470, height, 44, 10);

            later = Button("", false, delegate { Snooze(); });
            later.Put(Px(Side, height - 44 - Below, 158, 44));
            Button("知道了", true, delegate { Answered(); store.Remove(item); Close(); }).Put(Px(470 - 113 - Side, height - 44 - Below, 113, 44));
            timer.Interval = 1000;
            timer.Tick += delegate { UpdateTime(); };
            timer.Start();
            UpdateTime();
            store.Changed += Follow;
            light.Interval = 15;
            light.Tick += delegate { if (Flash.Done) light.Stop(); Shine(); };
        }

        // Once, when the window appears
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Flash.Go(400, Brightest, Shining);
            light.Start();
        }

        // Without taking the keyboard from what the user is typing
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            DrawSpark(e.Graphics, 13, 23, 41, true);
            Write(e.Graphics, item.Title, titleSize, true, Ui.Ink, Side, Above, TextWidth, titleHeight);
            Write(e.Graphics, time, 17, false, late ? Ui.Bad : Ui.Ink, Side, Above + titleHeight + 7, TextWidth, 26);
        }

        void UpdateTime()
        {
            DateTime now = DateTime.Now;
            double minutes = (item.When - now).TotalMinutes;
            string left = minutes > 0 ? "还有 " + Span(Math.Ceiling(minutes)) : minutes > -1 ? "现在" : "已过 " + Span(Math.Floor(-minutes));
            string text = Parser.Describe(item.When, now) + "，" + left;
            if (text == time) return;
            time = text;
            late = minutes <= 0;
            later.Text = late ? "5 分钟后再提醒" : "到点再提醒一次";
            Invalidate();
        }

        static string Span(double minutes)
        {
            int m = (int)minutes;
            if (m < 60) return m + " 分钟";
            if (m < 1440) return m / 60 + " 小时" + (m % 60 == 0 ? "" : " " + m % 60 + " 分钟");
            return m / 1440 + " 天";
        }

        // Deleted in the list, or taken back: then this has nothing more to say
        void Follow(object sender, EventArgs e)
        {
            if (handled || store.Items.Contains(item)) return;
            handled = true;
            Sounds.End(Sounds.Remind);
            Close();
        }

        void Answered()
        {
            handled = true;
            Sounds.End(Sounds.Remind);
            Sounds.Play(Sounds.Ok);
        }

        void Snooze()
        {
            Answered();
            PutOff();
            Close();
        }

        void PutOff()
        {
            DateTime now = DateTime.Now;
            item.RemindAt = item.When > now ? item.When : now.AddMinutes(5);
            item.Showing = false;
            store.Save();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            open.Remove(this);
            store.Changed -= Follow;
            timer.Dispose();
            light.Dispose();
            // Not on shutdown: an unanswered reminder comes back at the next start
            if (!handled) Sounds.End(Sounds.Remind);
            // Closed with Alt+F4: nobody has said that it is done
            if (!handled && e.CloseReason == CloseReason.UserClosing) PutOff();
            base.OnFormClosed(e);
        }
    }

    class ListForm : GlassForm
    {
        readonly Store store;
        readonly ReminderList rows;
        readonly GlassButton delete, all, back;
        readonly List<Reminder> gone = new List<Reminder>();       // what was deleted last

        public ListForm(Store s) : base(700, 390)
        {
            store = s;
            Text = "查看提醒";
            Middle = Centre();
            rows = new ReminderList(S);
            rows.Bounds = Px(35, 102, 630, 192);
            rows.SelectionChanged += delegate { Offer(); };
            Controls.Add(rows);
            all = Button("全选", false, delegate { rows.SelectAll(!rows.AllSelected); });
            all.Put(Px(28, 320, 106, 44));
            delete = Button("删除选中", false, delegate { Delete(); });
            delete.Put(Px(146, 320, 124, 44));
            back = Button("撤销", false, delegate { PutBack(); });
            back.Put(Px(395, 320, 80, 44));
            back.Visible = false;
            GlassButton close = Button("关闭", true, delegate { Close(); });
            close.Put(Px(574, 320, 98, 44));
            CancelButton = close;
            store.Changed += Refill;
            Refill(null, null);
            Shape(700, 390, 36, 0);
        }

        void Offer()
        {
            int n = rows.Selected.Count;
            delete.Enabled = n > 0;
            all.Enabled = rows.Count > 0;
            string text = rows.AllSelected ? "取消全选" : "全选", what = n > 1 ? "删除选中 " + n : "删除选中";
            if (all.Text != text) all.Text = text;
            if (delete.Text != what) delete.Text = what;
        }

        void Delete()
        {
            gone.Clear();
            gone.AddRange(rows.Selected);
            store.Remove(gone);
            Sounds.Play(Sounds.Undo);
            ShowGone();
        }

        void PutBack()
        {
            foreach (Reminder r in gone) r.Showing = false;     // its popup went away with it, and comes back too
            store.Add(gone);
            gone.Clear();
            Sounds.Play(Sounds.Ok);
            ShowGone();
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Delete && delete.Enabled) { Delete(); return true; }
            if (k == (Keys.Control | Keys.Z) && gone.Count > 0) { PutBack(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        void ShowGone() { back.Visible = gone.Count > 0; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (gone.Count > 0) Write(g, "已删除 " + gone.Count + " 条", 14, false, Ui.Muted, 290, 332, 100, 21);
            Write(g, "查看提醒", 21, true, Ui.Ink, 28, 26, 300, 31);
            using (GraphicsPath p = Glass.Rounded(Px(28, 66, 644, 240), 24 * S))
            using (Pen line = new Pen(Color.FromArgb(195, 214, 236), S)) { g.FillPath(Brushes.White, p); g.DrawPath(line, p); }
            Write(g, "时间", 13, false, Ui.Muted, 35 + ReminderList.TimeAt, 78, 100, 20);
            Write(g, "弹窗时间", 13, false, Ui.Muted, 35 + ReminderList.PopupAt, 78, 100, 20);
            Write(g, "事项", 13, false, Ui.Muted, 35 + ReminderList.TitleAt, 78, 100, 20);
        }

        void Refill(object sender, EventArgs e) { rows.Fill(store.Items, DateTime.Now); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            store.Changed -= Refill;
            base.OnFormClosed(e);
        }
    }

    // The reminders below each other. A long one takes several lines, so that all of it can be read.
    class ReminderList : Control
    {
        class Line
        {
            public Reminder Reminder;
            public string Time, Popup;
            public int Height;
            public bool Selected;
        }

        public const int TimeAt = 16, PopupAt = 246, TitleAt = 368;
        const int Row = 46, Letters = 15, TitleWide = 238;
        readonly float s;
        readonly List<Line> lines = new List<Line>();
        readonly Glow glow;
        int top, all, anchor = -1, current = -1, grabbed = -1, hovered = -1;
        bool overBar;
        public event EventHandler SelectionChanged;

        public ReminderList(float scale)
        {
            s = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.Selectable, true);
            glow = new Glow(delegate(Rectangle changed) { changed.Offset(0, -top); if (!IsDisposed) Invalidate(changed); });
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "提醒";
        }

        int Px(float units) { return (int)Math.Round(units * s); }

        public List<Reminder> Selected
        {
            get
            {
                List<Reminder> found = new List<Reminder>();
                foreach (Line l in lines) if (l.Selected) found.Add(l.Reminder);
                return found;
            }
        }

        public int Count { get { return lines.Count; } }
        public bool AllSelected { get { return lines.Count > 0 && Selected.Count == lines.Count; } }

        public void SelectAll(bool select)
        {
            foreach (Line l in lines) l.Selected = select;
            anchor = current = -1;
            Tell();
        }

        public void Fill(List<Reminder> reminders, DateTime now)
        {
            List<Reminder> before = Selected;
            lines.Clear();
            all = 0;
            anchor = current = -1;
            Hover(-1);
            foreach (Reminder r in reminders)
            {
                Line l = new Line();
                l.Reminder = r;
                l.Time = Parser.Describe(r.When, now);
                string hour = r.RemindAt.ToString("HH:mm", CultureInfo.InvariantCulture), full = Parser.Describe(r.RemindAt, now);
                // On another day: the date above the time, and the year only if it is another one than that of the event
                l.Popup = r.RemindAt.Date == r.When.Date ? hour : full.Substring(r.RemindAt.Year == r.When.Year && full.Contains("年") ? 5 : 0).Replace(hour, "\n" + hour);
                l.Selected = before.Contains(r);
                float high = Math.Max(HeightOf(l.Popup, PopupWide), HeightOf(r.Title, TitleWide));
                l.Height = Math.Max(Px(Row), (int)Math.Ceiling(high) + Px(24));
                all += l.Height;
                lines.Add(l);
            }
            MoveTo(top);
            Tell();
        }

        const int PopupWide = TitleAt - PopupAt - 8;

        float HeightOf(string text, int width) { using (Font f = Fonts.For(text, Letters * s, false)) return Fonts.Measure(text, f, Px(width), GlassForm.Lines).Height; }

        void Tell()
        {
            AccessibleDescription = current < 0 ? "" : lines[current].Time + " " + lines[current].Reminder.Title;
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            Invalidate();
        }

        void MoveTo(int y)
        {
            top = Math.Max(0, Math.Min(all - Height, y));
            if (hovered >= 0) Hover(LineAt(PointToClient(MousePosition).Y));
            Invalidate();
        }

        int LineAt(int y)
        {
            int from = -top;
            for (int i = 0; i < lines.Count; from += lines[i++].Height) if (y >= from && y < from + lines[i].Height) return i;
            return -1;
        }

        void Hover(int line)
        {
            if (line == hovered) return;
            hovered = line;
            if (line < 0) glow.Leave(); else glow.GoTo(BodyOf(line, TopOf(line)), 14 * s, Color.FromArgb(234, 243, 254), Color.FromArgb(150, Ui.Ring));
        }

        RectangleF BodyOf(int line, int y) { return new RectangleF(5 * s, y + 2 * s, Width - (all > Height ? 25 : 10) * s, lines[line].Height - 4 * s); }

        int TopOf(int line)
        {
            int y = 0;
            for (int i = 0; i < line; i++) y += lines[i].Height;
            return y;
        }

        void Choose(int line, Keys modifiers)
        {
            bool add = (modifiers & Keys.Control) != 0, range = (modifiers & Keys.Shift) != 0 && anchor >= 0;
            if (!range) anchor = line;
            for (int i = 0; i < lines.Count; i++)
            {
                bool hit = range ? i >= Math.Min(anchor, line) && i <= Math.Max(anchor, line) : i == line;
                lines[i].Selected = add && !range ? hit != lines[i].Selected : hit;
            }
            current = line;
            int y = TopOf(line);
            if (y < top) MoveTo(y);
            else if (y + lines[line].Height > top + Height) MoveTo(Math.Min(y, y + lines[line].Height - Height));
            Tell();
        }

        // The bar at the right, only when there is more than fits
        Rectangle Bar
        {
            get
            {
                if (all <= Height) return Rectangle.Empty;
                int length = Math.Max(Px(28), (int)((long)Height * Height / all));
                return new Rectangle(Width - Px(11), (int)((long)(Height - length) * top / (all - Height)), Px(5), length);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const TextFormatFlags One = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (lines.Count == 0) using (Font f = Fonts.For("", Letters * s, false)) Fonts.Write(g, "还没有提醒", f, ClientRectangle, Ui.Muted, One | TextFormatFlags.HorizontalCenter);
            glow.Draw(g, 0, -top);
            int y = -top;
            for (int i = 0; i < lines.Count; i++)
            {
                Line l = lines[i];
                if (y + l.Height > 0 && y < Height)
                {
                    if (l.Selected)
                        using (GraphicsPath p = Glass.Rounded(BodyOf(i, y), 14 * s))
                        using (SolidBrush b = new SolidBrush(Ui.Main)) g.FillPath(b, p);
                    using (Font f = Fonts.For(l.Time, Letters * s, true)) Fonts.Write(g, l.Time, f, new Rectangle(Px(TimeAt), y, Px(PopupAt - TimeAt - 6), l.Height), Ui.Ink, One);
                    Paragraph(g, l.Popup, PopupAt, PopupWide, y, l.Height);
                    Paragraph(g, l.Reminder.Title, TitleAt, TitleWide, y, l.Height);
                }
                y += l.Height;
            }
            Rectangle bar = Bar;
            if (bar.IsEmpty) return;
            using (GraphicsPath p = Glass.Rounded(bar, bar.Width / 2f))
            using (SolidBrush b = new SolidBrush(overBar || grabbed >= 0 ? Ui.Ring : Color.FromArgb(195, 214, 236))) g.FillPath(b, p);
        }

        void Paragraph(Graphics g, string text, int x, int width, int y, int height)
        {
            int high = (int)Math.Ceiling(HeightOf(text, width));
            using (Font f = Fonts.For(text, Letters * s, false)) Fonts.Write(g, text, f, new Rectangle(Px(x), y + (height - high) / 2, Px(width), high), Ui.Ink, GlassForm.Lines);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            Rectangle bar = Bar;
            if (!bar.IsEmpty && e.X >= bar.Left - Px(5))
            {
                if (e.Y < bar.Top || e.Y >= bar.Bottom) MoveTo(top + (e.Y < bar.Top ? -Height : Height));
                else grabbed = e.Y - bar.Top;
                Invalidate();
                return;
            }
            int line = LineAt(e.Y);
            if (line >= 0) Choose(line, ModifierKeys);
            else SelectAll(false);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rectangle bar = Bar;
            if (grabbed >= 0 && !bar.IsEmpty) MoveTo((int)((long)(e.Y - grabbed) * (all - Height) / Math.Max(1, Height - bar.Height)));
            bool over = !bar.IsEmpty && e.X >= bar.Left - Px(5);
            if (over != overBar) { overBar = over; Invalidate(); }
            Hover(over || grabbed >= 0 ? -1 : LineAt(e.Y));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); grabbed = -1; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); overBar = false; Hover(-1); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); MoveTo(top - e.Delta * Px(Row) * 3 / 2 / 120); }

        protected override bool IsInputKey(Keys k)
        {
            k &= Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (lines.Count == 0) return;
            if (e.KeyCode == Keys.A && e.Control) { SelectAll(true); return; }
            int last = lines.Count - 1, to = e.KeyCode == Keys.Up ? Math.Max(0, current - 1) : e.KeyCode == Keys.Down ? Math.Min(last, current + 1) : e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? last : -1;
            if (to >= 0) Choose(to, e.Modifiers & Keys.Shift);
            else if (e.KeyCode == Keys.PageUp) MoveTo(top - Height);
            else if (e.KeyCode == Keys.PageDown) MoveTo(top + Height);
        }
    }
}
