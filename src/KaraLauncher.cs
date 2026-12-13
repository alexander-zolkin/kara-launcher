using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Kara Launcher")]
[assembly: System.Reflection.AssemblyProduct("Kara Launcher")]
[assembly: System.Reflection.AssemblyDescription("Kara Launcher")]
[assembly: System.Reflection.AssemblyCopyright("GPL-3.0, github.com/alexander-zolkin/kara-launcher")]
[assembly: System.Reflection.AssemblyVersion("1.4.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.1.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.4.1")]

static class App {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    // anything unexpected: a line in kara-crash.log next to the exe and a message, instead of .NET's crash box
    // (one message and one log entry a minute at most: an error that repeats in a paint or a timer must not flood the screen)
    static DateTime crashAt = DateTime.MinValue; static int crashSkipped; static bool inCrash;
    // a run without the window (--install, --heal-rtfix, --install-only, --opq, --snapshot): no message box, a script would wait on it
    public static bool Headless;
    static System.Threading.Mutex one;  // the public launcher's one-per-folder lock, held to the end of the process
    public static void Crash(Exception ex) {
        if (inCrash || (DateTime.Now - crashAt).TotalSeconds < 60) { crashSkipped++; return; }
        inCrash = true; crashAt = DateTime.Now;
        string log = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "kara-crash.log");
        try { File.AppendAllText(log, DateTime.Now.ToString("s") + (crashSkipped > 0 ? "  (and " + crashSkipped + " more before)" : "") + "  " + ex + "\r\n\r\n"); } catch { }
        crashSkipped = 0;
        string msg = "Kara Launcher споткнулся: " + (ex == null ? "неизвестная ошибка" : ex.Message) + "\n\nПодробности — в " + log + ". Сборки и сейвы не тронуты.";
        if (!Headless) {
            try { MessageBox.Show(msg, "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            catch { try { System.Windows.Forms.MessageBox.Show(msg, "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { } }  // the launcher's own box needs its fonts: the system one if it failed
        }
        inCrash = false;
    }
    // anything thrown before the window's message loop, or in a run without one, ends in Crash and exit code 1, not in Windows' "stopped working" box
    [STAThread] static void Main(string[] a) {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => Crash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash(e.ExceptionObject as Exception); if (e.IsTerminating) Environment.Exit(1); };
        try { Run(a); } catch (Exception ex) { Crash(ex); Environment.Exit(1); }
    }
    static void Run(string[] a) {
        int ii = Array.IndexOf(a, "--install"), opq = Array.IndexOf(a, "--opq"), snp = Array.IndexOf(a, "--snapshot");
        Headless = (ii >= 0 && ii + 2 < a.Length) || Array.IndexOf(a, "--heal-rtfix") >= 0 || Array.IndexOf(a, "--install-only") >= 0 || (opq >= 0 && opq + 2 < a.Length) || (snp >= 0 && snp + 1 < a.Length);
        try { SetProcessDPIAware(); } catch { }
        using (var dg = Graphics.FromHwnd(IntPtr.Zero)) UI.S = Math.Max(1f, dg.DpiX / 96f);
        if (Screen.PrimaryScreen != null) { var wa = Screen.PrimaryScreen.WorkingArea; UI.S = Math.Max(1f, Math.Min(UI.S, Math.Min((wa.Width - 16f) / 1120f, (wa.Height - 16f) / 720f))); }  // the window stays on the screen (150 % on a 1080p laptop)
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int oi = Array.IndexOf(a, "--opq");
        if (oi >= 0 && oi + 2 < a.Length) { int t, c; File.WriteAllText(a[oi + 2], OpaquePatch.Apply(File.ReadAllText(a[oi + 1]), out t, out c), new UTF8Encoding(false)); Environment.Exit(t > 0 ? 0 : 2); return; }
        if (Array.IndexOf(a, "--snapshot") < 0) {
            uint h = 2166136261; foreach (char ch in Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\').ToLowerInvariant()) { h ^= ch; h *= 16777619; }
            one = new System.Threading.Mutex(false, "Local\\KaraLauncher-" + h.ToString("x8"));
            bool mine;
            try { mine = one.WaitOne(Array.IndexOf(a, "--updated") >= 0 ? 20000 : 0); } catch (System.Threading.AbandonedMutexException) { mine = true; }
            if (!mine && Headless) { Environment.ExitCode = 3; return; }  // another launcher has this folder
            if (!mine) {
                int me = Process.GetCurrentProcess().Id;
                foreach (var other in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Application.ExecutablePath))) {
                    try {
                        if (other.Id == me || other.MainWindowHandle == IntPtr.Zero || !string.Equals(Path.GetFullPath(other.MainModule.FileName), Path.GetFullPath(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase)) continue;
                        ShowWindow(other.MainWindowHandle, 9); SetForegroundWindow(other.MainWindowHandle); return;  // 9: restore
                    } catch { }
                }
                MessageBox.Show("Kara Launcher уже открыт: переключись на его окно.", "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
                return;
            }
        }
        var f = new MainForm();
        // after the public launcher's folder lock: a headless install or heal never runs beside an open launcher of the same folder
        if (ii >= 0 && ii + 2 < a.Length) { Environment.Exit(f.InstallHeadless(a[ii + 1], a[ii + 2])); return; }
        if (Array.IndexOf(a, "--heal-rtfix") >= 0) { Environment.Exit(f.HealHeadless()); return; }
        int si = Array.IndexOf(a, "--snapshot");
        if (si >= 0 && si + 1 < a.Length) { f.Snapshot(a[si + 1]); return; }
        if (Array.IndexOf(a, "--install-only") >= 0) { Environment.ExitCode = f.InstallHeadless(Array.IndexOf(a, "bandaid") >= 0 ? "bandaid" : "vodka"); GC.KeepAlive(one); return; }
        if (Array.IndexOf(a, "--install") >= 0) f.AutoInstall = true;
        int up = Array.IndexOf(a, "--updated"); if (up >= 0 && up + 1 < a.Length) f.UpdatedFrom = a[up + 1];
        int uf = Array.IndexOf(a, "--update-failed"); if (uf >= 0 && uf + 1 < a.Length) f.UpdateFailed = a[uf + 1];
        if (Array.IndexOf(a, "--update") >= 0) f.AutoUpdate = true;
        if (Array.IndexOf(a, "--play") >= 0) f.Shown += (s, e) => f.PlayNow();
        if (Array.IndexOf(a, "--preload") >= 0) f.Shown += (s, e) => f.PreloadNow();
        Application.Run(f);
        GC.KeepAlive(one);
    }
}

static class UI {
    public static readonly Color Bg = Color.FromArgb(13, 13, 18), Side = Color.FromArgb(17, 17, 24), Card = Color.FromArgb(23, 23, 31),
        Card2 = Color.FromArgb(32, 32, 43), Line = Color.FromArgb(44, 44, 58), Accent = Color.FromArgb(255, 79, 168),
        Accent2 = Color.FromArgb(255, 154, 60), Fg = Color.FromArgb(238, 238, 243), Muted = Color.FromArgb(140, 140, 160), Pop = Color.FromArgb(27, 27, 37), Soft = Color.FromArgb(205, 205, 216), Line2 = Color.FromArgb(60, 60, 78);
    public static float S = 1f; static string sans, sansDisp, icons; static PrivateFontCollection pfc; static FontFamily script;
    static bool Has(string n) { try { using (var f = new FontFamily(n)) return true; } catch { return false; } }
    static void Init() {
        if (sans != null) return;
        sans = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        sansDisp = Has("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";
        icons = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        try {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"fonts\Yellowtail-Regular.ttf");
            if (File.Exists(p)) { pfc = new PrivateFontCollection(); pfc.AddFontFile(p); script = pfc.Families[0]; }
            else using (var st = typeof(UI).Assembly.GetManifestResourceStream("fonts.Yellowtail-Regular.ttf")) if (st != null) {
                var bytes = new byte[st.Length]; int got = 0; while (got < bytes.Length) { int n = st.Read(bytes, got, bytes.Length - got); if (n <= 0) break; got += n; }
                IntPtr mem = Marshal.AllocCoTaskMem(bytes.Length); Marshal.Copy(bytes, 0, mem, bytes.Length);  // kept for the program's life: the collection reads it there
                pfc = new PrivateFontCollection(); pfc.AddMemoryFont(mem, bytes.Length); script = pfc.Families[0];
            }
        } catch { script = null; }
    }
    public static Font F(float size, FontStyle st = FontStyle.Regular) { Init(); return new Font(sans, size * 96f / 72f, st, GraphicsUnit.Pixel); }
    public static Font LF(float size, FontStyle st = FontStyle.Regular) { Init(); return new Font(sans, size * 96f / 72f * S, st, GraphicsUnit.Pixel); }
    public static Font LD(float size, FontStyle st = FontStyle.Bold) { Init(); return new Font(sansDisp, size * 96f / 72f * S, st, GraphicsUnit.Pixel); }
    public static Font D(float size, FontStyle st = FontStyle.Bold) { Init(); return new Font(sansDisp, size * 96f / 72f, st, GraphicsUnit.Pixel); }
    public static Font Icon(float size) { Init(); return new Font(icons, size * 96f / 72f, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Font Script(float size) { Init(); return script != null ? new Font(script, size * 96f / 72f, FontStyle.Regular, GraphicsUnit.Pixel) : new Font("Segoe Script", size * 0.8f * 96f / 72f, FontStyle.Bold, GraphicsUnit.Pixel); }
    public static GraphicsPath Round(RectangleF r, float rad) {
        var p = new GraphicsPath(); float d = rad * 2;
        if (rad <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static void Hq(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.InterpolationMode = InterpolationMode.HighQualityBicubic; }
    public static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
    public static float Ease(float t) { t = Math.Max(0f, Math.Min(1f, t)); return t * t * (3f - 2f * t); }
    // "main  · note" or "main (note)": the note drawn after the main text, quieter; "новая" as a small pill
    public static void Split(string s, out string main, out string note) {
        main = s; note = "";
        int i = s.IndexOf("  · ", StringComparison.Ordinal);
        if (i > 0) { main = s.Substring(0, i); note = s.Substring(i + 4).Replace("  · ", " · "); return; }
        int j = s.LastIndexOf(" (", StringComparison.Ordinal);
        if (j > 0 && s.EndsWith(")")) { main = s.Substring(0, j); note = s.Substring(j + 2, s.Length - j - 3); }
    }
    public static void Item(Graphics g, string s, Font f, Color fg, RectangleF r, float a = 1f) {
        string main, note; Split(s, out main, out note);
        if (note.Length == 0) { Text(g, s, f, fg, r); return; }
        float mw = g.MeasureString(main, f).Width;
        if (mw > r.Width - 40) { Text(g, main, f, fg, r); return; }
        Text(g, main, f, fg, new RectangleF(r.X, r.Y, mw + 2, r.Height));
        float x = r.X + mw + 2; bool pill = note == "новая" || note.StartsWith("новая, ", StringComparison.Ordinal) || note.StartsWith("новая · ", StringComparison.Ordinal);
        string rest = pill ? note.Substring(5).TrimStart(new[] { ',', ' ', '·' }) : ""; if (pill) note = "новая";
        using (var nf = F(pill ? 7.5f : 8.5f, pill ? FontStyle.Bold : FontStyle.Regular)) {
            if (pill) {
                float nw = g.MeasureString(note, nf).Width;
                var pr = new RectangleF(x + 4, r.Y + r.Height / 2 - 9, nw + 8, 18);
                using (var p = Round(pr, 9)) using (var b = new SolidBrush(Color.FromArgb((int)(46 * a), Accent))) g.FillPath(b, p);
                Text(g, note, nf, Color.FromArgb((int)(255 * a), Accent), pr, StringAlignment.Center);
                if (rest.Length > 0) using (var rf = F(8.5f)) Text(g, rest, rf, Color.FromArgb((int)(255 * a), Muted), new RectangleF(pr.Right + 6, r.Y + 1, Math.Max(0f, r.Right - pr.Right - 6), r.Height));
            } else Text(g, note, nf, Color.FromArgb((int)(255 * a), Muted), new RectangleF(x + 2, r.Y + 1, Math.Max(0f, r.Right - x - 2), r.Height));
        }
    }
    public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center) {
        using (var b = new SolidBrush(c)) using (var sf = new StringFormat { Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter }) { if (r.Height < 40) sf.FormatFlags |= StringFormatFlags.NoWrap; g.DrawString(s, f, b, r, sf); }
    }
}

// a value that eases between 0 and 1 on one shared ~60 Hz timer, repainting its control as it goes
class Anim {
    public static bool Off;   // snapshots: no animation, every value at once where it goes
    static readonly List<Anim> live = new List<Anim>(); static Timer timer;
    public float V, To; readonly Control owner; readonly float step;
    public Anim(Control owner, float ms) { this.owner = owner; step = 15f / Math.Max(15f, ms); }
    public void Set(float v) { V = To = v; live.Remove(this); }
    public void Go(float to) {
        To = to; if (Off) { V = to; return; }
        if (V == To) return;
        if (!live.Contains(this)) live.Add(this);
        if (timer == null) { timer = new Timer { Interval = 15 }; timer.Tick += Tick; }
        if (!timer.Enabled) timer.Start();
    }
    static void Tick(object s, EventArgs e) {
        for (int i = live.Count - 1; i >= 0; i--) {
            var a = live[i];
            if (a.owner.IsDisposed) { live.RemoveAt(i); continue; }
            float d = a.To - a.V;
            if (Math.Abs(d) <= a.step) { a.V = a.To; live.RemoveAt(i); } else a.V += d > 0 ? a.step : -a.step;
            a.owner.Invalidate();
        }
        if (live.Count == 0) timer.Stop();
    }
}

class Smooth : Control {
    protected bool hover, down; protected readonly Anim hovA; protected virtual bool Fades { get { return false; } }
    protected float LW { get { return Width / UI.S; } }
    protected float LH { get { return Height / UI.S; } }
    public Smooth() {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); hovA = new Anim(this, 170);
        BackColor = UI.Bg; ForeColor = UI.Fg;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; if (Fades) hovA.Go(1); Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; if (Fades) hovA.Go(0); Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
}

class DarkColors : ProfessionalColorTable {
    public override Color ToolStripDropDownBackground { get { return UI.Card2; } }
    public override Color MenuBorder { get { return UI.Line; } }
    public override Color MenuItemBorder { get { return Color.FromArgb(90, UI.Accent); } }
    public override Color MenuItemSelected { get { return Color.FromArgb(70, UI.Accent); } }
    public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(70, UI.Accent); } }
    public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(70, UI.Accent); } }
    public override Color ImageMarginGradientBegin { get { return UI.Card2; } }
    public override Color ImageMarginGradientMiddle { get { return UI.Card2; } }
    public override Color ImageMarginGradientEnd { get { return UI.Card2; } }
    public override Color SeparatorDark { get { return UI.Line; } }
}

class DarkSelect : Smooth {
    public readonly List<string> Items = new List<string>();
    int sel = -1; bool open; DateTime closedAt = DateTime.MinValue; readonly Anim openA;
    public event EventHandler SelectedIndexChanged;
    protected override bool Fades { get { return true; } }
    public DarkSelect(string[] items) { Items.AddRange(items); sel = 0; Cursor = Cursors.Hand; Font = UI.F(10f); BackColor = UI.Card; openA = new Anim(this, 180); }
    public int SelectedIndex { get { return sel; } set { if (value < 0 || value >= Items.Count || value == sel) return; sel = value; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); } }
    public string SelectedItem { get { return sel >= 0 && sel < Items.Count ? Items[sel] : ""; } }
    // new items and a selection, without the change event (lists filled later: the builds, a port's versions)
    public void Reset(List<string> items, int s) { Items.Clear(); Items.AddRange(items); sel = Items.Count == 0 ? -1 : Math.Max(0, Math.Min(s, Items.Count - 1)); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        float o = UI.Ease(openA.V), h = Enabled ? Math.Max(UI.Ease(hovA.V), o) : 0f;
        var r = new RectangleF(0.5f, 0.5f, LW - 1.5f, LH - 1.5f);
        using (var p = UI.Round(r, 10)) {
            using (var b = new SolidBrush(UI.Mix(UI.Card2, UI.Mix(UI.Card2, UI.Accent, 0.09f), h))) g.FillPath(b, p);
            using (var pen = new Pen(UI.Mix(UI.Line, UI.Mix(UI.Line, UI.Accent, 0.75f), h), 1f)) g.DrawPath(pen, p);
        }
        UI.Item(g, SelectedItem, Font, Enabled ? UI.Fg : UI.Muted, new RectangleF(12, 0, LW - 44, LH));
        // the chevron turns over while the list is open
        var st = g.Save(); g.TranslateTransform(LW - 21, LH / 2); g.RotateTransform(180f * o);
        using (var pen = new Pen(UI.Mix(UI.Muted, UI.Accent, h), 1.6f)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round; g.DrawLines(pen, new[] { new PointF(-4.5f, -2f), new PointF(0f, 2.5f), new PointF(4.5f, -2f) }); }
        g.Restore(st);
    }
    protected override void OnClick(EventArgs e) {
        base.OnClick(e);
        // the click that closed the list (on this box, outside the list) does not open it again
        if (open || (DateTime.Now - closedAt).TotalMilliseconds < 300) return;
        int gap = (int)Math.Round(6 * UI.S);
        var list = new DropList(Items, sel) { Font = Font, Size = new Size(Width, DropList.HeightFor(Items.Count)) };
        bool up = PointToScreen(new Point(0, Height + gap)).Y + list.Height > Screen.FromControl(this).WorkingArea.Bottom;
        list.Up = up;
        var pop = new DropPopup(list);
        list.Picked += i => { pop.Close(ToolStripDropDownCloseReason.ItemClicked); SelectedIndex = i; };
        pop.Closed += (s, a) => { open = false; closedAt = DateTime.Now; openA.Go(0); BeginInvoke((Action)(() => pop.Dispose())); };
        open = true; openA.Go(1);
        pop.Show(this, up ? new Point(0, -list.Height - gap) : new Point(0, Height + gap));
        list.Focus();
    }
}

// the list under a select: rows the full width, a soft highlight that fades between rows, the chosen row marked
class DropList : Control {
    public const int IH = 38, PadV = 6, PadH = 6;
    readonly List<string> items; readonly int sel; int hot = -1; readonly Anim show; readonly Anim[] ia; public bool Up;
    public event Action<int> Picked;
    public static int HeightFor(int n) { return (int)Math.Ceiling((PadV * 2 + n * IH) * UI.S); }
    public DropList(List<string> items, int sel) {
        this.items = items; this.sel = sel;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        BackColor = UI.Pop; ForeColor = UI.Fg; Cursor = Cursors.Hand;
        ia = new Anim[items.Count]; for (int i = 0; i < ia.Length; i++) ia[i] = new Anim(this, 120);
        show = new Anim(this, 150); show.Go(1);
    }
    public void Preview(int h) { show.Set(1); SetHot(h); if (h >= 0) ia[h].Set(1); }
    void SetHot(int h) { if (h == hot) return; if (hot >= 0) ia[hot].Go(0); hot = h; if (h >= 0) ia[h].Go(1); }
    int At(int y) { int i = (int)Math.Floor((y / UI.S - PadV) / IH); return i >= 0 && i < items.Count ? i : -1; }
    protected override void OnMouseMove(MouseEventArgs e) { SetHot(At(e.Y)); base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { SetHot(-1); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { int h = At(e.Y); if (e.Button == MouseButtons.Left && h >= 0 && Picked != null) Picked(h); base.OnMouseUp(e); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) { int h = hot < 0 ? sel : hot; SetHot(Math.Max(0, Math.Min(items.Count - 1, h + (e.KeyCode == Keys.Down ? 1 : -1)))); e.Handled = true; }
        else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Picked != null) { Picked(hot >= 0 ? hot : sel); e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(UI.Pop); g.ScaleTransform(UI.S, UI.S);
        float w = Width / UI.S, ht = Height / UI.S, a = UI.Ease(show.V);
        using (var p = UI.Round(new RectangleF(0.5f, 0.5f, w - 1.5f, ht - 1.5f), 8)) using (var pen = new Pen(UI.Line2)) g.DrawPath(pen, p);
        for (int i = 0; i < items.Count; i++) {
            var r = new RectangleF(PadH, PadV + i * IH + (1 - a) * (Up ? 5 : -5), w - 2 * PadH, IH - 2);
            float hv = UI.Ease(ia[i].V); bool s = i == sel;
            if (s || hv > 0.01f) using (var p = UI.Round(r, 8)) using (var b = new SolidBrush(s ? Color.FromArgb((int)((36 + 24 * hv) * a), UI.Accent) : Color.FromArgb((int)(20 * hv * a), 255, 255, 255))) g.FillPath(b, p);
            if (s) using (var p = UI.Round(new RectangleF(r.X + 5, r.Y + 11, 3, r.Height - 22), 1.5f)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * a), UI.Accent))) g.FillPath(b, p);
            Color fg = s ? Color.White : UI.Mix(UI.Soft, Color.White, hv);
            UI.Item(g, items[i], Font, Color.FromArgb((int)(255 * a), fg), new RectangleF(r.X + 14, r.Y, r.Width - 46, r.Height), a);
            if (s) using (var f = UI.Icon(9.5f)) UI.Text(g, "\uE73E", f, Color.FromArgb((int)(255 * a), UI.Accent), new RectangleF(r.Right - 32, r.Y, 24, r.Height), StringAlignment.Center);
        }
    }
}

class DropPopup : ToolStripDropDown {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    public DropPopup(Control content) {
        AutoSize = false; Padding = Padding.Empty; Margin = Padding.Empty; BackColor = UI.Pop; Renderer = new PopRenderer();
        var host = new ToolStripControlHost(content) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = content.Size };
        Items.Add(host); Size = content.Size;
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        // Windows 11: round corners as the main window has, and no system border (the list draws its own)
        try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); int none = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(Handle, 34, ref none, 4); } catch { }
    }
}
class PopRenderer : ToolStripRenderer {
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(UI.Pop); }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
}
class GlowButton : Smooth {
    public string Glyph = "\uE768"; public bool Primary = true; public int Glow = 14; public string Sub = "";
    readonly Anim shine; readonly Timer breath = new Timer { Interval = 40 };
    protected override bool Fades { get { return true; } }
    public GlowButton() {
        Cursor = Cursors.Hand; Font = UI.D(17f); shine = new Anim(this, 700); shine.Set(1);
        // the main button breathes softly while it waits (not while the window is minimized or the game runs)
        breath.Tick += (s, e) => { var f = FindForm(); if (Primary && Enabled && f != null && f.Visible && f.WindowState != FormWindowState.Minimized) Invalidate(); };
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (Primary && !Anim.Off) breath.Start(); }
    protected override void Dispose(bool d) { if (d) breath.Dispose(); base.Dispose(d); }
    protected override void OnMouseEnter(EventArgs e) { if (Primary && Enabled) { shine.Set(0); shine.Go(1); } base.OnMouseEnter(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        float hv = Enabled ? UI.Ease(hovA.V) : 0f;
        int m = Primary ? Glow : 0;
        var r = new RectangleF(m + 0.5f, m + 0.5f, LW - 2 * m - 1.5f, LH - 2 * m - 1.5f);
        if (Primary && Enabled) {
            float breathe = Anim.Off ? 0f : (float)(0.5 + 0.5 * Math.Sin(Environment.TickCount / 1000.0 * Math.PI * 2 / 2.8));
            float glow = 12f + 5f * breathe * (1 - hv) + 18f * hv;
            for (int i = m; i > 0; i -= 2) {
                using (var p = UI.Round(RectangleF.Inflate(r, i, i), 16 + i)) using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, (int)(glow * (m - i + 2) / m)), UI.Accent))) g.FillPath(b, p);
            }
        }
        using (var p = UI.Round(r, 16)) {
            if (Primary) {
                Color a = UI.Accent, b2 = UI.Accent2;
                if (down) { a = UI.Mix(a, Color.Black, 0.15f); b2 = UI.Mix(b2, Color.Black, 0.15f); } else { a = UI.Mix(a, Color.White, 0.12f * hv); b2 = UI.Mix(b2, Color.White, 0.12f * hv); }
                if (!Enabled) { a = UI.Line; b2 = UI.Line; }
                using (var lb = new LinearGradientBrush(r, a, b2, LinearGradientMode.Horizontal)) g.FillPath(lb, p);
                using (var hl = new LinearGradientBrush(r, Color.FromArgb(60, Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Vertical)) g.FillPath(hl, p);
                if (Enabled && shine.V < 1f) {
                    float bw = 90f, x = r.X - bw + (r.Width + 2 * bw) * UI.Ease(shine.V);
                    var br = new RectangleF(x, r.Y, bw, r.Height);
                    var st = g.Save(); g.SetClip(p);
                    using (var sb = new LinearGradientBrush(new RectangleF(br.X - 1, br.Y, br.Width + 2, br.Height), Color.Transparent, Color.Transparent, 20f)) {
                        sb.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, Color.White), Color.FromArgb(95, Color.White), Color.FromArgb(0, Color.White) }, Positions = new[] { 0f, 0.5f, 1f } };
                        g.FillRectangle(sb, br);
                    }
                    g.Restore(st);
                }
            } else {
                using (var b = new SolidBrush(down ? UI.Card : UI.Mix(UI.Card2, UI.Accent, 0.1f * hv))) g.FillPath(b, p);
                using (var pen = new Pen(UI.Mix(UI.Line, UI.Accent, hv), 1.2f)) g.DrawPath(pen, p);
            }
        }
        Color fg = !Enabled ? UI.Muted : Primary ? Color.FromArgb(20, 10, 18) : UI.Fg;
        using (var fi = UI.Icon(Primary ? 18f : 13f)) {
            var tsz = g.MeasureString(Text, Font);
            float iw = Glyph.Length == 0 ? 0 : (Primary ? 30 : 24), total = iw + tsz.Width;
            float x = r.X + (r.Width - total) / 2;
            float cy = Sub.Length > 0 ? r.Y + r.Height * 0.40f : r.Y + r.Height / 2;
            float nudge = Primary ? 3f * hv : 0f;   // the play glyph steps forward a little on hover
            UI.Text(g, Glyph, fi, Primary || !Enabled ? fg : UI.Mix(UI.Accent, UI.Mix(UI.Accent, Color.White, 0.35f), hv), new RectangleF(x + nudge, cy - 15, iw, 30));
            UI.Text(g, Text, Font, fg, new RectangleF(x + iw, cy - 18, tsz.Width + 4, 36));
            if (Sub.Length > 0) using (var fs = UI.F(8.5f)) UI.Text(g, Sub, fs, Primary ? Color.FromArgb(150, fg) : UI.Muted, new RectangleF(r.X, cy + 11, r.Width, 18), StringAlignment.Center);
        }
    }
}
class GlyphButton : Smooth {
    public string Glyph; public bool Danger;
    protected override bool Fades { get { return true; } }
    public GlyphButton(string glyph) { Glyph = glyph; Size = new Size(46, 34); BackColor = UI.Bg; }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(UI.Mix(BackColor, Danger ? Color.FromArgb(196, 43, 28) : UI.Card2, UI.Ease(hovA.V))); g.ScaleTransform(UI.S, UI.S);
        using (var f = UI.Icon(9f)) UI.Text(g, Glyph, f, UI.Mix(UI.Muted, Color.White, UI.Ease(hovA.V)), new RectangleF(0, 0, LW, LH), StringAlignment.Center);
    }
}

class NavItem : Smooth {
    public string Glyph, Label; public bool Selected, Dot; readonly Anim selA;
    protected override bool Fades { get { return true; } }
    public NavItem(string glyph, string label) { Glyph = glyph; Label = label; Size = new Size(64, 62); Cursor = Cursors.Hand; BackColor = UI.Side; selA = new Anim(this, 220); }
    protected override void OnPaint(PaintEventArgs e) {
        if (selA.To != (Selected ? 1f : 0f)) selA.Go(Selected ? 1f : 0f);
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        float hv = UI.Ease(hovA.V), sv = UI.Ease(selA.V);
        var r = new RectangleF(6, 2, LW - 12, LH - 4);
        if (hv > 0.01f || sv > 0.01f) using (var p = UI.Round(r, 12)) using (var b = new SolidBrush(UI.Mix(UI.Mix(UI.Side, UI.Card, hv), UI.Card2, sv))) g.FillPath(b, p);
        if (sv > 0.01f) { float bh = (LH - 32) * sv; using (var p = UI.Round(new RectangleF(0, LH / 2 - bh / 2, 4, bh), 2)) using (var b = new SolidBrush(UI.Accent)) g.FillPath(b, p); }
        Color c = UI.Mix(UI.Mix(UI.Muted, UI.Fg, hv), UI.Accent, sv);
        using (var f = UI.Icon(15f)) UI.Text(g, Glyph, f, c, new RectangleF(0, 8 - 2 * hv * (1 - sv), LW, 28), StringAlignment.Center);
        using (var f = UI.F(7.5f)) UI.Text(g, Label, f, UI.Mix(UI.Mix(UI.Muted, UI.Fg, hv), UI.Fg, sv), new RectangleF(0, 38, LW, 16), StringAlignment.Center);
        if (Dot) using (var b = new SolidBrush(UI.Accent2)) g.FillEllipse(b, LW / 2 + 9, 7, 8, 8);
    }
}
class Sidebar : Smooth {
    public Sidebar() { BackColor = UI.Side; }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(14, 16, 48, 48);
        using (var p = UI.Round(r, 14)) using (var b = new LinearGradientBrush(r, UI.Accent, UI.Accent2, 45f)) g.FillPath(b, p);
        using (var f = UI.D(15f, FontStyle.Bold)) UI.Text(g, "K", f, Color.White, r, StringAlignment.Center);
        using (var pen = new Pen(UI.Line)) g.DrawLine(pen, LW - 1, 0, LW - 1, LH);
    }
}

class Card : Smooth {
    public string Title = "", Desc = ""; public int Pad = 18, TextRight;
    public Card() { BackColor = UI.Bg; }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(0.5f, 0.5f, LW - 1.5f, LH - 1.5f);
        using (var p = UI.Round(r, 14)) { using (var b = new SolidBrush(UI.Card)) g.FillPath(b, p); using (var pen = new Pen(UI.Line)) g.DrawPath(pen, p); }
        if (Title.Length > 0) using (var f = UI.F(10.5f, FontStyle.Bold)) UI.Text(g, Title, f, UI.Fg, new RectangleF(Pad, 14, LW - 2 * Pad - TextRight, 24), StringAlignment.Near, StringAlignment.Near);
        if (Desc.Length > 0) using (var f = UI.F(9f)) UI.Text(g, Desc, f, UI.Muted, new RectangleF(Pad, 40, LW - 2 * Pad - TextRight, LH - 48), StringAlignment.Near, StringAlignment.Near);
    }
}

class Segmented : Smooth {
    public string[] Options; int sel; int hot = -1; float from, to; readonly Anim slide; readonly Anim[] ha;
    public event EventHandler SelectedIndexChanged;
    public Segmented(string[] o) { Options = o; Cursor = Cursors.Hand; Font = UI.F(9.5f, FontStyle.Bold); slide = new Anim(this, 260); slide.Set(1); ha = new Anim[o.Length]; for (int i = 0; i < o.Length; i++) ha[i] = new Anim(this, 130); }
    public int SelectedIndex { get { return sel; } set { if (value == sel) return; if (IsHandleCreated && Visible) { from = Pos; to = value; slide.Set(0); slide.Go(1); } else { from = to = value; slide.Set(1); } sel = value; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); } }
    float Pos { get { return from + (to - from) * UI.Ease(slide.V); } }
    float W { get { return (LW - 8f) / Options.Length; } }
    int At(int x) { int h = (int)Math.Floor((x / UI.S - 4) / W); return h >= 0 && h < Options.Length ? h : -1; }
    void SetHot(int h) { if (h == hot) return; if (hot >= 0) ha[hot].Go(0); hot = h; if (h >= 0) ha[h].Go(1); }
    protected override void OnMouseMove(MouseEventArgs e) { SetHot(At(e.X)); base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { SetHot(-1); base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e) { int h = At(e.X); if (h >= 0) SelectedIndex = h; base.OnMouseClick(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(0.5f, 0.5f, LW - 1.5f, LH - 1.5f);
        using (var p = UI.Round(r, LH / 2f)) { using (var b = new SolidBrush(UI.Card)) g.FillPath(b, p); using (var pen = new Pen(UI.Line)) g.DrawPath(pen, p); }
        for (int i = 0; i < Options.Length; i++) {
            float hv = UI.Ease(ha[i].V); if (hv <= 0.01f) continue;
            var cr = new RectangleF(4 + i * W, 4, W, LH - 8);
            using (var p = UI.Round(cr, cr.Height / 2)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * hv), UI.Card2))) g.FillPath(b, p);
        }
        float pos = Pos;
        var pr = new RectangleF(4 + pos * W, 4, W, LH - 8);
        for (int k = 3; k >= 1; k--) using (var p = UI.Round(RectangleF.Inflate(pr, k * 1.5f, k * 1.5f), pr.Height / 2 + k * 1.5f)) using (var b = new SolidBrush(Color.FromArgb(9 * (4 - k), UI.Accent))) g.FillPath(b, p);
        using (var p = UI.Round(pr, pr.Height / 2)) using (var b = new LinearGradientBrush(pr, UI.Accent, UI.Mix(UI.Accent, UI.Accent2, 0.6f), LinearGradientMode.Horizontal)) g.FillPath(b, p);
        for (int i = 0; i < Options.Length; i++) {
            var cr = new RectangleF(4 + i * W, 4, W, LH - 8);
            float on = Math.Max(0f, 1f - Math.Abs(pos - i));
            UI.Text(g, Options[i], Font, UI.Mix(UI.Mix(UI.Muted, UI.Fg, UI.Ease(ha[i].V)), Color.FromArgb(20, 10, 18), on), cr, StringAlignment.Center);
        }
    }
}
class SessionStats {
    public bool Ok, Crash; public DateTime When, Start, End; public double Minutes, AvgFps, LowFps; public int Hitches; public double Worst; public List<double> Fps = new List<double>();
    public string Ver = "", Mode = "", Key = "", Src = "";
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    public static SessionStats Read(string log, string ver = "", bool darner = false, string tag = "") {
        var s = new SessionStats(); s.Ver = ver;
        try {
            if (!File.Exists(log)) return s;
            s.When = File.GetLastWriteTime(log);
            var esc = new Regex("\x1b\\[[0-9;]*m");
            var rf = new Regex(@"^(\S+)Z\s.*host: ([\d.]+) fps, [\d.]+ ms/frame \([\d.]+ (?:ms )?preparing.*?(\d+) draws/frame");
            var rl = new Regex(@"times between presents over \d+ frames: .*longest ([\d.]+)");
            int minDraws = darner ? 300 : 600;   // the menus and loading screens draw a few hundred at most (rooms of a house ~1000); Darner leaves the RT passes out, so its world draws fewer
            DateTime first = DateTime.MinValue, last = DateTime.MinValue; double pendingLongest = 0; string firstStamp = "", opts = "";
            bool empty = false, karaDir = false;
            using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var sr = new StreamReader(fs, Encoding.UTF8, true, 1 << 16)) {
                string raw;
                while ((raw = sr.ReadLine()) != null) {
                    if (raw.IndexOf(" fps, ", StringComparison.Ordinal) >= 0) {
                        var m = rf.Match(raw.IndexOf('\x1b') >= 0 ? esc.Replace(raw, "") : raw);
                        if (m.Success && int.Parse(m.Groups[3].Value) > minDraws) {
                            s.Fps.Add(double.Parse(m.Groups[2].Value, IC));
                            DateTime t; if (DateTime.TryParse(m.Groups[1].Value, IC, DateTimeStyles.AssumeUniversal, out t)) { if (first == DateTime.MinValue) { first = t; firstStamp = m.Groups[1].Value; } last = t; }
                            if (pendingLongest > 500) s.Hitches++;
                            if (pendingLongest > s.Worst) s.Worst = pendingLongest;
                        }
                        continue;
                    }
                    if (raw.IndexOf("times between presents", StringComparison.Ordinal) >= 0) { var ml = rl.Match(raw.IndexOf('\x1b') >= 0 ? esc.Replace(raw, "") : raw); if (ml.Success) pendingLongest = double.Parse(ml.Groups[1].Value, IC); continue; }
                    if (opts.Length == 0) { int oi = raw.IndexOf("options set: ", StringComparison.Ordinal); if (oi >= 0) opts = esc.Replace(raw.Substring(oi + 13), ""); }
                    if (!karaDir && raw.IndexOf("shader replacements: folder read", StringComparison.Ordinal) >= 0 && raw.IndexOf("shader-replace-kara ", StringComparison.Ordinal) >= 0) karaDir = true;
                    if (!empty && raw.IndexOf("LARP_RT_EMPTY_FOR", StringComparison.Ordinal) >= 0) empty = true;
                    if (!s.Crash && raw.IndexOf("GPU device removed", StringComparison.Ordinal) >= 0) s.Crash = true;
                }
            }
            if (s.Fps.Count >= 3) {
                s.Ok = true; double sum = 0; foreach (var v in s.Fps) sum += v; s.AvgFps = sum / s.Fps.Count;
                var sorted = new List<double>(s.Fps); sorted.Sort(); s.LowFps = sorted[Math.Max(0, sorted.Count / 20)];
                s.Minutes = (last - first).TotalMinutes; s.Start = first; s.End = last; s.Key = ver + "|" + firstStamp;
            }
            if (darner) { s.Mode = tag; return s; }
            // light mode: the launcher's note beside the log (play.kara.txt), else guessed from the log
            int light = -1, cap = 0; bool rr = false;
            string side = Path.Combine(Path.GetDirectoryName(log), Path.GetFileNameWithoutExtension(log) + ".kara.txt");
            if (File.Exists(side)) {
                string st = File.ReadAllText(side);
                var a = Regex.Match(st, @"light=(\d)"); if (a.Success) light = int.Parse(a.Groups[1].Value);
                var c = Regex.Match(st, @"cap=(\d+)"); if (c.Success) cap = int.Parse(c.Groups[1].Value); rr = st.IndexOf("rr=1", StringComparison.Ordinal) >= 0;
            }
            if (light < 0) { if (empty) light = 1; else if (karaDir && VerAtLeast(ver, 1, 2, 1)) light = 0; }
            s.Mode = MakeMode(opts, light, cap, rr);
        } catch { }
        return s;
    }    static bool VerAtLeast(string v, int a, int b, int c) {
        var m = Regex.Match(v ?? "", @"(\d+)\.(\d+)\.(\d+)"); if (!m.Success) return false;
        long k = long.Parse(m.Groups[1].Value) * 1000000 + long.Parse(m.Groups[2].Value) * 1000 + long.Parse(m.Groups[3].Value);
        return k >= a * 1000000L + b * 1000L + c;
    }
    static string Opt(string o, string k) { var m = Regex.Match(o, @"(?:^|[ ,;:])" + Regex.Escape(k) + @"=([^,;(]+)"); return m.Success ? m.Groups[1].Value.Trim() : ""; }
    static string MakeMode(string o, int light, int cap, bool rr = false) {
        var parts = new List<string>();
        string res = Opt(o, "resolution");
        if (res == "2560x1440") parts.Add("1440p"); else if (res == "3840x2160") parts.Add("4K"); else if (res == "1920x1080") parts.Add("1080p"); else if (res.Length > 0) parts.Add(res);
        string up = Opt(o, "upscaler"), um = Opt(o, "upscaler_mode");
        if (up == "off") parts.Add("без DLSS");
        else if (up.Length > 0 || um.Length > 0) {
            string n = rr ? "DLSS-RR" : up.Length > 0 && up != "dlss" ? up.ToUpperInvariant() : "DLSS";
            string md = um == "quality" ? " Качество" : um == "balanced" ? " Баланс" : um == "performance" ? " Произв." : um == "ultra performance" ? " Ультра" : "";
            parts.Add(n + md);
        }
        string fg = Opt(o, "frame_generation");
        if (fg.Length > 0 && fg != "off") parts.Add("×" + fg.TrimEnd('x'));
        int rate = cap; if (rate == 0) int.TryParse(Opt(o, "frame_rate"), out rate);
        if (rate == 30) parts.Add("30 к/с");
        string[] li = { "RT: полный свет", "RT: свет неба", "RT: выкл", "RT: DRED" };
        if (light >= 0 && light < li.Length) parts.Add(li[light]);
        return string.Join(" · ", parts);
    }
    static List<double> Down(List<double> v, int n) {
        if (v.Count <= n) return v;
        var r = new List<double>(n);
        for (int i = 0; i < n; i++) { int a = (int)((long)i * v.Count / n), b = (int)((long)(i + 1) * v.Count / n); double sum = 0; for (int k = a; k < b; k++) sum += v[k]; r.Add(sum / Math.Max(1, b - a)); }
        return r;
    }
    public string ToLine() {
        var f = new StringBuilder(); foreach (var v in Down(Fps, 400)) { if (f.Length > 0) f.Append(','); f.Append(v.ToString("0.#", IC)); }
        return string.Join("\t", new[] { "R", Key, Src, Ver, Start.ToString("s", IC), End.ToString("s", IC), Minutes.ToString("0.##", IC), AvgFps.ToString("0.##", IC), LowFps.ToString("0.##", IC),
            Hitches.ToString(IC), Worst.ToString("0.#", IC), Crash ? "1" : "0", Mode.Replace('\t', ' '), f.ToString() });
    }
    public static SessionStats FromLine(string l) {
        try {
            var p = l.Split('\t'); if (p.Length < 14 || p[0] != "R") return null;
            var s = new SessionStats { Ok = true, Key = p[1], Src = p[2], Ver = p[3] };
            s.Start = DateTime.Parse(p[4], IC); s.End = DateTime.Parse(p[5], IC); s.When = s.End;
            s.Minutes = double.Parse(p[6], IC); s.AvgFps = double.Parse(p[7], IC); s.LowFps = double.Parse(p[8], IC);
            s.Hitches = int.Parse(p[9], IC); s.Worst = double.Parse(p[10], IC); s.Crash = p[11] == "1"; s.Mode = p[12];
            foreach (var x in p[13].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) s.Fps.Add(double.Parse(x, IC));
            return s;
        } catch { return null; }
    }
}
class LogSource { public string Dir, Pattern, Ver, Tag = ""; public bool Darner; }

// every session of every port, kept in <game>\kara-sessions.txt: logs are read once (by size + time) and stay in the history after the logs rotate away.
// Lines: R = a session, X = a log already read with no session in it, B = minutes added by hand (old ports whose logs are gone).
static class SessionHistory {
    public static double ExtraMinutes; public static string ExtraLabel = ""; public static bool ImportVil = true;
    public static List<SessionStats> Scan(string file, List<LogSource> srcs) {
        var list = new List<SessionStats>(); var seen = new Dictionary<string, bool>(); var skip = new List<string>(); var cur = new Dictionary<string, bool>(); var keep = new List<string>();
        ExtraMinutes = 0; ExtraLabel = ""; bool fresh = true;
        const string Head = "#kara-sessions v2";   // v2: rooms (600+ draws) count as in the world; a file of another version is read again from the logs
        try {
            var all = File.Exists(file) ? File.ReadAllLines(file, Encoding.UTF8) : new string[0];
            fresh = all.Length == 0 || all[0] != Head;
            foreach (var line in all) {
                if (fresh && !line.StartsWith("B\t")) continue;
                if (line.StartsWith("X\t")) { string x = line.Substring(2); seen[x] = true; skip.Add(x); continue; }
                if (line.StartsWith("B\t")) {
                    keep.Add(line); var p = line.Split('\t'); double m;
                    if (p.Length > 1 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out m)) { ExtraMinutes += m; if (p.Length > 2 && p[2].Length > 0) ExtraLabel = p[2]; }
                    continue;
                }
                var s = SessionStats.FromLine(line); if (s != null) { list.Add(s); seen[s.Src] = true; }
            }
        } catch { }
        bool changed = fresh;
        foreach (var src in srcs) {
            try {
                if (!Directory.Exists(src.Dir)) continue;
                foreach (var fi in new DirectoryInfo(src.Dir).GetFiles(src.Pattern)) {
                    string sig = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; cur[sig] = true;
                    if (seen.ContainsKey(sig)) continue;
                    seen[sig] = true; changed = true;
                    var s = SessionStats.Read(fi.FullName, src.Ver, src.Darner, src.Tag);
                    if (!s.Ok || s.Minutes < 1 || s.Key.Length == 0) { skip.Add(sig); continue; }
                    s.Src = sig; Upsert(list, s);
                }
            } catch { }
        }
        // VILauncher's own play counters: it launched VIctory and the Darner zips before this launcher (its sessions carry a length, no FPS line)
        try {
            string vj = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"VILauncher\settings.json");
            if (ImportVil && File.Exists(vj)) {
                var fi = new FileInfo(vj); string sig = "vil|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; cur[sig] = true;
                if (!seen.ContainsKey(sig)) { seen[sig] = true; changed = true; skip.Add(sig); foreach (var s in ReadVil(vj)) { s.Src = sig; Upsert(list, s); } }
            }
        } catch { }
        list.Sort((a, b) => b.Start.CompareTo(a.Start));
        if (changed) try {
            var sb = new StringBuilder(); sb.AppendLine(Head); foreach (var s in list) sb.AppendLine(s.ToLine());
            foreach (var x in keep) sb.AppendLine(x);
            foreach (var x in skip) if (cur.ContainsKey(x)) sb.AppendLine("X\t" + x);
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        } catch { }
        return list;
    }
    static void Upsert(List<SessionStats> list, SessionStats s) { int at = list.FindIndex(x => x.Key == s.Key); if (at < 0) list.Add(s); else if (s.Minutes >= list[at].Minutes) list[at] = s; }
    static double Num(Dictionary<string, object> d, string k) { object v; if (!d.TryGetValue(k, out v) || v == null) return 0; try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return 0; } }
    static List<SessionStats> ReadVil(string path) {
        var r = new List<SessionStats>();
        var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var root = js.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
        object psO; if (root == null || !root.TryGetValue("play_stats", out psO)) return r;
        var ps = psO as Dictionary<string, object>; if (ps == null) return r;
        foreach (var kv in ps) {
            var proj = kv.Value as Dictionary<string, object>; if (proj == null) continue;
            object ssO; if (!proj.TryGetValue("sessions", out ssO)) continue;
            var arr = ssO as object[]; if (arr == null) continue;
            bool vic = kv.Key.IndexOf("victory", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var o in arr) {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                double len = Num(d, "len"), at = Num(d, "at"); if (len < 60 || at <= 0) continue;
                var s = new SessionStats { Ok = true, Ver = vic ? "VIctory" : "Darner", Mode = "через VILauncher" };
                s.Start = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(at).ToLocalTime(); s.End = s.Start.AddSeconds(len); s.When = s.End;
                s.Minutes = len / 60; s.Key = "VIL|" + ((long)at).ToString(CultureInfo.InvariantCulture);
                object fo; var f = d.TryGetValue("fps", out fo) ? fo as Dictionary<string, object> : null;
                if (f != null) { s.AvgFps = Num(f, "avg"); double p5 = Num(f, "p5"); if (p5 > 0) s.LowFps = p5; }
                object ex; if (d.TryGetValue("exit", out ex) && ex is string && (string)ex == "crash") s.Crash = true;
                r.Add(s);
            }
        }
        return r;
    }
}
class SessionCard : Smooth {
    public List<SessionStats> List = new List<SessionStats>(); public int Index; public bool Wide;
    public event Action<int> Nav; public event EventHandler TitleClick;
    static readonly CultureInfo RU = new CultureInfo("ru-RU");
    int hot; float titleW = 140;
    public SessionCard() { BackColor = UI.Bg; SetStyle(ControlStyles.StandardDoubleClick, false); }
    SessionStats S { get { return Index >= 0 && Index < List.Count ? List[Index] : new SessionStats(); } }
    RectangleF Prev { get { return new RectangleF(LW - 74, 10, 28, 28); } }
    RectangleF Next { get { return new RectangleF(LW - 44, 10, 28, 28); } }
    bool CanPrev { get { return Index < List.Count - 1; } }
    bool CanNext { get { return Index > 0; } }
    int Hit(Point pt) {
        var q = new PointF(pt.X / UI.S, pt.Y / UI.S);
        if (List.Count > 1 && Prev.Contains(q)) return 1;
        if (List.Count > 1 && Next.Contains(q)) return 2;
        if (TitleClick != null && new RectangleF(12, 8, titleW + 12, 32).Contains(q)) return 3;
        return 0;
    }
    protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hot) { hot = h; Cursor = h != 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = 0; Cursor = Cursors.Default; base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e); int h = Hit(e.Location);
        if (h == 1 && CanPrev && Nav != null) Nav(1); else if (h == 2 && CanNext && Nav != null) Nav(-1); else if (h == 3 && TitleClick != null) TitleClick(this, EventArgs.Empty);
    }
    static string Span(SessionStats s) {
        string a = s.Start.ToString("d MMM, HH:mm", RU);
        return a + "–" + (s.End.Date == s.Start.Date ? s.End.ToString("HH:mm", RU) : s.End.ToString("d MMM, HH:mm", RU));
    }
    static void Arrow(Graphics g, RectangleF r, string glyph, bool on, bool hot) {
        if (on && hot) using (var p = UI.Round(r, 8)) using (var b = new SolidBrush(UI.Card2)) g.FillPath(b, p);
        using (var f = UI.Icon(8.5f)) UI.Text(g, glyph, f, !on ? Color.FromArgb(60, UI.Muted) : hot ? UI.Accent : UI.Fg, r, StringAlignment.Center);
    }    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(0.5f, 0.5f, LW - 1.5f, LH - 1.5f);
        using (var p = UI.Round(r, 16)) { using (var b = new SolidBrush(UI.Card)) g.FillPath(b, p); using (var pen = new Pen(UI.Line)) g.DrawPath(pen, p); }
        var S = this.S; int n = List.Count;
        string title = n == 0 || Index == 0 ? "Последняя сессия" : "Сессия " + (n - Index) + " из " + n;
        using (var f = UI.F(10.5f, FontStyle.Bold)) { titleW = g.MeasureString(title, f).Width; UI.Text(g, title, f, hot == 3 ? UI.Accent : UI.Fg, new RectangleF(18, 14, titleW + 8, 24), StringAlignment.Near, StringAlignment.Near); }
        float right = LW - 18;
        if (n > 1) { Arrow(g, Prev, "\uE76B", CanPrev, hot == 1); Arrow(g, Next, "\uE76C", CanNext, hot == 2); right = Prev.X - 6; }
        if (!S.Ok) { using (var f = UI.F(9.5f)) UI.Text(g, "Пока нет данных — сыграй, и здесь появится статистика FPS.", f, UI.Muted, new RectangleF(18, 48, LW - 36, 60), StringAlignment.Near, StringAlignment.Near); return; }
        string when = Span(S) + (S.Ver.Length > 0 ? "  ·  " + S.Ver : "");
        float ww;
        using (var f = UI.F(8.5f)) { ww = g.MeasureString(when, f).Width + 4; UI.Text(g, when, f, UI.Muted, new RectangleF(right - ww, 16, ww, 20), StringAlignment.Far, StringAlignment.Near); }
        float mx = 18 + titleW + 16, mw = right - ww - 16 - mx; bool pill = false;
        if (S.Crash) {
            using (var f = UI.F(8f, FontStyle.Bold)) {
                float pw = g.MeasureString("вылет", f).Width + 14; var pr = new RectangleF(mx, 15, pw, 20);
                if (mw > pw) { using (var p = UI.Round(pr, 10)) using (var b = new SolidBrush(Color.FromArgb(70, 230, 70, 70))) g.FillPath(b, p); UI.Text(g, "вылет", f, Color.FromArgb(255, 140, 140), pr, StringAlignment.Center); mx += pw + 10; mw -= pw + 10; pill = true; }
            }
        }
        if (Wide && S.Mode.Length > 0 && mw > 40) using (var f = UI.F(8.5f)) UI.Text(g, S.Mode, f, UI.Muted, new RectangleF(mx, 16, mw, 20), StringAlignment.Near, StringAlignment.Near);
        int cols = Wide ? 5 : 4;
        string wst = S.Worst >= 1000 ? (S.Worst / 1000).ToString("0.0", RU) + " с" : S.Worst.ToString("0") + " мс";
        bool pace = S.Worst > 0 || S.Hitches > 0; string[] vals = { S.AvgFps > 0 ? S.AvgFps.ToString("0") : "—", S.LowFps > 0 ? S.LowFps.ToString("0") : "—", S.Minutes.ToString("0") + " мин", pace ? S.Hitches.ToString() : "—", pace ? wst : "—" };
        string[] labs = { "средний FPS", "худшие 5%", "в мире", "рывков > 0,5 с", "самый долгий кадр" };
        float cw = (LW - 36) / (float)cols;
        for (int i = 0; i < cols; i++) {
            using (var f = UI.D(i < 2 ? 22f : 15f)) UI.Text(g, vals[i], f, i == 0 ? UI.Accent : UI.Fg, new RectangleF(18 + i * cw, 38, cw, 38), StringAlignment.Near, StringAlignment.Far);
            using (var f = UI.F(8f)) {
                UI.Text(g, labs[i], f, UI.Muted, new RectangleF(18 + i * cw, 78, cw, 18), StringAlignment.Near, StringAlignment.Near);
                if (i == 2 && S.Crash && !pill) { float lw = g.MeasureString(labs[i], f).Width; UI.Text(g, "·  вылет", f, Color.FromArgb(255, 120, 120), new RectangleF(18 + i * cw + lw, 78, cw - lw, 18), StringAlignment.Near, StringAlignment.Near); }
            }
        }
        var ch = new RectangleF(18, 104, LW - 36, LH - 118);
        if (S.Fps.Count <= 1) { using (var f = UI.F(8.5f)) UI.Text(g, "Графика FPS у этой сессии нет: VILauncher записывал только длительность.", f, UI.Muted, ch, StringAlignment.Center); }
        else {
            double max = 0; foreach (var v in S.Fps) max = Math.Max(max, v); max = Math.Max(30, Math.Ceiling(max / 10) * 10);
            var pts = new List<PointF>();
            for (int i = 0; i < S.Fps.Count; i++) pts.Add(new PointF(ch.X + ch.Width * i / (S.Fps.Count - 1), (float)(ch.Bottom - ch.Height * Math.Min(1, S.Fps[i] / max))));
            float y30 = (float)(ch.Bottom - ch.Height * 30 / max);
            using (var pen = new Pen(Color.FromArgb(60, UI.Muted)) { DashStyle = DashStyle.Dot }) g.DrawLine(pen, ch.X, y30, ch.Right, y30);
            using (var f = UI.F(7f)) UI.Text(g, "30", f, UI.Muted, new RectangleF(ch.Right - 22, y30 - 14, 22, 12), StringAlignment.Far);
            var area = new List<PointF>(pts); area.Add(new PointF(ch.Right, ch.Bottom)); area.Add(new PointF(ch.X, ch.Bottom));
            using (var b = new LinearGradientBrush(ch, Color.FromArgb(90, UI.Accent), Color.FromArgb(0, UI.Accent), LinearGradientMode.Vertical)) g.FillPolygon(b, area.ToArray());
            using (var pen = new Pen(UI.Accent, 1.8f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts.ToArray());
        }
    }
}
class SessionList : Smooth {
    public List<SessionStats> List = new List<SessionStats>(); public int Index; public event Action<int> Picked;
    int top, hot = -1; const float RH = 34, HH = 40;
    static readonly CultureInfo RU = new CultureInfo("ru-RU");
    static readonly string[] H = { "КОГДА", "ВЕРСИЯ", "В МИРЕ", "СРЕДНИЙ FPS", "ХУДШИЕ 5%", "РЫВКИ", "НАСТРОЙКИ" };
    static readonly float[] X = { 22, 150, 228, 318, 450, 550, 630 };
    public SessionList() { BackColor = UI.Bg; SetStyle(ControlStyles.Selectable, true); SetStyle(ControlStyles.StandardDoubleClick, false); }
    int Rows { get { return Math.Max(1, (int)((LH - HH - 8) / RH)); } }
    void Clamp() { top = Math.Max(0, Math.Min(top, List.Count - Rows)); }
    public void EnsureVisible(int i) { if (i < top) top = i; else if (i >= top + Rows) top = i - Rows + 1; Clamp(); }
    int RowAt(Point pt) { float y = pt.Y / UI.S - HH; if (y < 0) return -1; int k = (int)(y / RH); int i = top + k; return k < Rows && i < List.Count ? i : -1; }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); var f = FindForm(); if (f != null && f.ContainsFocus) Focus(); }
    protected override void OnMouseMove(MouseEventArgs e) { int h = RowAt(e.Location); if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { top -= Math.Sign(e.Delta) * 3; Clamp(); hot = RowAt(PointToClient(MousePosition)); Invalidate(); base.OnMouseWheel(e); }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); Focus(); int h = RowAt(e.Location); if (h >= 0 && Picked != null) Picked(h); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode == Keys.Down && Index < List.Count - 1 && Picked != null) Picked(Index + 1);
        else if (e.KeyCode == Keys.Up && Index > 0 && Picked != null) Picked(Index - 1);
        base.OnKeyDown(e);
    }
    RectangleF Cell(int c, float y) { return new RectangleF(X[c], y, (c + 1 < X.Length ? X[c + 1] : LW - 22) - X[c] - 8, RH); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(0.5f, 0.5f, LW - 1.5f, LH - 1.5f);
        using (var p = UI.Round(r, 14)) { using (var b = new SolidBrush(UI.Card)) g.FillPath(b, p); using (var pen = new Pen(UI.Line)) g.DrawPath(pen, p); }
        using (var f = UI.F(7.5f, FontStyle.Bold)) for (int c = 0; c < H.Length; c++) UI.Text(g, H[c], f, UI.Muted, new RectangleF(X[c], 10, Cell(c, 0).Width, 22));
        using (var pen = new Pen(UI.Line)) g.DrawLine(pen, 14, HH - 4, LW - 14, HH - 4);
        if (List.Count == 0) { using (var f = UI.F(9.5f)) UI.Text(g, "Пока пусто — история появится после первой сессии.", f, UI.Muted, new RectangleF(22, HH + 8, LW - 44, 30)); return; }
        Clamp(); int rows = Rows;
        using (var f = UI.F(9.5f)) using (var fb = UI.D(11f)) using (var fp = UI.F(7.5f, FontStyle.Bold))
        for (int k = 0; k < rows && top + k < List.Count; k++) {
            int i = top + k; var s = List[i]; float y = HH + k * RH;
            var rr = new RectangleF(8, y + 2, LW - 30, RH - 4);
            if (i == Index || i == hot) using (var p = UI.Round(rr, 8)) using (var b = new SolidBrush(i == Index ? UI.Card2 : Color.FromArgb(28, 28, 38))) g.FillPath(b, p);
            if (i == Index) using (var p = UI.Round(new RectangleF(9, y + 10, 3, RH - 20), 1.5f)) using (var b = new SolidBrush(UI.Accent)) g.FillPath(b, p);
            UI.Text(g, s.Start.ToString("d MMM, HH:mm", RU), f, UI.Fg, Cell(0, y));
            UI.Text(g, s.Ver, f, UI.Muted, Cell(1, y));
            UI.Text(g, s.Minutes.ToString("0") + " мин", f, UI.Fg, Cell(2, y));
            if (s.AvgFps <= 0) UI.Text(g, "—", f, UI.Muted, new RectangleF(X[3], y, 34, RH)); else { UI.Text(g, s.AvgFps.ToString("0"), fb, UI.Accent, new RectangleF(X[3], y, 34, RH));
            var tr = new RectangleF(X[3] + 36, y + RH / 2 - 2, 64, 4);
            using (var p = UI.Round(tr, 2)) using (var b = new SolidBrush(UI.Line)) g.FillPath(b, p);
            float fw = (float)(64 * Math.Max(0.06, Math.Min(1, s.AvgFps / 60)));
            using (var p = UI.Round(new RectangleF(tr.X, tr.Y, fw, 4), 2)) using (var b = new LinearGradientBrush(new RectangleF(tr.X - 1, tr.Y, 66, 4), UI.Accent, UI.Accent2, LinearGradientMode.Horizontal)) g.FillPath(b, p); }
            UI.Text(g, s.LowFps > 0 ? s.LowFps.ToString("0") : "—", f, s.LowFps > 0 ? UI.Fg : UI.Muted, Cell(4, y));
            bool pc = s.Worst > 0 || s.Hitches > 0; UI.Text(g, pc ? s.Hitches.ToString() : "—", f, !pc ? UI.Muted : s.Hitches >= 20 ? UI.Accent2 : UI.Fg, Cell(5, y));
            var mc = Cell(6, y);
            if (s.Crash) {
                float pw = g.MeasureString("вылет", fp).Width + 12; var pr = new RectangleF(mc.X, y + RH / 2 - 9, pw, 18);
                using (var p = UI.Round(pr, 9)) using (var b = new SolidBrush(Color.FromArgb(70, 230, 70, 70))) g.FillPath(b, p);
                UI.Text(g, "вылет", fp, Color.FromArgb(255, 140, 140), pr, StringAlignment.Center);
                mc = new RectangleF(mc.X + pw + 8, mc.Y, mc.Width - pw - 8, mc.Height);
            }
            UI.Text(g, s.Mode.Length > 0 ? s.Mode : "—", f, UI.Muted, mc);
        }
        if (List.Count > rows) {
            float ty0 = HH, th0 = LH - HH - 10; float th = Math.Max(24, th0 * rows / List.Count); float ty = ty0 + (th0 - th) * top / Math.Max(1, List.Count - rows);
            using (var p = UI.Round(new RectangleF(LW - 12, ty, 4, th), 2)) using (var b = new SolidBrush(UI.Line)) g.FillPath(b, p);
        }
    }
}
class TotalBadge : Smooth {
    public string Value = "", Sub = ""; public bool Big;
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        if (Big) {
            using (var f = UI.D(20f)) UI.Text(g, Value, f, UI.Accent, new RectangleF(0, 0, LW, 36), StringAlignment.Far);
            using (var f = UI.F(9f)) UI.Text(g, Sub, f, UI.Muted, new RectangleF(0, 40, LW, 22), StringAlignment.Far);
        } else {
            float vw; using (var f = UI.F(10.5f, FontStyle.Bold)) { vw = g.MeasureString(Value, f).Width + 4; UI.Text(g, Value, f, hover ? UI.Accent : UI.Fg, new RectangleF(LW - vw, 0, vw, LH), StringAlignment.Far); }
            using (var f = UI.F(8f, FontStyle.Bold)) UI.Text(g, Sub, f, UI.Muted, new RectangleF(0, 0, LW - vw - 8, LH), StringAlignment.Far);
        }
    }
}
class KeyHints : Smooth {
    static readonly string[][] K = { new[] { "F9", "FPS и время кадра" }, new[] { "F10", "меню порта" }, new[] { "F7", "вид от первого лица" }, new[] { "F8", "камера в машине" } };
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        float x = 0;
        using (var fk = UI.F(8.5f, FontStyle.Bold)) using (var ft = UI.F(8.5f))
            foreach (var k in K) {
                var kr = new RectangleF(x, 4, 36, 24);
                using (var p = UI.Round(kr, 6)) { using (var b = new SolidBrush(UI.Card2)) g.FillPath(b, p); using (var pen = new Pen(UI.Line)) g.DrawPath(pen, p); }
                UI.Text(g, k[0], fk, UI.Fg, kr, StringAlignment.Center);
                float tw = g.MeasureString(k[1], ft).Width;
                UI.Text(g, k[1], ft, UI.Muted, new RectangleF(x + 42, 4, tw + 4, 24));
                x += 42 + tw + 22;
            }
    }
}
class Hero : Smooth {
    Bitmap art; public string Version = "Larp"; public List<string> Chips = new List<string>();
    public Hero() { BackColor = UI.Bg; }
    protected override void OnResize(EventArgs e) { if (art != null) { art.Dispose(); art = null; } base.OnResize(e); }
    static PointF Bez(PointF a, PointF b, PointF c, float t) { float u = 1 - t; return new PointF(u * u * a.X + 2 * u * t * b.X + t * t * c.X, u * u * a.Y + 2 * u * t * b.Y + t * t * c.Y); }
    static void Palm(Graphics g, float bx, float by, float h, float lean, float s, Color c) {
        var top = new PointF(bx + lean, by - h); var ctl = new PointF(bx + lean * 0.15f, by - h * 0.55f);
        var left = new List<PointF>(); var right = new List<PointF>();
        for (int i = 0; i <= 24; i++) {
            float t = i / 24f; var p = Bez(new PointF(bx, by), ctl, top, t); var q = Bez(new PointF(bx, by), ctl, top, Math.Min(1, t + 0.01f));
            float dx = q.X - p.X, dy = q.Y - p.Y, len = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-3f; float w = (9 - 5 * t) * s;
            left.Add(new PointF(p.X - dy / len * w, p.Y + dx / len * w)); right.Insert(0, new PointF(p.X + dy / len * w, p.Y - dx / len * w));
        }
        left.AddRange(right);
        using (var b = new SolidBrush(c)) {
            g.FillPolygon(b, left.ToArray());
            float[] ang = { -172, -145, -115, -80, -48, -18, 12, 196 };
            for (int k = 0; k < ang.Length; k++) {
                double a = ang[k] * Math.PI / 180; float L = (74 + (k % 3) * 8) * s;
                var tip = new PointF(top.X + (float)Math.Cos(a) * L, top.Y + (float)Math.Sin(a) * L * 0.5f + 38 * s);
                var mid = new PointF(top.X + (float)Math.Cos(a) * L * 0.55f, top.Y + (float)Math.Sin(a) * L * 0.45f - 10 * s);
                using (var p = new GraphicsPath()) {
                    float th = 9 * s;
                    p.AddBezier(top, new PointF(mid.X, mid.Y - th), new PointF(mid.X + (tip.X - mid.X) * 0.6f, mid.Y + (tip.Y - mid.Y) * 0.4f - th * 0.4f), tip);
                    p.AddBezier(tip, new PointF(mid.X + (tip.X - mid.X) * 0.5f, mid.Y + (tip.Y - mid.Y) * 0.6f + th * 0.3f), new PointF(mid.X, mid.Y + th * 0.6f), top);
                    g.FillPath(b, p);
                }
            }
            g.FillEllipse(b, top.X - 6 * s, top.Y - 2 * s, 12 * s, 12 * s);
        }
    }
    void Render() {
        art = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
        using (var g = Graphics.FromImage(art)) {
            UI.Hq(g); float W = Width, H = Height, hz = H * 0.66f;
            var sky = new RectangleF(0, 0, W, hz + 1);
            using (var b = new LinearGradientBrush(sky, Color.Black, Color.Black, LinearGradientMode.Vertical)) {
                var cb = new ColorBlend(4); cb.Colors = new[] { Color.FromArgb(20, 8, 46), Color.FromArgb(88, 24, 110), Color.FromArgb(230, 70, 150), Color.FromArgb(255, 150, 70) }; cb.Positions = new[] { 0f, 0.45f, 0.82f, 1f };
                b.InterpolationColors = cb; g.FillRectangle(b, sky);
            }
            var rnd = new Random(7);
            for (int i = 0; i < 70; i++) { float x = (float)rnd.NextDouble() * W, y = (float)rnd.NextDouble() * hz * 0.5f; int a = 60 + rnd.Next(150); float sz = rnd.Next(3) == 0 ? 2f : 1.2f; using (var b = new SolidBrush(Color.FromArgb(a, 255, 230, 250))) g.FillEllipse(b, x, y, sz, sz); }
            float sr = H * 0.30f; var sc = new PointF(W * 0.70f, hz - sr * 0.35f);
            var sunR = new RectangleF(sc.X - sr, sc.Y - sr, sr * 2, sr * 2);
            for (int i = 6; i >= 1; i--) using (var b = new SolidBrush(Color.FromArgb(10, 255, 120, 170))) g.FillEllipse(b, RectangleF.Inflate(sunR, i * 9, i * 9));
            using (var sp = new GraphicsPath()) {
                sp.AddEllipse(sunR);
                using (var reg = new Region(sp)) {
                    for (int i = 0; i < 7; i++) { float y = sc.Y + sr * (0.05f + i * 0.14f); float th = 2 + i * 1.6f; reg.Exclude(new RectangleF(sunR.X - 2, y, sunR.Width + 4, th)); }
                    using (var b = new LinearGradientBrush(sunR, Color.FromArgb(255, 240, 120), Color.FromArgb(255, 70, 150), LinearGradientMode.Vertical)) g.FillRegion(b, reg);
                }
            }
            var sea = new RectangleF(0, hz, W, H - hz);
            using (var b = new LinearGradientBrush(sea, Color.FromArgb(48, 14, 72), Color.FromArgb(13, 13, 18), LinearGradientMode.Vertical)) g.FillRectangle(b, sea);
            
            using (var pen = new Pen(Color.FromArgb(70, 255, 79, 168), 1f)) {
                for (int i = 1; i < 12; i++) { float t = i / 12f; float y = hz + (H - hz) * t * t; g.DrawLine(pen, 0, y, W, y); }
                for (int i = -16; i <= 16; i++) g.DrawLine(pen, W * 0.5f + i * 8, hz, W * 0.5f + i * W / 9f, H);
            }
            for (int i = 0; i < 16; i++) { float t = i / 16f; float yy = hz + 4 + (H - hz) * 0.8f * t; float ww = sr * (1.7f - t * 1.1f); using (var pen = new Pen(Color.FromArgb((int)(150 * (1 - t)), 255, 170 - (int)(60 * t), 130), 1.5f + t * 2.5f)) g.DrawLine(pen, sc.X - ww / 2, yy, sc.X + ww / 2, yy); }
            using (var pen = new Pen(Color.FromArgb(160, 255, 200, 120), 1.4f)) g.DrawLine(pen, 0, hz, W, hz);
            Color pc = Color.FromArgb(14, 6, 22);
            Palm(g, W * 0.93f, H + 6, H * 0.92f, -W * 0.05f, H / 300f * 1.15f, pc);
            Palm(g, W * 0.985f, H + 6, H * 0.70f, -W * 0.02f, H / 300f * 0.9f, pc);
            Palm(g, W * 0.52f, H + 4, H * 0.46f, W * 0.015f, H / 300f * 0.6f, Color.FromArgb(200, pc));
            using (var b = new LinearGradientBrush(new RectangleF(0, 0, W * 0.62f, H), Color.FromArgb(235, 13, 13, 18), Color.FromArgb(0, 13, 13, 18), LinearGradientMode.Horizontal)) g.FillRectangle(b, 0, 0, W * 0.62f - 1, H);
            using (var b = new LinearGradientBrush(new RectangleF(0, H * 0.55f, W, H * 0.45f + 1), Color.FromArgb(0, 13, 13, 18), Color.FromArgb(200, 13, 13, 18), LinearGradientMode.Vertical)) g.FillRectangle(b, 0, H * 0.55f + 1, W, H * 0.45f - 1);
        }
    }
    protected override void OnPaint(PaintEventArgs e) {
        if (art == null) Render();
        var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
        var r = new RectangleF(0, 0, LW - 1, LH - 1);
        using (var p = UI.Round(r, 20)) {
            g.SetClip(p); g.DrawImage(art, new RectangleF(0, 0, LW, LH)); g.ResetClip();
            using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255))) g.DrawPath(pen, p);
        }
        var badge = new RectangleF(32, 28, 0, 24);
        using (var f = UI.F(8.5f, FontStyle.Bold)) {
            badge.Width = g.MeasureString(Version.ToUpper(), f).Width + 18;
            using (var p = UI.Round(badge, 12)) using (var b = new SolidBrush(Color.FromArgb(160, 255, 79, 168))) g.FillPath(b, p);
            UI.Text(g, Version.ToUpper(), f, Color.White, badge, StringAlignment.Center);
        }
        using (var f = UI.D(50f, FontStyle.Bold)) UI.Text(g, "KARA", f, Color.White, new RectangleF(24, 56, 520, 84), StringAlignment.Near, StringAlignment.Center);
        using (var f = UI.Script(30f)) UI.Text(g, "Launcher", f, UI.Accent, new RectangleF(34, 128, 420, 56), StringAlignment.Near, StringAlignment.Center);
        using (var f = UI.F(9.5f)) UI.Text(g, "Свой обход зависания RT на NVIDIA · VODKA, Bandaid и Larp", f, Color.FromArgb(210, UI.Fg), new RectangleF(34, 186, 600, 22));
        float x = 34;
        using (var f = UI.F(8.5f, FontStyle.Bold))
            foreach (var c in Chips) {
                float w = g.MeasureString(c, f).Width + 20; var cr = new RectangleF(x, LH - 52, w, 26);
                using (var p = UI.Round(cr, 13)) { using (var b = new SolidBrush(Color.FromArgb(160, 23, 23, 31))) g.FillPath(b, p); using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255))) g.DrawPath(pen, p); }
                UI.Text(g, c, f, UI.Fg, cr, StringAlignment.Center); x += w + 8;
            }
    }
}

class Page : Panel {
    public Page() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = UI.Bg; }
    public void Header(string title, string sub) {
        Controls.Add(new Label { Text = title, Font = UI.LD(20f), ForeColor = UI.Fg, BackColor = UI.Bg, AutoSize = true, Location = new Point(22, 0) });
        Controls.Add(new Label { Text = sub, Font = UI.LF(9.5f), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = false, Size = new Size(990, 22), Location = new Point(26, 42) });
    }
}
partial class MainForm : Form {
    readonly string homeDir, dataDir, iniPath, prefsPath, verPath; string gameDir; bool legacy, snapshotting; Label gameLbl; static long vramMb; string larpDir; DarkSelect cVer; readonly List<string> verDirs = new List<string>(); Label cap; Card buildCard;
    DarkSelect cPreset, cRes, cDlss, cFg, cDetail, cLight, cShadow, cWindow, cFps, cPrompts, cHang, cTaa, cKeep, cRefl, cMouse, cCap, cWait, cRr, cSharp, cExpo, cVib, cVign, cDof, cFlare, cHdr, cConsole; bool applying; Card picNote;
    Segmented seg; Hero hero; SessionCard session, histCard; SessionList histList; List<SessionStats> hist = new List<SessionStats>(); string histPath; TotalBadge totHome, totHist; Label status; GlowButton play, warm;
    readonly List<Page> pages = new List<Page>(); readonly List<NavItem> navs = new List<NavItem>();
    const string SIX = "3592426e3e9142d8,36f04a4ed0ad1d9b,6d7fe7745ab9c6d8,b58eb3ca6ee46427,f22a76fcb967ee59,f607780aa8e502d0";
    // RTDistantShadowTrace* (32_Tiled, TemporalUpsample4X32_Tiled, LeakPlug32_Tiled, LeakPlugTemporalUpsample4X32_Tiled): hung the 4080 in heavy/open spots (DRED 2026-12-06)
    const string DIST = "a1b20bc47e3c9597,17829ac71aab4e8d,e8c962358d862e3f,afeea48bbb9913ad";
    const int SB = 76, TB = 44;
    public const string LauncherVersion = "1.4.1";
    const string Repo = "alexander-zolkin/kara-launcher";
    // Bandaid's scripts\launch.ps1 switches (efa018b) but LARP_PERF_OVERLAY and LARP_CONTROLS
    const string BDSW = "LARP_DEFER=1;LARP_DEFER_WORKERS=8;LARP_INSN_RECORD=1;LARP_D3D12_BACKGROUND=0;LARP_PATCH_CLZERO=1;LARP_FEED_COPY=unlocked;LARP_HEAP_LOOKS=lean;LARP_HEAP_AHEAD=1;LARP_FEED_SEND=prepared;LARP_TRIM=1;LARP_QOS=high;LARP_REPLAY=lean;LARP_EXEC_BATCH=1;LARP_OPUS=lib;LARP_INFLATE=libdeflate;LARP_PIECES=fast;LARP_PIECES_TAKE=apart;LARP_TEX_AHEAD=1;LARP_OVERLAY_THREAD=1;LARP_CHAIN_PRIO=title;LARP_LOCK_BOOST=1;LARP_CORES=smt;LARP_XLATE_PLACE=slow-first;LARP_NO_BOOST=1;LARP_ARENA_KEEP=256;LARP_HOST_DEDUPE=1;LARP_EXEC_HELP=1;LARP_COPY_FAST=1;LARP_VIEW_LEAKS=1;LARP_VIEW_FINISH_GUARD=1;LARP_AUDIO_MIX_UNLOCK=1;LARP_APU_AHEAD=1;LARP_DSP_AHEAD=1;LARP_MADE_YIELD=1;LARP_CARD_MARKS=lists;LARP_MESH_WARM=1;LARP_PIPE_SKIP=wide;LARP_COMPILE_ASYNC=1;LARP_INPLACE=1;LARP_MOUSE_THREAD=1;LARP_MENU=imgui;LARP_AUDIO_HELPER=fast;LARP_WARM=used;LARP_BACKBUFFER_BUDGET=fit;LARP_DRIVER_CACHE_TRIM=1;LARP_COPY_SLABS=1;LARP_ONE_MAKER=1;LARP_BUFFER_AHEAD=1;LARP_PLANE_COMPOSITE=1;LARP_HEAP_COPY_COMPACT=1";

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    public MainForm() {
        homeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        if (homeDir.Length == 2 && homeDir[1] == ':') homeDir += "\\";  // the exe at a drive's root: D:\ itself, not the drive-relative D:
        // saves and game settings are shared by every Larp version: <game>\Larp-data if it exists, else this folder's data
        string shared = Path.Combine(ParentDir, "Larp-data");
        legacy = Directory.Exists(shared);
        dataDir = legacy ? shared : Path.Combine(homeDir, "data");
        iniPath = Path.Combine(dataDir, @"7952987A\settings.ini");
        prefsPath = Path.Combine(homeDir, "kara-launcher.txt");
        verPath = Path.Combine(homeDir, "kara-launcher-version.txt");
        histPath = legacy ? Path.Combine(ParentDir, "kara-sessions.txt") : Path.Combine(homeDir, "kara-sessions.txt");
        DetectGpu(); SessionHistory.ImportVil = legacy;
        string gd = Path.Combine(homeDir, "game-dir.txt");
        gameDir = File.Exists(gd) ? (File.ReadAllText(gd).Trim() + "\n").Split('\n')[0].Trim() : "";
        FindVersions();
        larpDir = verDirs.Count > 0 ? verDirs[0] : homeDir;
        try { if (File.Exists(verPath)) { string want = File.ReadAllText(verPath).Trim(); foreach (var d in verDirs) if (string.Equals(Path.GetFileName(d), want, StringComparison.OrdinalIgnoreCase)) larpDir = d; } } catch { }
        string ver = verDirs.Count > 0 ? VerName(larpDir) : "нет сборки";

        Text = "Kara Launcher"; StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.None;
        BackColor = UI.Bg; ForeColor = UI.Fg; Font = UI.F(10f); ClientSize = new Size(1120, 720); DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var side = new Sidebar { Location = new Point(0, 0), Size = new Size(SB, 720) };
        Controls.Add(side);
        string[][] nav = { new[] { "\uE80F", "Главная" }, new[] { "\uE7F4", "Графика" }, new[] { "\uE706", "Свет и RT" }, new[] { "\uE790", "Картинка" }, new[] { "\uE7FC", "Игра" }, new[] { "\uE946", "Сборка" }, new[] { "\uE81C", "История" }, new[] { "\uE765", "Управление" } };
        for (int i = 0; i < nav.Length; i++) { int idx = i; var n = new NavItem(nav[i][0], nav[i][1]) { Location = new Point(6, 84 + i * 66) }; n.Click += (s, e) => ShowPage(idx); navs.Add(n); side.Controls.Add(n); }
        buildNav = navs[5];
        var logsBtn = new NavItem("\uE8B7", "Логи") { Location = new Point(6, 720 - 76) };
        logsBtn.Click += (s, e) => { Directory.CreateDirectory(Path.Combine(larpDir, "logs")); Process.Start("explorer.exe", Path.Combine(larpDir, "logs")); };
        side.Controls.Add(logsBtn);
        side.MouseDown += Drag;

        var close = new GlyphButton("\uE8BB") { Danger = true, Location = new Point(1120 - 46, 0) }; close.Click += (s, e) => Close();
        var min = new GlyphButton("\uE921") { Location = new Point(1120 - 92, 0) }; min.Click += (s, e) => WindowState = FormWindowState.Minimized;
        Controls.Add(close); Controls.Add(min);
        cap = new Label { Text = "Kara Launcher " + LauncherVersion + "  ·  " + ver, Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = true, Location = new Point(SB + 24, 13) };
        cap.MouseDown += Drag; Controls.Add(cap);
        MouseDown += Drag;

        for (int i = 0; i < 8; i++) { var p = new Page { Location = new Point(SB, TB), Size = new Size(1120 - SB, 720 - TB), Visible = false }; pages.Add(p); Controls.Add(p); }

        cPreset = new DarkSelect(new[] { "Свой", "Качество", "Баланс", "Производительность", "Максимум FPS" });
        cRes = new DarkSelect(new[] { "2560x1440", "3840x2160", "1920x1080" });
        cDlss = new DarkSelect(new[] { "Качество", "Баланс", "Производительность", "Ультра-производительность", "Выкл (апскейлер игры)" });
        cFg = new DarkSelect(new[] { "Выкл", "DLSS ×2", "MVFG ×3", "MVFG ×4" });
        cDetail = new DarkSelect(new[] { "Высокая (как на Xbox)", "Средняя", "Низкая", "Минимум" });
        cLight = new DarkSelect(new[] { "Полный свет RT (рекомендуется)", "Свет неба (запасной, как раньше)", "Без RT (если игра виснет на месте)", "Поиск зависания (DRED)" });
        cTaa = new DarkSelect(new[] { "Включено (меньше зерна)", "Выключено (резче, но зернит)" });
        cShadow = new DarkSelect(new[] { "Нет", "Слабая", "Средняя", "Сильная" });
        cWindow = new DarkSelect(new[] { "Без рамки", "Полный экран", "В окне" });
        cFps = new DarkSelect(new[] { "Показывать (F9 — скрыть)", "Скрыть (F9 — показать)" });
        cPrompts = new DarkSelect(new[] { "Геймпад Xbox", "Геймпад PlayStation", "Клавиатура", "Авто (по тому, что подключено)" });
        cHang = new DarkSelect(new[] { "Ждать, пока отвиснет", "Закрыть через 30 с (как в игре)" });
        cMouse = new DarkSelect(new[] { "Выкл (только геймпад)", "Вкл (мышь и клавиатура)" });
        cRefl = new DarkSelect(new[] { "Как в игре", "Низкие", "Средние" });
        cKeep = new DarkSelect(new[] { "Только использованные" });
        cCap = new DarkSelect(new[] { "60 к/с", "30 к/с (ровнее, с генерацией = 60)" });
        cWait = new DarkSelect(new[] { "Не ждать дольше 8 мс", "Ждать сборки (рывок)" });
        cRr = new DarkSelect(new[] { "Выкл (быстрее)", "Вкл (−3–6% FPS)" });
        cSharp = new DarkSelect(new[] { "Выкл", "Слабая (0.2)", "Средняя (0.4)", "Сильная (0.6)" });
        cExpo = new DarkSelect(new[] { "Как в игре", "Темнее (−0.5)", "Чуть темнее (−0.25)", "Чуть светлее (+0.25)", "Светлее (+0.5)" });
        cVib = new DarkSelect(new[] { "Как в игре", "Сочнее (+0.15)", "Ещё сочнее (+0.3)" });
        cVign = new DarkSelect(new[] { "Вкл (как в игре)", "Выкл" });
        cDof = new DarkSelect(new[] { "Вкл (как в игре)", "Выкл" });
        cFlare = new DarkSelect(new[] { "Вкл (как в игре)", "Выкл" });
        cHdr = new DarkSelect(new[] { "Выкл", "Вкл (HDR10)" });
        cConsole = new DarkSelect(new[] { "Xbox Series X (10+ ГБ)", "Xbox Series S (6–8 ГБ)" });
        cInput = new DarkSelect(new[] { "Только геймпад", "Клавиатура и мышь (и геймпад)" });
        cSens = new DarkSelect(new[] { "0.5×", "0.75×", "1× (по умолчанию)", "1.25×", "1.5×", "2×", "3×" });
        cInvY = new DarkSelect(new[] { "Выкл", "Вкл" });
        cKbDrive = new DarkSelect(new[] { "Вкл", "Выкл" });

        var home = pages[0];
        hero = new Hero { Location = new Point(24, 0), Size = new Size(996, 330), Version = ver };
        hero.MouseDown += Drag; home.Controls.Add(hero);
        play = new GlowButton { Text = "ИГРАТЬ", Glyph = "\uE768", Primary = true, Location = new Point(24 - 14, 350 - 14), Size = new Size(300 + 28, 70 + 28), BackColor = UI.Bg };
        play.Click += (s, e) => Play(); home.Controls.Add(play);
        warm = new GlowButton { Text = "Прогреть шейдеры", Glyph = "\uE945", Primary = false, Font = UI.F(10.5f, FontStyle.Bold), Sub = "после обновления сборки", Location = new Point(340, 350), Size = new Size(216, 70) };
        warm.Click += (s, e) => Play(true); home.Controls.Add(warm);
        status = new Label { Text = "Готово к запуску.", Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = false, AutoEllipsis = true, Size = new Size(540, 38), Location = new Point(26, 432) };
        home.Controls.Add(status);
        home.Controls.Add(new Label { Text = "ПРОФИЛЬ", Font = UI.LF(8f, FontStyle.Bold), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = true, Location = new Point(26, 470) });
        seg = new Segmented(new[] { "Качество", "Баланс", "Произв.", "Макс FPS", "Свой" }) { Location = new Point(24, 494), Size = new Size(532, 44) };
        home.Controls.Add(seg);
        session = new SessionCard { Location = new Point(588, 350), Size = new Size(432, 188) };
        session.Nav += d => ShowSession(session.Index + d); session.TitleClick += (s, e) => ShowPage(6);
        home.Controls.Add(session);
        home.Controls.Add(new KeyHints { Location = new Point(24, 566), Size = new Size(660, 32) });
        totHome = new TotalBadge { Location = new Point(700, 566), Size = new Size(320, 32), Cursor = Cursors.Hand }; totHome.Click += (s, e) => ShowPage(6); home.Controls.Add(totHome); totHome.BringToFront();
        home.Controls.Add(new Label { Text = "СБОРКА", Font = UI.LF(8f, FontStyle.Bold), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = true, Location = new Point(26, 624) });
        var vl = new string[verDirs.Count]; for (int i = 0; i < vl.Length; i++) vl[i] = VerLabel(verDirs[i]);
        cVer = new DarkSelect(vl) { Location = new Point(132, 614), Size = new Size(424, 36), BackColor = UI.Bg };
        cVer.SelectedIndex = Math.Max(0, verDirs.IndexOf(larpDir));
        cVer.SelectedIndexChanged += (s, e) => { if (cVer.SelectedIndex < verDirs.Count) SwitchVersion(verDirs[cVer.SelectedIndex]); };
        if (verDirs.Count == 0) cVer.Items.Add("— сборка не установлена —");
        home.Controls.Add(cVer);
        updBtn = new UpdatePill { Text = "Обновить", Location = new Point(1120 - 92 - 8 - 136, 0), Size = new Size(136, 36) };
        updBtn.Click += (s, e) => SelfUpdate(); Controls.Add(updBtn);  // 1.3.1: in the title bar, like Telegram's, not on the home page
        home.Controls.Add(new Label { Text = "Сейвы общие для всех сборок: папка «" + Path.GetFileName(dataDir) + "»", Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = true, Location = new Point(590, 624) });

        var gp = pages[1]; gp.Header("Графика", "Разрешение, DLSS и детали заметно влияют на FPS в Bandaid и VODKA; в Larp почти нет — там упор в процессор.");
        int y = 82;
        SettingCard(gp, 24, y, "Профиль", "Быстрые наборы настроек", cPreset); SettingCard(gp, 534, y, "Разрешение", "Вывод игры", cRes); y += 100;
        SettingCard(gp, 24, y, "DLSS", "Режим апскейла", cDlss); SettingCard(gp, 534, y, "Генерация кадров", "Удваивает кадры на экране", cFg); y += 100;
        SettingCard(gp, 24, y, "Графика игры", "Дальность, тени, растительность", cDetail); SettingCard(gp, 534, y, "Сглаживание игры", "TAA игры поверх DLSS", cTaa); y += 100;
        SettingCard(gp, 24, y, "Подсветка теней", "Гамма для тёмных мест", cShadow); SettingCard(gp, 534, y, "Окно", "Как показывать игру", cWindow); y += 100;
        SettingCard(gp, 24, y, "Отражения", "Качество отражений игры", cRefl); SettingCard(gp, 534, y, "Профиль консоли", "Series S — для карт на 6–8 ГБ", cConsole);
        BuildDlss5(gp);  // KaraDlss5.cs: DLSS 5 through OptiScaler, the model imported by the player

        var lp = pages[2]; lp.Header("Свет и RT", "Как сборка Kara обходит зависание RT-шейдеров освещения на RTX 4080.");
        SettingCard(lp, 24, 82, "Освещение (RT)", "Режим обхода зависания", cLight, 996);
        lp.Controls.Add(new Card { Location = new Point(24, 184), Size = new Size(996, 236), Title = "Что значат режимы",
            Desc = "•  Полный свет — все RT-шейдеры света и дальние RT-тени считают настоящую сцену: правильный свет в помещениях, тени вдали. Чтобы RTX 4080 не висла, эти шейдеры видят стекло и листву непрозрачными (так же, как ближние RT-тени). Сборки с RT-фиксом Kara (VODKA, Bandaid, Larp); сборка без фикса на NVIDIA играет со «Светом неба».\n\n•  Свет неба — запасной режим, как было раньше: шейдеры света видят пустую сцену и небо, в помещениях «иней» на стёклах и тёмные углы; дальних RT-теней нет.\n\n•  Без RT — если игра виснет в каком-то месте: уйти оттуда, сохраниться и вернуть основной режим.\n\n•  Поиск зависания (DRED) — полный свет плюс запись: если игра повиснет, в логе будет видно, какой шейдер виноват." });

        var pp = pages[3]; pp.Header("Картинка", "Новые настройки картинки. Где названы сборки, работает только в них; остальное — везде.");
        SettingCard(pp, 24, 82, "Ray Reconstruction", "Шумодав DLSS · Bandaid, VODKA", cRr); SettingCard(pp, 534, 82, "Резкость", "Повышение резкости · не Larp 1.2", cSharp);
        SettingCard(pp, 24, 182, "Экспозиция", "Темнее или светлее · не VODKA", cExpo); SettingCard(pp, 534, 182, "Насыщенность", "Цвета сочнее · Bandaid", cVib);
        SettingCard(pp, 24, 282, "Виньетка", "Тёмные края · Bandaid, VODKA", cVign); SettingCard(pp, 534, 282, "Глубина резкости", "Размытие фона · Bandaid, VODKA", cDof);
        SettingCard(pp, 24, 382, "Блики от солнца", "Только в Bandaid", cFlare); SettingCard(pp, 534, 382, "HDR", "Только для HDR-монитора", cHdr);
        picNote = new Card { Location = new Point(24, 482), Size = new Size(996, 130), Title = "Что работает сейчас", Desc = "" }; pp.Controls.Add(picNote);

        var gm = pages[4]; gm.Header("Игра", "Подсказки, оверлей и поведение при зависании.");
        SettingCard(gm, 24, 82, "FPS на экране", "Оверлей порта (F9)", cFps); SettingCard(gm, 534, 82, "Подсказки кнопок", "Какие иконки показывать", cPrompts);
        SettingCard(gm, 24, 182, "Если игра замрёт", "Сторожевой таймер игры", cHang); SettingCard(gm, 534, 182, "Лимит кадров", "Ровнее кадры — меньше рывков", cCap); SettingCard(gm, 24, 282, "Новый шейдер в игре", "Рывок или объект чуть позже", cWait);

        var ab = pages[5]; ab.Header("Сборка", "Порт и версия: лончер сам скачает и поставит. Между установленными сборками выбирай на главной."); AddPortCard(ab);
        ab.Controls.Add(new Card { Location = new Point(24, 250), Size = new Size(486, 236), Title = "Что делает лончер",
            Desc = "•  Ставит официальные релизы VODKA (skuza-oss/vodka), Bandaid (dasidk/bandaid) и Larp (larpcity/larp) с GitHub и сверяет их SHA-256.\n\n•  К VODKA ставит D3D12, DLSS, Streamline и FSR её официальным скриптом; у Bandaid и Larp всё это уже в архиве.\n\n•  На NVIDIA меняет 11 RT-шейдеров света и теней на версии с непрозрачными лучами: без этого RTX 40 виснет (larpcity/larp #3813). Оригиналы — в shader-replace-orig.\n\n•  Файлов игры в лончере нет: нужен свой дамп." });
        buildCard = new Card { Location = new Point(534, 250), Size = new Size(486, 236), Title = BuildTitle(larpDir), Desc = BuildText(larpDir) }; ab.Controls.Add(buildCard);
        var gdb = new GlowButton { Text = "Папка игры…", Glyph = "\uE838", Primary = false, Font = UI.F(10f, FontStyle.Bold), Location = new Point(24, 506), Size = new Size(230, 52) };
        gdb.Click += (s, e) => AskGameDir(); ab.Controls.Add(gdb);
        var gh = new GlowButton { Text = "RT-фикс: PR #3813", Glyph = "\uE8A7", Primary = false, Font = UI.F(10f, FontStyle.Bold), Location = new Point(534, 506), Size = new Size(230, 52) };
        gh.Click += (s, e) => { try { Process.Start("https://github.com/larpcity/larp/pull/3813"); } catch { } };
        ab.Controls.Add(gh);
        var rp = new GlowButton { Text = "Лончер на GitHub", Glyph = "\uE774", Primary = false, Font = UI.F(10f, FontStyle.Bold), Location = new Point(780, 506), Size = new Size(240, 52) };
        rp.Click += (s, e) => { try { Process.Start("https://github.com/" + Repo); } catch { } };
        ab.Controls.Add(rp);
        gameLbl = new Label { Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Bg, AutoSize = false, Size = new Size(996, 48), Location = new Point(26, 574) };
        ab.Controls.Add(gameLbl); UpdateGameLabel();

        BuildControlsPage(pages[7]);
        var hp = pages[6]; hp.Header("История", "Все запуски по логам: время в игре и FPS. Клик по строке, ↑↓ или ‹ › — выбрать сессию.");
        hp.Controls[hp.Controls.Count - 1].Width = 500; totHist = new TotalBadge { Big = true, Location = new Point(540, 0), Size = new Size(480, 64) }; hp.Controls.Add(totHist); totHist.BringToFront();
        histCard = new SessionCard { Wide = true, Location = new Point(24, 82), Size = new Size(996, 200) };
        histCard.Nav += d => ShowSession(histCard.Index + d); hp.Controls.Add(histCard);
        histList = new SessionList { Location = new Point(24, 298), Size = new Size(996, 362) };
        histList.Picked += i => ShowSession(i); hp.Controls.Add(histList);
        cPreset.SelectedIndexChanged += (s, e) => { ApplyPreset(); SyncSeg(); UpdateChips(); };
        seg.SelectedIndexChanged += (s, e) => { if (applying) return; int[] map = { 1, 2, 3, 4, 0 }; cPreset.SelectedIndex = map[seg.SelectedIndex]; };
        foreach (var c in new[] { cRes, cDlss, cFg, cDetail, cLight, cShadow }) c.SelectedIndexChanged += (s, e) => { if (!applying && cPreset.SelectedIndex != 0) { applying = true; cPreset.SelectedIndex = 0; applying = false; SyncSeg(); } UpdateChips(); };
        foreach (var c in new[] { cTaa, cWindow, cFps, cPrompts, cHang, cKeep, cRefl, cMouse, cCap, cWait, cRr, cSharp, cExpo, cVib, cVign, cDof, cFlare, cHdr, cConsole }) c.SelectedIndexChanged += (s, e) => UpdateChips();
        // mouse and keyboard on: key-cap prompts instead of a pad's icons (Auto is left: it shows the keys while they are used);
        // off: the pad's icons picked before. Not while prefs load, so a saved pair stays as it was
        int padPrompts = 0;
        cInput.SelectedIndexChanged += (s, e) => { if (applying) return; if (cInput.SelectedIndex == 1) { if (cPrompts.SelectedIndex <= 1) { padPrompts = cPrompts.SelectedIndex; cPrompts.SelectedIndex = 2; } } else if (cPrompts.SelectedIndex == 2) cPrompts.SelectedIndex = padPrompts; };
        LoadPrefs(); SyncSeg(); UpdateChips(); UpdatePicNote(); RefreshSession();
        ctlReady = true; BuildBindRows();  // the page shows the build file's mouse settings, and writes its changes from now on
        if (UI.S != 1f) Scale(new SizeF(UI.S, UI.S));
        scaledUp = true;
        ShowPage(0);
    }
    protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { } }
    void Drag(object s, MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }

    void SettingCard(Page p, int x, int y, string title, string desc, DarkSelect sel, int w = 486) {
        var c = new Card { Location = new Point(x, y), Size = new Size(w, 84), Title = title, Desc = desc, TextRight = Math.Min(320, w / 2) + 10 };
        int sw = Math.Min(320, w / 2);
        sel.Location = new Point(w - sw - 18, 24); sel.Size = new Size(sw, 36); sel.BackColor = UI.Card;
        c.Controls.Add(sel); p.Controls.Add(c);
    }
    void FindVersions() {
        verDirs.Clear();
        var roots = new List<string>();
        try { var parent = Directory.GetParent(homeDir); if (parent != null) roots.Add(parent.FullName); } catch { }
        roots.Add(Path.Combine(homeDir, "builds"));
        foreach (var root in roots) {
            try {
                if (!Directory.Exists(root)) continue;
                foreach (var d in Directory.GetDirectories(root)) {
                    string n = Path.GetFileName(d), full = d.TrimEnd('\\');
                    if (n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".unzip", StringComparison.OrdinalIgnoreCase) || n.IndexOf(".old", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    bool ok = (n.StartsWith("Larp-v", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(d, @"bin\larp.exe")))
                        || (n.StartsWith("Bandaid", StringComparison.OrdinalIgnoreCase) && IsBandaid(d))
                        || (n.StartsWith("Vodka", StringComparison.OrdinalIgnoreCase) && IsVodka(d));
                    if (ok && !verDirs.Exists(x => string.Equals(x, full, StringComparison.OrdinalIgnoreCase))) verDirs.Add(full);
                }
            } catch { }
        }
        if (File.Exists(Path.Combine(homeDir, @"bin\larp.exe")) && !verDirs.Exists(x => string.Equals(x, homeDir, StringComparison.OrdinalIgnoreCase))) verDirs.Add(homeDir);
        for (int i = 0; i < verDirs.Count; i++) if (string.Equals(verDirs[i], homeDir, StringComparison.OrdinalIgnoreCase)) verDirs[i] = homeDir;
        verDirs.Sort((a, b) => VerKey(b).CompareTo(VerKey(a)));
    }
    static long VerKey(string dir) {
        var m = Regex.Match(Path.GetFileName(dir), @"(\d+)\.(\d+)\.(\d+)");
        return m.Success ? long.Parse(m.Groups[1].Value) * 1000000 + long.Parse(m.Groups[2].Value) * 1000 + long.Parse(m.Groups[3].Value) : 0;
    }
    static string VerName(string dir) {
        string v = BuildVersion(dir);
        if (IsVodka(dir)) return "VODKA" + (v.Length > 0 ? " " + v : "");
        if (IsBandaid(dir)) return "Bandaid" + (v.Length > 0 ? " " + v : "");
        return Path.GetFileName(dir).Replace("Larp-v", "Larp ").Replace("Larp-", "Larp ");
    }
    static bool IsBandaid(string dir) { return File.Exists(Path.Combine(dir, @"bin\bandaid.exe")); }
    static bool IsVodka(string dir) { return File.Exists(Path.Combine(dir, @"bin\vodka.exe")); }
    static string BuildTitle(string dir) { return IsBandaid(dir) ? "Сборка Bandaid" : IsVodka(dir) ? "Сборка VODKA" : File.Exists(Path.Combine(dir, @"bin\larp.exe")) ? "Официальная сборка" : "Сборка не установлена"; }
    string VerLabel(string dir) {
        string s = VerName(dir); bool? rt = RtMarker(dir); var pd = PortDef.Of(dir);
        var same = pd == null ? new List<string>() : InstalledOf(pd); bool newest = same.Count > 1 && string.Equals(same[0], dir, StringComparison.OrdinalIgnoreCase);
        if (IsBandaid(dir) || IsVodka(dir)) return s + "  · " + (newest ? "новая, " : "") + (rt == false ? (gpuNvidia ? "без RT-фикса" : "фикс не нужен") : "RT-фикс Kara");
        if (newest) s += "  · новая";
        if (!File.Exists(Path.Combine(dir, @"bin\larp-kara.exe"))) s += rt == true ? "  · RT-фикс Kara" : gpuNvidia ? "  · без RT-фикса" : "  · фикс не нужен";
        return s;
    }
    static string BuildText(string dir) { try { var bt = Path.Combine(dir, "BUILD.txt"); if (File.Exists(bt)) return string.Join("\n", File.ReadAllLines(bt)); } catch { } return IsBandaid(dir) || IsVodka(dir) || File.Exists(Path.Combine(dir, @"bin\larp.exe")) ? "BUILD.txt не найден" : "Выбери порт и версию в карточке выше и нажми «Установить»: лончер скачает официальный релиз, поставит всё нужное и на NVIDIA наложит RT-фикс."; }
    void SwitchVersion(string dir) {
        larpDir = dir; string ver = VerName(dir);
        try { File.WriteAllText(verPath, Path.GetFileName(dir)); } catch { }
        cap.Text = "Kara Launcher " + LauncherVersion + "  ·  " + ver; hero.Version = ver; hero.Invalidate();
        buildCard.Title = BuildTitle(dir); buildCard.Desc = BuildText(dir); buildCard.Invalidate(); UpdateChips(); UpdatePicNote(); BuildBindRows();
        RefreshSession();
        status.Text = IsBandaid(dir) ? "Выбран Bandaid. Сейвы общие; перед запуском лончер копирует их в Saves\\Bandaid-auto." : IsVodka(dir) ? "Выбран VODKA. Сейвы общие; перед запуском лончер копирует их в Saves\\Vodka-auto." : "Выбрана " + ver + ". Сейвы и настройки — общие.";
    }
    void ShowPage(int i) { for (int k = 0; k < pages.Count; k++) { pages[k].Visible = k == i; navs[k].Selected = k == i; navs[k].Invalidate(); } if (i >= 0 && i < pages.Count && pages[i] == buildPage) RefetchIfMissing(); }
    void SyncSeg() { bool was = applying; applying = true; int[] back = { 4, 0, 1, 2, 3 }; seg.SelectedIndex = back[Math.Max(0, cPreset.SelectedIndex)]; applying = was; }
    void UpdateChips() {
        if (hero == null) return;
        string[] dl = { "DLSS Качество", "DLSS Баланс", "DLSS Произв.", "DLSS Ультра", "Без DLSS" };
        string[] fg = { "", "Кадры ×2", "MVFG ×3", "MVFG ×4" };
        string[] li = { "RT: полный свет", "RT: свет неба", "RT: выкл", "RT: DRED" };
        hero.Chips = new List<string> { gpuName, cRes.SelectedItem.Replace("2560x1440", "1440p").Replace("3840x2160", "4K").Replace("1920x1080", "1080p"), (IsBandaid(larpDir) || IsVodka(larpDir)) && cRr.SelectedIndex == 1 && cDlss.SelectedIndex < 4 ? dl[cDlss.SelectedIndex].Replace("DLSS", "DLSS-RR") : dl[cDlss.SelectedIndex] };
        if (fg[cFg.SelectedIndex].Length > 0) hero.Chips.Add(fg[cFg.SelectedIndex]);
        hero.Chips.Add(li[cLight.SelectedIndex]); if (cHdr.SelectedIndex == 1) hero.Chips.Add("HDR"); if (cConsole != null && cConsole.SelectedIndex == 1) hero.Chips.Add("Series S"); hero.Invalidate();
    }
    void UpdatePicNote() {
        if (warm != null) { warm.Sub = IsBandaid(larpDir) ? "Bandaid прогревает сам" : IsVodka(larpDir) ? "после обновления VODKA" : PortDef.Of(larpDir) != null ? "после обновления Larp" : "после установки сборки"; warm.Invalidate(); }
        if (picNote == null) return;
        picNote.Desc = !IsBandaid(larpDir) && !IsVodka(larpDir) && !File.Exists(Path.Combine(larpDir, @"bin\larp.exe")) ? "Сборка не установлена: поставь VODKA, Bandaid или Larp на странице «Сборка»."
            : IsBandaid(larpDir)
            ? "Выбран Bandaid — работают все настройки на этой странице.\n\nRay Reconstruction на замере стоил 3–6% FPS, а днём на набережной разницы в картинке видно не было. Пробовать стоит ночью, в дождь и там, где много отражений."
            : IsVodka(larpDir) ? "Выбран VODKA — работают Ray Reconstruction, резкость, виньетка, глубина резкости и HDR.\n\nЭкспозиция, насыщенность и блики в VODKA не настраиваются."
            : "Выбран " + VerName(larpDir) + " — работают резкость, экспозиция и HDR.\n\nRay Reconstruction, виньетка и глубина резкости есть в Bandaid и VODKA, насыщенность и блики — только в Bandaid (сборка выбирается на главной, в списке «Сборка»).";
        picNote.Invalidate();
    }
    void RefreshSession() { try { hist = SessionHistory.Scan(histPath, Sources()); } catch { } ShowSession(0); UpdateTotals(); }
    void ShowSession(int i) {
        i = Math.Max(0, Math.Min(i, hist.Count - 1));
        foreach (var c in new[] { session, histCard }) if (c != null) { c.List = hist; c.Index = i; c.Invalidate(); }
        if (histList != null) { histList.List = hist; histList.Index = i; histList.EnsureVisible(i); histList.Invalidate(); }
    }

    List<LogSource> Sources() {
        var l = new List<LogSource>();
        foreach (var d in verDirs) {
            string v = Regex.Match(Path.GetFileName(d), @"\d+(\.\d+)+").Value, ver = v.Length > 0 ? v : Path.GetFileName(d);
            // VODKA and Bandaid in versioned folders keep their port's name (a bare number is Larp in the history)
            if ((IsVodka(d) || IsBandaid(d)) && v.Length > 0) ver = (IsVodka(d) ? "Vodka " : "Bandaid ") + v;
            l.Add(new LogSource { Dir = Path.Combine(d, "logs"), Pattern = "play*.log", Ver = ver });
        }
        try { var parent = Directory.GetParent(homeDir); if (parent != null) foreach (var d in parent.GetDirectories("Darner*")) l.Add(new LogSource { Dir = Path.Combine(d.FullName, @"profile\logs"), Pattern = "darner-play*.log", Ver = "Darner", Darner = true, Tag = d.Name.Replace("Darner-v", "Darner ").Replace("Darner-", "Darner ") }); } catch { }
        return l;
    }
    static string Port(SessionStats s) { return Regex.IsMatch(s.Ver, @"^\d") ? "Larp" : Regex.Replace(s.Ver, @"\s+v?\d+(\.\d+)+$", ""); }
    // minutes covered by the sessions, overlaps counted once (two logs of one evening may overlap: a hung run left open beside a new one)
    static double Union(List<SessionStats> l) {
        var iv = new List<KeyValuePair<DateTime, DateTime>>(); foreach (var s in l) if (s.End > s.Start) iv.Add(new KeyValuePair<DateTime, DateTime>(s.Start, s.End));
        iv.Sort((a, b) => a.Key.CompareTo(b.Key));
        double sum = 0; DateTime cs = DateTime.MinValue, ce = DateTime.MinValue;
        foreach (var x in iv) { if (x.Key > ce) { if (ce > cs) sum += (ce - cs).TotalMinutes; cs = x.Key; ce = x.Value; } else if (x.Value > ce) ce = x.Value; }
        if (ce > cs) sum += (ce - cs).TotalMinutes; return sum;
    }
    void UpdateTotals() {
        double all = Union(hist) + SessionHistory.ExtraMinutes; DateTime since = DateTime.MaxValue;
        var by = new Dictionary<string, List<SessionStats>>(); var order = new List<string>();
        foreach (var s in hist) { if (s.Start < since) since = s.Start; string k = Port(s); if (!by.ContainsKey(k)) { by[k] = new List<SessionStats>(); order.Add(k); } by[k].Add(s); }
        var mins = new Dictionary<string, double>(); foreach (var k in order) mins[k] = Union(by[k]);
        order.Sort((a, b) => mins[b].CompareTo(mins[a]));
        if (totHome != null) { totHome.Value = Dur(all); totHome.Sub = "ВСЕГО В ИГРЕ"; totHome.Invalidate(); }
        if (totHist != null) {
            var parts = new List<string> { hist.Count + " " + Plural(hist.Count, "сессия", "сессии", "сессий") };
            if (order.Count > 1) foreach (var k in order) parts.Add(k + " " + Dur(mins[k]));
            if (SessionHistory.ExtraMinutes > 0) parts.Add((SessionHistory.ExtraLabel.Length > 0 ? SessionHistory.ExtraLabel : "до истории") + " ~" + Dur(SessionHistory.ExtraMinutes));
            if (hist.Count > 0) parts.Add("с " + since.ToString("d MMM", new CultureInfo("ru-RU")));
            totHist.Value = Dur(all) + " в игре"; totHist.Sub = string.Join(" · ", parts); totHist.Invalidate();
        }
    }
    static string Dur(double min) { int m = (int)Math.Round(min); if (m < 60) return m + " мин"; int h = m / 60; m %= 60; return h >= 100 || m == 0 ? h + " ч" : h + " ч " + m + " мин"; }
    static string Plural(int n, string one, string few, string many) { int a = n % 100, b = n % 10; return a >= 11 && a <= 14 ? many : b == 1 ? one : b >= 2 && b <= 4 ? few : many; }
    public void Snapshot(string dir) {
        snapshotting = true; Anim.Off = true;
        LoadReleasesNow();
        var sps = new[] { cVer, cLight, cExpo };
        for (int k = 0; k < sps.Length; k++) {
            var dlp = new DropList(sps[k].Items, sps[k].SelectedIndex) { Font = sps[k].Font, Size = new Size(sps[k].Width, DropList.HeightFor(sps[k].Items.Count)) };
            dlp.Preview(Math.Min(1, sps[k].Items.Count - 1)); dlp.CreateControl();
            using (var bmp = new Bitmap(dlp.Width, dlp.Height)) { dlp.DrawToBitmap(bmp, new Rectangle(0, 0, dlp.Width, dlp.Height)); bmp.Save(Path.Combine(dir, "launcher-drop" + k + ".png")); }
            dlp.Dispose();
        }
        StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); ShowInTaskbar = false; Show(); Application.DoEvents();
        int ssi; if (int.TryParse(Environment.GetEnvironmentVariable("KARA_SNAP_SESSION"), out ssi)) ShowSession(ssi);
        for (int i = 0; i < pages.Count; i++) {
            ShowPage(i); Application.DoEvents();
            using (var bmp = new Bitmap(Width, Height)) { DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height)); bmp.Save(Path.Combine(dir, "launcher-page" + i + ".png")); }
        }
        Close();
    }

    void ApplyPreset() {
        bool was = applying; applying = true;
        switch (cPreset.SelectedIndex) {
            case 1: Set(0, 0, 1, 0, 0, 0); break;
            case 2: Set(0, 1, 1, 1, 0, 0); break;
            case 3: Set(0, 2, 1, 2, 0, 0); break;
            case 4: Set(0, 3, 1, 3, 0, 0); break;
        }
        applying = was;
    }
    void Set(int res, int dlss, int fg, int detail, int light, int shadow) {
        cRes.SelectedIndex = res; cDlss.SelectedIndex = dlss; cFg.SelectedIndex = fg; cDetail.SelectedIndex = detail; cLight.SelectedIndex = light; cShadow.SelectedIndex = shadow;
    }
    DarkSelect[] All() { return new[] { cPreset, cRes, cDlss, cFg, cDetail, cLight, cShadow, cWindow, cFps, cPrompts, cHang, cTaa, cKeep, cRefl, cMouse, cCap, cWait, cRr, cSharp, cExpo, cVib, cVign, cDof, cFlare, cHdr, cConsole, cInput, cSens, cInvY, cKbDrive }; }
    void LoadPrefs() {
        cPreset.SelectedIndex = 1; ApplyPreset();
        cConsole.SelectedIndex = vramMb > 0 && vramMb < 10000 ? 1 : 0;  // the first run: Series S on a card under 10 GB
        cInput.SelectedIndex = 1; cSens.SelectedIndex = 2; cPrompts.SelectedIndex = 3;  // the keyboard and mouse on, as both builds have them by default; prompts by what is plugged in
        if (!gpuNvidia) { cDlss.SelectedIndex = 4; cFg.SelectedIndex = 0; }  // DLSS and its frame generation need an NVIDIA card
        if (!File.Exists(prefsPath)) return;
        try {
            var p = File.ReadAllText(prefsPath).Split(','); var all = All();
            applying = true;
            for (int i = 0; i < all.Length && i < p.Length; i++) { int v; if (int.TryParse(p[i], out v) && v < all[i].Items.Count) all[i].SelectedIndex = v; }
        } catch { }
        applying = false;
    }
    void SavePrefs() { var sb = new List<string>(); foreach (var c in All()) sb.Add(c.SelectedIndex.ToString()); File.WriteAllText(prefsPath, string.Join(",", sb)); }

    public void PlayNow() { Play(); }
    public void PreloadNow() { Play(true); }
    void Play(bool preload = false) {
        lock (healGate) { if (healCopying) { status.Text = "Секунду: лончер накладывает RT-фикс на сборку. Нажми ещё раз."; return; } launching = true; }  // the heal waits for the start
        try {
            if (installing) { status.Text = "Идёт установка — подожди немного."; return; }
            if (!GameOk() && !AskGameDir()) return;
            if (verDirs.Count == 0 || (!IsBandaid(larpDir) && !IsVodka(larpDir) && !File.Exists(Path.Combine(larpDir, @"bin\larp.exe")))) {
                if (verDirs.Count > 0) {  // the build's folder went away while the launcher was open: another one, if there is
                    string gone = VerName(larpDir); RefreshVersionList(null);
                    if (verDirs.Count > 0) { status.Text = "Сборки " + gone + " больше нет на диске — выбрана " + VerName(larpDir) + ". Нажми «Играть» ещё раз."; return; }
                }
                OfferInstall(); return;
            }
            if (GameRunning()) { status.Text = "Игра уже запущена."; return; }
            bool bd = IsBandaid(larpDir), vd = IsVodka(larpDir); warmDone = false;
            // Bandaid: the warm button starts it with every listed pipeline made at the start, and closes it when they are (WatchBandaidWarm)
            string title = Path.Combine(gameDir, "game_scarlett_master.exe");
            if (!File.Exists(title)) { MessageBox.Show("Не найдена игра: " + title); return; }
            SavePrefs(); WriteIni();
            string bin = Path.Combine(larpDir, "bin");
            string exe = bd ? Path.Combine(bin, "bandaid.exe") : vd ? Path.Combine(bin, "vodka.exe") : Path.Combine(bin, File.Exists(Path.Combine(bin, "larp-kara.exe")) ? "larp-kara.exe" : "larp.exe");
            if ((bd || vd) && !preload && !BackupSaves(bd ? "Bandaid" : "Vodka")) return;
            Directory.CreateDirectory(dataDir);
            var env = new Dictionary<string, string>();
            env["LARP_CACHE_DIR"] = Path.Combine(larpDir, "cache");
            env["LARP_DATA_DIR"] = dataDir;
            env["LARP_FRAME_RATE"] = cCap.SelectedIndex == 1 ? "30" : "60";
            env["LARP_DLSS_PATH"] = Path.Combine(bin, "dlss");
            env["LARP_FSR_PATH"] = Path.Combine(bin, "fsr");
            env["LARP_DS_TRIGGERS"] = "1";
            env["LARP_PROMPTS"] = new[] { "xbox", "playstation", "keys", "auto" }[cPrompts.SelectedIndex];
            env["LARP_DISPLAY_MODE"] = new[] { "borderless", "fullscreen", "windowed" }[cWindow.SelectedIndex];
            if (cFps.SelectedIndex == 0) env["LARP_PERF_OVERLAY"] = "1";
            env["LARP_STACKS_AT_KILL"] = "1";
            if (cInput.SelectedIndex == 0) { env["LARP_CONTROLS"] = "pad"; env["LARP_MAP_MOUSE"] = "0"; env["LARP_MOUSE_CAMERA"] = "0"; }
            // VODKA has no LARP_CONTROLS: its mouse and keyboard go off with LARP_MNK=0
            /* VODKA: LARP_MNK by «Управление → Ввод» (ApplyControls) */
            env["LARP_AUDIO_LOCK"] = "1"; if (cWait.SelectedIndex == 0) env["LARP_PIPELINE_WAIT_MS"] = "8";
            if (cHang.SelectedIndex == 0) env["LARP_TITLE_WATCHDOG"] = "0";
            if (bd) {
                // Bandaid's own switches as its scripts\launch.ps1 sets them (efa018b), but the overlay and the controls, which are the launcher's
                foreach (var sw in BDSW.Split(';')) { int eq = sw.IndexOf('='); env[sw.Substring(0, eq)] = sw.Substring(eq + 1); }
                if (cInput.SelectedIndex == 1) env["LARP_CONTROLS"] = "mnk";
                // the output size, upscaler and frame generation by the environment: the first run has no settings.ini yet
                env["LARP_RESOLUTION"] = cRes.SelectedItem;
                if (cDlss.SelectedIndex < 4) { env["LARP_UPSCALER"] = "dlss"; env["LARP_UPSCALER_SCALE"] = new[] { "0.667", "0.58", "0.5", "0.333" }[cDlss.SelectedIndex]; } else env["LARP_UPSCALER"] = "off";
                env["LARP_FRAME_GENERATION"] = new[] { "off", "2x", "3x", "4x" }[cFg.SelectedIndex]; if (cFg.SelectedIndex > 0) env["LARP_FRAME_GENERATOR"] = cFg.SelectedIndex == 1 ? "dlss" : "mvfg";
                env["LARP_REFLEX"] = "on";
                // a new shader: Bandaid draws on without it (the object shows a moment late); "wait" = the draw waits for it, as in Larp
                if (cWait.SelectedIndex == 1) { env.Remove("LARP_PIPE_SKIP"); env.Remove("LARP_COMPILE_ASYNC"); }
                if (cRr.SelectedIndex == 1 && cDlss.SelectedIndex < 4) env["LARP_UPSCALER"] = "dlss-rr";
                if (cVib.SelectedIndex > 0) env["LARP_VIBRANCE"] = new[] { "", "0.15", "0.3" }[cVib.SelectedIndex];
                if (cVign.SelectedIndex == 1) env["LARP_NO_VIGNETTE"] = "1";
                if (cDof.SelectedIndex == 1) env["LARP_NO_DOF"] = "1";
                if (cFlare.SelectedIndex == 1) env["LARP_NO_LENS_FLARE"] = "1";
                // Larp-kara's switches Bandaid does not have
                foreach (var no in new[] { "LARP_TITLE_WATCHDOG", "LARP_PIPELINE_WAIT_MS", "LARP_STACKS_AT_KILL", "LARP_MAP_MOUSE", "LARP_MOUSE_CAMERA" }) env.Remove(no);
                // the warm button: no LARP_WARM, so the start makes every listed pipeline, not only those earlier runs drew with
                if (preload) env["LARP_WARM"] = "off";  // unset, bandaid.exe puts its own default (used) back
            }
            if (vd) {
                // VODKA as its own launcher starts it by default (launcher/src-tauri/src/process.rs, config.rs), but Series X as the others
                env["LARP_RT"] = "hardware"; env["LARP_SUBRENDER_WORKERS"] = "8"; env["LARP_LAZY_PIPELINES"] = "0"; env["LARP_ULTRAWIDE"] = "0";
                env["LARP_STREAMLINE_DIR"] = Path.Combine(bin, "streamline");
                // VODKA takes the output size only from the environment: its settings.ini line is ignored
                env["LARP_RESOLUTION"] = cRes.SelectedItem;
                // the upscaler and frame generation too: the first run has no settings.ini yet
                if (cDlss.SelectedIndex < 4) { env["LARP_UPSCALER"] = "dlss"; env["LARP_UPSCALER_SCALE"] = new[] { "0.667", "0.58", "0.5", "0.333" }[cDlss.SelectedIndex]; } else env["LARP_UPSCALER"] = "off";
                env["LARP_FRAME_GENERATION"] = new[] { "off", "2x", "3x", "4x" }[cFg.SelectedIndex]; if (cFg.SelectedIndex > 0) env["LARP_FRAME_GENERATOR"] = "dlss";
                env["LARP_REFLEX"] = "on";
                // RTX 20/30 have no DLSS frame generation of their own: VODKA's MFG-Unlocker gives it, as VODKA's launcher does
                string mfg = Path.Combine(bin, @"mfg\MFGUnlocker.dll"); if (cFg.SelectedIndex > 0 && File.Exists(mfg) && Regex.IsMatch(gpuName, @"RTX\s*(20|30)\d\d")) env["LARP_MFG_UNLOCKER"] = mfg;
                if (cRr.SelectedIndex == 1 && cDlss.SelectedIndex < 4) env["LARP_RR"] = "on";
                if (cVign.SelectedIndex == 1) env["LARP_VIGNETTE"] = "0";
                if (cDof.SelectedIndex == 1) env["LARP_DEPTH_OF_FIELD"] = "0";
            }
            ApplyControls(larpDir, env);
            if (cSharp.SelectedIndex > 0) env["LARP_SHARPENING"] = new[] { "", "0.2", "0.4", "0.6" }[cSharp.SelectedIndex];
            if (cExpo.SelectedIndex > 0) env["LARP_EXPOSURE"] = new[] { "", "-0.5", "-0.25", "+0.25", "+0.5" }[cExpo.SelectedIndex];
            if (cHdr.SelectedIndex == 1) env["LARP_HDR"] = "1";
            // shader-replace-kara with its note beside it (shader-replace-kara.txt): the opaque-ray replacements built for this version
            string kara = Path.Combine(bin, "shader-replace-kara");
            bool opq = Directory.Exists(kara) && File.Exists(kara + ".txt");
            string repl = Path.Combine(bin, "shader-replace");
            if (cTaa.SelectedIndex == 0) env["LARP_KEEP_GAME_TAA"] = "1";
            bool k = exe.EndsWith("larp-kara.exe");
            if (k) env["LARP_RT_LOG_VIEWS"] = "1";
            int li = cLight.SelectedIndex;
            // Bandaid: the #3813 opaque rays are built into its shader-replace; sky light / no RT = the RT light and distant shadow programs skipped
            bool? rtm = RtMarker(larpDir); bool noFix = false;
            // a build the launcher installed without the RT fix: the full RT light would hang an RTX 40, so it plays with the sky light
            if ((bd || vd || !k) && rtm != true && gpuNvidia && (li == 0 || li == 3)) { li = 1; noFix = true; }
            if (bd || vd) { env["LARP_SHADER_REPLACE"] = repl; if (li == 3) env["LARP_D3D12_DRED"] = "1"; else if (li == 1 || li == 2) env["LARP_SKIP_PIPELINES"] = SIX + "," + DIST; }
            // an official Larp the launcher installed with the RT fix in its own shader-replace: the full light, as in VODKA and Bandaid
            else if (!k && (rtm == true || !gpuNvidia) && (li == 0 || li == 3)) { env["LARP_SHADER_REPLACE"] = repl; if (li == 3) env["LARP_D3D12_DRED"] = "1"; }
            else if ((li == 0 || li == 3) && k && opq) { env["LARP_SHADER_REPLACE"] = kara; if (li == 3) env["LARP_D3D12_DRED"] = "1"; }
            else if (li == 2 && k) { env["LARP_SHADER_REPLACE"] = repl; env["LARP_HOST_RT"] = "0"; }
            else if (k) { env["LARP_SHADER_REPLACE"] = repl; env["LARP_RT_EMPTY_FOR"] = SIX + "," + DIST; if (li == 3) env["LARP_D3D12_DRED"] = "1"; }
            else { env["LARP_SHADER_REPLACE"] = Path.Combine(bin, "shader-replace"); env["LARP_SKIP_PIPELINES"] = noFix || li == 1 || li == 2 ? SIX + "," + DIST : SIX; }
            string d5note; if (!Dlss5BeforePlay(bin, exe, preload, out d5note)) { status.Text = d5note; return; }  // KaraDlss5.cs
            string logs = Path.Combine(larpDir, "logs"); Directory.CreateDirectory(logs);
            string log = Path.Combine(logs, preload ? "preload.log" : "play.log");
            if (!preload) RotatePlayLog(logs, log);
            if (!preload) try { File.WriteAllText(Path.Combine(logs, "play.kara.txt"), "light=" + li + " cap=" + env["LARP_FRAME_RATE"] + ((env.ContainsKey("LARP_UPSCALER") && env["LARP_UPSCALER"] == "dlss-rr") || env.ContainsKey("LARP_RR") ? " rr=1" : "")); } catch { }
            // the warm button: older builds make every pipeline and exit by themselves (LARP_PRELOAD); VODKA 0.7+ has no LARP_PRELOAD:
            // it starts as for play, without frame generation, and is closed once its menu hold is over (WatchVodkaWarm)
            bool vwarm = preload && VodkaPrepares(larpDir);
            if (preload) { if (vwarm) env["LARP_FRAME_GENERATION"] = "off"; else env["LARP_PRELOAD"] = "1"; env.Remove("LARP_TITLE_WATCHDOG"); }
            var psi = new ProcessStartInfo(exe, "run \"" + title + "\" --execute" + (cConsole.SelectedIndex == 1 ? " --console series-s" : "") + " -- -skipToIIS");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WorkingDirectory = larpDir; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            foreach (System.Collections.DictionaryEntry de in Environment.GetEnvironmentVariables()) { string key = (string)de.Key; if (key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)) psi.EnvironmentVariables.Remove(key); }
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
            StreamWriter logW;  // opened before the game starts: its output has somewhere to go from the first line
            try { logW = new StreamWriter(new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)); }
            catch (IOException) { log = Path.Combine(Path.GetDirectoryName(log), "play-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log"); logW = new StreamWriter(new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)); }
            logW.AutoFlush = true;
            Process proc;
            try { proc = Process.Start(psi); } catch { logW.Dispose(); throw; }
            int ended = 0;  // the log closes when both output streams of the game have ended, not when its process has: a slow teardown must not hold up the session
            DataReceivedEventHandler toLog = (s2, e2) => { lock (logW) { try { if (e2.Data != null) logW.WriteLine(e2.Data); else if (++ended == 2) logW.Dispose(); } catch { } } };
            proc.OutputDataReceived += toLog; proc.ErrorDataReceived += toLog; proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
            if (bd && preload) WatchBandaidWarm(log, proc);
            if (vwarm) WatchVodkaWarm(log);
            status.Text = preload ? "Прогрев идёт: окно игры закроется само, когда всё соберётся." : bd ? "Bandaid запущен, копия сейвов — в Saves\\Bandaid-auto. Приятной игры!" : vd ? "VODKA запущен, копия сейвов — в Saves\\Vodka-auto. Приятной игры!" : "Игра запущена. Приятной игры!";
            if (vwarm) status.Text = "Прогрев VODKA: игра собирает пайплайны (счётчик в её окне) и закроется сама. Первый раз после обновления VODKA это долго.";
            if (noFix) status.Text += " Без RT-фикса Kara — включён «Свет неба».";
            if (d5note != null) status.Text += " " + d5note;
            if (!File.Exists(iniPath) && (cDetail.SelectedIndex != 0 || cRefl.SelectedIndex != 0 || cShadow.SelectedIndex != 0))
                status.Text += " Детали, отражения и подсветка теней сработают со второго запуска: файл настроек игра создаёт при первом.";
            play.Enabled = false; warm.Enabled = false; play.Invalidate(); warm.Invalidate();
            WindowState = FormWindowState.Minimized;
            proc.Exited += (s, e) => BeginInvoke((Action)(() => {
                WindowState = FormWindowState.Normal; play.Enabled = true; warm.Enabled = true; play.Invalidate(); warm.Invalidate();
                status.Text = preload ? (((vwarm || bd) ? warmDone : proc.ExitCode == 0 || warmDone) ? "Прогрев готов — можно играть!" : "Прогрев прерван (код " + proc.ExitCode + "), лог logs\\preload.log") : (proc.ExitCode == 0 ? "Игра закрыта." : "Игра завершилась с кодом " + proc.ExitCode + " — лог в logs\\play.log");
                RefreshSession();
            }));
            proc.EnableRaisingEvents = true;  // after the handler: an exit at once still reaches it
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка запуска"); }
        finally { launching = false; }
    }
    // Bandaid's save code is older than Larp 1.3.0's: a zip of the shared data (saves + settings) before each of its runs, the last 10 kept
    bool BackupSaves(string tag) {
        try {
            if (!Directory.Exists(dataDir) || Directory.GetFileSystemEntries(dataDir).Length == 0) return true;
            string dir = Path.Combine(Path.Combine(legacy ? ParentDir : homeDir, "Saves"), tag + "-auto"); Directory.CreateDirectory(dir);
            string zip = Path.Combine(dir, Path.GetFileName(dataDir) + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            var old = new DirectoryInfo(dir).GetFiles("*.zip"); Array.Sort(old, (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
            // nothing changed since the last copy (the game's settings file aside): no new one, so relaunches never push the good copies out
            DateTime newest = DateTime.MinValue; bool scanned = false;
            try { foreach (var fi in new DirectoryInfo(dataDir).EnumerateFiles("*", SearchOption.AllDirectories)) if (fi.LastWriteTime > newest && !string.Equals(fi.FullName, iniPath, StringComparison.OrdinalIgnoreCase)) newest = fi.LastWriteTime; scanned = true; } catch { }
            // only the settings file there (no saves yet, or they went missing): nothing worth a copy, and the copies with saves stay
            if (scanned && (newest == DateTime.MinValue || (old.Length > 0 && newest <= old[0].LastWriteTime))) return true;
            status.Text = "Сохраняю копию сейвов перед запуском…"; status.Refresh();
            string part = zip + ".part"; if (File.Exists(part)) File.Delete(part);
            try { System.IO.Compression.ZipFile.CreateFromDirectory(dataDir, part, System.IO.Compression.CompressionLevel.Fastest, true); } catch { try { File.Delete(part); } catch { } throw; }
            if (File.Exists(zip)) File.Delete(zip);  // two starts in the same second
            File.Move(part, zip);
            // kept: the 10 newest, and the newest of each of the last 14 days
            old = new DirectoryInfo(dir).GetFiles("*.zip"); Array.Sort(old, (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
            var days = new HashSet<DateTime>();
            for (int i = 0; i < old.Length; i++) { var day = old[i].LastWriteTime.Date; bool firstOfDay = days.Add(day); if (i < 10 || (firstOfDay && day > DateTime.Today.AddDays(-14))) continue; old[i].Delete(); }
            return true;
        } catch (Exception ex) {
            return MessageBox.Show("Не получилось сохранить копию сейвов перед запуском " + tag + ":\n" + ex.Message + "\n\nЗапустить всё равно?", "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }
    }
    bool warmDone;
    // Bandaid's warm run does not end by itself: 30 s after the log says every queued pipeline is made (its blobs written by then), the game is closed
    void WatchBandaidWarm(string log, Process game) {
        DateTime? doneAt = null;
        var tm = new Timer { Interval = 2000 };
        tm.Tick += (s, e) => {
            bool gone; try { gone = game.HasExited; } catch { gone = true; }
            if (gone) { tm.Stop(); tm.Dispose(); return; }
            if (doneAt == null) {
                try {
                    using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                        if (fs.Length > 65536) fs.Seek(-65536, SeekOrigin.End);
                        if (new StreamReader(fs).ReadToEnd().IndexOf("every queued one is made", StringComparison.Ordinal) >= 0) doneAt = DateTime.Now;
                    }
                } catch { }
                if (doneAt != null) status.Text = "Прогрев: всё собрано, дописываю кэш и закрываю игру…";
            } else if ((DateTime.Now - doneAt.Value).TotalSeconds >= 30) {
                warmDone = true;
                try { game.Kill(); } catch { }
                tm.Stop(); tm.Dispose();
            }
        };
        tm.Start();
    }
    static void RotatePlayLog(string logs, string log) {
        try {
            string side = Path.Combine(logs, "play.kara.txt");
            if (!File.Exists(log) || new FileInfo(log).Length == 0) { if (File.Exists(side)) File.Delete(side); return; }
            string stamp = "play-" + File.GetLastWriteTime(log).ToString("yyyyMMdd-HHmmss");
            File.Move(log, Path.Combine(logs, stamp + ".log"));
            if (File.Exists(side)) File.Move(side, Path.Combine(logs, stamp + ".kara.txt"));
            // the history keeps every session (kara-sessions.txt); the logs themselves: the last 20
            var old = new DirectoryInfo(logs).GetFiles("play-*.log");
            Array.Sort(old, (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
            for (int i = 20; i < old.Length; i++) { string sc = Path.Combine(logs, Path.GetFileNameWithoutExtension(old[i].Name) + ".kara.txt"); old[i].Delete(); if (File.Exists(sc)) File.Delete(sc); }
        } catch { }
    }
    // ---- controls: the keyboard and mouse of VODKA (bindings.ini, LARP_MNK_BINDINGS) and Bandaid (controls.ini, LARP_CONTROLS_INI) ----
    DarkSelect cInput, cSens, cInvY, cKbDrive, cScheme; Panel bindPanel; Card bindCard; GlowButton bindOpen, bindReset; bool scaledUp, ctlReady, applyingCtl;
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string idList);
    static readonly string[] SensF = { "0.5", "0.75", "1", "1.25", "1.5", "2", "3" };
    // VODKA 0.6.3's own default file (crates/larp-hle/src/modules/gameinput/mnk.rs, DEFAULT_BINDINGS_INI)
    const string VodkaDefaultBindings = "# Save to reload bindings while playing, or use F10 -> Controls.\r\n# Restart to change Enabled, NativeAim, MenuMouse or prompt icons.\r\n# Live hotkeys: F5 = on-foot mode, F6 = cursor lock, F8 = auto-center, [/] = AimSensitivity\r\nSensitivity = 0.135\r\nNativeAim = 1\r\nAimSensitivity = 0.0015\r\nInvertY = 0\r\nMenuMouse = 1\r\nPrompts = auto\r\nKeyboardDriving = 1\r\nVehicleAutoCenter = auto\r\nNativeActions = 1\r\nWheelWeaponSwitch = 1\r\nHeadlights = H\r\nQuickThrow = G\r\nSwitchShoulder = X\r\nDive = Ctrl\r\nVehicleAim = Mouse2\r\nHandbrake = Space\r\nAircraftYawLeft = Q\r\nAircraftYawRight = E\r\nFocus = CapsLock, Mouse4\r\nRightStickMouse = Alt\r\nMoveUp = W\r\nMoveDown = S\r\nMoveLeft = A\r\nMoveRight = D\r\nSprint = none\r\nSprintMode = tap\r\nRT = Mouse1\r\nLT = Mouse2\r\nA = Shift, Enter\r\nB = R, Backspace\r\nX = Space, X\r\nY = F\r\nLB = Tab\r\nRB = Q, Mouse5\r\nLS = Ctrl\r\nRS = C, Mouse3\r\nMenu = Esc\r\nView = V\r\nDpadUp = Up\r\nDpadDown = Down\r\nDpadLeft = Left\r\nDpadRight = E, Right\r\nLookUp = I\r\nLookDown = K\r\nLookLeft = J\r\nLookRight = L\r\n";
    // the lines the page lists: the file's key and what it does (VODKA binds keys to the pad's buttons)
    static readonly string[][] VodkaRows = {
        new[] { "MoveUp", "Вперёд" }, new[] { "MoveDown", "Назад" }, new[] { "MoveLeft", "Влево" }, new[] { "MoveRight", "Вправо" },
        new[] { "A", "Бег / выбор (A)" }, new[] { "X", "Прыжок (X)" }, new[] { "LS", "Присесть (L3)" }, new[] { "Y", "Сесть в транспорт (Y)" },
        new[] { "RT", "Стрельба / газ (RT)" }, new[] { "LT", "Прицел / тормоз (LT)" }, new[] { "B", "Перезарядка / назад (B)" }, new[] { "RB", "Укрытие (RB)" },
        new[] { "LB", "Колесо оружия (LB)" }, new[] { "RS", "Взгляд назад (R3)" }, new[] { "View", "Карта" }, new[] { "Menu", "Пауза" },
        new[] { "DpadUp", "Телефон (D-pad вверх)" }, new[] { "DpadDown", "D-pad вниз" }, new[] { "DpadLeft", "D-pad влево" }, new[] { "DpadRight", "D-pad вправо" },
        new[] { "Sprint", "Бег отдельной клавишей" }, new[] { "Focus", "Фокус" }, new[] { "Dive", "Перекат / нырок" }, new[] { "QuickThrow", "Быстрый бросок" },
        new[] { "SwitchShoulder", "Сменить плечо" }, new[] { "Headlights", "Фары" }, new[] { "Handbrake", "Ручник" }, new[] { "VehicleAim", "Прицел из машины" },
        new[] { "AircraftYawLeft", "Самолёт: влево" }, new[] { "AircraftYawRight", "Самолёт: вправо" }, new[] { "RightStickMouse", "Мышь как правый стик" },
        new[] { "LookUp", "Камера вверх" }, new[] { "LookDown", "Камера вниз" }, new[] { "LookLeft", "Камера влево" }, new[] { "LookRight", "Камера вправо" }
    };
    // The game's pad scheme (Pause → Settings → Controls). VODKA's own file is for Classic, the game's scheme on a new save: A sprints, X jumps,
    // L3 crouches. On Standard A jumps, L3 sprints, B crouches and reloads, X is melee. The page names the buttons by the scheme the file is
    // for, and choosing a scheme puts Shift on sprint, Space on jump and Ctrl on crouch in it: the button, its Classic keys, its Standard keys
    static readonly string[][] VodkaSchemeKeys = {
        new[] { "A", "Shift, Enter", "Space, Enter" }, new[] { "B", "R, Backspace", "Ctrl, R, Backspace" }, new[] { "X", "Space, X", "X" }, new[] { "LS", "Ctrl", "Shift" } };
    static readonly Dictionary<string, string> VodkaStdLabels = new Dictionary<string, string> {
        { "A", "Прыжок / выбор (A)" }, { "X", "Ближний бой (X)" }, { "LS", "Бег (L3)" }, { "B", "Присесть / перезарядка (B)" } };
    static bool KeyIn(string v, string k) {
        if (v == null) return false;
        foreach (var part in v.Split('|')[0].Split(',')) if (part.Trim().Equals(k, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    // the scheme the file is for: the launcher's own comment line when there is one (written on a choice or a reset), else a guess from the
    // keys: Standard when L3 has Shift, or A has Space without Shift
    const string SchemeMark = "# Kara Launcher: pad scheme =";
    static bool VodkaStd(string[] lines, string[] defs) {
        foreach (var line in lines) { var t = line.Trim(); if (t.StartsWith(SchemeMark, StringComparison.OrdinalIgnoreCase)) return t.Substring(SchemeMark.Length).Trim().StartsWith("Standard", StringComparison.OrdinalIgnoreCase); }
        string a = IniGet(lines, "A") ?? IniGet(defs, "A"), ls = IniGet(lines, "LS") ?? IniGet(defs, "LS");
        return KeyIn(ls, "Shift") || KeyIn(a, "Space") && !KeyIn(a, "Shift");
    }
    static void SetSchemeMark(string path, bool std) {
        var lines = new List<string>(File.ReadAllLines(path));
        lines.RemoveAll(l => l.Trim().StartsWith(SchemeMark, StringComparison.OrdinalIgnoreCase));
        int at = 0; while (at < lines.Count && lines[at].TrimStart().StartsWith("#")) at++;  // after the file's own header
        lines.Insert(at, SchemeMark + " " + (std ? "Standard" : "Classic"));
        string tmp = path + ".tmp";
        File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
        File.Replace(tmp, path, null);
    }
    static bool HasSchemeMark(string path) {
        foreach (var l in File.ReadAllLines(path)) if (l.Trim().StartsWith(SchemeMark, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    // a scheme's four buttons and its comment line in one write, over the file's lines or over start (a reset): a failure leaves the old file
    static void WriteVodkaScheme(string path, bool std, string[] start) {
        var lines = new List<string>(start ?? File.ReadAllLines(path));
        foreach (var r in VodkaSchemeKeys) {
            bool done = false;  // as IniSet: the first line of the key takes the value and later ones go
            for (int i = 0; i < lines.Count; i++) {
                var t = lines[i].Trim(); if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                int eq = t.IndexOf('='); if (eq <= 0 || !string.Equals(t.Substring(0, eq).Trim(), r[0], StringComparison.OrdinalIgnoreCase)) continue;
                if (!done) { lines[i] = r[0] + " = " + (std ? r[2] : r[1]); done = true; } else { lines.RemoveAt(i); i--; }
            }
            if (!done) lines.Add(r[0] + " = " + (std ? r[2] : r[1]));
        }
        lines.RemoveAll(l => l.Trim().StartsWith(SchemeMark, StringComparison.OrdinalIgnoreCase));
        int at = 0; while (at < lines.Count && lines[at].TrimStart().StartsWith("#")) at++;
        lines.Insert(at, SchemeMark + " " + (std ? "Standard" : "Classic"));
        string tmp = path + ".tmp";
        File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }
    static string VodkaLabel(string key, string label, bool std) { string l; return std && VodkaStdLabels.TryGetValue(key, out l) ? l : label; }
    void ApplyVodkaScheme() {
        string p = BindPath(larpDir); if (p == null || !IsVodka(larpDir)) return;
        bool std = cScheme.SelectedIndex == 1;
        try {
            EnsureBindFile(larpDir);
            File.Copy(p, p + ".bak", true);
            WriteVodkaScheme(p, std, null);
            BuildBindRows();
            status.Text = "Схема «" + (std ? "Стандартная" : "Классическая") + "»: Shift — бег, пробел — прыжок, Ctrl — присесть. В игре должна стоять та же схема: Пауза → Настройки → Управление. Прежний файл — " + Path.GetFileName(p) + ".bak";
            bindCard.Desc = status.Text; bindCard.Invalidate();
        } catch (Exception ex) {
            try { BuildBindRows(); } catch { }  // the select shows the file's scheme again
            status.Text = "Схема не записана: " + ex.Message; bindCard.Desc = status.Text; bindCard.Invalidate();
        }
    }
    // Bandaid 1.0.7's actions with their default keys (binds.rs ACTIONS: the owner's keymap, used where controls.ini has no line)
    static readonly string[][] BandaidRows = {
        new[] { "move_up", "Вперёд", "W" }, new[] { "move_down", "Назад", "S" }, new[] { "move_left", "Влево", "A" }, new[] { "move_right", "Вправо", "D" },
        new[] { "sprint", "Бег", "Shift" }, new[] { "jump", "Прыжок", "Space" }, new[] { "crouch", "Присесть", "Ctrl" }, new[] { "walk", "Шаг (удерживать)", "none" },
        new[] { "shoot", "Стрельба", "Mouse1" }, new[] { "aim", "Прицел", "Mouse2" }, new[] { "reload", "Перезарядка", "R" }, new[] { "melee", "Ближний бой", "V" },
        new[] { "cover", "Укрытие", "Q" }, new[] { "weapon_wheel", "Колесо оружия", "Tab, Mouse4" }, new[] { "enter_vehicle", "Сесть в транспорт", "F" }, new[] { "look_behind", "Взгляд назад", "Mouse3" },
        new[] { "map", "Карта", "M" }, new[] { "menu", "Пауза", "Esc" }, new[] { "phone", "Телефон", "Y" }, new[] { "focus", "Фокус", "T" },
        new[] { "partner_menu", "Меню напарника", "B" }, new[] { "detonate", "Взрыватель", "J" }, new[] { "radio", "Радио", "Period, Slash" }, new[] { "interact", "Взаимодействие", "none" },
        new[] { "headlights", "Фары", "L" }, new[] { "horn", "Гудок", "H" }, new[] { "car_mode", "Езда: W/S — газ и тормоз", "CapsLock" }, new[] { "rest", "Отдых", "Z" },
        new[] { "confirm", "Меню: выбрать", "Enter" }, new[] { "cancel", "Меню: назад", "Backspace" }
    };    string BindPath(string dir) { return IsVodka(dir) ? Path.Combine(dir, "bindings.ini") : IsBandaid(dir) ? Path.Combine(dir, "controls.ini") : null; }
    const string BandaidBindHeader = "; Bandaid controls.ini (Kara Launcher): action = keys, several keys by commas, none for none.\r\n; An action without a line keeps Bandaid's default keys. In game: F10 -> Controls.\r\n";
    void EnsureBindFile(string dir) {
        string p = BindPath(dir); if (p == null || File.Exists(p)) return;
        File.WriteAllText(p, IsVodka(dir) ? VodkaDefaultBindings : BandaidBindHeader, new UTF8Encoding(false));
    }
    // Bandaid's other names of an action (binds.rs ACTIONS): it adds up the keys of every name of an action
    static readonly Dictionary<string, string[]> BandaidAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) {
        { "menu", new[] { "pause", "start" } }, { "map", new[] { "view" } }, { "weapon_wheel", new[] { "weapon_menu" } }, { "phone", new[] { "waink" } },
        { "sprint", new[] { "run" } }, { "move_up", new[] { "move_forward" } }, { "move_down", new[] { "move_back" } }, { "enter_vehicle", new[] { "enter_exit" } },
        { "aim", new[] { "aim_key" } }, { "shoot", new[] { "shoot_key" } }, { "car_mode", new[] { "drive_mode" } }, { "confirm", new[] { "select" } }, { "cancel", new[] { "back" } }
    };
    static string[] BandaidAliasesOf(string key) { string[] a; return BandaidAliases.TryGetValue(key, out a) ? a : new string[0]; }
    // an action's keys as Bandaid reads them: its own line's and its other names' lines' together, the first "| mode" kept
    static string BandaidGet(string[] lines, string key) {
        var raw = new List<string>();
        var names = new List<string> { key }; names.AddRange(BandaidAliasesOf(key));
        foreach (var n in names) { string v = IniGet(lines, n); if (v != null) raw.Add(v); }
        if (raw.Count <= 1) return raw.Count == 0 ? null : raw[0];
        var keys = new List<string>(); string mode = null;
        foreach (var v in raw) {
            int bar = v.IndexOf('|'); if (bar >= 0 && mode == null) mode = v.Substring(bar);
            foreach (var part in (bar >= 0 ? v.Substring(0, bar) : v).Split(',')) {
                string k = part.Trim(); if (k.Length == 0 || k.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                if (!keys.Exists(x => x.Equals(k, StringComparison.OrdinalIgnoreCase))) keys.Add(k);
            }
        }
        string all = keys.Count == 0 ? "none" : string.Join(", ", keys.ToArray());
        return mode == null ? all : all + " " + mode;
    }
    static string IniGet(string[] lines, string key) {
        string found = null;  // the last line of the key, as Bandaid reads it
        foreach (var line in lines) {
            var t = line.Trim(); if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
            int eq = t.IndexOf('='); if (eq <= 0) continue;
            if (string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) found = t.Substring(eq + 1).Trim();
        }
        return found;
    }
    // the lines of the names in drop go too (Bandaid's other names of the action: their keys would still press it)
    static void IniSet(string path, string key, string value, params string[] drop) {
        var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
        bool done = false;  // the first line of the key takes the value and later ones go: Bandaid reads the last, VODKA adds them up
        for (int i = 0; i < lines.Count; i++) {
            var t = lines[i].Trim(); if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
            int eq = t.IndexOf('='); if (eq <= 0) continue;
            string name = t.Substring(0, eq).Trim();
            if (Array.Exists(drop, d => string.Equals(name, d, StringComparison.OrdinalIgnoreCase))) { lines.RemoveAt(i); i--; continue; }
            if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase)) continue;
            if (!done) { lines[i] = key + " = " + value; done = true; } else { lines.RemoveAt(i); i--; }
        }
        if (!done) lines.Add(key + " = " + value);
        string tmp = path + ".tmp";  // whole beside it, then in its place: a full disk or a crash leaves the old file
        File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }
    // before a start: the page's mouse settings into the build's file, and the file's path to the build
    void ApplyControls(string dir, Dictionary<string, string> env) {
        string p = BindPath(dir); if (p == null) return;
        try {
            EnsureBindFile(dir);
            if (IsVodka(dir)) {
                env["LARP_MNK_BINDINGS"] = p;
                if (cInput.SelectedIndex == 0) env["LARP_MNK"] = "0";
            } else {
                env["LARP_CONTROLS_INI"] = p;
            }
        } catch (Exception ex) { status.Text = "Не удалось записать раскладку: " + ex.Message; }
    }
    int Sc(int v) { return scaledUp ? (int)Math.Round(v * UI.S) : v; }
    void BuildControlsPage(Page cp) {
        cp.Header("Управление", "Клавиатура и мышь в VODKA и Bandaid. Всё это меняется и прямо в игре: F10 → Controls.");
        SettingCard(cp, 24, 82, "Ввод", "Чем управлять игрой", cInput); SettingCard(cp, 534, 82, "Чувствительность мыши", "Обзор мышью", cSens);
        SettingCard(cp, 24, 182, "Инверсия по вертикали", "Мышь вверх — камера вниз", cInvY); SettingCard(cp, 534, 182, "Езда с клавиатуры", "W / S за рулём — газ и тормоз", cKbDrive);
        bindCard = new Card { Location = new Point(24, 282), Size = new Size(996, 380), Title = "Клавиши", Desc = "" }; cp.Controls.Add(bindCard);
        cScheme = new DarkSelect(new[] { "Схема: Классическая", "Схема: Стандартная" }) { Location = new Point(996 - 280 - 18, 22), Size = new Size(280, 36), BackColor = UI.Card };
        cScheme.SelectedIndexChanged += (s, e) => { if (ctlReady && !applyingCtl) ApplyVodkaScheme(); };
        new ToolTip { InitialDelay = 300, AutoPopDelay = 30000 }.SetToolTip(cScheme, "Схема геймпада в игре: Пауза → Настройки → Управление. Выбери ту же, что в игре:\nлаунчер переставит клавиши так, что Shift — бег, пробел — прыжок, Ctrl — присесть.\nVODKA рассчитана на «Классическую» — она стоит в игре по умолчанию в новой игре.");
        bindCard.Controls.Add(cScheme);
        bindPanel = new Panel { Location = new Point(16, 76), Size = new Size(964, 240), AutoScroll = true, BackColor = UI.Card }; bindCard.Controls.Add(bindPanel);
        bindPanel.HandleCreated += (s, e) => { try { SetWindowTheme(bindPanel.Handle, "DarkMode_Explorer", null); } catch { } };  // a dark scroll bar (Windows 10 1809+)
        foreach (var c in new[] { cSens, cInvY, cKbDrive }) c.SelectedIndexChanged += (s, e) => { if (ctlReady && !applyingCtl) WriteMouseSettings(); };
        var open = bindOpen = new GlowButton { Text = "Открыть файл раскладки", Glyph = "\uE8E5", Primary = false, Font = UI.F(9.5f, FontStyle.Bold), Location = new Point(16, 324), Size = new Size(250, 44), BackColor = UI.Card };
        open.Click += (s, e) => { string p = BindPath(larpDir); if (p == null) return; try { EnsureBindFile(larpDir); Process.Start("notepad.exe", "\"" + p + "\""); } catch (Exception ex) { status.Text = ex.Message; } };
        bindCard.Controls.Add(open);
        var reset = bindReset = new GlowButton { Text = "Сбросить клавиши", Glyph = "\uE777", Primary = false, Font = UI.F(9.5f, FontStyle.Bold), Location = new Point(282, 324), Size = new Size(220, 44), BackColor = UI.Card };
        reset.Click += (s, e) => {
            string p = BindPath(larpDir); if (p == null) return;
            if (MessageBox.Show(this, "Вернуть клавиши " + VerName(larpDir) + " к раскладке по умолчанию?", "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { if (File.Exists(p)) File.Copy(p, p + ".bak", true); if (IsVodka(larpDir)) WriteVodkaScheme(p, cScheme.SelectedIndex == 1, VodkaDefaultBindings.Split(new[] { "\r\n" }, StringSplitOptions.None)); else File.WriteAllText(p, BandaidBindHeader, new UTF8Encoding(false)); BuildBindRows(); status.Text = "Клавиши сброшены, прежний файл — " + Path.GetFileName(p) + ".bak"; } catch (Exception ex) { status.Text = ex.Message; }
        };
        bindCard.Controls.Add(reset);
        BuildBindRows();
    }    void BuildBindRows() {
        if (bindPanel == null) return;
        bindPanel.SuspendLayout();
        while (bindPanel.Controls.Count > 0) { var c = bindPanel.Controls[0]; bindPanel.Controls.RemoveAt(0); c.Dispose(); }
        string dir = larpDir, p = BindPath(dir);
        foreach (Control c in new Control[] { cSens, cInvY, cKbDrive, bindOpen, bindReset }) if (c != null) { c.Enabled = p != null; c.Invalidate(); }  // nothing to set for Larp or without a build
        if (p == null) {
            bindCard.Title = "Клавиши"; bindCard.TextRight = 0; if (cScheme != null) cScheme.Visible = false;
            bindCard.Desc = "Переназначать клавиши можно в VODKA и Bandaid: выбери одну из них на главной или поставь на странице «Сборка».";
            bindCard.Invalidate(); bindPanel.ResumeLayout(); return;
        }
        bool vd = IsVodka(dir); var rows = vd ? VodkaRows : BandaidRows;
        string[] defs = VodkaDefaultBindings.Split(new[] { "\r\n" }, StringSplitOptions.None);
        string[] lines;
        try { lines = File.Exists(p) ? File.ReadAllLines(p) : (vd ? defs : new string[0]); } catch { lines = vd ? defs : new string[0]; }
        bool std = vd && VodkaStd(lines, defs);
        // the file's own mouse settings show on the page: they may have changed in game (F10 -> Controls)
        applyingCtl = true;
        try {
            string sv = IniGet(lines, vd ? "Sensitivity" : "sensitivity"), iv = IniGet(lines, vd ? "InvertY" : "invert_y"), kv = IniGet(lines, vd ? "KeyboardDriving" : "keyboard_driving");
            double sf;  // what is not in the file is the build's default: 1x, not inverted, W / S drive
            if (cScheme != null) { cScheme.Visible = vd; if (vd) cScheme.SelectedIndex = std ? 1 : 0; } bindCard.TextRight = vd ? 280 + 24 : 0;
            cSens.SelectedIndex = 2; cInvY.SelectedIndex = 0; cKbDrive.SelectedIndex = 0;
            if (sv != null && double.TryParse(sv, NumberStyles.Float, CultureInfo.InvariantCulture, out sf)) {
                if (vd) sf /= 0.135;
                int best = 0; for (int k = 1; k < SensF.Length; k++) if (Math.Abs(double.Parse(SensF[k], CultureInfo.InvariantCulture) - sf) < Math.Abs(double.Parse(SensF[best], CultureInfo.InvariantCulture) - sf)) best = k;
                cSens.SelectedIndex = best;
            }
            if (iv != null) cInvY.SelectedIndex = iv == "1" || iv.Equals("true", StringComparison.OrdinalIgnoreCase) || iv.Equals("on", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            if (kv != null) cKbDrive.SelectedIndex = kv == "0" || kv.Equals("false", StringComparison.OrdinalIgnoreCase) || kv.Equals("off", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        } finally { applyingCtl = false; }        bindCard.Title = "Клавиши · " + VerName(dir);
        bindCard.Desc = "Клик по клавише — назначить другую, «Без клавиши» в окне выбора — убрать. Файл: " + p;
        bindCard.Invalidate();
        for (int i = 0; i < rows.Length; i++) {
            string key = rows[i][0], label = vd ? VodkaLabel(key, rows[i][1], std) : rows[i][1];
            string val = vd ? IniGet(lines, key) : BandaidGet(lines, key);
            if (val == null) val = vd ? (IniGet(defs, key) ?? "none") : rows[i][2];
            int x = (i % 2) * 476, y = (i / 2) * 40;
            var lb = new Label { Text = label, Font = UI.LF(9.5f), ForeColor = UI.Soft, BackColor = UI.Card, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(Sc(x + 4), Sc(y + 2)), Size = new Size(Sc(236), Sc(34)) };
            var bt = new Button { Text = KeyText(val), Font = UI.LF(9.5f, FontStyle.Bold), ForeColor = UI.Fg, BackColor = UI.Card2, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Location = new Point(Sc(x + 244), Sc(y + 2)), Size = new Size(Sc(200), Sc(34)), TabStop = false };
            bt.FlatAppearance.BorderColor = UI.Line2; bt.FlatAppearance.MouseOverBackColor = UI.Line; bt.FlatAppearance.MouseDownBackColor = UI.Line2;
            bt.Click += (s, e) => Rebind((Button)s, key, label);
            bindPanel.Controls.Add(lb); bindPanel.Controls.Add(bt);
        }
        bindPanel.ResumeLayout();
    }
    void Rebind(Button bt, string key, string label) {
        string dir = larpDir, p = BindPath(dir); if (p == null) return;
        using (var kc = new KeyCapture(label)) {
            if (kc.ShowDialog(this) != DialogResult.OK || kc.Result == null) return;
            if (dir != larpDir || bt.IsDisposed) return;  // the build changed while the dialog was open (an install finished): nothing to write
            try {
                EnsureBindFile(larpDir);
                string val = kc.Result; bool vd = IsVodka(larpDir);
                if (vd && cScheme != null && !HasSchemeMark(p)) SetSchemeMark(p, cScheme.SelectedIndex == 1);  // the scheme the page shows stays when a key changes
                if (!vd && val != "none") { string was = BandaidGet(File.ReadAllLines(p), key); int bar = was == null ? -1 : was.IndexOf('|'); if (bar >= 0) val += " " + was.Substring(bar); }  // Bandaid's "| tap" and the like stay
                IniSet(p, key, val, vd ? new string[0] : BandaidAliasesOf(key)); bt.Text = KeyText(val);
                string clash = Clash(p, vd, key, kc.Result);
                status.Text = !vd && val == "none" && (key == "shoot" || key == "aim") ? label + ": в Bandaid прицел и выстрел всё равно остаются на кнопках мыши."
                    : clash != null ? label + ": " + kc.Result + ". Эта клавиша уже стоит на " + clash + " — в игре сработает и то, и то."
                    : label + ": " + kc.Result + " (" + Path.GetFileName(p) + ")";
                bindCard.Desc = status.Text; bindCard.Invalidate();  // said on this page too: the status line is on the home page
            }
            catch (Exception ex) { status.Text = "Не удалось записать: " + ex.Message; }
        }
    }    // the page's mouse settings into the selected build's file at once
    void WriteMouseSettings() {
        string p = BindPath(larpDir); if (p == null) return;
        try {
            EnsureBindFile(larpDir);
            double f = double.Parse(SensF[cSens.SelectedIndex], CultureInfo.InvariantCulture);
            if (IsVodka(larpDir)) {
                IniSet(p, "Sensitivity", (0.135 * f).ToString("0.####", CultureInfo.InvariantCulture));
                IniSet(p, "InvertY", cInvY.SelectedIndex == 1 ? "1" : "0");
                IniSet(p, "KeyboardDriving", cKbDrive.SelectedIndex == 0 ? "1" : "0");
            } else {
                IniSet(p, "sensitivity", f.ToString("0.##", CultureInfo.InvariantCulture));
                IniSet(p, "invert_y", cInvY.SelectedIndex == 1 ? "1" : "0");
                IniSet(p, "keyboard_driving", cKbDrive.SelectedIndex == 0 ? "1" : "0");
            }
            status.Text = "Мышь: записано в " + Path.GetFileName(p) + ".";
        } catch (Exception ex) { status.Text = "Не удалось записать раскладку: " + ex.Message; }
    }    static readonly Dictionary<string, string> KeyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        { "Mouse1", "ЛКМ" }, { "Mouse2", "ПКМ" }, { "Mouse3", "Колесо (клик)" }, { "Mouse4", "Мышь 4" }, { "Mouse5", "Мышь 5" }, { "WheelUp", "Колесо ↑" }, { "WheelDown", "Колесо ↓" },
        { "Period", "." }, { "Comma", "," }, { "Slash", "/" }, { "Backslash", "\\" }, { "Semicolon", ";" }, { "Apostrophe", "'" }, { "Minus", "-" }, { "Equals", "=" },
        { "LeftBracket", "[" }, { "RightBracket", "]" }, { "LBracket", "[" }, { "RBracket", "]" }, { "Quote", "'" }, { "Grave", "`" }, { "Space", "Пробел" }, { "Escape", "Esc" }, { "Return", "Enter" }, { "Back", "Backspace" } };
    // what a key button shows: the file's names in plain words (ЛКМ, «.», Пробел); the file itself keeps its own names
    static string KeyText(string v) {
        if (v == null || v.Trim().Length == 0 || v.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return "—";
        var parts = new List<string>();
        foreach (var raw in v.Split(',')) {
            string t = raw.Trim(), tail = ""; int bar = t.IndexOf('|'); if (bar >= 0) { tail = " " + t.Substring(bar).Trim(); t = t.Substring(0, bar).Trim(); }
            if (t.Length == 0) continue; string n; parts.Add((KeyNames.TryGetValue(t, out n) ? n : t) + tail);
        }
        return parts.Count == 0 ? "—" : string.Join(", ", parts);
    }
    // the other actions of the page the key already presses: VODKA presses all of them; Bandaid takes a key bound in the
    // file off the defaults by itself, so there only the file's own lines count
    string Clash(string p, bool vd, string key, string k) {
        if (k == null || k == "none") return null;
        string[] now; try { now = File.ReadAllLines(p); } catch { return null; }
        string[] defs = VodkaDefaultBindings.Split(new[] { "\r\n" }, StringSplitOptions.None);
        var hit = new List<string>();
        bool std = vd && VodkaStd(now, defs);
        foreach (var row in vd ? VodkaRows : BandaidRows) {
            if (row[0] == key) continue;
            string v = vd ? IniGet(now, row[0]) : BandaidGet(now, row[0]); if (v == null && vd) v = IniGet(defs, row[0]); if (v == null) continue;
            foreach (var part in v.Split('|')[0].Split(',')) if (part.Trim().Equals(k, StringComparison.OrdinalIgnoreCase)) { hit.Add("«" + (vd ? VodkaLabel(row[0], row[1], std) : row[1]) + "»"); break; }
        }
        return hit.Count == 0 ? null : string.Join(", ", hit.ToArray());
    }    // ---- the launcher updating itself from its GitHub releases, the way Telegram does: the new version is downloaded and its SHA-256
    // checked in the background, then «Обновить» in the title bar swaps it in and restarts at once (the zip's exe in place of its own;
    // installed from the .msi, the next .msi). No question pops up: the button waits until it is pressed ----
    UpdatePill updBtn; ToolTip updTip; Timer updTimer;
    string updVersion, updReady; bool updMsi, updChecking;  // updReady: the unpacked release folder, or the checked .msi
    public string UpdatedFrom, UpdateFailed; public bool AutoUpdate;
    class LauncherRelease { public string Ver, ZipUrl, ZipSha, MsiUrl, MsiSha; }
    static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
    static string GetText(string url) {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "KaraLauncher/" + LauncherVersion; req.Timeout = 15000; req.AllowAutoRedirect = true;
        using (var resp = req.GetResponse()) using (var rd = new StreamReader(resp.GetResponseStream())) return rd.ReadToEnd();
    }
    void CheckLauncherUpdate() {
        string self = Path.GetFileName(Application.ExecutablePath), own = Path.Combine(homeDir, "KaraLauncher.exe");
        if ((self.Equals("KaraLauncher.new.exe", StringComparison.OrdinalIgnoreCase) || self.Equals("KaraLauncher.old.exe", StringComparison.OrdinalIgnoreCase)) && !File.Exists(own)) {
            try { File.Copy(Application.ExecutablePath, own, false); } catch { }  // an update stopped between its two renames: the launcher's name back, from the copy that runs
        } else { try { File.Delete(Path.Combine(homeDir, "KaraLauncher.old.exe")); } catch { } }
        CleanUpdateDownloads();
        StartUpdateCheck();
        if (updTimer == null) { updTimer = new Timer { Interval = 3 * 60 * 60 * 1000 }; updTimer.Tick += (s, e) => StartUpdateCheck(); updTimer.Start(); }  // left open for days, it still finds the next one
    }
    void StartUpdateCheck() {
        if (updChecking || IsDisposed) return;
        updChecking = true;
        bool asked = AutoUpdate, msi = InstalledByMsi(); string haveVer = updVersion, haveReady = updReady;
        var th = new System.Threading.Thread(() => {
            string said = null, ready = null; LauncherRelease rel = null;
            for (int attempt = 1; ; attempt++) {  // --update tries three times, 10 s apart: a network that comes up late
                try {
                    rel = LatestRelease(msi, out said);
                    if (rel != null) ready = rel.Ver == haveVer && haveReady != null && (File.Exists(haveReady) || Directory.Exists(haveReady)) ? haveReady : PrepareUpdate(rel, msi);
                    break;
                } catch (Exception ex) { rel = null; ready = null; said = "Не удалось проверить обновление лончера: " + ex.Message; if (!asked || attempt >= 3) break; System.Threading.Thread.Sleep(10000); }
            }
            try {
                BeginInvoke((Action)(() => {
                    updChecking = false;
                    if (rel != null && ready != null) UpdateReady(rel.Ver, ready, ready.EndsWith(".msi", StringComparison.OrdinalIgnoreCase));
                    else if (asked && said != null) status.Text = said;
                }));
            } catch { }
        });
        th.IsBackground = true; th.Start();
    }
    // the latest release when it is newer and has this release's package with a checksum; else null, and said tells why
    LauncherRelease LatestRelease(bool msi, out string said) {
        said = null;
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        var rel = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(GetText("https://api.github.com/repos/" + Repo + "/releases/latest")) as Dictionary<string, object>;
        string tag = Str(rel, "tag_name").TrimStart('v', 'V');
        Version have = new Version(LauncherVersion), got;
        if (!Version.TryParse(tag, out got) || got <= have) { said = "Обновлений нет: Kara Launcher " + LauncherVersion + " — последняя версия."; return null; }
        var r = new LauncherRelease { Ver = tag };
        string sums = null, zipName = "KaraLauncher-" + tag + ".zip", msiName = "KaraLauncher-" + tag + ".msi";
        object assetsObj; rel.TryGetValue("assets", out assetsObj);
        var assets = assetsObj as System.Collections.IEnumerable;
        if (assets != null) foreach (var o in assets) {
            var a = o as Dictionary<string, object>; string name = Str(a, "name");
            if (name == "SHA256SUMS.txt") sums = Str(a, "browser_download_url");
            bool zip = string.Equals(name, zipName, StringComparison.OrdinalIgnoreCase), isMsi = string.Equals(name, msiName, StringComparison.OrdinalIgnoreCase);
            if (!zip && !isMsi) continue;  // this release's own packages only
            var dm = Regex.Match(Str(a, "digest"), "^sha256:([0-9a-fA-F]{64})$"); string dg = dm.Success ? dm.Groups[1].Value.ToLowerInvariant() : null;
            if (zip) { r.ZipUrl = Str(a, "browser_download_url"); r.ZipSha = dg; } else { r.MsiUrl = Str(a, "browser_download_url"); r.MsiSha = dg; }
        }
        if (((r.ZipUrl != null && r.ZipSha == null) || (r.MsiUrl != null && r.MsiSha == null)) && sums != null) {
            string text = GetText(sums);
            var m = Regex.Match(text, @"(?im)^([0-9a-f]{64})\s+\*?" + Regex.Escape(zipName) + @"\s*$"); if (r.ZipUrl != null && r.ZipSha == null && m.Success) r.ZipSha = m.Groups[1].Value.ToLowerInvariant();
            m = Regex.Match(text, @"(?im)^([0-9a-f]{64})\s+\*?" + Regex.Escape(msiName) + @"\s*$"); if (r.MsiUrl != null && r.MsiSha == null && m.Success) r.MsiSha = m.Groups[1].Value.ToLowerInvariant();
        }
        if (r.ZipSha == null) r.ZipUrl = null;
        if (r.MsiSha == null) r.MsiUrl = null;
        if (r.ZipUrl == null && !(r.MsiUrl != null && msi)) { said = "Kara Launcher " + tag + " вышел без пакета с контрольной суммой: вслепую не ставлю."; return null; }  // nothing is installed blind
        return r;
    }
    // the release's package in downloads\, checked, the zip unpacked: the button appears only when all this is done
    string PrepareUpdate(LauncherRelease r, bool msi) {
        string dl = Path.Combine(homeDir, "downloads"); Directory.CreateDirectory(dl);
        if (msi && r.MsiUrl != null) { string m = Path.Combine(dl, "KaraLauncher-" + r.Ver + ".msi"); Grab(r.MsiUrl, m, r.MsiSha); return m; }
        string zip = Path.Combine(dl, "KaraLauncher-" + r.Ver + ".zip"); Grab(r.ZipUrl, zip, r.ZipSha);
        string x = Path.Combine(dl, "KaraLauncher-" + r.Ver); if (Directory.Exists(x)) Directory.Delete(x, true);
        ZipFile.ExtractToDirectory(zip, x);
        string root = File.Exists(Path.Combine(x, @"KaraLauncher\KaraLauncher.exe")) ? Path.Combine(x, "KaraLauncher") : x;
        if (!File.Exists(Path.Combine(root, "KaraLauncher.exe"))) throw new Exception("в архиве нет KaraLauncher.exe");
        return root;
    }
    // quiet, unlike a build's download: nothing in the status line while it runs
    static void Grab(string url, string path, string sha) {
        if (File.Exists(path) && Sha256(path) == sha) return;
        string part = path + ".part";
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "KaraLauncher/" + LauncherVersion; req.AllowAutoRedirect = true; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
        using (var resp = req.GetResponse()) using (var src = resp.GetResponseStream()) using (var dst = File.Create(part)) src.CopyTo(dst);
        string h = Sha256(part);
        if (h != sha) { try { File.Delete(part); } catch { } throw new Exception("контрольная сумма нового Kara Launcher не совпала (" + h.Substring(0, 12) + "…), файл удалён"); }
        if (File.Exists(path)) File.Delete(path);
        File.Move(part, path);
    }
    // put here by the .msi: its registry value names this folder (a portable copy elsewhere updates itself as before)
    bool InstalledByMsi() {
        try {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Kara Launcher")) {
                string d = k == null ? null : Convert.ToString(k.GetValue("InstallDir"));
                return !string.IsNullOrEmpty(d) && string.Equals(Path.GetFullPath(d).TrimEnd('\\'), Path.GetFullPath(homeDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
        } catch { return false; }
    }
    void UpdateReady(string ver, string ready, bool msi) {
        bool fresh = ver != updVersion;
        updVersion = ver; updReady = ready; updMsi = msi;
        if (updTip == null) updTip = new ToolTip { InitialDelay = 300 };
        updTip.SetToolTip(updBtn, "Kara Launcher " + ver + " уже скачан и проверен (у тебя " + LauncherVersion + ").\nНажми — лончер перезапустится новой версией. Сборки, сейвы и настройки останутся.");
        updBtn.Appear();
        if (AutoUpdate) { SelfUpdate(); return; }  // --update: at once
        if (fresh && !installing && !asking && DateTime.Now >= keepNoteUntil) status.Text = "Kara Launcher " + ver + " готов: нажми «Обновить» вверху справа.";
    }
    void SelfUpdate() {
        if (updReady == null || updBtn.Busy) return;
        if (installing) { ShowPage(0); status.Text = "Дождись конца установки сборки, потом «Обновить»."; return; }
        if (GameRunning()) { ShowPage(0); status.Text = "Сначала закрой игру, потом «Обновить»."; return; }
        if (!File.Exists(updReady) && !Directory.Exists(updReady)) {  // someone cleaned downloads\: fetch it again, the button comes back when it is ready
            updReady = null; updBtn.Visible = false; ShowPage(0); status.Text = "Обновление пропало из папки downloads — скачиваю заново…"; StartUpdateCheck(); return;
        }
        lock (healGate) { if (healCopying) { ShowPage(0); status.Text = "Секунду: лончер накладывает RT-фикс на сборку. Нажми ещё раз."; return; } installing = true; }  // not in the middle of the heal's copy
        updBtn.Busy = true; updBtn.Refresh(); SetInstallButtons(false);
        try {
            if (updMsi) ApplyMsi(updVersion, updReady); else ApplyZip(updVersion, updReady);
            try { File.WriteAllText(Path.Combine(Path.Combine(homeDir, "downloads"), "update-pending.txt"), updVersion); } catch { }  // checked by the next start
            Hide(); Application.Exit();  // the new launcher is starting: it waits for this one to let go of the folder
        } catch (Exception ex) {
            installing = false; SetInstallButtons(true); updBtn.Busy = false; updBtn.Invalidate();
            ShowPage(0); status.Text = "Обновление не удалось: " + ex.Message;
            MessageBox.Show(this, "Обновление лончера не удалось:\n\n" + ex.Message, "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    void ApplyZip(string ver, string root) {
        string fresh = Path.Combine(root, "KaraLauncher.exe");
        if (!File.Exists(fresh)) throw new Exception("в пакете нет KaraLauncher.exe");
        string exe = Application.ExecutablePath, old = Path.Combine(homeDir, "KaraLauncher.old.exe"), staged = Path.Combine(homeDir, "KaraLauncher.new.exe");
        File.Copy(fresh, staged, true);  // whole beside it first: then only two renames, each undone if the next fails
        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);  // a running program can be renamed, not overwritten
        try { File.Move(staged, exe); } catch { File.Move(old, exe); throw; }
        foreach (var f in Directory.GetFiles(root)) {
            string n = Path.GetFileName(f); if (n.Equals("KaraLauncher.exe", StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Copy(f, Path.Combine(homeDir, n), true); } catch { }
        }
        string fonts = Path.Combine(root, "fonts");
        if (Directory.Exists(fonts)) { Directory.CreateDirectory(Path.Combine(homeDir, "fonts")); foreach (var f in Directory.GetFiles(fonts)) { try { File.Copy(f, Path.Combine(Path.Combine(homeDir, "fonts"), Path.GetFileName(f)), true); } catch { } } }
        try { Process.Start(new ProcessStartInfo(exe, "--updated " + LauncherVersion) { UseShellExecute = false, WorkingDirectory = homeDir }); }
        catch { try { File.Move(exe, staged); File.Move(old, exe); } catch { } throw; }
    }
    // installed from the .msi: the next .msi upgrades it (Windows' list of programs shows the new version), then starts it.
    // A small PowerShell waits for this launcher to close, runs the installer with a progress bar only, and starts the launcher again
    void ApplyMsi(string ver, string msi) {
        string dl = Path.GetDirectoryName(msi), home = Path.GetFullPath(homeDir).TrimEnd('\\'), exe = Path.Combine(homeDir, "KaraLauncher.exe"), log = Path.Combine(dl, "KaraLauncher-" + ver + "-msi.log");  // INSTALLFOLDER without the last \ (it would escape the quote); the exe and its folder with it (D:\ at a drive's root)
        Func<string, string> q = t => "'" + t.Replace("'", "''") + "'";
        string ps = "$ErrorActionPreference='SilentlyContinue'; Wait-Process -Id " + Process.GetCurrentProcess().Id + " -Timeout 60; "
            + "$p = Start-Process -FilePath (Join-Path $env:WINDIR 'System32\\msiexec.exe') -ArgumentList @('/i', ('\"' + " + q(msi) + " + '\"'), '/passive', '/norestart', '/l*v', ('\"' + " + q(log) + " + '\"'), ('INSTALLFOLDER=\"' + " + q(home) + " + '\"')) -Wait -PassThru; "
            + "$c = $p.ExitCode; if ($c -eq 0 -or $c -eq 3010) { Start-Process -FilePath " + q(exe) + " -ArgumentList '--updated " + LauncherVersion + "' -WorkingDirectory " + q(homeDir) + " } "
            + "else { Start-Process -FilePath " + q(exe) + " -ArgumentList ('--update-failed ' + $c) -WorkingDirectory " + q(homeDir) + " }";
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(ps)));
        psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WorkingDirectory = dl;
        Process.Start(psi);
    }
    void AfterUpdate() {
        // an update that was started but did not arrive (the installer or its helper stopped by antivirus or a policy)
        string pend = Path.Combine(Path.Combine(homeDir, "downloads"), "update-pending.txt"), want = null;
        try { if (File.Exists(pend)) { want = File.ReadAllText(pend).Trim(); File.Delete(pend); } } catch { }
        if (want != null && UpdatedFrom == null && UpdateFailed == null && want != LauncherVersion) { keepNoteUntil = DateTime.Now.AddMinutes(2); status.Text = "Обновление до " + want + " не дошло до конца (его мог остановить антивирус), осталась версия " + LauncherVersion + ". Нажми «Обновить» ещё раз или скачай новую версию с GitHub."; return; }
        if (UpdateFailed != null) { keepNoteUntil = DateTime.Now.AddMinutes(2); status.Text = "Установщик не обновил Kara Launcher (код " + UpdateFailed + "), осталась версия " + LauncherVersion + ". Журнал установщика — в папке downloads."; return; }
        if (UpdatedFrom == null) return;
        status.Text = "Kara Launcher обновлён: " + UpdatedFrom + " → " + LauncherVersion + ".";
        var tm = new Timer { Interval = 3000 };
        tm.Tick += (s, e) => { tm.Stop(); tm.Dispose(); try { File.Delete(Path.Combine(homeDir, "KaraLauncher.old.exe")); } catch { } };
        tm.Start();
    }
    // what earlier updates left in downloads\: packages of this version or older (installer logs stay)
    void CleanUpdateDownloads() {
        try { File.Delete(Path.Combine(homeDir, "kara-launcher-skip.txt")); } catch { }  // 1.3.0 and older: "don't ask about this version"
        try {
            string dl = Path.Combine(homeDir, "downloads"); if (!Directory.Exists(dl)) return;
            var have = new Version(LauncherVersion);
            foreach (var p in Directory.GetFileSystemEntries(dl, "KaraLauncher-*")) {
                var m = Regex.Match(Path.GetFileName(p), @"^KaraLauncher-(\d+(?:\.\d+){1,3})(?:\.zip|\.msi)?(?:\.part)?$", RegexOptions.IgnoreCase);
                Version v; if (!m.Success || !Version.TryParse(m.Groups[1].Value, out v) || v > have) continue;
                try { if (Directory.Exists(p)) Directory.Delete(p, true); else File.Delete(p); } catch { }
            }
        } catch { }
    }
    static bool GameRunning() {
        foreach (var n in new[] { "vodka", "bandaid", "larp", "larp-kara" })
            foreach (var p in Process.GetProcessesByName(n)) {
                try { if (!p.HasExited) return true; } catch { return true; }  // one that has exited but whose teardown hangs in the driver no longer counts
            }
        return false;
    }
    // the title bar's «Обновить», shown once the new launcher is downloaded and checked: always in sight, whatever page is open
    class UpdatePill : Smooth {
        public bool Busy; readonly Anim inA; readonly Timer pulse = new Timer { Interval = 40 };
        protected override bool Fades { get { return true; } }
        public UpdatePill() {
            Cursor = Cursors.Hand; BackColor = UI.Bg; Visible = false; inA = new Anim(this, 380);
            pulse.Tick += (s, e) => { var f = FindForm(); if (Visible && !Busy && f != null && f.Visible && f.WindowState != FormWindowState.Minimized) Invalidate(); };
        }
        public void Appear() {
            if (Visible) { Invalidate(); return; }
            inA.Set(0); Visible = true; BringToFront(); inA.Go(1);
            if (!Anim.Off) pulse.Start();
        }
        protected override void Dispose(bool d) { if (d) pulse.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics; UI.Hq(g); g.Clear(BackColor); g.ScaleTransform(UI.S, UI.S);
            float hv = UI.Ease(hovA.V), iv = Anim.Off ? 1f : UI.Ease(inA.V);
            float breathe = Anim.Off || Busy ? 0f : (float)(0.5 + 0.5 * Math.Sin(Environment.TickCount / 1000.0 * Math.PI * 2 / 2.4));
            const float m = 4f;
            float h = LH - 2 * m, w = (LW - 2 * m) * (0.82f + 0.18f * iv);
            var r = new RectangleF((LW - w) / 2, m, w, h);
            for (int i = (int)m; i > 0; i--) {  // a soft glow that breathes, brighter under the mouse
                int ga = (int)((8f + 14f * breathe + 22f * hv) * (m - i + 1) / m * iv);
                using (var p = UI.Round(RectangleF.Inflate(r, i, i), h / 2 + i)) using (var b = new SolidBrush(Color.FromArgb(Math.Min(255, ga), UI.Accent))) g.FillPath(b, p);
            }
            int al = (int)(255 * iv);
            using (var p = UI.Round(r, h / 2)) {
                Color a = UI.Accent, b2 = UI.Accent2;
                if (Busy) { a = UI.Mix(a, UI.Card2, 0.45f); b2 = UI.Mix(b2, UI.Card2, 0.45f); }
                else if (down) { a = UI.Mix(a, Color.Black, 0.15f); b2 = UI.Mix(b2, Color.Black, 0.15f); }
                else { a = UI.Mix(a, Color.White, 0.14f * hv); b2 = UI.Mix(b2, Color.White, 0.14f * hv); }
                using (var lb = new LinearGradientBrush(r, Color.FromArgb(al, a), Color.FromArgb(al, b2), LinearGradientMode.Horizontal)) g.FillPath(lb, p);
                using (var hl = new LinearGradientBrush(r, Color.FromArgb((int)(55 * iv), Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Vertical)) g.FillPath(hl, p);
            }
            Color fg = Color.FromArgb(al, 20, 10, 18);
            string t = Busy ? "Обновляю…" : Text;
            using (var f = UI.F(9.5f, FontStyle.Bold)) using (var fi = UI.Icon(10.5f)) {
                float tw = g.MeasureString(t, f).Width, iw = 20f, x = r.X + (r.Width - iw - tw) / 2;
                UI.Text(g, "", fi, fg, new RectangleF(x, r.Y, iw, r.Height), StringAlignment.Center);
                UI.Text(g, t, f, fg, new RectangleF(x + iw, r.Y, tw + 4, r.Height));
            }
        }
    }
    // ---- the first run: the game's folder, the card, the first build; the exe's own place ----
    public bool AutoInstall;  // --install: no question before installing the newest VODKA
    static string gpuName = "GPU"; static bool gpuNvidia;
    static void DetectGpu() {
        try {
            using (var q = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController")) {
                string best = null;
                foreach (System.Management.ManagementObject o in q.Get()) {
                    string n = Convert.ToString(o["Name"]);
                    if (string.IsNullOrEmpty(n) || Regex.IsMatch(n, "Virtual|Basic|Parsec|Remote|Meta|Indirect", RegexOptions.IgnoreCase)) continue;
                    bool nv = n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (nv && !gpuNvidia) { gpuNvidia = true; best = n; } else if (best == null) best = n;
                }
                if (best != null) gpuName = Regex.Replace(best, @"^(NVIDIA\s+(GeForce\s+)?|AMD\s+|Intel\(R\)\s+)", "", RegexOptions.IgnoreCase).Trim();
            }
        } catch { }
        // the card's memory: the display adapters' class keys (WMI's AdapterRAM stops at 4 GB)
        try {
            using (var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) {
                if (cls != null) foreach (var sub in cls.GetSubKeyNames()) {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    try {
                        using (var k = cls.OpenSubKey(sub)) {
                            if (k == null) continue;
                            string desc = Convert.ToString(k.GetValue("DriverDesc"));
                            if (gpuNvidia && desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            object q = k.GetValue("HardwareInformation.qwMemorySize"); long bytes = q is long ? (long)q : 0;
                            if (bytes == 0) { object mm = k.GetValue("HardwareInformation.MemorySize"); if (mm is int) bytes = (uint)(int)mm; else if (mm is byte[] && ((byte[])mm).Length >= 4) bytes = BitConverter.ToUInt32((byte[])mm, 0); }
                            if (bytes / 1048576 > vramMb) vramMb = bytes / 1048576;
                        }
                    } catch { }
                }
            }
        } catch { }
    }
    // snapshots draw off screen and never take the focus from what the user is doing
    protected override bool ShowWithoutActivation { get { return snapshotting; } }
    bool GameOk() { return !string.IsNullOrEmpty(gameDir) && File.Exists(Path.Combine(gameDir, "game_scarlett_master.exe")); }
    void UpdateGameLabel() {
        if (gameLbl == null) return;
        gameLbl.Text = (GameOk() ? "Папка игры: " + gameDir : "Папка игры не выбрана: нажми «Папка игры…» и укажи папку дампа, где лежит game_scarlett_master.exe.")
            + "\nСейвы: " + dataDir + "   ·   Видеокарта: " + gpuName + (vramMb > 0 ? ", " + Math.Round(vramMb / 1024.0) + " ГБ" : "");
    }
    bool asking;  // a question of ours is open: an update found meanwhile waits for its button
    bool AskGameDir() {
        asking = true;
        try { return AskGameDirNow(); } finally { asking = false; }
    }
    bool AskGameDirNow() {
        using (var dlg = new OpenFileDialog { Title = "Укажи game_scarlett_master.exe в папке дампа игры", Filter = "Игра (game_scarlett_master.exe)|game_scarlett_master.exe", CheckFileExists = true, Multiselect = false, RestoreDirectory = true }) {
            if (GameOk()) dlg.InitialDirectory = gameDir;
            while (dlg.ShowDialog(this) == DialogResult.OK) {
                string p = Path.GetDirectoryName(dlg.FileName);
                if (File.Exists(Path.Combine(p, "game_scarlett_master.exe"))) {
                    gameDir = p; try { File.WriteAllText(Path.Combine(homeDir, "game-dir.txt"), p); } catch { }
                    UpdateGameLabel(); status.Text = "Папка игры: " + p; return true;
                }
                MessageBox.Show(this, "Нужен файл game_scarlett_master.exe из корневой папки дампа игры.", "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        return false;
    }
    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        if (snapshotting) return;
        BeginInvoke((Action)(() => {
            AfterUpdate();
            if (MoveOutOfDownloads()) return;
            CheckLauncherUpdate();  // whatever happens with the questions below
            if (!GameOk()) { status.Text = "Сначала укажи папку с игрой."; if (!AskGameDir()) { status.Text = "Не выбрана папка игры: страница «Сборка» → «Папка игры…»."; return; } }
            if (verDirs.Count == 0) OfferInstall();
        }));
    }
    // the portable exe started from Downloads or the desktop, nothing of it there yet: builds and saves take gigabytes next to it,
    // so it offers to copy itself into a folder of its own and start from there
    bool MoveOutOfDownloads() {
        if (legacy || verDirs.Count > 0 || File.Exists(Path.Combine(homeDir, "game-dir.txt")) || Directory.Exists(Path.Combine(homeDir, "builds")) || Directory.Exists(Path.Combine(homeDir, "data"))) return false;
        string here = homeDir.TrimEnd('\\'), prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var spots = new List<string> { Path.Combine(prof, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.GetTempPath().TrimEnd('\\') };
        try { using (var uk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders")) { string dlf = uk == null ? null : Convert.ToString(uk.GetValue("{374DE290-123F-4565-9164-39C4925E467B}")); if (!string.IsNullOrEmpty(dlf)) spots.Add(Environment.ExpandEnvironmentVariables(dlf)); } } catch { }  // «Загрузки» moved to another disk
        bool inTemp = here.StartsWith(Path.GetTempPath().TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);  // started right out of an archive
        if (!inTemp && !spots.Exists(x => !string.IsNullOrEmpty(x) && string.Equals(x.TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase))) return false;
        asking = true;
        try {
            if (MessageBox.Show(this, "Kara Launcher хранит рядом с собой сборки, кэш шейдеров и сейвы — это несколько гигабайт, а он запущен " + (inTemp ? "прямо из архива, из временной папки, которую архиватор потом удалит" : "из папки «" + Path.GetFileName(here) + "»") + ".\n\nВыбрать для лончера отдельную папку? Он скопирует себя туда и запустится оттуда (например, D:\\Games\\Kara Launcher).\n\n«Нет» — остаться здесь.", "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            using (var fb = new FolderBrowserDialog { Description = "Папка для Kara Launcher: здесь будут сборки, кэш шейдеров и сейвы", ShowNewFolderButton = true }) {
                if (fb.ShowDialog(this) != DialogResult.OK) return false;
                string to = fb.SelectedPath;
                if (string.Equals(to.TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase)) return false;
                if (Directory.GetFileSystemEntries(to).Length > 0 && !File.Exists(Path.Combine(to, "KaraLauncher.exe"))) to = Path.Combine(to, "Kara Launcher");
                Directory.CreateDirectory(to);
                string exe = Path.Combine(to, "KaraLauncher.exe");
                File.Copy(Application.ExecutablePath, exe, true);
                Process.Start(new ProcessStartInfo(exe, "--moved") { UseShellExecute = false, WorkingDirectory = to });
                Application.Exit(); return true;
            }
        } catch (Exception ex) { MessageBox.Show(this, "Не получилось перенести лончер: " + ex.Message + "\n\nОн останется здесь.", "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
        finally { asking = false; }
    }
    // no build yet: the newest VODKA, once its release list has come from GitHub
    bool offerPending;
    void OfferInstall() {
        if (installing) return;
        bool any = false; foreach (var pd in PortDef.All) { List<PortRelease> x; if (releases.TryGetValue(pd.Key, out x) && x.Count > 0) any = true; }
        if (!any) {
            offerPending = true;
            status.Text = fetching ? "Загружаю с GitHub список версий…" : "Нет связи с GitHub — проверь интернет. Лончер сам попробует ещё раз; сборку можно поставить и на странице «Сборка».";
            return;
        }
        offerPending = false;
        if (AutoInstall) { List<PortRelease> v; if (releases.TryGetValue("vodka", out v) && v.Count > 0) StartPortInstall(v[0], false); return; }
        PortRelease pick; asking = true;
        try { pick = PickFirstBuild(); } finally { asking = false; }
        if (pick != null) StartPortInstall(pick, false);
        else status.Text = "Сборку можно поставить потом: страница «Сборка».";
    }
    // the first run: the port and its version in one window, the newest VODKA preselected; null = later
    PortRelease PickFirstBuild() {
        float S = UI.S; Func<float, int> P = v => (int)Math.Round(v * S);
        var ports = new List<PortDef>(); foreach (var pd in PortDef.All) { List<PortRelease> x; if (releases.TryGetValue(pd.Key, out x) && x.Count > 0) ports.Add(pd); }
        PortRelease chosen = null;
        using (var f = new Form { FormBorderStyle = FormBorderStyle.None, BackColor = UI.Card, ForeColor = UI.Fg, ShowInTaskbar = false, KeyPreview = true, Text = "Kara Launcher" }) {
            int W = P(600), x0 = P(28), y = P(18), half = (W - 2 * x0 - P(12)) / 2;
            try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            f.Controls.Add(new Label { Text = "Kara Launcher", Font = UI.LF(8.5f), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = true, Location = new Point(x0, y) });
            y += P(28);
            f.Controls.Add(new Label { Text = "Что поставить?", Font = UI.LF(15f, FontStyle.Bold), ForeColor = UI.Fg, BackColor = UI.Card, AutoSize = true, Location = new Point(x0, y) });
            y += P(44);
            string intro = "Выбери порт и его версию. Лончер скачает официальный релиз с GitHub, сверит SHA-256 и поставит всё нужное" + (gpuNvidia ? ", а на NVIDIA — RT-фикс Kara" : "") + ". Потом останется нажать «Играть». Другие порты и версии можно добавить в любой момент на странице «Сборка».";
            var lf = UI.LF(10f); var isz = TextRenderer.MeasureText(intro, lf, new Size(W - 2 * x0, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
            f.Controls.Add(new Label { Text = intro, Font = lf, ForeColor = UI.Fg, BackColor = UI.Card, AutoSize = false, Size = new Size(W - 2 * x0, isz.Height + P(4)), Location = new Point(x0, y), UseMnemonic = false });
            y += isz.Height + P(20);
            f.Controls.Add(new Label { Text = "ПОРТ", Font = UI.LF(8f, FontStyle.Bold), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = true, Location = new Point(x0, y) });
            f.Controls.Add(new Label { Text = "ВЕРСИЯ", Font = UI.LF(8f, FontStyle.Bold), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = true, Location = new Point(x0 + half + P(12), y) });
            y += P(22);
            var names = new List<string>(); foreach (var pd in ports) names.Add(pd.Key == "vodka" ? pd.Name + "  · рекомендую" : pd.Name);
            var cp = new DarkSelect(names.ToArray()) { Location = new Point(x0, y), Size = new Size(half, P(38)), BackColor = UI.Card };
            var cv = new DarkSelect(new[] { "—" }) { Location = new Point(x0 + half + P(12), y), Size = new Size(half, P(38)), BackColor = UI.Card };
            f.Controls.Add(cp); f.Controls.Add(cv);
            y += P(50);
            var note = new Label { Text = "", Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = false, Size = new Size(W - 2 * x0, P(58)), Location = new Point(x0, y), UseMnemonic = false };
            f.Controls.Add(note);
            y += P(68);
            Func<PortDef> curPort = () => ports[Math.Max(0, Math.Min(ports.Count - 1, cp.SelectedIndex))];
            Func<PortRelease> curRel = () => { var l = releases[curPort().Key]; int i = cv.SelectedIndex; return i >= 0 && i < l.Count ? l[i] : null; };
            Action fillNote = () => {
                var r = curRel(); if (r == null) { note.Text = ""; return; }
                double mb = Math.Round(r.Size / 1048576.0) + (r.Port.Key == "vodka" ? 200 : 0);
                string what = r.Port.Key == "vodka" ? "Форк Larp от skuza: плавность, стабильная видеопамять, DLSS Frame Generation."
                    : r.Port.Key == "bandaid" ? "Форк Larp от dasidk: часть работы снята с процессора, больше FPS в городе." : "Исходный порт от larpcity.";
                note.Text = what + "\n" + r.Port.Name + " " + r.Ver + " от " + r.Date.ToLocalTime().ToString("d MMMM", new CultureInfo("ru-RU")) + ", около " + mb + " МБ" + (r.Port.Key == "vodka" ? " вместе с рантаймами" : "") + ".";
            };
            Action fillVers = () => {
                var l = releases[curPort().Key]; var items = new List<string>();
                for (int i = 0; i < l.Count; i++) items.Add(l[i].Ver + (i == 0 ? "  · новая" : ""));
                cv.Reset(items, 0); fillNote();
            };
            cp.SelectedIndexChanged += (s2, e2) => fillVers();
            cv.SelectedIndexChanged += (s2, e2) => fillNote();
            cp.SelectedIndex = Math.Max(0, ports.FindIndex(pd => pd.Key == "vodka")); fillVers();
            int bh = P(44), bx = W - P(24);
            var later = new GlowButton { Text = "Позже", Primary = false, Glow = 0, Glyph = "", Font = UI.F(10.5f, FontStyle.Bold), BackColor = UI.Card, Size = new Size(P(130), bh) };
            var go = new GlowButton { Text = "Установить", Primary = true, Glow = 0, Glyph = "", Font = UI.F(10.5f, FontStyle.Bold), BackColor = UI.Card, Size = new Size(P(170), bh) };
            bx -= later.Width; later.Location = new Point(bx, y); bx -= P(10) + go.Width; go.Location = new Point(bx, y);
            go.Click += (s2, e2) => { chosen = curRel(); f.DialogResult = chosen != null ? DialogResult.OK : DialogResult.Cancel; };
            later.Click += (s2, e2) => { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(go); f.Controls.Add(later);
            f.KeyDown += (s2, e2) => { if (e2.KeyCode == Keys.Escape) f.DialogResult = DialogResult.Cancel; else if (e2.KeyCode == Keys.Enter) { chosen = curRel(); f.DialogResult = chosen != null ? DialogResult.OK : DialogResult.Cancel; } };
            f.ClientSize = new Size(W, y + bh + P(22));
            f.Paint += (s2, e2) => { using (var pen = new Pen(UI.Line)) e2.Graphics.DrawRectangle(pen, 0, 0, f.ClientSize.Width - 1, f.ClientSize.Height - 1); };
            if (!Visible || WindowState == FormWindowState.Minimized) { f.StartPosition = FormStartPosition.CenterScreen; f.ShowInTaskbar = true; f.TopMost = true; f.ShowDialog(); }
            else { f.StartPosition = FormStartPosition.CenterParent; f.ShowDialog(this); }
        }
        return chosen;
    }
    void AfterReleases() { if (offerPending && verDirs.Count == 0 && !installing && !asking) OfferInstall(); }
    // --install-only [vodka|bandaid|larp]: the newest release without the window
    public int InstallHeadless(string kind) { return InstallHeadless(kind, "latest"); }
    void SetInstallButtons(bool on) { SetBusy(!on); }
    // the RT fixes this release carries, by the SHA-256 of the build's own program (rtfix\lib in the repository)
    static bool FromBundle(string sha, string to) {
        try {
            using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("rtfix." + sha + ".dxil")) {
                if (st == null) return false;
                string part = to + ".part";
                using (var f = File.Create(part)) st.CopyTo(f);
                if (File.Exists(to)) File.Delete(to);
                File.Move(part, to); return true;
            }
        } catch { return false; }
    }    void WriteIni() {
        if (!File.Exists(iniPath)) return;
        var v = new Dictionary<string, string>();
        v["resolution"] = cRes.SelectedItem;
        string[] dl = { "quality", "balanced", "performance", "ultra performance", "default" };
        if (cDlss.SelectedIndex < 4) { v["upscaler"] = "dlss"; v["upscaler_mode"] = dl[cDlss.SelectedIndex]; } else { v["upscaler"] = "off"; v["upscaler_mode"] = "default"; }
        switch (cFg.SelectedIndex) {
            case 0: v["frame_generation"] = "off"; break;
            case 1: v["frame_generation"] = "2x"; v["frame_generator"] = "dlss"; break;
            case 2: v["frame_generation"] = "3x"; v["frame_generator"] = "mvfg"; break;
            case 3: v["frame_generation"] = "4x"; v["frame_generator"] = "mvfg"; break;
        }
        v["reflex"] = "on";
        v["gamma"] = new[] { "default", "18", "21", "24" }[cShadow.SelectedIndex];
        string[] keys = { "lod_scale", "grass_lod", "small_cull_threshold", "tree_quality", "tree_tessellation_enabled", "volumetrics_quality", "volumetrics_lighting_quality",
            "directional_shadow_quality", "local_shadow_quality", "shadow_grass_shadows", "shadow_soft_shadows", "shadow_particle_shadows", "shadow_long_shadows",
            "particle_quality", "water_quality", "reflection_quality", "vehicle_hd_count", "vehicle_lod_bias", "decal_quality" };
        foreach (var key in keys) v[key] = "default";
        int d = cDetail.SelectedIndex;
        if (d >= 1) { v["lod_scale"] = "0.75"; v["grass_lod"] = "0.75"; v["small_cull_threshold"] = "1"; v["tree_quality"] = "medium"; v["volumetrics_quality"] = "medium"; v["volumetrics_lighting_quality"] = "medium";
            v["directional_shadow_quality"] = "medium"; v["local_shadow_quality"] = "medium"; v["shadow_grass_shadows"] = "medium"; v["particle_quality"] = "medium"; }
        if (d >= 2) { v["lod_scale"] = "0.5"; v["grass_lod"] = "0.5"; v["small_cull_threshold"] = "2"; v["tree_quality"] = "low"; v["tree_tessellation_enabled"] = "off"; v["volumetrics_quality"] = "low";
            v["volumetrics_lighting_quality"] = "low"; v["directional_shadow_quality"] = "low"; v["local_shadow_quality"] = "low"; v["shadow_grass_shadows"] = "low"; v["shadow_soft_shadows"] = "low";
            v["shadow_particle_shadows"] = "off"; v["particle_quality"] = "low"; v["water_quality"] = "low"; v["reflection_quality"] = "low"; v["vehicle_hd_count"] = "2"; v["vehicle_lod_bias"] = "0.5"; }
        if (d >= 3) { v["lod_scale"] = "0.25"; v["grass_lod"] = "0.25"; v["small_cull_threshold"] = "4"; v["shadow_long_shadows"] = "off"; v["vehicle_hd_count"] = "1"; v["vehicle_lod_bias"] = "1"; v["decal_quality"] = "low"; }
        if (cRefl.SelectedIndex == 1) v["reflection_quality"] = "low"; else if (cRefl.SelectedIndex == 2) v["reflection_quality"] = "medium";
        string text = File.ReadAllText(iniPath);
        foreach (var kv in v) text = Regex.Replace(text, "(?m)^" + Regex.Escape(kv.Key) + @"[ \t]*=[^\r\n]*", kv.Key + " = " + kv.Value);
        File.WriteAllText(iniPath, text, new UTF8Encoding(false));
    }
}

// The next key, mouse button or wheel notch, by the names VODKA's bindings.ini and Bandaid's controls.ini both read.
class KeyCapture : Form {
    public string Result; readonly Label msg;
    public KeyCapture(string action) {
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
        BackColor = UI.Accent; Padding = new Padding(2); ClientSize = new Size((int)(460 * UI.S), (int)(194 * UI.S));
        msg = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = UI.LF(10.5f), ForeColor = UI.Fg, BackColor = UI.Pop,
            Text = "«" + action + "»\n\nНажми клавишу или кнопку мыши.\nEsc — отмена" };
        msg.MouseDown += (s, e) => Btn(e.Button);
        MouseDown += (s, e) => Btn(e.Button);
        MouseWheel += (s, e) => Take(e.Delta > 0 ? "WheelUp" : "WheelDown");
        // a button, not a key, takes the key off: every key can be bound (its click is its own, not a Mouse1 to bind)
        var none = new Button { Text = "Без клавиши", Dock = DockStyle.Bottom, Height = (int)(34 * UI.S), Font = UI.LF(9.5f), ForeColor = UI.Fg, BackColor = UI.Card2, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, TabStop = false };
        none.FlatAppearance.BorderColor = UI.Line2; none.FlatAppearance.MouseOverBackColor = UI.Line;
        none.Click += (s, e) => Take("none");
        Controls.Add(msg); Controls.Add(none);
    }
    void Btn(MouseButtons b) {
        string n = b == MouseButtons.Left ? "Mouse1" : b == MouseButtons.Right ? "Mouse2" : b == MouseButtons.Middle ? "Mouse3" : b == MouseButtons.XButton1 ? "Mouse4" : b == MouseButtons.XButton2 ? "Mouse5" : null;
        if (n != null) Take(n);
    }
    void Take(string n) { Result = n; DialogResult = DialogResult.OK; }
    protected override bool ProcessCmdKey(ref Message m, Keys keyData) {
        Keys k = keyData & Keys.KeyCode;
        if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        string n = KeyName(k);
        if (n != null) Take(n); else msg.Text = "Эту клавишу сборки не знают — выбери другую.\nEsc — отмена";
        return true;
    }
    public static string KeyName(Keys k) {
        if (k >= Keys.A && k <= Keys.Z) return k.ToString();
        if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
        if (k >= Keys.F1 && k <= Keys.F12) return "F" + (1 + (k - Keys.F1));
        if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "Num" + (k - Keys.NumPad0);
        switch (k) {
            case Keys.Space: return "Space";
            case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey: return "Shift";
            case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey: return "Ctrl";
            case Keys.Menu: case Keys.LMenu: case Keys.RMenu: return "Alt";
            case Keys.Tab: return "Tab";
            case Keys.Enter: return "Enter";
            case Keys.Back: return "Backspace";
            case Keys.CapsLock: return "CapsLock";
            case Keys.Up: return "Up";
            case Keys.Down: return "Down";
            case Keys.Left: return "Left";
            case Keys.Right: return "Right";
            case Keys.Insert: return "Insert";
            case Keys.Delete: return "Delete";
            case Keys.Home: return "Home";
            case Keys.End: return "End";
            case Keys.PageUp: return "PageUp";
            case Keys.PageDown: return "PageDown";
            case Keys.Oemcomma: return "Comma";
            case Keys.OemPeriod: return "Period";
            case Keys.OemMinus: return "Minus";
            case Keys.Oemplus: return "Equals";
            case Keys.OemSemicolon: return "Semicolon";
            case Keys.OemQuestion: return "Slash";
            case Keys.OemPipe: return "Backslash";
            case Keys.OemOpenBrackets: return "LBracket";
            case Keys.OemCloseBrackets: return "RBracket";
            case Keys.OemQuotes: return "Quote";
            case Keys.Oemtilde: return "Grave";
        }
        return null;
    }
}

// Questions and messages in the launcher's own look, with Russian buttons: Windows' box names its buttons in the system's language
// ("Yes" and "No" on an English Windows). Every MessageBox.Show of the launcher lands here: a class of the file's own namespace
// is found before the one that System.Windows.Forms brings in
static class MessageBox {
    public static DialogResult Show(string text) { return KaraBox.Ask(null, text, "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.None); }
    public static DialogResult Show(string text, string caption) { return KaraBox.Ask(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return KaraBox.Ask(null, text, caption, buttons, icon); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return KaraBox.Ask(owner, text, caption, buttons, icon); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, MessageBoxOptions options) { return KaraBox.Ask(null, text, caption, buttons, icon); }
}
class KaraBox : Form {
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    readonly DialogResult escape; readonly MessageBoxIcon kind; bool chosen; GlowButton[] btns; DialogResult[] results; int sel;
    public static DialogResult Ask(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) {
        var oc = owner as Control;
        if (oc != null && !oc.IsDisposed && oc.InvokeRequired) return (DialogResult)oc.Invoke((Func<DialogResult>)(() => Ask(owner, text, caption, buttons, icon)));
        var of = oc == null ? null : oc.FindForm();
        using (var f = new KaraBox(text, caption, buttons, icon)) {
            if (of == null || of.IsDisposed || !of.Visible || of.WindowState == FormWindowState.Minimized) {  // nothing to sit on: in the middle of the screen, above the rest
                f.StartPosition = FormStartPosition.CenterScreen; f.ShowInTaskbar = true; f.TopMost = true; return f.ShowDialog();
            }
            f.StartPosition = FormStartPosition.CenterParent; return f.ShowDialog(of);
        }
    }
    KaraBox(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) {
        float S = UI.S; Func<float, int> P = v => (int)Math.Round(v * S);
        Text = string.IsNullOrEmpty(caption) ? "Kara Launcher" : caption; kind = icon;
        FormBorderStyle = FormBorderStyle.None; BackColor = UI.Card; ForeColor = UI.Fg; ShowInTaskbar = false; KeyPreview = true; DoubleBuffered = true; MinimizeBox = false; MaximizeBox = false;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        string glyph = null; Color gc = UI.Accent;
        switch (icon) {
            case MessageBoxIcon.Question: glyph = ""; break;
            case MessageBoxIcon.Information: glyph = ""; break;
            case MessageBoxIcon.Warning: glyph = ""; gc = UI.Accent2; break;
            case MessageBoxIcon.Error: glyph = ""; gc = Color.FromArgb(255, 96, 96); break;
        }
        int W = P(500), tx = P(glyph != null ? 76 : 28);
        var cap = new Label { Text = Text, Font = UI.LF(8.5f), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = true, Location = new Point(P(28), P(18)), UseMnemonic = false };
        cap.MouseDown += Drag; Controls.Add(cap);
        if (glyph != null) { var ic = new Label { Text = glyph, Font = UI.Icon(20f * S), ForeColor = gc, BackColor = UI.Card, AutoSize = false, Size = new Size(P(40), P(40)), Location = new Point(P(26), P(50)), TextAlign = ContentAlignment.MiddleCenter }; ic.MouseDown += Drag; Controls.Add(ic); }
        var font = UI.LF(10.5f);
        var sz = TextRenderer.MeasureText(text ?? "", font, new Size(W - tx - P(28), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        var body = new Label { Text = text ?? "", Font = font, ForeColor = UI.Fg, BackColor = UI.Card, AutoSize = false, Size = new Size(W - tx - P(28), sz.Height + P(4)), Location = new Point(tx, P(56)), UseMnemonic = false };
        body.MouseDown += Drag; Controls.Add(body);
        string[] names; DialogResult[] res;
        switch (buttons) {
            case MessageBoxButtons.OKCancel: names = new[] { "ОК", "Отмена" }; res = new[] { DialogResult.OK, DialogResult.Cancel }; escape = DialogResult.Cancel; break;
            case MessageBoxButtons.YesNo: names = new[] { "Да", "Нет" }; res = new[] { DialogResult.Yes, DialogResult.No }; escape = DialogResult.No; break;
            case MessageBoxButtons.YesNoCancel: names = new[] { "Да", "Нет", "Отмена" }; res = new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel }; escape = DialogResult.Cancel; break;
            case MessageBoxButtons.RetryCancel: names = new[] { "Повторить", "Отмена" }; res = new[] { DialogResult.Retry, DialogResult.Cancel }; escape = DialogResult.Cancel; break;
            case MessageBoxButtons.AbortRetryIgnore: names = new[] { "Прервать", "Повторить", "Пропустить" }; res = new[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore }; escape = DialogResult.Abort; break;
            default: names = new[] { "ОК" }; res = new[] { DialogResult.OK }; escape = DialogResult.OK; break;
        }
        results = res; btns = new GlowButton[names.Length];
        int by = body.Bottom + P(26), bh = P(42), x = W - P(24);
        for (int i = names.Length - 1; i >= 0; i--) {
            int bw = P(Math.Max(112, 40 + 11 * names[i].Length)); x -= bw;
            var r = res[i];
            var b = new GlowButton { Text = names[i], Primary = i == 0, Glow = 0, Glyph = "", Font = UI.F(10.5f, FontStyle.Bold), BackColor = UI.Card, Location = new Point(x, by), Size = new Size(bw, bh) };
            btns[i] = b; b.Click += (s, e) => { chosen = true; DialogResult = r; };
            Controls.Add(b); x -= P(10);
        }
        ClientSize = new Size(W, by + bh + P(22));
        MouseDown += Drag;
    }
    void Drag(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
    }
    protected override void OnShown(EventArgs e) {
        base.OnShown(e); Activate();
        try {
            if (kind == MessageBoxIcon.Error) System.Media.SystemSounds.Hand.Play();
            else if (kind == MessageBoxIcon.Warning) System.Media.SystemSounds.Exclamation.Play();
            else if (kind == MessageBoxIcon.Information) System.Media.SystemSounds.Asterisk.Play();
        } catch { }
    }
    // Tab and the arrows move the bright button, Enter and Space press it (the first one is bright to begin with)
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        Keys k = keyData & Keys.KeyCode; bool back = k == Keys.Left || (k == Keys.Tab && (keyData & Keys.Shift) != 0);
        if (btns != null && btns.Length > 1 && (k == Keys.Tab || k == Keys.Left || k == Keys.Right)) { Pick(sel + (back ? -1 : 1)); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    void Pick(int i) { sel = (i % btns.Length + btns.Length) % btns.Length; for (int k = 0; k < btns.Length; k++) { btns[k].Primary = k == sel; btns[k].Invalidate(); } }
    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { chosen = true; DialogResult = results[sel]; e.Handled = true; }
        else if (e.KeyCode == Keys.Escape) { chosen = true; DialogResult = escape; e.Handled = true; }
        base.OnKeyDown(e);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (!chosen) DialogResult = escape; base.OnFormClosing(e); }  // Alt+F4 answers as Esc does
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        using (var pen = new Pen(UI.Line)) e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
}
