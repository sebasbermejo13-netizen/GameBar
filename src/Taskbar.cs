// Barra de tareas: ajustes propios (barra_tareas.json, mismo formato que TranslucentTB)
// y el motor que aplica el estilo usando ExplorerTAP.dll (componente de TranslucentTB, GPLv3).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace BarraJuegos
{
    static class Ttb
    {
        public static readonly string[] StateKeys =
        {
            "desktop_appearance", "visible_window_appearance", "maximized_window_appearance",
            "start_opened_appearance", "search_opened_appearance", "task_view_opened_appearance"
        };
        public static string[] StateNames { get { return new[] { L.T("Escritorio"), L.T("Ventana abierta"), L.T("Maximizada"), L.T("Inicio"), L.T("Búsqueda"), L.T("Vista de tareas") }; } }   // según el idioma
        public static readonly string[] AccentKeys = { "normal", "opaque", "clear", "acrylic", "blur" };
        public static string[] AccentNames { get { return new[] { L.T("Normal"), L.T("Opaco"), L.T("Transparente"), L.T("Acrílico"), L.T("Desenfoque") }; } }   // según el idioma

        public static string OwnPath { get { return Path.Combine(Program.BaseDir, "barra_tareas.json"); } }

        // Ajustes propios; la primera vez se importan los de TranslucentTB si existen
        public static Dictionary<string, object> LoadOwn(Settings cfg)
        {
            Dictionary<string, object> cur;
            if (File.Exists(OwnPath) && TryRead(OwnPath, out cur)) return cur;
            if (!File.Exists(OwnPath))
            {
                Dictionary<string, object> d = null;
                string old = Locate(cfg);
                if (old != null && File.Exists(old)) d = Load(old);
                if (d == null || d.Count <= 1)
                {
                    d = Load(null);
                    SetAccent(d, 0, 2); // escritorio: transparente
                    SetColor(d, 0, Color.FromArgb(0, 0, 0, 0));
                }
                Save(OwnPath, d);
                return d;
            }
            return Load(OwnPath);
        }

        public static void CloseTranslucentTB()
        {
            try { foreach (var p in Process.GetProcessesByName("TranslucentTB")) { try { p.Kill(); } catch { } } } catch { }
        }

        public static bool Running
        {
            get { try { return Process.GetProcessesByName("TranslucentTB").Length > 0; } catch { return false; } }
        }

        // Devuelve la ruta del settings.json (o null) y guarda la ruta del programa si lo encuentra abierto
        public static string Locate(Settings cfg)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("TranslucentTB"))
                {
                    try
                    {
                        string exe = p.MainModule.FileName;
                        if (!exe.Equals(cfg.TtbPath, StringComparison.OrdinalIgnoreCase)) { cfg.TtbPath = exe; cfg.Save(); }
                    }
                    catch { }
                }
            }
            catch { }

            // versión de la Microsoft Store
            try
            {
                string pk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                foreach (var d in Directory.GetDirectories(pk, "*TranslucentTB*"))
                    return Path.Combine(d, "RoamingState", "settings.json");
            }
            catch { }

            // versión portable: settings.json junto al programa
            if (!string.IsNullOrEmpty(cfg.TtbPath) && File.Exists(cfg.TtbPath))
                return Path.Combine(Path.GetDirectoryName(cfg.TtbPath), "settings.json");
            return null;
        }

        public static void Start(Settings cfg)
        {
            if (Running || string.IsNullOrEmpty(cfg.TtbPath) || !File.Exists(cfg.TtbPath)) return;
            try { Process.Start(new ProcessStartInfo(cfg.TtbPath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(cfg.TtbPath) }); } catch { }
        }

        // ---------------- JSON ----------------

        public static Dictionary<string, object> Load(string path)
        {
            try
            {
                if (path != null && File.Exists(path))
                {
                    string txt = File.ReadAllText(path);
                    var d = new JavaScriptSerializer().DeserializeObject(txt) as Dictionary<string, object>;
                    if (d != null) return d;
                }
            }
            catch { }
            return new Dictionary<string, object> { { "$schema", "https://TranslucentTB.github.io/settings.schema.json" } };
        }

        // Lectura segura: si el archivo se está reemplazando en ese instante, reintenta; si no puede, devuelve false
        public static bool TryRead(string path, out Dictionary<string, object> doc)
        {
            doc = null;
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    if (!File.Exists(path)) { System.Threading.Thread.Sleep(25); continue; }
                    string txt;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) txt = sr.ReadToEnd();
                    var d = new JavaScriptSerializer().DeserializeObject(txt) as Dictionary<string, object>;
                    if (d != null) { doc = d; return true; }
                }
                catch { }
                System.Threading.Thread.Sleep(25);
            }
            return false;
        }

        public static bool Save(string path, Dictionary<string, object> doc)
        {
            if (path == null) return false;
            string json = new JavaScriptSerializer().Serialize(doc);
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                    Directory.CreateDirectory(dir);
                    string tmp = Path.GetFullPath(path) + ".tmp";
                    File.WriteAllText(tmp, json);
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                    return true;
                }
                catch { System.Threading.Thread.Sleep(30); }
            }
            return false;
        }

        static Dictionary<string, object> Obj(Dictionary<string, object> doc, string key)
        {
            object o;
            var d = doc.TryGetValue(key, out o) ? o as Dictionary<string, object> : null;
            if (d == null) { d = new Dictionary<string, object>(); doc[key] = d; }
            return d;
        }

        public static int GetAccent(Dictionary<string, object> doc, int state)
        {
            object v;
            if (Obj(doc, StateKeys[state]).TryGetValue("accent", out v))
            {
                int i = Array.IndexOf(AccentKeys, (v as string ?? "").ToLowerInvariant());
                if (i >= 0) return i;
            }
            return 0;
        }

        public static void SetAccent(Dictionary<string, object> doc, int state, int accent)
        {
            Obj(doc, StateKeys[state])["accent"] = AccentKeys[accent];
        }

        public static Color GetColor(Dictionary<string, object> doc, int state)
        {
            object v;
            if (Obj(doc, StateKeys[state]).TryGetValue("color", out v))
            {
                string s = (v as string ?? "").TrimStart('#');
                try
                {
                    if (s.Length == 6) s += "FF";
                    if (s.Length == 8)
                        return Color.FromArgb(int.Parse(s.Substring(6, 2), NumberStyles.HexNumber), int.Parse(s.Substring(0, 2), NumberStyles.HexNumber),
                            int.Parse(s.Substring(2, 2), NumberStyles.HexNumber), int.Parse(s.Substring(4, 2), NumberStyles.HexNumber));
                }
                catch { }
            }
            return Color.FromArgb(0, 0, 0, 0);
        }

        public static void SetColor(Dictionary<string, object> doc, int state, Color c)
        {
            Obj(doc, StateKeys[state])["color"] = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2") + c.A.ToString("X2");
        }

        public static bool GetEnabled(Dictionary<string, object> doc, int state)
        {
            if (state == 0) return true;
            object v;
            return Obj(doc, StateKeys[state]).TryGetValue("enabled", out v) && v is bool && (bool)v;
        }

        public static void SetEnabled(Dictionary<string, object> doc, int state, bool on)
        {
            if (state > 0) Obj(doc, StateKeys[state])["enabled"] = on;
        }

        public static bool GetLine(Dictionary<string, object> doc)
        {
            object v;
            return !(Obj(doc, StateKeys[0]).TryGetValue("show_line", out v) && v is bool && !(bool)v);
        }

        public static void SetLine(Dictionary<string, object> doc, bool on)
        {
            foreach (var k in StateKeys) Obj(doc, k)["show_line"] = on;
        }

        public static bool GetHideTray(Dictionary<string, object> doc)
        {
            object v;
            return doc.TryGetValue("hide_tray", out v) && v is bool && (bool)v;
        }

        public static void SetHideTray(Dictionary<string, object> doc, bool on) { doc["hide_tray"] = on; }
    }
}

namespace BarraJuegos
{
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    [ComImport, Guid("5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarAppearanceService
    {
        [PreserveSig] int SetTaskbarAppearance(IntPtr taskbar, int brush, uint color);
        [PreserveSig] int SetTaskbarBlur(IntPtr taskbar, uint color, float blurAmount);
        [PreserveSig] int ReturnTaskbarToDefaultAppearance(IntPtr taskbar);
        [PreserveSig] int SetTaskbarBorderVisibility(IntPtr taskbar, int visible);
        [PreserveSig] int RestoreAllTaskbarsToDefault();
        [PreserveSig] int RestoreAllTaskbarsToDefaultWhenProcessDies(uint pid);
        [PreserveSig] int KillExplorerWhenPackageUninstalls([MarshalAs(UnmanagedType.LPWStr)] string packageFullName);
    }

    // Motor de la barra de tareas (dentro de la barra de juegos; sin TranslucentTB.exe).
    // Solo reacciona a avisos de Windows (ventanas que se abren, mueven, minimizan, cambio de ventana activa).
    class TaskbarEngine : NativeWindow, IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int InjectFn(IntPtr window, ref Guid riid, out IntPtr ppv);
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        const int BrushAcrylic = 0, BrushSolid = 1;
        static readonly Guid IID_Service = new Guid("5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0");

        readonly Settings cfg;
        Dictionary<string, object> doc;
        ITaskbarAppearanceService service;
        IntPtr tapModule;
        readonly List<IntPtr> hooks = new List<IntPtr>();
        WinEventProc proc;
        readonly Timer debounce = new Timer { Interval = 60 };
        struct Applied { public int State, Accent, Argb; public bool Line; }
        readonly Dictionary<IntPtr, Applied> applied = new Dictionary<IntPtr, Applied>();

        // ¿esta ventana (que se movió) podría tapar un monitor entero? si no, no cambia nada
        static bool CouldCover(IntPtr h)
        {
            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            IntPtr mon = MonitorFromWindow(h, 0);
            if (mon == IntPtr.Zero) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(mon, ref mi)) return false;
            return r.Right - r.Left >= mi.rcWork.Right - mi.rcWork.Left - 16 && r.Bottom - r.Top >= mi.rcWork.Bottom - mi.rcWork.Top - 16;
        }
        readonly Dictionary<uint, string> procNames = new Dictionary<uint, string>();
        readonly HashSet<IntPtr> ours = new HashSet<IntPtr>();
        uint taskbarCreatedMsg;
        public string LastError = "";

        public TaskbarEngine(Settings cfg)
        {
            this.cfg = cfg;
            CreateHandle(new CreateParams { Caption = "BarraJuegos_Tareas", Style = 0 }); // ventana oculta para avisos del sistema
            taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
            debounce.Tick += delegate { debounce.Stop(); Refresh(false); };
        }

        public bool Active { get { return service != null; } }

        public void SetOurWindows(IEnumerable<IntPtr> hwnds)
        {
            ours.Clear();
            foreach (var h in hwnds) ours.Add(h);
        }

        public bool Start()
        {
            Dictionary<string, object> d;
            if (File.Exists(Ttb.OwnPath) && Ttb.TryRead(Ttb.OwnPath, out d)) doc = d;
            else if (!File.Exists(Ttb.OwnPath)) doc = Ttb.LoadOwn(cfg);   // primera vez: se crea (o se importa)
            if (doc == null) { LastError = L.T("No se pudieron leer los ajustes de la barra de tareas"); return false; }
            if (Ttb.Running) { LastError = L.T("TranslucentTB está abierto"); return false; }
            if (!Inject()) return false;
            if (proc == null)
            {
                proc = OnWinEvent;
                Hook(0x0003, 0x0003);   // ventana activa
                Hook(0x0016, 0x0017);   // minimizar / restaurar
                Hook(0x8002, 0x8003);   // mostrar / ocultar
                Hook(0x8001, 0x8001);   // destruir
                Hook(0x800B, 0x800B);   // mover / cambiar tamaño
                Hook(0x8017, 0x8018);   // ocultas por el sistema (escritorios virtuales)
            }
            applied.Clear();
            Refresh(true);
            return true;
        }

        readonly Timer reloadTimer = new Timer { Interval = 200 };
        bool reloadHooked;

        // Se llama cada vez que cambia el archivo; espera a que terminen los clics y aplica solo lo que cambió
        public void Reload()
        {
            if (!reloadHooked)
            {
                reloadHooked = true;
                reloadTimer.Tick += delegate
                {
                    reloadTimer.Stop();
                    Dictionary<string, object> d;
                    if (!Ttb.TryRead(Ttb.OwnPath, out d)) return; // se queda con el estilo anterior
                    doc = d;
                    Refresh(false);
                };
            }
            // como mucho una vez cada 0,2 s (así al arrastrar la opacidad se ve en directo sin saturar)
            if (!reloadTimer.Enabled) reloadTimer.Start();
        }

        bool Inject()
        {
            service = null;
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero) { LastError = L.T("No se encontró la barra de tareas"); return false; }
                if (tapModule == IntPtr.Zero)
                {
                    string dll = Path.Combine(Program.BaseDir, "Componentes", "ExplorerTAP.dll");
                    if (!File.Exists(dll)) { LastError = L.T("Falta Componentes\\ExplorerTAP.dll"); return false; }
                    tapModule = LoadLibrary(dll);
                    if (tapModule == IntPtr.Zero) { LastError = L.T("No se pudo cargar ExplorerTAP.dll"); return false; }
                }
                IntPtr fn = GetProcAddress(tapModule, "InjectExplorerTAP");
                if (fn == IntPtr.Zero) { LastError = L.T("ExplorerTAP.dll no válido"); return false; }
                var inject = (InjectFn)Marshal.GetDelegateForFunctionPointer(fn, typeof(InjectFn));
                Guid iid = IID_Service;
                IntPtr ppv;
                int hr = inject(tray, ref iid, out ppv);
                if (hr == unchecked((int)0x80070666))
                {
                    LastError = L.T("Hay otra versión del componente activa en Windows. Reinicia el Explorador de Windows (o el PC) una vez.");
                    return false;
                }
                if (hr < 0 || ppv == IntPtr.Zero) { LastError = L.T("No se pudo conectar con la barra de tareas (0x") + hr.ToString("X8") + ")"; return false; }
                service = (ITaskbarAppearanceService)Marshal.GetObjectForIUnknown(ppv);
                Marshal.Release(ppv);
                // si la barra de juegos se cierra o falla, la barra de tareas vuelve a la normalidad
                service.RestoreAllTaskbarsToDefaultWhenProcessDies((uint)Process.GetCurrentProcess().Id);
                LastError = "";
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                service = null;
                return false;
            }
        }

        void Hook(uint min, uint max)
        {
            IntPtr h = SetWinEventHook(min, max, IntPtr.Zero, proc, 0, 0, 0 /* WINEVENT_OUTOFCONTEXT */);
            if (h != IntPtr.Zero) hooks.Add(h);
        }

        void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return; // solo ventanas
            if (ev != 0x0003)
            {
                if (GetAncestor(hwnd, 2) != hwnd) return;                    // solo ventanas principales
                // tooltips, ventanas de herramientas, ocultas sin título...: nunca cambian el estilo de la barra
                long ex = GetWindowLongPtr(hwnd, -20).ToInt64();
                if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return;
                if ((ex & 0x08000000) != 0) return;
                if (ev != 0x8001 && GetWindowTextLength(hwnd) == 0) return;   // (al destruirse ya puede no tener título)
                if (ev == 0x800B && !hadMaximized && !IsZoomed(hwnd) && !CouldCover(hwnd)) return;   // moverse sin tapar nada: da igual
            }
            if (!debounce.Enabled) debounce.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (taskbarCreatedMsg != 0 && (uint)m.Msg == taskbarCreatedMsg)
            {
                // el explorador se reinició: volver a conectar
                var t = new Timer { Interval = 2500 };
                t.Tick += delegate { t.Stop(); t.Dispose(); if (proc != null && Inject()) { applied.Clear(); Refresh(true); } };
                t.Start();
            }
            else if (m.Msg == 0x001A /* WM_SETTINGCHANGE */ || m.Msg == 0x007E /* WM_DISPLAYCHANGE */)
            {
                applied.Clear();
                if (!debounce.Enabled) debounce.Start();
            }
            base.WndProc(ref m);
        }

        public void Stop()
        {
            foreach (var h in hooks) UnhookWinEvent(h);
            hooks.Clear();
            proc = null;
            debounce.Stop();
            if (service != null)
            {
                try { service.RestoreAllTaskbarsToDefault(); } catch { }
                try { Marshal.ReleaseComObject(service); } catch { }
                service = null;
            }
            applied.Clear();
        }

        public void Dispose()
        {
            Stop();
            DestroyHandle();
        }

        // ---------------- Decidir el estilo ----------------

        public void Refresh(bool force)
        {
            if (service == null || doc == null) return;
            IntPtr fg = GetForegroundWindow();
            string fgProc = ProcName(fg);
            string fgClass = ClassOf(fg);
            IntPtr fgMon = MonitorFromWindow(fg, 2);
            bool start = fgProc == "startmenuexperiencehost";
            bool search = fgProc == "searchhost" || fgProc == "searchapp";
            bool taskView = fgProc == "explorer" && (fgClass == "XamlExplorerHostIslandWindow" || fgClass == "MultitaskingViewFrame");

            // ventanas visibles y maximizadas por monitor (colecciones reutilizadas: sin basura en cada aviso)
            visible.Clear();
            maximized.Clear();
            if (enumProc == null) enumProc = EnumOne;
            EnumWindows(enumProc, IntPtr.Zero);
            hadMaximized = maximized.Count > 0;

            foreach (var tb in Taskbars())
            {
                IntPtr mon = MonitorFromWindow(tb, 2);
                int state = 0;
                if (taskView && Ttb.GetEnabled(doc, 5)) state = 5;
                else if (start && fgMon == mon && Ttb.GetEnabled(doc, 3)) state = 3;
                else if (search && fgMon == mon && Ttb.GetEnabled(doc, 4)) state = 4;
                else if (maximized.Contains(mon) && Ttb.GetEnabled(doc, 2)) state = 2;
                else if (visible.Contains(mon) && Ttb.GetEnabled(doc, 1)) state = 1;
                Apply(tb, state, force);
            }
        }

        readonly HashSet<IntPtr> visible = new HashSet<IntPtr>(), maximized = new HashSet<IntPtr>();
        EnumProc enumProc;
        bool hadMaximized;

        bool EnumOne(IntPtr h, IntPtr l)
        {
                if (!IsWindowVisible(h) || IsIconic(h) || ours.Contains(h)) return true;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true; // ventanas de herramientas
                if ((ex & 0x08000000) != 0) return true;                  // WS_EX_NOACTIVATE
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                clsSb.Length = 0;
                int n = GetClassName(h, clsSb, clsSb.Capacity);
                if (Is(n, "Progman") || Is(n, "WorkerW") || Is(n, "Shell_TrayWnd") || Is(n, "Shell_SecondaryTrayWnd")) return true;
                if (GetWindowTextLength(h) == 0) return true;
                IntPtr mon = MonitorFromWindow(h, 0);
                if (mon == IntPtr.Zero) return true;
                visible.Add(mon);
                if (IsZoomed(h)) maximized.Add(mon);
                else
                {
                    RECT r; var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                    if (GetWindowRect(h, out r) && GetMonitorInfo(mon, ref mi) &&
                        r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom)
                        maximized.Add(mon); // pantalla completa
                }
                return true;
        }

        void Apply(IntPtr tb, int state, bool force)
        {
            int accent = Ttb.GetAccent(doc, state);
            Color c = Ttb.GetColor(doc, state);
            bool line = Ttb.GetLine(doc);
            var key = new Applied { State = state, Accent = accent, Argb = c.ToArgb(), Line = line };
            Applied last;
            if (!force && applied.TryGetValue(tb, out last) && last.Accent == key.Accent && last.Argb == key.Argb && last.Line == key.Line) { applied[tb] = key; return; }
            applied[tb] = key;
            uint abgr = (uint)c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | ((uint)c.A << 24);
            try
            {
                switch (Ttb.AccentKeys[accent])
                {
                    case "normal": service.ReturnTaskbarToDefaultAppearance(tb); break;
                    case "blur": service.SetTaskbarBlur(tb, abgr, 3f); break;
                    case "opaque": service.SetTaskbarAppearance(tb, BrushSolid, abgr | 0xFF000000u); break;
                    case "acrylic": service.SetTaskbarAppearance(tb, BrushAcrylic, abgr); break;
                    default: service.SetTaskbarAppearance(tb, BrushSolid, abgr); break; // transparente
                }
                service.SetTaskbarBorderVisibility(tb, line ? 1 : 0);
            }
            catch
            {
                // el explorador se reinició: se volverá a conectar con el aviso TaskbarCreated
                applied.Clear();
            }
        }

        static readonly List<IntPtr> tbList = new List<IntPtr>();
        static List<IntPtr> Taskbars()
        {
            var list = tbList;
            list.Clear();
            IntPtr t = FindWindow("Shell_TrayWnd", null);
            if (t != IntPtr.Zero) list.Add(t);
            IntPtr s = IntPtr.Zero;
            while ((s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) list.Add(s);
            return list;
        }

        string ProcName(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            string n;
            if (procNames.TryGetValue(pid, out n)) return n;
            try { n = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant(); } catch { n = ""; }
            if (procNames.Count > 200) procNames.Clear();
            procNames[pid] = n;
            return n;
        }

        static readonly System.Text.StringBuilder clsSb = new System.Text.StringBuilder(128);
        static bool Is(int n, string s)
        {
            if (n != s.Length) return false;
            for (int i = 0; i < n; i++) if (clsSb[i] != s[i]) return false;
            return true;
        }
        static string ClassOf(IntPtr h)
        {
            clsSb.Length = 0;
            GetClassName(h, clsSb, clsSb.Capacity);
            return clsSb.ToString();
        }

        // ---------------- Win32 ----------------

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    }
}
