// Kara Launcher: DLSS 5 (NVIDIA's neural rendering) in the ports, for RTX 50 cards. The ports only know DLSS Super Resolution, so the
// community OptiScaler build «DLSS 5 Optimised» (github.com/Skynizz/optiscaler-dlss5, GPL-3.0; DLSS 5 in OptiScaler by Dagherbou) goes
// next to the port's exe: it takes the game's DLSS calls and runs NVIDIA's model on the frame. NVIDIA's model nvngx_dlssnr.dll is neither
// shipped nor downloaded: the player imports their own once (Графика → DLSS 5). Before each start the launcher puts four files next to the
// exe (OptiScaler as winmm.dll, or dxgi.dll where the exe loads winmm late; its forwarder; the model; OptiScaler.ini) or, with DLSS 5 off,
// takes away exactly the files it put there (kara-dlss5.txt lists them). A file it did not put there is never touched.
// NVIDIA's own model starts only on RTX 50; on RTX 20-40 only a modified (unsigned) one runs. The card says which the GPU needs (1.4.1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

partial class MainForm {
    const string D5Ver = "1.3.0";
    const string D5Url = "https://github.com/Skynizz/optiscaler-dlss5/releases/download/v1.3.0/OptiScaler-DLSS5-1.3.0-win-x64.zip";
    const string D5Sha = "2f0ee88ac00848602c1422db19c29b3c992d3e0039675aa900a3cde9cf05dd8a";
    const string D5Mark = "kara-dlss5.txt", D5Off = "OptiScaler.ini.kara-off";
    static readonly string[] D5Pkgs = { "OptiScaler.dll", "OptiScaler.ini", "nvngx.dll_dlssnr.dll" };
    const string D5Help = "DLSS 5 дорисовывает свет и материалы нейросетью NVIDIA поверх кадра DLSS. Официально работает только на RTX 50 с драйвером 616.56 и новее. На RTX 20–40 оригинальная модель NVIDIA не запускается: там работает только изменённая (неофициально), и FPS падает сильнее — начни с «Вкл · быстрее».\n\n" +
        "Порты сами DLSS 5 не умеют, поэтому лаунчер кладёт рядом с игрой OptiScaler «DLSS 5 Optimised» (открытый мод, GPL-3.0). Когда DLSS 5 выключен, лаунчер его убирает.\n\n" +
        "Модели NVIDIA (nvngx_dlssnr.dll) в лаунчере нет: это файл NVIDIA, лаунчер его не скачивает и не раздаёт. Найди её сам и нажми «Импорт DLL». Если модель скачал RHI (%LOCALAPPDATA%\\RHI\\DLSS-NR), «Импорт DLL» сразу откроет её.\n\n" +
        "В игре: Insert — меню OptiScaler, вкладка DLSS 5; F6 — сравнить с DLSS 5 и без. DLSS 5 заметно снижает FPS. Неофициально: NVIDIA и авторы портов это не поддерживают.";
    DarkSelect cDlss5; Card d5Card; GlowButton d5Import; ToolTip d5Tip; volatile bool d5Fetching; volatile string d5FetchErr;
    string D5Dir { get { return Path.Combine(homeDir, "dlss5"); } }
    string D5Model { get { return Path.Combine(D5Dir, "nvngx_dlssnr.dll"); } }
    string D5Pkg { get { return Path.Combine(D5Dir, "optiscaler-" + D5Ver); } }

    // the card on «Графика»: the mode and the import button; called while the window is built, before it is scaled
    void BuildDlss5(Page gp) {
        cDlss5 = new DarkSelect(new[] { "Выкл", "Вкл · качество", "Вкл · быстрее" });
        try { int v; if (int.TryParse(File.ReadAllText(Path.Combine(D5Dir, "mode.txt")).Trim(), out v) && v > 0 && v < 3 && File.Exists(D5Model)) cDlss5.SelectedIndex = v; } catch { }
        const int w = 996, sw = 250, bw = 170;
        d5Card = new Card { Location = new Point(24, 582), Size = new Size(w, 84), Title = "DLSS 5 · нейрорендеринг", TextRight = sw + bw + 24 };
        cDlss5.Location = new Point(w - sw - 18, 24); cDlss5.Size = new Size(sw, 36); cDlss5.BackColor = UI.Card;
        d5Import = new GlowButton { Text = "Импорт DLL", Glyph = "", Primary = false, Font = UI.F(9.5f, FontStyle.Bold), Location = new Point(w - sw - 18 - 12 - bw, 24), Size = new Size(bw, 36), BackColor = UI.Card };
        d5Import.Click += (s, e) => ImportDlss5();
        cDlss5.SelectedIndexChanged += (s, e) => {
            if (cDlss5.SelectedIndex > 0 && !File.Exists(D5Model)) { ImportDlss5(); if (!File.Exists(D5Model)) { cDlss5.SelectedIndex = 0; return; } }
            try { Directory.CreateDirectory(D5Dir); File.WriteAllText(Path.Combine(D5Dir, "mode.txt"), cDlss5.SelectedIndex.ToString()); } catch { }
            if (cDlss5.SelectedIndex > 0) FetchDlss5Pkg();
            UpdateDlss5Card();
        };
        d5Card.Controls.Add(cDlss5); d5Card.Controls.Add(d5Import); gp.Controls.Add(d5Card);
        d5Tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 30000 };
        d5Tip.SetToolTip(d5Card, D5Help); d5Tip.SetToolTip(d5Import, D5Help);
        if (cDlss != null) cDlss.SelectedIndexChanged += (s, e) => UpdateDlss5Card();
        UpdateDlss5Card();
    }
    void UpdateDlss5Card() {
        if (d5Card == null) return;
        string desc;
        if (d5Fetching) desc = "Скачиваю OptiScaler для DLSS 5…";
        else if (!File.Exists(D5Model)) desc = FindDlss5Model() != null ? "Модель nvngx_dlssnr.dll есть в папке RHI: нажми «Импорт DLL»."
            : GpuGen >= 20 && GpuGen < 50 ? "На RTX " + GpuGen + " нужна изменённая nvngx_dlssnr.dll: найди её сам и импортируй."
            : "Для RTX 50, поверх DLSS. Модель nvngx_dlssnr.dll найди сам и импортируй.";
        else {
            bool signed = D5Info("signed") == "1", older = GpuGen >= 20 && GpuGen < 50;
            desc = "nvngx_dlssnr.dll " + D5Info("version") + (signed && older ? " · оригинал NVIDIA: на RTX " + GpuGen + " не запустится"
                : (signed ? " · подпись NVIDIA" : older ? " · изменённая" : " · без подписи NVIDIA") + (GpuGen > 0 ? " · в игре Insert → DLSS 5" : " · видеокарта не RTX"));
            if (cDlss5.SelectedIndex > 0 && cDlss != null && cDlss.SelectedIndex >= 4) desc = "DLSS выключен, а DLSS 5 работает только поверх него: включи DLSS выше.";
            else if (cDlss5.SelectedIndex > 0 && d5FetchErr != null) desc = "OptiScaler не скачался: " + d5FetchErr + ". «Играть» попробует ещё раз.";
            else if (cDlss5.SelectedIndex > 0 && !D5PkgReady()) desc = "OptiScaler для DLSS 5 ещё не скачан: лаунчер скачает его при «Играть».";
        }
        d5Card.Desc = desc; d5Card.Invalidate();
    }
    string D5Info(string key) {
        try { foreach (var l in File.ReadAllLines(Path.Combine(D5Dir, "model.txt"))) if (l.StartsWith(key + "=")) return l.Substring(key.Length + 1); } catch { }
        return "";
    }

    void ImportDlss5() {
        if (AnyGameRunning()) { MessageBox.Show("Сначала закрой игру: модель DLSS 5 лежит рядом с ней и сейчас занята.", "DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        string f;
        using (var d = new OpenFileDialog { Title = "Модель DLSS 5 от NVIDIA: nvngx_dlssnr.dll", Filter = "Модель DLSS 5 (nvngx_dlssnr.dll)|nvngx_dlssnr.dll|Все DLL (*.dll)|*.dll", CheckFileExists = true, RestoreDirectory = true }) {
            string found = FindDlss5Model();  // RHI's download, if there is one: the dialog opens on it
            if (found != null) { d.InitialDirectory = Path.GetDirectoryName(found); d.FileName = Path.GetFileName(found); }
            if (d.ShowDialog(this) != DialogResult.OK) return;
            f = d.FileName;
        }
        string why = CheckDlss5Dll(f);
        if (why != null) { MessageBox.Show(why, "DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        status.Text = "Проверяю подпись DLL…"; status.Refresh();
        bool signed = NvidiaSigned(f);
        if (!signed && MessageBox.Show("Эта DLL не подписана NVIDIA, то есть её изменили. Так делают, чтобы DLSS 5 запускался на RTX 20–40. Что ещё в ней поменяли, лаунчер знать не может: она может уронить игру или оказаться вирусом.\n\nВсё равно импортировать?",
            "DLSS 5", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { status.Text = "DLL не импортирована."; return; }
        if (signed && GpuGen >= 20 && GpuGen < 50 && MessageBox.Show("Это оригинальная модель NVIDIA. На RTX " + GpuGen + " она не запускается: NVIDIA пока включила DLSS 5 только для RTX 50. "
            + "Игра пойдёт как обычно, просто без DLSS 5. На RTX " + GpuGen + " работает только изменённая модель (неофициально).\n\nВсё равно импортировать эту?",
            "DLSS 5", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) { status.Text = "DLL не импортирована."; return; }
        string ver = DllVer(f);
        try {
            Directory.CreateDirectory(D5Dir);
            string part = D5Model + ".part";
            try {
                File.Copy(f, part, true);
                if (File.Exists(D5Model)) File.Replace(part, D5Model, null); else File.Move(part, D5Model);
            } finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }
            File.WriteAllText(Path.Combine(D5Dir, "model.txt"), "version=" + ver + "\r\nsigned=" + (signed ? "1" : "0") + "\r\n", new UTF8Encoding(false));
        } catch (Exception ex) {
            MessageBox.Show("Не получилось скопировать DLL: " + ex.Message + "\n\nЕсли игра запущена с DLSS 5, закрой её и попробуй ещё раз.", "DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        status.Text = "DLSS 5: модель " + ver + " импортирована. Выбери «Вкл» и нажми «Играть».";
        if (cDlss5.SelectedIndex > 0) FetchDlss5Pkg();
        UpdateDlss5Card();
    }
    // null = looks like NVIDIA's model; otherwise why not (a size, PE and name check: the model itself is not documented)
    static string CheckDlss5Dll(string f) {
        try {
            long len = new FileInfo(f).Length;
            if (len < 20L * 1024 * 1024)
                return "Это не модель DLSS 5: файл всего " + (len / 1024) + " КБ, а модель весит больше 100 МБ." +
                    (Path.GetFileName(f).Equals("nvngx.dll_dlssnr.dll", StringComparison.OrdinalIgnoreCase) ? "\n\nnvngx.dll_dlssnr.dll — переходник из OptiScaler, его лаунчер ставит сам. Нужна nvngx_dlssnr.dll." : "");
            using (var st = File.OpenRead(f)) using (var br = new BinaryReader(st)) {
                if (br.ReadUInt16() != 0x5A4D) return "Это не DLL.";
                st.Position = 0x3C; st.Position = br.ReadInt32();
                if (br.ReadUInt32() != 0x4550) return "Это не DLL.";
                if (br.ReadUInt16() != 0x8664) return "Это не 64-битная DLL, а игре нужна 64-битная.";
                st.Position += 16; if ((br.ReadUInt16() & 0x2000) == 0) return "Это программа, а не DLL.";
            }
            var fv = FileVersionInfo.GetVersionInfo(f);
            string tag = string.Join(" ", new[] { Path.GetFileName(f), fv.OriginalFilename, fv.InternalName, fv.FileDescription, fv.ProductName });
            if (tag.IndexOf("dlssnr", StringComparison.OrdinalIgnoreCase) < 0 && tag.IndexOf("Neural Render", StringComparison.OrdinalIgnoreCase) < 0)
                return "Похоже, это не модель DLSS 5: «" + (fv.FileDescription ?? Path.GetFileName(f)).Trim() + "». Нужна nvngx_dlssnr.dll (NVIDIA DLSS Neural Rendering).";
        } catch (Exception ex) { return "Не читается: " + ex.Message; }
        return null;
    }
    static string DllVer(string f) {
        try { var fv = FileVersionInfo.GetVersionInfo(f); return fv.FileMajorPart + "." + fv.FileMinorPart + "." + fv.FileBuildPart + "." + fv.FilePrivatePart; } catch { return "?"; }
    }

    // Authenticode, checked by Windows, and signed by NVIDIA
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WtFile { public int cbStruct; public string path; public IntPtr hFile; public IntPtr pgKnownSubject; }
    [StructLayout(LayoutKind.Sequential)]
    struct WtData {
        public int cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public int dwUIChoice, fdwRevocationChecks, dwUnionChoice;
        public IntPtr pFile; public int dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public int dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
    }
    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, IntPtr data);
    static bool NvidiaSigned(string f) {
        IntPtr pf = IntPtr.Zero, pd = IntPtr.Zero;
        try {
            var fi = new WtFile { cbStruct = Marshal.SizeOf(typeof(WtFile)), path = f };
            pf = Marshal.AllocHGlobal(fi.cbStruct); Marshal.StructureToPtr(fi, pf, false);
            var d = new WtData { cbStruct = Marshal.SizeOf(typeof(WtData)), dwUIChoice = 2, dwUnionChoice = 1, pFile = pf, dwProvFlags = 0x1000 };
            pd = Marshal.AllocHGlobal(d.cbStruct); Marshal.StructureToPtr(d, pd, false);
            if (WinVerifyTrust(new IntPtr(-1), new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), pd) != 0) return false;
            var cert = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(f);
            string cn = new System.Security.Cryptography.X509Certificates.X509Certificate2(cert).GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false) ?? "";
            return cn.StartsWith("NVIDIA Corporation", StringComparison.OrdinalIgnoreCase);
        } catch { return false; }
        finally {
            if (pd != IntPtr.Zero) { Marshal.DestroyStructure(pd, typeof(WtData)); Marshal.FreeHGlobal(pd); }
            if (pf != IntPtr.Zero) { Marshal.DestroyStructure(pf, typeof(WtFile)); Marshal.FreeHGlobal(pf); }
        }
    }
    // the newest NVIDIA RTX generation in the PC (60, 50, 40, 30, 20; 1 = an RTX not known here; 0 = none): NVIDIA's own model starts on 50 and newer
    static int? gpuGen;
    static int GpuGen { get { if (gpuGen == null) gpuGen = DetectGpuGen(); return gpuGen.Value; } }
    static bool Rtx50 { get { return GpuGen >= 50; } }
    static int DetectGpuGen() {
        int best = 0;
        try {
            using (var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                if (cls != null) foreach (var sub in cls.GetSubKeyNames()) {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    try { using (var k = cls.OpenSubKey(sub)) if (k != null) best = Math.Max(best, GpuGenOf(Convert.ToString(k.GetValue("DriverDesc")))); } catch { }
                }
        } catch { }
        return best;
    }
    static int GpuGenOf(string d) {
        if (string.IsNullOrEmpty(d)) return 0;
        var ic = RegexOptions.IgnoreCase;
        if (Regex.IsMatch(d, @"RTX\s*60[5-9]0|Rubin", ic)) return 60;
        if (Regex.IsMatch(d, @"RTX\s*50[5-9]0|Blackwell", ic)) return 50;
        if (Regex.IsMatch(d, @"RTX\s*40[5-9]0|\bAda\b", ic)) return 40;  // GeForce RTX 40, RTX 2000-6000 Ada (SFF) Generation
        if (Regex.IsMatch(d, @"RTX\s*30[5-9]0|RTX\s*A\d{3,4}\b", ic)) return 30;  // GeForce RTX 30, RTX A500-A6000
        if (Regex.IsMatch(d, @"RTX\s*20[5-8]0|TITAN\s*RTX|Quadro\s*RTX", ic)) return 20;
        return Regex.IsMatch(d, @"\bRTX\b", ic) ? 1 : 0;
    }
    // nvngx_dlssnr.dll that RHI downloaded (%LOCALAPPDATA%\RHI\DLSS-NR), the newest; null = none. Only offered in «Импорт DLL», never copied by itself
    static string FindDlss5Model() {
        try {
            string la = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(la)) return null;
            string r = Path.Combine(la, @"RHI\DLSS-NR"), best = null; DateTime bt = DateTime.MinValue;
            if (!Directory.Exists(r)) return null;
            foreach (var f in Directory.GetFiles(r, "nvngx_dlssnr.dll", SearchOption.AllDirectories)) { var t = File.GetLastWriteTimeUtc(f); if (best == null || t > bt) { bt = t; best = f; } }
            return best;
        } catch { return null; }
    }

    // OptiScaler «DLSS 5 Optimised», the release zip pinned by SHA-256: only its three files are kept (plus its README)
    bool D5PkgReady() { foreach (var n in D5Pkgs) if (!File.Exists(Path.Combine(D5Pkg, n))) return false; return true; }
    void FetchDlss5Pkg() {
        if (d5Fetching || D5PkgReady()) return;
        d5Fetching = true; d5FetchErr = null; UpdateDlss5Card();
        new Thread(() => {
            string err = null;
            try {
                Directory.CreateDirectory(D5Dir);
                string zip = Path.Combine(D5Dir, "OptiScaler-DLSS5-" + D5Ver + "-win-x64.zip"), tmp = D5Pkg + ".tmp";
                Fetch(D5Url, zip, D5Sha, "OptiScaler DLSS 5");
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                using (var z = ZipFile.OpenRead(zip))
                    foreach (var en in z.Entries) if (Array.IndexOf(D5Pkgs, en.Name) >= 0 || en.Name == "README.txt") en.ExtractToFile(Path.Combine(tmp, en.Name), true);
                foreach (var n in D5Pkgs) if (!File.Exists(Path.Combine(tmp, n))) throw new Exception("в архиве нет " + n);
                if (Directory.Exists(D5Pkg)) Directory.Delete(D5Pkg, true);
                Directory.Move(tmp, D5Pkg);
                try { File.Delete(zip); } catch { }
            } catch (Exception ex) { err = FirstLine(ex.Message); }
            d5FetchErr = err; d5Fetching = false;
            try { BeginInvoke((Action)(() => { status.Text = err == null ? "OptiScaler для DLSS 5 скачан, можно играть." : "OptiScaler для DLSS 5 не скачался: " + err; UpdateDlss5Card(); })); } catch { }
        }) { IsBackground = true }.Start();
    }

    // Before a start. DLSS 5 on: its files next to the exe; off, or the warm-up: the launcher's own files away. false = do not start (note says why)
    bool Dlss5BeforePlay(string bin, string exe, bool preload, out string note) {
        note = null;
        try {
            bool want = !preload && cDlss5 != null && cDlss5.SelectedIndex > 0;
            if (want && !File.Exists(D5Model)) { want = false; note = "DLSS 5 не включён: нет модели nvngx_dlssnr.dll (Графика → Импорт DLL)."; }
            if (want && cDlss.SelectedIndex >= 4) { want = false; note = "DLSS 5 не включён: он работает поверх DLSS, а DLSS выключен."; }
            if (want && !D5PkgReady()) { FetchDlss5Pkg(); note = "Секунду: лаунчер качает OptiScaler для DLSS 5. Нажми «Играть», когда скачается."; return false; }
            if (!want) { RemoveDlss5(bin); return true; }
            string foreign = PutDlss5(bin, exe);
            if (foreign != null) RemoveDlss5(bin);  // none of the launcher's files stays half on: the game starts without DLSS 5
            note = foreign != null ? "DLSS 5 не включён: рядом с игрой уже лежит чужой " + foreign + " (другой мод?). Убери его или выключи DLSS 5." : "DLSS 5 включён: Insert в игре — меню OptiScaler.";
        } catch (Exception ex) {
            // its files could not be put or taken away (another program holds one): half there, the game would start with OptiScaler
            try { RemoveDlss5(bin); note = "DLSS 5 не включён: " + FirstLine(ex.Message); }
            catch (Exception ex2) { note = "Игра не запущена: не получилось убрать файлы DLSS 5 из папки сборки (" + FirstLine(ex2.Message) + "). Их держит другая программа: закрой её или подожди минуту и нажми «Играть» ещё раз."; return false; }
        }
        return true;
    }
    // null, or the name of a file in the way that the launcher did not put there (then nothing is changed)
    string PutDlss5(string bin, string exe) {
        var own = ReadD5Mark(bin);
        string proxy = StaticImports(exe).Contains("winmm.dll") ? "winmm.dll" : "dxgi.dll";
        string ini = Path.Combine(bin, "OptiScaler.ini"), off = Path.Combine(bin, D5Off);
        // ours = listed in kara-dlss5.txt and still the very file put there (size and time); the ini is ours by name (the menu edits it)
        foreach (var n in new[] { proxy, "nvngx.dll_dlssnr.dll", "nvngx_dlssnr.dll", "OptiScaler.ini" })
            if (File.Exists(Path.Combine(bin, n)) && (n == "OptiScaler.ini" ? !own.ContainsKey(n) : !Ours(Path.Combine(bin, n), own))) return n;
        if (!File.Exists(ini) && File.Exists(off)) { File.Move(off, ini); own["OptiScaler.ini"] = "config"; WriteD5Mark(bin, own); }  // the settings of the last time
        foreach (var n in new[] { "winmm.dll", "dxgi.dll" })
            if (n != proxy && Ours(Path.Combine(bin, n), own)) { File.Delete(Path.Combine(bin, n)); own.Remove(n); WriteD5Mark(bin, own); }
        Link(Path.Combine(D5Pkg, "OptiScaler.dll"), bin, proxy, own);
        Link(Path.Combine(D5Pkg, "nvngx.dll_dlssnr.dll"), bin, "nvngx.dll_dlssnr.dll", own);
        Link(D5Model, bin, "nvngx_dlssnr.dll", own);
        // OptiScaler.ini: the package's one with the installer's keys the first time; later only the mode, when it changed (the menu's own settings stay)
        string mode = cDlss5.SelectedIndex.ToString(), had;
        bool fresh = !File.Exists(ini);
        var set = new List<string[]>();
        if (fresh) {
            set.Add(new[] { "Upscalers", "Dx12Upscaler", "dlss" });
            set.Add(new[] { "Log", "LogToFile", "true" }); set.Add(new[] { "Log", "LogLevel", "2" });
            foreach (var kv in new[] { "CacheEnabled=true", "PreSr=true", "WorkingScale=0.67", "JbuUpsample=true", "CacheRefreshBlend=1.0", "WhitePointSource=3" }) {
                int eq = kv.IndexOf('='); set.Add(new[] { "DlssNr", kv.Substring(0, eq), kv.Substring(eq + 1) });
            }
        }
        if (fresh || !own.TryGetValue("mode", out had) || had != mode) {
            set.Add(new[] { "DlssNr", "Enabled", "true" });
            set.Add(new[] { "DlssNr", "CacheInterval", mode == "2" ? "2" : "1" });  // «быстрее»: the model every other frame, as the fork's Performance preset
        }
        if (set.Count > 0) File.WriteAllText(ini, IniSet(File.ReadAllText(fresh ? Path.Combine(D5Pkg, "OptiScaler.ini") : ini), set), new UTF8Encoding(false));
        own["OptiScaler.ini"] = "config"; own["mode"] = mode; WriteD5Mark(bin, own);
        return null;
    }
    void RemoveDlss5(string bin) {
        string mark = Path.Combine(bin, D5Mark);
        if (!File.Exists(mark)) return;
        var own = ReadD5Mark(bin, true);  // unreadable now: an exception, so the mark stays and its files do not turn "foreign"
        // the DLLs first: if one is held, the ini and the mark stay as they are and the next start tries again
        foreach (var n in D5Names) if (n != "OptiScaler.ini" && own.ContainsKey(n) && Ours(Path.Combine(bin, n), own)) File.Delete(Path.Combine(bin, n));
        string ini = Path.Combine(bin, "OptiScaler.ini");
        if (own.ContainsKey("OptiScaler.ini") && File.Exists(ini)) { string off = Path.Combine(bin, D5Off); if (File.Exists(off)) File.Delete(off); File.Move(ini, off); }  // kept for the next time
        File.Delete(mark);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string target, IntPtr sa);
    static void Link(string src, string bin, string name, Dictionary<string, string> own) {
        string dst = Path.Combine(bin, name);
        if (File.Exists(dst) && Stamp(dst) == Stamp(src)) { own[name] = Stamp(dst); return; }
        if (File.Exists(dst)) File.Delete(dst);
        if (!CreateHardLink(dst, src, IntPtr.Zero)) File.Copy(src, dst);  // another drive: a copy
        own[name] = Stamp(dst); WriteD5Mark(bin, own);
    }
    static string Stamp(string f) { var fi = new FileInfo(f); return fi.Length + "\t" + fi.LastWriteTimeUtc.Ticks; }
    static bool Ours(string f, Dictionary<string, string> own) { string v; return File.Exists(f) && own.TryGetValue(Path.GetFileName(f), out v) && v == Stamp(f); }
    // the only names the launcher ever puts next to the exe: a key outside them in kara-dlss5.txt is never acted on
    static readonly string[] D5Names = { "winmm.dll", "dxgi.dll", "nvngx.dll_dlssnr.dll", "nvngx_dlssnr.dll", "OptiScaler.ini" };
    static Dictionary<string, string> ReadD5Mark(string bin, bool strict = false) {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var l in File.ReadAllLines(Path.Combine(bin, D5Mark))) { int t = l.IndexOf('\t'); if (t > 0 && !l.StartsWith("#")) d[l.Substring(0, t)] = l.Substring(t + 1); } } catch { if (strict) throw; }
        return d;
    }
    static void WriteD5Mark(string bin, Dictionary<string, string> d) {
        var sb = new StringBuilder("# Kara Launcher: DLSS 5 files it put here; it removes them when DLSS 5 is off\r\n");
        foreach (var kv in d) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append("\r\n");
        File.WriteAllText(Path.Combine(bin, D5Mark), sb.ToString(), new UTF8Encoding(false));
    }
    // section/key/value lines set in an ini: a key already there is replaced, a missing one goes at the end of its section
    static string IniSet(string text, List<string[]> set) {
        var outp = new List<string>(); var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string sec = null;
        Action<string> flush = s => { if (s != null) foreach (var e in set) if (string.Equals(e[0], s, StringComparison.OrdinalIgnoreCase) && done.Add(e[0] + "." + e[1])) outp.Add(e[1] + "=" + e[2]); };
        foreach (var l in text.Replace("\r\n", "\n").Split('\n')) {
            var m = Regex.Match(l, @"^\[(.+)\]\s*$");
            if (m.Success) { flush(sec); sec = m.Groups[1].Value; outp.Add(l); continue; }
            var kv = Regex.Match(l, @"^([A-Za-z0-9_]+)=");
            string[] hit = null;
            if (kv.Success && sec != null) foreach (var e in set) if (string.Equals(e[0], sec, StringComparison.OrdinalIgnoreCase) && string.Equals(e[1], kv.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) hit = e;
            if (hit != null) { outp.Add(hit[1] + "=" + hit[2]); done.Add(hit[0] + "." + hit[1]); } else outp.Add(l);
        }
        flush(sec);
        foreach (var e in set) if (done.Add(e[0] + "." + e[1])) { outp.Add("[" + e[0] + "]"); outp.Add(e[1] + "=" + e[2]); }
        return string.Join("\r\n", outp).TrimEnd('\r', '\n') + "\r\n";
    }
    // the DLLs an exe imports when it loads (not the delay-loaded ones), lower case
    static HashSet<string> StaticImports(string exe) {
        var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try {
            var b = File.ReadAllBytes(exe); int pe = BitConverter.ToInt32(b, 0x3C);
            int nsec = BitConverter.ToUInt16(b, pe + 6), optSize = BitConverter.ToUInt16(b, pe + 20), opt = pe + 24;
            int dd = opt + (BitConverter.ToUInt16(b, opt) == 0x20b ? 112 : 96), sec = opt + optSize;
            if (BitConverter.ToUInt32(b, dd - 4) < 2) return res;  // NumberOfRvaAndSizes: no import directory
            uint imp = BitConverter.ToUInt32(b, dd + 8);
            Func<uint, int> off = rva => {
                for (int i = 0; i < nsec; i++) {
                    int s = sec + i * 40; uint va = BitConverter.ToUInt32(b, s + 12), vs = BitConverter.ToUInt32(b, s + 8), raw = BitConverter.ToUInt32(b, s + 20), rs = BitConverter.ToUInt32(b, s + 16);
                    if (rva >= va && rva < va + Math.Max(vs, rs)) return rva - va < rs ? (int)(rva - va + raw) : -1;
                }
                return -1;
            };
            int o = imp == 0 ? -1 : off(imp);
            while (o >= 0) {
                uint name = BitConverter.ToUInt32(b, o + 12); if (name == 0) break;
                int n = off(name), e = n; while (b[e] != 0) e++;
                res.Add(Encoding.ASCII.GetString(b, n, e - n).ToLowerInvariant()); o += 20;
            }
        } catch { }
        return res;
    }
}
