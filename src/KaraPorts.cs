using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// The ports the launcher installs by itself: official GitHub releases, each into <game>\<prefix><version>, next to the builds already there
class PortDef {
    public string Key, Name, Repo, Prefix, Exe, Hlsl; public Regex Asset, Tag; public int Rank;
    public static readonly PortDef[] All = {
        new PortDef { Key = "vodka", Name = "VODKA", Repo = "skuza-oss/vodka", Prefix = "Vodka-", Exe = "vodka.exe", Hlsl = "shaders/replace/", Rank = 0,
            Asset = new Regex(@"^vodka-win64\.zip$", RegexOptions.IgnoreCase), Tag = new Regex(@"^v?(\d+\.\d+\.\d+)$") },
        new PortDef { Key = "bandaid", Name = "Bandaid", Repo = "dasidk/bandaid", Prefix = "Bandaid-", Exe = "bandaid.exe", Hlsl = "", Rank = 1,
            Asset = new Regex(@"^bandaid-[\w.-]*\.zip$", RegexOptions.IgnoreCase), Tag = new Regex(@"^v?(\d+\.\d+\.\d+)$") },
        new PortDef { Key = "larp", Name = "Larp", Repo = "larpcity/larp", Prefix = "Larp-v", Exe = "larp.exe", Hlsl = "shaders/replace/", Rank = 2,
            Asset = new Regex(@"^larp-v\d+\.\d+\.\d+-windows-FULL\.zip$", RegexOptions.IgnoreCase), Tag = new Regex(@"^v(\d+\.\d+\.\d+)$") },
    };
    public static PortDef Of(string dir) { foreach (var p in All) if (File.Exists(Path.Combine(Path.Combine(dir, "bin"), p.Exe))) return p; return null; }
    public static PortDef ByKey(string k) { foreach (var p in All) if (string.Equals(p.Key, k, StringComparison.OrdinalIgnoreCase)) return p; return null; }
}
class PortRelease { public PortDef Port; public string Ver = "", Tag = "", Url, Asset = "", Sha = "", Sums = ""; public long Size; public DateTime Date; public Version V; }

static class Gh {
    public static string Get(string url, int timeout) {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;  // TLS 1.2
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "KaraLauncher"; req.Timeout = timeout; req.ReadWriteTimeout = timeout; req.AllowAutoRedirect = true;
        if (url.StartsWith("https://api.github.com/", StringComparison.Ordinal)) req.Accept = "application/vnd.github+json";
        using (var resp = req.GetResponse()) using (var sr = new StreamReader(resp.GetResponseStream(), new UTF8Encoding(false))) return sr.ReadToEnd();
    }
    // stable releases with the Windows package, newest first; the SHA-256 from GitHub's asset digest (or the release's SHA256SUMS.txt)
    public static List<PortRelease> Releases(PortDef p) {
        var list = new List<PortRelease>();
        var arr = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(Get("https://api.github.com/repos/" + p.Repo + "/releases?per_page=60", 20000)) as object[];
        if (arr == null) throw new Exception("GitHub ответил не списком релизов");
        foreach (var o in arr) {
            var d = o as Dictionary<string, object>; if (d == null || Flag(d, "draft") || Flag(d, "prerelease")) continue;
            var m = p.Tag.Match(Str(d, "tag_name")); if (!m.Success) continue;
            var r = new PortRelease { Port = p, Tag = Str(d, "tag_name"), Ver = m.Groups[1].Value, V = new Version(m.Groups[1].Value) };
            DateTime.TryParse(Str(d, "published_at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out r.Date);
            object ao; var assets = d.TryGetValue("assets", out ao) ? ao as object[] : null; if (assets == null) continue;
            foreach (var x in assets) {
                var a = x as Dictionary<string, object>; if (a == null) continue;
                string n = Str(a, "name");
                if (n.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) r.Sums = Str(a, "browser_download_url");
                else if (r.Url == null && p.Asset.IsMatch(n)) {
                    r.Asset = n; r.Url = Str(a, "browser_download_url"); string dg = Str(a, "digest");
                    if (dg.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) r.Sha = dg.Substring(7).ToLowerInvariant();
                    long sz; long.TryParse(Str(a, "size"), out sz); r.Size = sz;
                }
            }
            if (r.Url != null) list.Add(r);
        }
        list.Sort((a, b) => b.V.CompareTo(a.V));
        for (int i = list.Count - 1; i > 0; i--) if (list[i].V == list[i - 1].V) list.RemoveAt(i);
        if (list.Count > 12) list.RemoveRange(12, list.Count - 12);  // the newest twelve: the dropdown stays on the screen
        return list;
    }
    static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
    static bool Flag(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
}

// Kara's RT fix as a text patch (larpcity/larp #3813): every RayQuery<flags> -> RayQuery<OPAQUE_RAYS(flags)>, every TraceRayInline's
// flags -> force_opaque(flags), queries that already cull non-opaque geometry left alone. Gives rtfix\vodka-0.6.3 byte for byte.
static class OpaquePatch {
    static readonly string[] Head = {
        "// kara: always the opaque-ray build of this program (larpcity/larp #3813, #486): every ray query traces all",
        "// geometry as opaque (RAY_FLAG_FORCE_OPAQUE set, FORCE_NON_OPAQUE cleared); queries with CULL_NON_OPAQUE are left as they are.",
        "#define OPAQUE_RAYS(f) (((f) & ~2u) | 1u)",
        "uint force_opaque(uint f) { return OPAQUE_RAYS(f); }" };
    static readonly Regex RQ = new Regex(@"^(\s*(?:static\s+)?)RayQuery<(.+)>(\s+)(\w+)(\s*;.*)$");
    static readonly Regex TR = new Regex(@"^(\s*)(\w+)\.TraceRayInline\(([^,]+),\s*(.+),\s*([^,]+),\s*([^,]+)\);(.*)$");
    static bool Has(string s, string what) { return s.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0; }
    public static string Apply(string text, out int templates, out int calls) {
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = Regex.Split(text, "\r?\n");
        var skip = new Dictionary<string, bool>(); templates = 0; calls = 0;
        for (int i = 0; i < lines.Length; i++) {
            string l = lines[i];
            var m = RQ.Match(l);
            if (m.Success) {
                string flags = m.Groups[2].Value, name = m.Groups[4].Value;
                if (Has(flags, "CULL_NON_OPAQUE") || Regex.IsMatch(flags, @"^OPAQUE_RAYS\(", RegexOptions.IgnoreCase)) { skip[name] = true; continue; }
                skip[name] = false;
                lines[i] = m.Groups[1].Value + "RayQuery<OPAQUE_RAYS(" + flags + ")>" + m.Groups[3].Value + name + m.Groups[5].Value; templates++; continue;
            }
            m = TR.Match(l);
            if (m.Success) {
                string name = m.Groups[2].Value, flags = m.Groups[4].Value;
                if (!skip.ContainsKey(name)) throw new Exception("строка " + (i + 1) + ": TraceRayInline у " + name + " раньше его RayQuery");
                if (skip[name] || Has(flags, "CULL_NON_OPAQUE") || Regex.IsMatch(flags, @"^force_opaque\(", RegexOptions.IgnoreCase)) continue;
                lines[i] = m.Groups[1].Value + name + ".TraceRayInline(" + m.Groups[3].Value + ", force_opaque(" + flags + "), " + m.Groups[5].Value + ", " + m.Groups[6].Value + ");" + m.Groups[7].Value; calls++; continue;
            }
            if (Has(l, "TraceRayInline(") || Has(l, "RayQuery<")) throw new Exception("строка " + (i + 1) + ": незнакомая запись запроса лучей");
        }
        return string.Join(nl, Head) + nl + string.Join(nl, lines);
    }
}
partial class MainForm {
    // ---- «Сборка»: a port and its version from GitHub, installed next to the others with the RT fix, runtimes, keys and shader cache ----
    DarkSelect cPort, cPortVer; GlowButton installBtn; Label portNote; NavItem buildNav;
    volatile bool installing; bool fetching; string fetchErr = ""; DateTime fetchAt, foldedAt; Page buildPage;
    // the RT-fix heal copies into a build only while no game starts or runs, and «Играть» waits for its copy
    readonly object healGate = new object(); volatile bool healCopying, launching;
    // a warning on the status line that routine notes (an update ready, new port versions) do not cover for a while
    DateTime keepNoteUntil;
    // the install's robocopy, PowerShell or dxc: killed, and no new one started, when the window closes in the middle
    static Process installChild; static volatile bool installCancelled; static readonly object childGate = new object();
    readonly Dictionary<string, List<PortRelease>> releases = new Dictionary<string, List<PortRelease>>();
    static readonly string[] RtIds = { "3592426e3e9142d8", "36f04a4ed0ad1d9b", "6d7fe7745ab9c6d8", "b58eb3ca6ee46427", "f22a76fcb967ee59", "41d9434155880e8a", "9ac4b1d124bf5473",
        "a1b20bc47e3c9597", "17829ac71aab4e8d", "e8c962358d862e3f", "afeea48bbb9913ad" };
    string ParentDir { get { return Path.GetDirectoryName(homeDir) ?? homeDir; } }  // the exe at a drive's root has none: its own folder then
    string GameRoot { get { string b = Path.Combine(homeDir, "builds"); Directory.CreateDirectory(b); return b; } }

    void AddPortCard(Page ab) {
        buildPage = ab;
        var card = new Card { Location = new Point(24, 82), Size = new Size(996, 150), Title = "Установить или обновить порт", TextRight = 590,
            Desc = "Лончер скачает официальный релиз с GitHub, сверит SHA-256, поставит RT-фикс Kara и рантаймы, перенесёт клавиши и кэш шейдеров из прошлой версии. Прошлая версия остаётся в списке." };
        var names = new List<string>(); foreach (var p in PortDef.All) names.Add(p.Name);
        cPort = new DarkSelect(names.ToArray()) { Location = new Point(416, 22), Size = new Size(170, 36), BackColor = UI.Card };
        cPortVer = new DarkSelect(new[] { "загружаю список…" }) { Location = new Point(598, 22), Size = new Size(230, 36), BackColor = UI.Card };
        installBtn = new GlowButton { Text = "Установить", Glyph = "\uE896", Primary = false, Font = UI.F(10f, FontStyle.Bold), Location = new Point(840, 16), Size = new Size(140, 48), BackColor = UI.Card };
        portNote = new Label { Text = "", Font = UI.LF(9f), ForeColor = UI.Muted, BackColor = UI.Card, AutoSize = false, Location = new Point(418, 72), Size = new Size(562, 66) };
        cPort.SelectedIndexChanged += (s, e) => FillPortVersions(-1);
        cPortVer.SelectedIndexChanged += (s, e) => UpdatePortNote();
        installBtn.Click += (s, e) => StartPortInstall();
        card.Controls.Add(cPort); card.Controls.Add(cPortVer); card.Controls.Add(installBtn); card.Controls.Add(portNote);
        ab.Controls.Add(card);
        int idx = PortDef.All.Length; for (int i = 0; i < PortDef.All.Length; i++) if (PortDef.Of(larpDir) == PortDef.All[i]) idx = i;
        if (idx < PortDef.All.Length) cPort.SelectedIndex = idx;
        Shown += (s, e) => { FetchReleases(false); ScheduleReleases(3 * 3600 * 1000); };
    }

    // a build's version: from its folder (Vodka-0.7.0, Larp-v1.3.1), else from the first line of its BUILD.txt ("VODKA 0.6.3 от …")
    static string BuildVersion(string dir) {
        var m = Regex.Match(Path.GetFileName(dir) ?? "", @"(?:-v?|\s)(\d+\.\d+\.\d+)$"); if (m.Success) return m.Groups[1].Value;
        try { string bt = Path.Combine(dir, "BUILD.txt"); if (File.Exists(bt)) { string f = File.ReadAllLines(bt)[0]; m = Regex.Match(f, @"^\S+\s+v?(\d+\.\d+\.\d+)(?!\.)"); if (m.Success) return m.Groups[1].Value; } } catch { }
        return "";
    }
    static Version Ver(string s) { Version v; return Version.TryParse(s, out v) ? v : new Version(0, 0, 0); }
    static int CompareBuilds(string a, string b) {
        var pa = PortDef.Of(a); var pb = PortDef.Of(b);
        int ra = pa == null ? 9 : pa.Rank, rb = pb == null ? 9 : pb.Rank;
        if (ra != rb) return ra.CompareTo(rb);
        int c = Ver(BuildVersion(b)).CompareTo(Ver(BuildVersion(a)));
        return c != 0 ? c : string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
    }
    static bool Unfinished(string dir) { return Regex.IsMatch(Path.GetFileName(dir) ?? "", @"\.(part|unzip|old)(-\d{8}-\d{6})?$", RegexOptions.IgnoreCase); }
    // kara-rtfix.txt in a build the launcher installed: "ok …" the fix is in bin\shader-replace, "none …" it is not; null for older builds
    static bool? RtMarker(string dir) {
        try { string f = Path.Combine(dir, "kara-rtfix.txt"); if (File.Exists(f)) return File.ReadAllText(f).TrimStart().StartsWith("ok", StringComparison.OrdinalIgnoreCase); } catch { }
        if (File.Exists(Path.Combine(dir, @"bin\shader-replace-orig\3592426e3e9142d8.compute.dxil"))) return true;
        return IsVodka(dir) || IsBandaid(dir) ? (bool?)false : null;
    }
    List<string> InstalledOf(PortDef p) { var l = new List<string>(); foreach (var d in verDirs) if (PortDef.Of(d) == p) l.Add(d); return l; }
    string InstalledDir(PortDef p, string ver) { foreach (var d in InstalledOf(p)) if (BuildVersion(d) == ver) return d; return null; }

    // snapshots: the lists right away, so the page shows them
    public void LoadReleasesNow() { foreach (var p in PortDef.All) { try { releases[p.Key] = Gh.Releases(p); } catch { } } FillPortVersions(-1); CheckPortUpdates(); }
    void FetchReleases(bool force) {
        if (fetching) return;
        fetching = true; fetchErr = ""; fetchAt = DateTime.Now; FillPortVersions(-1);
        var dirs = new List<string>(verDirs); string lib = Path.Combine(homeDir, "rtfix"); bool heal = gpuNvidia && !installing;
        var th = new System.Threading.Thread(() => {
            var got = new Dictionary<string, List<PortRelease>>(); var errs = new List<string>();
            foreach (var p in PortDef.All) { try { got[p.Key] = Gh.Releases(p); } catch (Exception ex) { errs.Add(p.Name + ": " + ex.Message); } }
            var healed = new List<string>();
            if (heal) foreach (var d in dirs) {
                string n;  // copied only if no install, start or game has begun meanwhile (checked again right before the copy)
                try { n = HealRtFix(d, lib, () => { lock (healGate) { if (installing || launching || AnyGameRunning()) return false; healCopying = true; return true; } }); }
                finally { healCopying = false; }
                if (n != null) healed.Add(n);
            }
            try {
                BeginInvoke((Action)(() => {
                    foreach (var kv in got) releases[kv.Key] = kv.Value;
                    fetching = false; fetchErr = string.Join("; ", errs);
                    if (errs.Count > 0) RetryReleasesLater(); else releaseRetry = 0;
                    FillPortVersions(-1); CheckPortUpdates(); AfterReleases();
                    // after the notes of new versions, so this one stays on the status line
                    if (healed.Count > 0 && !installing) { RefreshVersionList(larpDir); status.Text = "RT-фикс Kara пришёл из репозитория лончера и наложен: " + string.Join(", ", healed) + ". Полный RT-свет на NVIDIA снова доступен."; keepNoteUntil = DateTime.Now.AddMinutes(2); }
                }));
            } catch { }
        });
        th.IsBackground = true; th.Start();
    }
    // «Сборка» opened without the lists (offline at the start, GitHub's hourly limit): asked again at once, at most every 30 s
    void RefetchIfMissing() { if (!App.Headless && !headless && !fetching && !installing && (DateTime.Now - fetchAt).TotalSeconds > 30 && (releases.Count < PortDef.All.Length || fetchErr.Length > 0)) FetchReleases(true); }
    PortDef CurPort { get { return PortDef.All[Math.Max(0, cPort.SelectedIndex)]; } }
    List<PortRelease> CurList { get { List<PortRelease> l; return releases.TryGetValue(CurPort.Key, out l) ? l : null; } }
    PortRelease CurRelease { get { var l = CurList; int i = cPortVer.SelectedIndex; return l != null && i >= 0 && i < l.Count ? l[i] : null; } }
    void FillPortVersions(int pick) {
        if (cPortVer == null) return;
        var l = CurList; var items = new List<string>(); int sel = 0;
        if (l == null || l.Count == 0) items.Add(fetching ? "загружаю список…" : l == null ? "нет связи с GitHub" : "релизов нет");
        else {
            var inst = InstalledOf(CurPort); Version newestInst = null; foreach (var d in inst) { var v = Ver(BuildVersion(d)); if (newestInst == null || v > newestInst) newestInst = v; }
            for (int i = 0; i < l.Count; i++) {
                var r = l[i]; var notes = new List<string>();
                notes.Add(r.Date.ToLocalTime().ToString("d MMM", new CultureInfo("ru-RU")));
                if (InstalledDir(CurPort, r.Ver) != null) notes.Add("установлена");
                else if (i == 0 && (newestInst == null || r.V > newestInst)) notes.Insert(0, "новая");
                items.Add(r.Ver + "  · " + string.Join(", ", notes));
            }
            sel = pick >= 0 ? pick : 0;
        }
        cPortVer.Reset(items, sel);
        UpdatePortNote();
    }
    void UpdatePortNote() {
        if (portNote == null) return;
        var r = CurRelease;
        if (installing) { installBtn.Enabled = false; installBtn.Invalidate(); return; }
        if (r == null) {
            portNote.Text = fetching ? "Список версий загружается с GitHub…" : "Не удалось получить список версий с GitHub" + (fetchErr.Length > 0 ? ": " + fetchErr : "") + ". Проверь интернет и открой страницу ещё раз.";
            installBtn.Enabled = false; installBtn.Invalidate(); return;
        }
        string have = InstalledDir(r.Port, r.Ver);
        var parts = new List<string> { r.Port.Name + " " + r.Ver + " от " + r.Date.ToLocalTime().ToString("d MMMM yyyy", new CultureInfo("ru-RU")) + ", " + Math.Round(r.Size / 1048576.0) + " МБ (" + r.Port.Repo + ")" };
        bool here = have != null && string.Equals(Path.GetFileName(have), r.Port.Prefix + r.Ver, StringComparison.OrdinalIgnoreCase);
        if (here) parts.Add("Уже стоит в " + Path.GetFileName(have) + ". «Заново» поставит её ещё раз, старая папка останется рядом с пометкой .old.");
        else if (have != null) parts.Add("Эта версия уже стоит в папке " + Path.GetFileName(have) + " (её не трогаю). Новая копия встанет рядом, в " + r.Port.Prefix + r.Ver + ", клавиши и кэш возьмёт оттуда.");
        else parts.Add("Встанет в папку " + r.Port.Prefix + r.Ver + (r.Port.Key == "vodka" ? "; клавиши и кэш шейдеров возьмёт из прошлой VODKA." : r.Port.Key == "larp" ? ": официальная сборка, без патчей exe (larp-kara)." : "; это официальный пакет dasidk."));
        if (r.Sha.Length == 0 && r.Sums.Length == 0) parts.Add("Внимание: у релиза нет опубликованной суммы SHA-256 — поставить его лончер откажется.");
        portNote.Text = string.Join("\n", parts);
        installBtn.Text = here ? "Заново" : "Установить"; installBtn.Enabled = true; installBtn.Invalidate();
    }
    // a newer release of a port that is installed: a note on the status line and a dot on «Сборка», the page set to it
    void CheckPortUpdates() {
        var news = new List<string>(); int firstPort = -1;
        for (int i = 0; i < PortDef.All.Length; i++) {
            var p = PortDef.All[i]; List<PortRelease> l; if (!releases.TryGetValue(p.Key, out l) || l.Count == 0) continue;
            var inst = InstalledOf(p); if (inst.Count == 0) continue;
            Version best = null; foreach (var d in inst) { var v = Ver(BuildVersion(d)); if (best == null || v > best) best = v; }
            if (l[0].V > best) { news.Add(p.Name + " " + l[0].Ver); if (firstPort < 0) firstPort = i; }
        }
        if (buildNav != null) { buildNav.Dot = news.Count > 0; buildNav.Invalidate(); }
        if (news.Count == 0) return;
        if (!portJumped) { portJumped = true; if (cPort.SelectedIndex != firstPort) cPort.SelectedIndex = firstPort; else FillPortVersions(0); }  // once: a later refresh does not move the user's pick
        if (!installing && play.Enabled && DateTime.Now >= keepNoteUntil) status.Text = "Доступно обновление: " + string.Join(", ", news) + " — поставить можно на странице «Сборка».";
    }
    bool AnyGameRunning() {
        foreach (var n in new[] { "larp", "larp-kara", "bandaid", "vodka" }) foreach (var p in Process.GetProcessesByName(n)) { try { if (!p.HasExited) return true; } catch { return true; } }  // no access to it (an elevated game): running
        return false;
    }
    void SetBusy(bool busy) {
        foreach (Control c in new Control[] { play, warm, installBtn, cPort, cPortVer, cVer }) if (c != null) { c.Enabled = !busy; c.Invalidate(); }
    }
    void StartPortInstall() { StartPortInstall(CurRelease, true); }
    void StartPortInstall(PortRelease r, bool ask) {
        if (r == null || installing) return;
        if (AnyGameRunning()) { status.Text = "Сначала закрой игру: пока она идёт, сборку не ставлю."; if (portNote != null) portNote.Text = status.Text; return; }
        string have = InstalledDir(r.Port, r.Ver);
        bool here = have != null && string.Equals(Path.GetFileName(have), r.Port.Prefix + r.Ver, StringComparison.OrdinalIgnoreCase);
        if (ask && have != null && MessageBox.Show(this, r.Port.Name + " " + r.Ver + " уже стоит в папке " + Path.GetFileName(have) + ".\n\n" + (here ? "Поставить заново? Старая папка останется рядом с пометкой .old, клавиши и кэш шейдеров из неё перенесутся." : "Поставить ещё одну копию в папку " + r.Port.Prefix + r.Ver + "? Папка " + Path.GetFileName(have) + " останется как есть, клавиши и кэш возьму из неё."),
            "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        int pi = Array.IndexOf(PortDef.All, r.Port); if (pi >= 0 && cPort.SelectedIndex != pi) cPort.SelectedIndex = pi;
        lock (healGate) { if (healCopying) { status.Text = "Секунду: лончер накладывает RT-фикс на сборку. Нажми ещё раз."; return; } installing = true; installCancelled = false; }
        installing = true; SetBusy(true); ShowPage(0); status.Text = "Ставлю " + r.Port.Name + " " + r.Ver + "…";
        var th = new System.Threading.Thread(() => {
            string dir = null, err = null, note = "";
            try { dir = DoPortInstall(r, out note); } catch (Exception ex) { err = ex.Message; }
            try { BeginInvoke((Action)(() => PortInstallDone(r, dir, note, err))); } catch { }
        });
        th.IsBackground = true; th.Start();
    }
    void PortInstallDone(PortRelease r, string dir, string note, string err) {
        installing = false; SetBusy(false);
        string name = r.Port.Name + " " + r.Ver;
        if (err != null) {
            status.Text = "Не получилось поставить " + name + ": " + err;
            MessageBox.Show(this, "Не получилось поставить " + name + ":\n\n" + err + "\n\nУже установленные сборки не тронуты.", "Kara Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            UpdatePortNote(); return;
        }
        RefreshVersionList(dir);
        FillPortVersions(cPortVer.SelectedIndex); CheckPortUpdates();
        status.Text = "Установлена и выбрана сборка " + name + " (" + note + "). Первый запуск один раз соберёт шейдеры — «Прогреть шейдеры» сделает это заранее.";
    }
    void RefreshVersionList(string select) {
        FindVersions();
        if (cPortVer != null) { FillPortVersions(cPortVer.SelectedIndex); CheckPortUpdates(); }  // «Сборка» shows the builds as they are now
        var labels = new List<string>(); foreach (var d in verDirs) labels.Add(VerLabel(d));
        if (verDirs.Count == 0) {  // the last build's folder went away: the page as on a first run, nothing pointing at the gone folder
            cVer.Reset(new List<string> { "— сборка не установлена —" }, 0);
            larpDir = homeDir; cap.Text = "Kara Launcher " + LauncherVersion + "  ·  нет сборки"; hero.Version = "нет сборки"; hero.Invalidate();
            buildCard.Title = BuildTitle(homeDir); buildCard.Desc = BuildText(homeDir); buildCard.Invalidate();
            UpdateChips(); UpdatePicNote(); BuildBindRows(); RefreshSession();
            return;
        }
        int at = select == null ? -1 : verDirs.FindIndex(x => string.Equals(x, select, StringComparison.OrdinalIgnoreCase));
        if (at < 0) at = Math.Max(0, verDirs.FindIndex(x => string.Equals(x, larpDir, StringComparison.OrdinalIgnoreCase)));
        cVer.Reset(labels, at);
        if (at < verDirs.Count) SwitchVersion(verDirs[at]);
    }

    bool headless; string sayLog;
    void Say(string t) {
        if (headless) { try { File.AppendAllText(sayLog, DateTime.Now.ToString("HH:mm:ss ") + t + "\r\n", new UTF8Encoding(false)); } catch { } return; }
        try { BeginInvoke((Action)(() => { status.Text = t; })); } catch { }
    }
    // --install <vodka|bandaid|larp> <version|latest>: the same install without the window (tests, scripts); the exit code says how it went
    public int InstallHeadless(string port, string ver) {
        headless = true; sayLog = Path.Combine(homeDir, "install-cli.log");
        try {
            var p = PortDef.ByKey(port); if (p == null) throw new Exception("неизвестный порт " + port);
            PortRelease r = null; foreach (var x in Gh.Releases(p)) if (r == null && (x.Ver == ver || ver == "latest")) r = x;
            if (r == null) throw new Exception("нет релиза " + p.Name + " " + ver);
            Say("install " + p.Name + " " + r.Ver + " (" + r.Tag + ")");
            string note; string d = DoPortInstall(r, out note); Say("OK " + d + " · " + note); return 0;
        } catch (Exception ex) { Say("FAIL " + ex.Message); return 1; }
    }

    // a failed install leaves nothing half-made behind (the builds already there stay as they were)
    string DoPortInstall(PortRelease r, out string note) {
        string dest = Path.Combine(GameRoot, r.Port.Prefix + r.Ver);
        try { return DoPortInstallCore(r, out note); }
        catch { foreach (var d in new[] { dest + ".part", dest + ".unzip" }) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } } throw; }
    }
    string DoPortInstallCore(PortRelease r, out string note) {
        var p = r.Port; string root = GameRoot;
        string dest = Path.Combine(root, p.Prefix + r.Ver), tmp = dest + ".part", unz = dest + ".unzip";
        string dl = Path.Combine(homeDir, "downloads"); Directory.CreateDirectory(dl);
        string zip = Path.Combine(dl, p.Key + "-" + r.Ver + "-" + r.Asset);
        string sha = r.Sha, sums = "";
        if (r.Sums.Length > 0) { try { sums = Gh.Get(r.Sums, 20000); } catch { } }
        foreach (var line in sums.Split('\n')) {
            var m = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
            if (!m.Success || m.Groups[2].Value.Trim() != r.Asset) continue;
            string s2 = m.Groups[1].Value.ToLowerInvariant();
            if (sha.Length == 64 && s2 != sha) throw new Exception("сумма в SHA256SUMS.txt не совпадает с суммой GitHub — не ставлю");
            sha = s2;
        }
        if (sha.Length != 64) throw new Exception("у релиза нет суммы SHA-256 для " + r.Asset + ", без проверки не ставлю");
        Fetch(r.Url, zip, sha, p.Name + " " + r.Ver);
        foreach (var d in new[] { tmp, unz }) if (Directory.Exists(d)) Directory.Delete(d, true);
        Say("Распаковываю " + p.Name + " " + r.Ver + "…");
        ZipFile.ExtractToDirectory(zip, unz);
        // the package: vodka.exe at its root (VODKA), or a folder with bin\<exe> (Larp; Bandaid's bandaid\)
        if (File.Exists(Path.Combine(unz, p.Exe))) { Directory.CreateDirectory(tmp); MoveDir(unz, Path.Combine(tmp, "bin")); }
        else {
            string top = FindBuildRoot(unz, p.Exe, 2); if (top == null) throw new Exception("в архиве нет bin\\" + p.Exe);
            MoveDir(top, tmp);
            if (Directory.Exists(unz)) Directory.Delete(unz, true);
        }
        string bin = Path.Combine(tmp, "bin");
        string from = MigrateSource(p, dest, r.V);
        var lines = new List<string>();
        if (p.Key == "vodka") {
            // the last VODKA's runtimes first: the script below checks them against its own sums and fetches only what differs
            if (from != null) foreach (var rt in new[] { "D3D12", "dlss", "fsr", "streamline", "SDL3" }) { string a = Path.Combine(Path.Combine(from, "bin"), rt); if (Directory.Exists(a)) Robo(a, Path.Combine(bin, rt)); }
            Say("Проверяю и докачиваю D3D12, DLSS, Streamline и FSR (скрипт VODKA, суммы сверяет он)…");
            string rlog = Path.Combine(dl, p.Key + "-" + r.Ver + "-runtimes.log");  // in downloads: a failed install takes its .part folder with it
            RunRuntimes(bin, rlog); try { File.Copy(rlog, Path.Combine(tmp, "install.log"), true); } catch { }
            lines.Add("•  D3D12, DLSS, Streamline, FSR — скриптом VODKA get-runtimes.ps1, суммы сверены");
        } else {
            foreach (var need in new[] { @"D3D12\D3D12Core.dll", @"dlss\nvngx_dlss.dll" }) {
                if (File.Exists(Path.Combine(bin, need))) continue;
                string sub = need.Split('\\')[0], a = from == null ? null : Path.Combine(Path.Combine(from, "bin"), sub);
                if (a != null && Directory.Exists(a)) Robo(a, Path.Combine(bin, sub));
                if (!File.Exists(Path.Combine(bin, need))) throw new Exception("в пакете нет bin\\" + need);
            }
            lines.Add("•  D3D12, DLSS и FSR — из пакета " + p.Name);
        }
        string rt2 = gpuNvidia ? ApplyRtFixAuto(r, tmp, bin) : "none видеокарта не NVIDIA";
        File.WriteAllText(Path.Combine(tmp, "kara-rtfix.txt"), rt2 + "\r\n", new UTF8Encoding(false));
        bool rtOk = rt2.StartsWith("ok", StringComparison.Ordinal);
        string moved = from != null ? Migrate(p, from, tmp) : "";
        string theirs = Path.Combine(tmp, "BUILD.txt"); if (File.Exists(theirs)) File.Move(theirs, Path.Combine(tmp, "BUILD-" + p.Key + ".txt"));
        var bt = new List<string> { p.Name + " " + r.Ver + " — официальный релиз " + p.Repo + " (" + r.Tag + "), SHA-256 архива сверен",
            rtOk ? "•  + RT-фикс Kara: " + rt2.Substring(3) + "; оригиналы в bin\\shader-replace-orig"
                 : !gpuNvidia ? "•  RT-фикс Kara не нужен: видеокарта не NVIDIA" : "•  RT-фикс Kara не наложен: " + rt2.Substring(5) + ". На RTX 40 полный RT-свет может вешать игру — лончер включит «Свет неба»" };
        bt.AddRange(lines);
        if (moved.Length > 0) bt.Add("•  Из " + VerName(from) + ": " + moved);
        bt.Add("•  Поставлено Kara Launcher " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
        File.WriteAllLines(Path.Combine(tmp, "BUILD.txt"), bt.ToArray(), new UTF8Encoding(true));
        if (installCancelled) throw new OperationCanceledException("установка прервана");  // the window closed meanwhile: nothing half-made goes in
        string old = null;
        if (Directory.Exists(dest)) { old = dest + ".old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"); MoveDir(dest, old); }
        try { MoveDir(tmp, dest); } catch { if (old != null && !Directory.Exists(dest)) MoveDir(old, dest); throw; }
        note = (rtOk ? "RT-фикс Kara" : gpuNvidia ? "без RT-фикса" : "RT-фикс не нужен") + (moved.Length > 0 ? ", " + moved + " из " + VerName(from) : "");
        return dest;
    }
    static string FindBuildRoot(string dir, string exe, int depth) {
        if (File.Exists(Path.Combine(Path.Combine(dir, "bin"), exe))) return dir;
        if (depth > 0) foreach (var d in Directory.GetDirectories(dir)) { string f = FindBuildRoot(d, exe, depth - 1); if (f != null) return f; }
        return null;
    }
    // the same version reinstalled: itself (or the same version in another folder, as Vodka for 0.6.3); else the newest older one; else the oldest newer one
    string MigrateSource(PortDef p, string dest, Version v) {
        if (Directory.Exists(dest)) return dest;
        string same = null, older = null, newer = null; Version ov = null, nv = null;
        foreach (var d in InstalledOf(p)) {
            var x = Ver(BuildVersion(d));
            if (x == v) { if (same == null) same = d; } else if (x < v) { if (ov == null || x > ov) { older = d; ov = x; } } else if (nv == null || x < nv) { newer = d; nv = x; }
        }
        return same ?? older ?? newer;
    }
    // keys and the shader cache; copied, so the old build keeps its own
    string Migrate(PortDef p, string from, string tmp) {
        var done = new List<string>();
        foreach (var rel in new[] { "bindings.ini", @"bin\bindings.ini", "controls.ini", @"bin\controls.ini" }) {
            string a = Path.Combine(from, rel); if (!File.Exists(a)) continue;
            string b = Path.Combine(tmp, rel); if (File.Exists(b)) File.Copy(b, b + ".package", true);
            Directory.CreateDirectory(Path.GetDirectoryName(b)); File.Copy(a, b, true);
            if (!done.Contains("клавиши")) done.Add("клавиши");
        }
        string ca = Path.Combine(from, "cache");
        if (Directory.Exists(ca)) {
            long size = DirSize(ca); string gb = Math.Round(size / 1073741824.0, 1).ToString(CultureInfo.InvariantCulture);
            if (new DriveInfo(Path.GetPathRoot(tmp)).AvailableFreeSpace > size + (8L << 30)) {
                Say("Копирую кэш шейдеров из " + VerName(from) + " (" + gb + " ГБ)…");
                if (Robo(ca, Path.Combine(tmp, "cache"))) done.Add("кэш шейдеров " + gb + " ГБ"); else done.Add("кэш скопировался не весь");
            } else done.Add("кэш не скопирован: на диске мало места");
        }
        return string.Join(", ", done);
    }
    static long DirSize(string d) { long s = 0; try { foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories)) s += f.Length; } catch { } return s; }
    static bool Robo(string a, string b) {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "\"" + a + "\" \"" + b + "\" /E /MT:16 /R:1 /W:1 /NJH /NJS /NFL /NDL /NP") { UseShellExecute = false, CreateNoWindow = true };
        Process pr;
        lock (childGate) { if (installCancelled) throw new OperationCanceledException("установка прервана"); pr = Process.Start(psi); installChild = pr; }
        using (pr) { pr.WaitForExit(); lock (childGate) installChild = null; if (installCancelled) throw new OperationCanceledException("установка прервана"); return pr.ExitCode < 8; }
    }
    void Fetch(string url, string path, string sha, string label) {
        if (File.Exists(path) && Sha256(path) == sha) { Say(label + ": архив уже скачан, сумма сходится"); return; }
        string part = path + ".part";
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        for (int attempt = 1; ; attempt++) {  // a dropped connection: two more tries
            try {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "KaraLauncher"; req.AllowAutoRedirect = true; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var src = resp.GetResponseStream())
                using (var dst = File.Create(part)) {
                    long total = resp.ContentLength, got = 0; var buf = new byte[1 << 16]; int n; DateTime last = DateTime.MinValue;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0) {
                        dst.Write(buf, 0, n); got += n;
                        if ((DateTime.Now - last).TotalMilliseconds > 300) { last = DateTime.Now; Say("Скачиваю " + label + "… " + Mb(got) + (total > 0 ? " из " + Mb(total) : "") + " МБ"); }
                    }
                }
                break;
            } catch (Exception ex) {
                if (attempt >= 3 || !(ex is WebException || ex is IOException)) throw;
                Say(label + ": связь оборвалась, пробую ещё раз (" + (attempt + 1) + " из 3)…"); System.Threading.Thread.Sleep(3000 * attempt);
            }
        }
        Say("Сверяю SHA-256 " + label + "…");
        string h = Sha256(part);
        if (h != sha) { try { File.Delete(part); } catch { } throw new Exception(label + ": контрольная сумма не совпала (" + h.Substring(0, 12) + "…), файл удалён"); }
        if (File.Exists(path)) File.Delete(path);
        File.Move(part, path);
    }
    static string Sha256(string f) { using (var st = File.OpenRead(f)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(st)).Replace("-", "").ToLowerInvariant(); }
    static string Mb(long b) { return (b / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture); }
    static string FirstLine(string s) { s = (s ?? "").Trim(); int i = s.IndexOf('\n'); s = i > 0 ? s.Substring(0, i).Trim() : s; return s.Length > 160 ? s.Substring(0, 160) + "…" : s; }
    void RunRuntimes(string bin, string log) {
        string script = Path.Combine(bin, @"scripts\get-runtimes.ps1");
        if (!File.Exists(script)) throw new Exception("в архиве VODKA нет scripts\\get-runtimes.ps1");
        // the components this version's script knows (older ones have no DLSSRR)
        string st = File.ReadAllText(script); var cl = new List<string>();
        foreach (var c in new[] { "D3D12", "DLSS", "DLSSRR", "Streamline", "MFG", "FSR", "SDL3" }) if (st.IndexOf("'" + c + "'", StringComparison.Ordinal) >= 0) cl.Add(c);
        if (cl.Count == 0) cl.AddRange(new[] { "D3D12", "DLSS", "Streamline", "FSR" });
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"& '" + script.Replace("'", "''") + "' -Destination '" + bin.Replace("'", "''") + "' -Components " + string.Join(",", cl) + "\"");
        psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        var sb = new StringBuilder();
        using (var pr = new Process { StartInfo = psi }) {
            DataReceivedEventHandler add = (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            pr.OutputDataReceived += add; pr.ErrorDataReceived += add;
            long before = DirSize(bin); int tick = 0;
            lock (childGate) { if (installCancelled) throw new OperationCanceledException("установка прервана"); pr.Start(); installChild = pr; }
            pr.BeginOutputReadLine(); pr.BeginErrorReadLine();
            while (!pr.WaitForExit(1000)) {
                if (++tick % 2 == 0) Say("Проверяю и докачиваю рантаймы VODKA (D3D12, DLSS, Streamline, FSR; суммы сверяет её скрипт)… скачано " + Mb(Math.Max(0, DirSize(bin) - before)) + " МБ");
                if (tick > 1800) { try { pr.Kill(); } catch { } pr.WaitForExit(5000); lock (sb) File.WriteAllText(log, sb.ToString(), new UTF8Encoding(true)); throw new Exception("скрипт VODKA get-runtimes.ps1 не закончил за 30 минут (медленная связь или его остановили), подробности: " + log); }
            }
            pr.WaitForExit(); lock (childGate) installChild = null;
            lock (sb) File.WriteAllText(log, sb.ToString(), new UTF8Encoding(true));
            if (installCancelled) throw new OperationCanceledException("установка прервана");
            if (pr.ExitCode != 0) throw new Exception("скрипт VODKA get-runtimes.ps1 завершился с кодом " + pr.ExitCode + ", подробности: " + log);
        }
        foreach (var need in new[] { @"D3D12\D3D12Core.dll", @"dlss\nvngx_dlss.dll", @"streamline\sl.interposer.dll", @"fsr\amd_fidelityfx_loader_dx12.dll" })
            if (!File.Exists(Path.Combine(bin, need))) throw new Exception("после скрипта VODKA нет " + need + ", подробности: " + log);
    }

    // ---- the release lists: asked again after 1, 2, 4… up to 30 minutes when GitHub did not answer (offline, its hourly limit),
    // and every 3 hours anyway, so a launcher that stays open learns of new versions ----
    int releaseRetry; Timer releaseTimer; bool portJumped;
    // a folder move that antivirus or the indexer holds for a moment: tried again before giving up
    static void MoveDir(string a, string b) {
        for (int i = 0; ; i++) {
            try { Directory.Move(a, b); return; }
            catch (Exception ex) { if (i >= 6 || !(ex is IOException || ex is UnauthorizedAccessException)) throw; }
            System.Threading.Thread.Sleep(500 * (i + 1));
        }
    }
    void RetryReleasesLater() { int min = Math.Min(30, 1 << Math.Min(releaseRetry, 5)); releaseRetry++; ScheduleReleases(min * 60000); }
    void ScheduleReleases(int ms) {
        if (releaseTimer == null) { releaseTimer = new Timer(); releaseTimer.Tick += (s, e) => { releaseTimer.Stop(); if (installing) { ScheduleReleases(60000); return; } ScheduleReleases(3 * 3600 * 1000); FetchReleases(true); }; }  // in an install: a minute later
        releaseTimer.Stop(); releaseTimer.Interval = ms; releaseTimer.Start();
    }
    // closing the window in the middle of an install asks first (the half-made folder goes with the next install of that version)
    protected override void OnFormClosing(FormClosingEventArgs e) {
        // the game writes its log through the launcher: closed now, the game would lose its output, so the window only folds away
        if (!headless && !App.Headless && e.CloseReason == CloseReason.UserClosing && AnyGameRunning()
            // a second try within a minute asks: a game process stuck in the driver, or one started without the launcher, must not hold it open
            && ((DateTime.Now - foldedAt).TotalSeconds > 60 || MessageBox.Show(this, "Игра ещё не закрылась (или её процесс завис при выходе). Закрыть лончер всё равно?\n\nЕсли игра на самом деле идёт, она может вылететь: её журнал пишется через лончер.", "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)) {
            e.Cancel = true; foldedAt = DateTime.Now; WindowState = FormWindowState.Minimized; status.Text = "Игра ещё идёт: лончер свернулся, а не закрылся — через него пишется журнал игры. Закрыть его можно после игры."; return; }
        if (installing && !headless && e.CloseReason == CloseReason.UserClosing && MessageBox.Show(this, "Идёт установка сборки. Прервать её и закрыть лончер?\n\nНедоделанная папка уберётся при следующей установке этой версии.", "Kara Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { e.Cancel = true; return; }
        base.OnFormClosing(e);
        if (installing && !e.Cancel) lock (childGate) { installCancelled = true; try { var p = installChild; if (p != null && !p.HasExited) p.Kill(); } catch { } }  // the install stops: its child killed, no new one started, nothing half-made moved in
    }

    // ---- RT fixes published after this launcher was built: rtfix/lib of the launcher's repository, each checked against its index.tsv ----
    const string FixRepo = "https://raw.githubusercontent.com/alexander-zolkin/kara-launcher/main/rtfix/lib/";
    static Dictionary<string, string> fixIndex; static DateTime fixIndexAt;
    static readonly object fixLock = new object();
    static readonly object fixFileLock = new object();  // the heal and an install never write the same fix at once
    static bool FixFor(string sha, string fx) { lock (fixFileLock) return File.Exists(fx) || FromBundle(sha, fx) || FromRepo(sha, fx); }
    static bool FromRepo(string sha, string to) {
        Dictionary<string, string> ix;
        lock (fixLock) {
            if (fixIndex == null || (DateTime.UtcNow - fixIndexAt).TotalMinutes > 20) {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); bool ok = false;
                try {
                    foreach (var line in Gh.Get(FixRepo + "index.tsv", 15000).Split('\n')) {
                        var c = line.TrimEnd('\r').Split('\t');
                        if (c.Length >= 4 && c[0].Length == 64 && c[3].Trim().Length == 64) d[c[0]] = c[3].Trim().ToLowerInvariant();
                    }
                    ok = true;
                } catch { }  // offline: no fixes from the repository for half a minute (an install does not wait on each shader), then asked again
                fixIndex = d; fixIndexAt = ok ? DateTime.UtcNow : DateTime.UtcNow.AddMinutes(-19.5);
            }
            ix = fixIndex;
        }
        string want; if (!ix.TryGetValue(sha, out want)) return false;
        string part = to + ".part";
        try {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var req = (HttpWebRequest)WebRequest.Create(FixRepo + sha.ToLowerInvariant() + ".dxil");
            req.UserAgent = "KaraLauncher"; req.Timeout = 20000; req.ReadWriteTimeout = 30000;
            using (var resp = req.GetResponse()) using (var src = resp.GetResponseStream()) using (var dst = File.Create(part)) src.CopyTo(dst);
            if (Sha256(part) != want) { File.Delete(part); return false; }
            if (File.Exists(to)) File.Delete(to);
            File.Move(part, to); return true;
        } catch { try { if (File.Exists(part)) File.Delete(part); } catch { } return false; }
    }
    // --heal-rtfix: what each release-list refresh does for builds installed without the fix, without the window (tests, scripts);
    // exit 0 = some build got its fix, 1 = nothing to do, 2 = the card is not NVIDIA, 3 = a game runs (or another launcher has the folder)
    public int HealHeadless() {
        headless = true; sayLog = Path.Combine(homeDir, "install-cli.log");
        if (!gpuNvidia) { Say("heal: the card is not NVIDIA"); return 2; }
        if (AnyGameRunning()) { Say("heal: a game is running, nothing done"); return 3; }
        string lib = Path.Combine(homeDir, "rtfix"); int n = 0;
        bool gameRan = false;
        foreach (var d in new List<string>(verDirs)) { string h = HealRtFix(d, lib, () => { if (AnyGameRunning()) { gameRan = true; return false; } return true; }); if (h != null) { Say("heal: " + h + " got the RT fix"); n++; } }
        Say("heal: " + n + " build(s)" + (gameRan ? ", a game started meanwhile" : "")); return n > 0 ? 0 : gameRan ? 3 : 1;
    }
    // a build installed without the fix (no ready one for its programs then, nothing to compile one with) gets it once the repository
    // has fixes for all of its programs: checked after each release list, on NVIDIA, never while a game or an install runs
    static string HealRtFix(string dir, string lib, Func<bool> mayCopy) {
        try {
            string mk = Path.Combine(dir, "kara-rtfix.txt");
            if (!File.Exists(mk) || !File.ReadAllText(mk).TrimStart().StartsWith("none", StringComparison.OrdinalIgnoreCase)) return null;
            string bin = Path.Combine(dir, "bin"), sr = Path.Combine(bin, "shader-replace"), orig = Path.Combine(bin, "shader-replace-orig");
            if (!Directory.Exists(sr)) return null;
            Directory.CreateDirectory(lib);
            var plan = new List<KeyValuePair<string, string>>();
            foreach (var id in RtIds) {
                string f = Path.Combine(sr, id + ".compute.dxil"); if (!File.Exists(f)) continue;
                string o = Path.Combine(orig, id + ".compute.dxil");
                string h = Sha256(File.Exists(o) ? o : f), fx = Path.Combine(lib, h + ".dxil");
                if (!FixFor(h, fx)) return null;  // all of them or none
                plan.Add(new KeyValuePair<string, string>(f, fx));
            }
            if (plan.Count == 0) return null;
            if (mayCopy != null && !mayCopy()) return null;  // a game or an install started meanwhile: the next list refresh tries again
            Directory.CreateDirectory(orig);
            foreach (var kv in plan) { string o = Path.Combine(orig, Path.GetFileName(kv.Key)); if (!File.Exists(o)) File.Copy(kv.Key, o, false); File.Copy(kv.Value, kv.Key, true); }
            File.WriteAllText(mk, "ok " + plan.Count + " шейдеров света и теней с непрозрачными лучами (фикс из репозитория лончера, наложен " + DateTime.Now.ToString("dd.MM.yyyy") + ")\r\n", new UTF8Encoding(false));
            try { File.AppendAllText(Path.Combine(dir, "BUILD.txt"), "•  + RT-фикс Kara наложен " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ": " + plan.Count + " шейдеров из репозитория лончера; оригиналы в bin\\shader-replace-orig\r\n", new UTF8Encoding(false)); } catch { }
            return Path.GetFileName(dir);
        } catch { return null; }
    }

    // The RT fix by the original's SHA-256: <launcher>\rtfix\<sha of the build's own program>.dxil. A program not met before is built here:
    // its source from the release's tag (or Bandaid's package), the opaque-ray patch, dxc from the Windows SDK with the ports' flags.
    // Anything missing: nothing is replaced, and the build plays with «Свет неба» on «Полный свет».
    string ApplyRtFixAuto(PortRelease r, string root, string bin) {
        string sr = Path.Combine(bin, "shader-replace");
        if (!Directory.Exists(sr)) return "none в сборке нет папки shader-replace";
        string lib = Path.Combine(homeDir, "rtfix"); Directory.CreateDirectory(lib);
        var plan = new List<KeyValuePair<string, string>>(); var missing = new List<KeyValuePair<string, string>>();
        foreach (var id in RtIds) {
            string f = Path.Combine(sr, id + ".compute.dxil"); if (!File.Exists(f)) continue;
            string h = Sha256(f), fx = Path.Combine(lib, h + ".dxil");
            if (FixFor(h, fx)) plan.Add(new KeyValuePair<string, string>(f, fx)); else missing.Add(new KeyValuePair<string, string>(f, h));
        }
        if (plan.Count + missing.Count == 0) return "none в сборке нет шейдеров, которые чинит фикс";
        int built = 0;
        if (missing.Count > 0) {
            string dxc = FindDxc();
            if (dxc == null) return "none для " + missing.Count + " шейдеров этой версии готового фикса пока нет, а собрать его нечем (нужен dxc.exe из Windows SDK). Когда фикс появится в репозитории лончера, лончер наложит его сам";
            string work = Path.Combine(lib, "build-" + r.Port.Key + "-" + r.Ver); Directory.CreateDirectory(work);
            foreach (var m in missing) {
                string id = Path.GetFileName(m.Key).Substring(0, 16);
                Say("RT-фикс Kara: собираю шейдер " + id + " под " + r.Port.Name + " " + r.Ver + " (" + (built + 1) + " из " + missing.Count + ")…");
                string src, patched; int t, c;
                try { src = HlslFor(r, root, id); } catch (Exception ex) { return "none нет исходника " + id + ": " + ex.Message; }
                try { patched = OpaquePatch.Apply(src, out t, out c); } catch (Exception ex) { return "none " + id + ": " + ex.Message; }
                if (t == 0) return "none " + id + ": в исходнике не нашлось запросов лучей";
                string hl = Path.Combine(work, id + ".compute.hlsl"), dx = Path.Combine(work, id + ".compute.dxil");
                File.WriteAllText(hl, patched, new UTF8Encoding(false));
                try { FetchIncludes(r, root, patched, work, 0); } catch (Exception ex) { return "none " + id + ": не скачались его #include: " + ex.Message; }
                string err; if (!Dxc(dxc, hl, dx, out err)) return "none " + id + " не собрался: " + FirstLine(err);
                lock (fixFileLock) { string fxp = Path.Combine(lib, m.Value + ".dxil"); File.Copy(dx, fxp + ".part", true); if (File.Exists(fxp)) File.Delete(fxp); File.Move(fxp + ".part", fxp); }  // whole, under the lock the heal reads with
                File.AppendAllText(Path.Combine(lib, "index.txt"), m.Value + "\t" + id + "\t" + r.Port.Key + " " + r.Ver + "\tbuilt " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\t" + t + " templates, " + c + " calls\r\n");
                plan.Add(new KeyValuePair<string, string>(m.Key, Path.Combine(lib, m.Value + ".dxil"))); built++;
            }
        }
        string orig = Path.Combine(bin, "shader-replace-orig"); Directory.CreateDirectory(orig);
        foreach (var kv in plan) { File.Copy(kv.Key, Path.Combine(orig, Path.GetFileName(kv.Key)), true); File.Copy(kv.Value, kv.Key, true); }
        return "ok " + plan.Count + " шейдеров света и теней с непрозрачными лучами" + (built > 0 ? " (" + built + " собраны под эту версию)" : "");
    }
    // the files a source includes (Larp's view_heap_layout.hlsli and others), next to it in the work folder, as dxc looks for them
    static void FetchIncludes(PortRelease r, string root, string text, string work, int depth) {
        if (depth > 8) return;
        foreach (Match m in Regex.Matches(text, "^[ \\t]*#[ \\t]*include[ \\t]+\"([^\"]+)\"", RegexOptions.Multiline)) {
            string name = m.Groups[1].Value, dst = Path.Combine(work, name.Replace('/', '\\'));
            if (File.Exists(dst)) continue;
            string body = SourceFile(r, root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.WriteAllText(dst, body, new UTF8Encoding(false));
            FetchIncludes(r, root, body, work, depth + 1);
        }
    }
    static string HlslFor(PortRelease r, string root, string id) { return SourceFile(r, root, id + ".compute.hlsl"); }
    static string SourceFile(PortRelease r, string root, string name) {
        if (r.Port.Hlsl.Length > 0) return Gh.Get("https://raw.githubusercontent.com/" + r.Port.Repo + "/" + r.Tag + "/" + r.Port.Hlsl + name, 60000);
        foreach (var sub in new[] { @"src\shaders\replace", @"shaders\replace" }) { string f = Path.Combine(Path.Combine(root, sub), name); if (File.Exists(f)) return File.ReadAllText(f); }
        throw new Exception("в пакете нет " + name);
    }
    // dxc 1.6 of the Windows 11 SDK 22621 built the fixes checked in the game; else the newest SDK's
    static string FindDxc() {
        string kits = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Windows Kits\10\bin");
        string pref = Path.Combine(kits, @"10.0.22621.0\x64\dxc.exe"); if (File.Exists(pref)) return pref;
        string best = null; Version bv = null;
        try { foreach (var d in Directory.GetDirectories(kits)) { Version v; string f = Path.Combine(d, @"x64\dxc.exe"); if (File.Exists(f) && Version.TryParse(Path.GetFileName(d), out v) && (bv == null || v > bv)) { best = f; bv = v; } } } catch { }
        return best;
    }
    static bool Dxc(string dxc, string src, string dst, out string err) {
        var psi = new ProcessStartInfo(dxc, "-nologo -T cs_6_6 -E main -HV 2021 -O3 -Qstrip_reflect \"" + src + "\" -Fo \"" + dst + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        var sb = new StringBuilder();
        using (var p = new Process { StartInfo = psi }) {
            DataReceivedEventHandler add = (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            p.OutputDataReceived += add; p.ErrorDataReceived += add;
            lock (childGate) { if (installCancelled) throw new OperationCanceledException("установка прервана"); p.Start(); installChild = p; }
            p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit(); lock (childGate) installChild = null;
            if (installCancelled) throw new OperationCanceledException("установка прервана");
            lock (sb) err = sb.ToString();
            return p.ExitCode == 0 && File.Exists(dst) && new FileInfo(dst).Length > 0;
        }
    }
    // VODKA 0.7+ (its prepare-shaders made pipelines 3-4 times slower than the game on the RTX 4080 PC): the warm-up is the game's own
    // menu hold, which ends with "startup queue drained" once every listed pipeline is made (no input needed); then its window is closed (and after
    // 25 s more the process ended). The pipelines stay in the cache.
    static bool VodkaPrepares(string dir) { return IsVodka(dir) && Ver(BuildVersion(dir)) >= new Version(0, 7, 0); }
    void WatchVodkaWarm(string log) {
        DateTime? doneAt = null; bool closing = false;
        var tm = new Timer { Interval = 2000 };
        tm.Tick += (s, e) => {
            var ps = Process.GetProcessesByName("vodka");
            if (ps.Length == 0) { tm.Stop(); tm.Dispose(); return; }
            if (doneAt == null) {
                try {
                    using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                        if (fs.Length > 262144) fs.Seek(-262144, SeekOrigin.End);
                        string tail = new StreamReader(fs).ReadToEnd(); if (tail.IndexOf("startup queue drained", StringComparison.Ordinal) >= 0 || tail.IndexOf("render phases are built", StringComparison.Ordinal) >= 0) doneAt = DateTime.Now;
                    }
                } catch { }
                if (doneAt != null) status.Text = "Прогрев: всё собрано, закрываю игру…";
            } else if (!closing && (DateTime.Now - doneAt.Value).TotalSeconds >= 20) {
                closing = true; warmDone = true;
                foreach (var p in ps) { try { p.CloseMainWindow(); } catch { } }
            } else if (closing && (DateTime.Now - doneAt.Value).TotalSeconds >= 45) {
                foreach (var p in ps) { try { p.Kill(); } catch { } }
                tm.Stop(); tm.Dispose();
            }
        };
        tm.Start();
    }
}