using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("松手记")]
[assembly: AssemblyProduct("hold-to-remind")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace HoldToRemind
{
    static class Program
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hold-to-remind");

        [STAThread]
        static void Main(string[] args)
        {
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

        public static void Log(Exception e)
        {
            try { File.WriteAllText(Path.Combine(Folder, "error.log"), DateTime.Now + "\r\n" + e, Encoding.UTF8); }
            catch (IOException) { }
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

        public void Add(Reminder r) { Items.Add(r); Save(); }
        public void Remove(Reminder r) { Items.Remove(r); Save(); }

        public void Save()
        {
            Items.Sort(delegate(Reminder a, Reminder b) { return a.When.CompareTo(b.When); });
            StringBuilder sb = new StringBuilder();
            foreach (Reminder r in Items)
                sb.Append(r.When.ToString(Format, CultureInfo.InvariantCulture)).Append('\t')
                  .Append(r.RemindAt.ToString(Format, CultureInfo.InvariantCulture)).Append('\t').Append(r.Title).Append("\r\n");
            // Write beside it first, so that a crash cannot leave half a file
            string temp = file + ".tmp";
            File.WriteAllText(temp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
    }

    class Tray : ApplicationContext
    {
        static readonly Keys[] Choices = {
            Keys.LMenu, Keys.RMenu, Keys.RControlKey, Keys.CapsLock, Keys.Apps, Keys.Insert, Keys.Scroll, Keys.Pause, Keys.F1, Keys.F2, Keys.F3, Keys.F4,
            Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12
        };
        readonly Store store = new Store(Path.Combine(Program.Folder, "reminders.txt"));
        readonly string keyFile = Path.Combine(Program.Folder, "hold-key.txt");
        readonly NotifyIcon icon = new NotifyIcon();
        readonly MenuItem keyMenu = new MenuItem();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer(), keyTimer = new System.Windows.Forms.Timer();
        readonly EventWaitHandle show;
        readonly HoldKey holdKey = new HoldKey((int)Keys.LMenu);
        DateTime watched = DateTime.Now;
        Listener listener;
        InputForm input;
        ListForm list;

        public Tray(EventWaitHandle showSignal)
        {
            show = showSignal;
            int saved;
            if (File.Exists(keyFile) && int.TryParse(File.ReadAllText(keyFile), out saved) && Array.IndexOf(Choices, (Keys)saved) >= 0) holdKey.Key = saved;

            foreach (Keys k in Choices)
            {
                Keys choice = k;
                MenuItem item = new MenuItem(Ui.KeyName(k), delegate { UseKey(choice); File.WriteAllText(keyFile, ((int)choice).ToString()); });
                item.RadioCheck = true;
                item.Tag = k;
                keyMenu.MenuItems.Add(item);
            }
            MenuItem create = new MenuItem("新建提醒", delegate { Input(true).Type(); });
            create.DefaultItem = true;
            icon.ContextMenu = new ContextMenu(new MenuItem[] {
                create,
                new MenuItem("查看提醒", delegate { OpenList(); }),
                keyMenu,
                new MenuItem("-"),
                new MenuItem("退出（不再提醒）", delegate { Quit(); })
            });
            icon.Icon = Ui.AppIcon;
            icon.DoubleClick += delegate { Input(true).Type(); };
            UseKey((Keys)holdKey.Key);
            icon.Visible = true;

            holdKey.Prepare += delegate { listener = new Listener(); };
            holdKey.Started += delegate { Input(false).StartHold(Ui.KeyName((Keys)holdKey.Key), listener); };
            holdKey.Ended += delegate { listener.Stop(); };
            holdKey.Cancelled += delegate { listener.Cancel(); if (input != null) input.CancelHold(); };
            if (!Native.Watch(holdKey)) icon.ShowBalloonTip(10000, "松手记", "按住说话不可用，请双击这个图标新建提醒", ToolTipIcon.Warning);

            keyTimer.Interval = 30;
            keyTimer.Tick += delegate { holdKey.Tick(); };
            keyTimer.Start();
            timer.Interval = 500;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void UseKey(Keys k)
        {
            holdKey.Key = (int)k;
            icon.Text = "松手记（按住 " + Ui.KeyName(k) + " 说话）";
            keyMenu.Text = "按住说话的键：" + Ui.KeyName(k);
            foreach (MenuItem i in keyMenu.MenuItems) i.Checked = (Keys)i.Tag == k;
        }

        void Tick()
        {
            if (show.WaitOne(0)) Input(true).Type();
            // Compared with the clock every time, so sleep and shutdown only delay a reminder
            DateTime now = DateTime.Now;
            Speech.UnloadWhenIdle();
            if (holdKey.Idle && Math.Abs((now - watched).TotalMinutes) > 5) { Native.Watch(holdKey); watched = now; }
            foreach (Reminder r in store.Items.ToArray())
            {
                if (r.Showing || r.RemindAt > now) continue;
                r.Showing = true;
                new AlertForm(r, store).Show();
                SystemSounds.Exclamation.Play();
            }
        }

        InputForm Input(bool activate)
        {
            if (input == null || input.IsDisposed) { input = new InputForm(store, activate); input.Show(); }
            return input;
        }

        void OpenList()
        {
            if (list == null || list.IsDisposed) { list = new ListForm(store); list.Show(); }
            list.Activate();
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
        public static readonly Color Accent = Color.FromArgb(37, 99, 235), Muted = Color.FromArgb(100, 110, 125),
            Bad = Color.FromArgb(190, 50, 40), Good = Color.FromArgb(20, 125, 70);
        public static readonly Icon AppIcon = LoadIcon();

        static Icon LoadIcon()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) return new Icon(s, SystemInformation.SmallIconSize);
        }

        public static void Setup(Form f, int width, int height)
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96, 96);
            f.AutoScaleMode = AutoScaleMode.Dpi;
            f.ClientSize = new Size(width, height);
            f.Font = Font(10, false);
            f.BackColor = Color.White;
            f.Icon = AppIcon;
            f.Text = "松手记";
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = f.MinimizeBox = false;
            f.StartPosition = FormStartPosition.CenterScreen;
        }

        public static Font Font(float size, bool bold)
        {
            return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        public static Label Label(Form f, int x, int y, int w, int h, float size, bool bold, Color color)
        {
            Label l = new Label();
            l.SetBounds(x, y, w, h);
            l.Font = Font(size, bold);
            l.ForeColor = color;
            l.UseMnemonic = false;
            l.AutoEllipsis = true;
            f.Controls.Add(l);
            return l;
        }

        public static Button Button(Form f, string text, int x, int y, int w, bool primary, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, w, 36);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(200, 205, 212);
            b.BackColor = primary ? Accent : Color.White;
            b.ForeColor = primary ? Color.White : Color.FromArgb(40, 45, 55);
            b.Click += click;
            f.Controls.Add(b);
            return b;
        }

        public static string KeyName(Keys k)
        {
            return k == Keys.LMenu ? "左 Alt" : k == Keys.RMenu ? "右 Alt" : k == Keys.CapsLock ? "CapsLock" : k == Keys.RControlKey ? "右 Ctrl" : k == Keys.Apps ? "菜单键"
                : k == Keys.Scroll ? "ScrollLock" : k.ToString();
        }
    }

    class InputForm : Form
    {
        const double DoneSeconds = 4, WarningSeconds = 10, FailedSeconds = 8;
        const string Prompt = "什么时间，做什么事";
        readonly Store store;
        readonly bool activate;
        readonly TextBox box = new TextBox();
        readonly Panel meter = new Panel();
        readonly Label heading, preview, detail, status;
        readonly Button save, cancel;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Listener listener;      // set while speaking and recognizing
        DateTime? done, failed;
        string keyName = "";
        ParseResult result = new ParseResult();
        Reminder saved;

        public InputForm(Store s, bool takeFocus)
        {
            store = s;
            activate = takeFocus;
            Ui.Setup(this, 480, 292);
            heading = Ui.Label(this, 20, 16, 440, 26, 11, true, Color.Black);
            Ui.Label(this, 20, 42, 440, 22, 9, false, Ui.Muted).Text = "例如“明天下午三点开会”“半小时后给客户打电话”";
            box.SetBounds(20, 70, 440, 58);
            box.Multiline = true;
            box.Font = Ui.Font(12, false);
            box.MaxLength = 200;
            box.TextChanged += delegate { failed = null; Reparse(); };
            Controls.Add(box);
            meter.SetBounds(20, 134, 0, 4);
            meter.BackColor = Ui.Accent;
            Controls.Add(meter);
            preview = Ui.Label(this, 20, 146, 440, 30, 13, true, Color.Black);
            detail = Ui.Label(this, 20, 178, 440, 24, 10, false, Ui.Muted);
            status = Ui.Label(this, 20, 204, 440, 24, 9, false, Ui.Muted);
            cancel = Ui.Button(this, "取消", 236, 236, 100, false, delegate { CancelOrUndo(); });
            save = Ui.Button(this, "保存", 350, 236, 110, true, delegate { SaveReminder(); });
            AcceptButton = save;
            CancelButton = cancel;
            ResumeLayout(false);
            timer.Interval = 50;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            Restart();
        }

        // While speaking, the keyboard stays with the program that the user is working in
        protected override bool ShowWithoutActivation { get { return !activate; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8; return p; }   // WS_EX_TOPMOST
        }

        // From the tray icon or the start menu
        public void Type()
        {
            Restart();
            Native.ToForeground(Handle);
            Activate();
            box.Focus();
        }

        // The key is held down: listen until it is released
        public void StartHold(string key, Listener l)
        {
            keyName = key;
            Restart();
            listener = l;
            box.ReadOnly = true;
            save.Visible = false;
            preview.Text = "";
        }

        // It was a key combination after all
        public void CancelHold() { if (listener != null && !IsDisposed) Close(); }

        void Restart()
        {
            if (listener != null) listener.Cancel();
            listener = null;
            done = failed = null;
            saved = null;
            box.Enabled = save.Visible = true;
            box.ReadOnly = false;
            box.Text = "";
            meter.Width = 0;
            cancel.Text = "取消";
            heading.Text = Prompt;
            Reparse();
        }

        void Reparse()
        {
            DateTime now = DateTime.Now;
            result = Parser.Parse(box.Text, now);
            bool ok = result.Error == null;
            save.Enabled = ok;
            status.ForeColor = Ui.Muted;
            status.Text = "";
            if (!ok)
            {
                preview.ForeColor = Ui.Bad;
                preview.Text = result.Error;
                detail.Text = "";
                return;
            }
            preview.ForeColor = Ui.Accent;
            preview.Text = Parser.Describe(result.When.Value, now) + "　" + (result.Title == "" ? "什么事？" : result.Title);
            detail.Text = RemindText(result.RemindAt(now), result.When.Value, now);
            status.ForeColor = Ui.Bad;
            status.Text = result.Warning ?? "";
        }

        static string RemindText(DateTime at, DateTime when, DateTime now)
        {
            return "将在 " + Parser.Describe(at, now) + " 弹窗提醒" + (at == when ? "（到点提醒）" : "");
        }

        void Tick()
        {
            DateTime now = DateTime.Now;
            if (done != null)
            {
                if ((now - done.Value).TotalSeconds > (result.Warning == null ? DoneSeconds : WarningSeconds)) Close();
                return;
            }
            // Nothing was heard, and the user is not typing either
            if (failed != null && box.Text == "" && !box.Focused && (now - failed.Value).TotalSeconds > FailedSeconds) { Close(); return; }
            if (listener == null) return;
            if (listener.Text != null || listener.Error != null) { Finish(now); return; }
            heading.Text = listener.Recording ? "正在听，说完松开 " + keyName : listener.Stopped ? "正在识别…" : "正在打开麦克风…";
            meter.Width = listener.Recording ? (int)(box.Width * Math.Min(1, listener.Level * 2)) : 0;
        }

        // The key was released and the speech is recognized: save without asking
        void Finish(DateTime now)
        {
            string text = listener.Text, error = listener.Error;
            listener = null;
            meter.Width = 0;
            box.ReadOnly = false;
            save.Visible = true;
            box.Text = text ?? "";
            if (error == null && result.Error == null) { SaveReminder(); return; }
            failed = now;
            heading.Text = "没有保存";
            if (error != null) { preview.ForeColor = Ui.Bad; preview.Text = error; }
            status.ForeColor = Ui.Muted;
            status.Text = "按住 " + keyName + " 重说一遍，或在上面改好文字后按回车";
        }

        void SaveReminder()
        {
            if (done != null || listener != null || result.Error != null) return;
            DateTime now = DateTime.Now;
            saved = new Reminder();
            saved.When = result.When.Value;
            saved.RemindAt = result.RemindAt(now);
            saved.Title = result.Title == "" ? "提醒" : result.Title;
            store.Add(saved);
            done = now;
            heading.Text = "已设好";
            preview.ForeColor = Ui.Good;
            preview.Text = Parser.Describe(saved.When, now) + "　" + saved.Title;
            detail.Text = RemindText(saved.RemindAt, saved.When, now);
            cancel.Text = "撤销";
            box.Enabled = save.Visible = false;
        }

        void CancelOrUndo()
        {
            if (done != null) store.Remove(saved);
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (listener != null) listener.Cancel();
            timer.Dispose();
            base.OnFormClosed(e);
        }
    }

    class AlertForm : Form
    {
        static int count;
        readonly Reminder item;
        readonly Store store;
        readonly Label time;
        readonly Button later;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        bool handled;

        public AlertForm(Reminder r, Store s)
        {
            item = r;
            store = s;
            Ui.Setup(this, 440, 216);
            Text = "提醒";
            StartPosition = FormStartPosition.Manual;
            Label title = Ui.Label(this, 24, 22, 392, 76, 16, true, Color.Black);
            title.Text = r.Title;
            time = Ui.Label(this, 24, 106, 392, 28, 11, false, Ui.Accent);
            later = Ui.Button(this, "", 24, 158, 180, false, delegate { Snooze(); });
            Ui.Button(this, "知道了", 286, 158, 130, true, delegate { handled = true; store.Remove(item); Close(); });
            ResumeLayout(false);
            timer.Interval = 1000;
            timer.Tick += delegate { UpdateTime(); };
            timer.Start();
            UpdateTime();
        }

        // On top of other windows, without taking the keyboard from what the user is typing
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8; return p; }   // WS_EX_TOPMOST
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Several at once: side by side instead of hiding each other
            int shift = count++ % 6 * 32;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.X + (area.Width - Width) / 2 + shift, area.Y + (area.Height - Height) / 3 + shift);
        }

        void UpdateTime()
        {
            DateTime now = DateTime.Now;
            double minutes = (item.When - now).TotalMinutes;
            string left = minutes > 0 ? "还有 " + Span(Math.Ceiling(minutes)) : minutes > -1 ? "现在" : "已过 " + Span(Math.Floor(-minutes));
            time.Text = Parser.Describe(item.When, now) + "，" + left;
            if (minutes <= 0) time.ForeColor = Ui.Bad;
            later.Text = minutes > 0 ? "到点再提醒一次" : "5 分钟后再提醒";
        }

        static string Span(double minutes)
        {
            int m = (int)minutes;
            if (m < 60) return m + " 分钟";
            if (m < 1440) return m / 60 + " 小时" + (m % 60 == 0 ? "" : " " + m % 60 + " 分钟");
            return m / 1440 + " 天";
        }

        void Snooze()
        {
            handled = true;
            DateTime now = DateTime.Now;
            item.RemindAt = item.When > now ? item.When : now.AddMinutes(5);
            item.Showing = false;
            store.Save();
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            // Not on shutdown: an unanswered reminder comes back at the next start
            if (!handled && e.CloseReason == CloseReason.UserClosing) store.Remove(item);
            base.OnFormClosed(e);
        }
    }

    class ListForm : Form
    {
        readonly Store store;
        readonly ListView view = new ListView();
        readonly Button delete;

        public ListForm(Store s)
        {
            store = s;
            Ui.Setup(this, 560, 360);
            Text = "查看提醒";
            view.SetBounds(16, 16, 528, 280);
            view.View = View.Details;
            view.FullRowSelect = true;
            view.HideSelection = false;
            view.Columns.Add("时间", 170);
            view.Columns.Add("弹窗时间", 170);
            view.Columns.Add("事项", 165);
            view.SelectedIndexChanged += delegate { delete.Enabled = view.SelectedItems.Count > 0; };
            Controls.Add(view);
            delete = Ui.Button(this, "删除选中", 16, 308, 110, false, delegate { DeleteSelected(); });
            Ui.Button(this, "关闭", 444, 308, 100, true, delegate { Close(); });
            ResumeLayout(false);
            store.Changed += Refill;
            Refill(null, null);
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified);
            foreach (ColumnHeader c in view.Columns) c.Width = (int)(c.Width * factor.Width);
        }

        void Refill(object sender, EventArgs e)
        {
            DateTime now = DateTime.Now;
            view.Items.Clear();
            foreach (Reminder r in store.Items)
            {
                ListViewItem i = new ListViewItem(new string[] { Parser.Describe(r.When, now), Parser.Describe(r.RemindAt, now), r.Title });
                i.Tag = r;
                view.Items.Add(i);
            }
            delete.Enabled = false;
        }

        void DeleteSelected()
        {
            List<Reminder> chosen = new List<Reminder>();
            foreach (ListViewItem i in view.SelectedItems) chosen.Add((Reminder)i.Tag);
            foreach (Reminder r in chosen) store.Remove(r);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            store.Changed -= Refill;
            base.OnFormClosed(e);
        }
    }
}
