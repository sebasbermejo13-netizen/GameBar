// Barra de juegos: lleva el mouse al borde de la pantalla (sobre el escritorio) y salen tus juegos.
// "BarraJuegos.exe --config" abre la ventana de ajustes (proceso aparte: al cerrarla no consume nada).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("GameBar")]
[assembly: System.Reflection.AssemblyProduct("GameBar")]
[assembly: System.Reflection.AssemblyVersion("1.3.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.1.0")]

namespace BarraJuegos
{
    static class Program
    {
        // icono de la app desde el recurso, en el tamaño pedido (sin reescalar el de 32 px)
        public static Icon AppIcon(int size)
        {
            try
            {
                using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon"))
                    return size > 0 ? new Icon(st, size, size) : new Icon(st);
            }
            catch { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        }

        public static System.Threading.Mutex mutex;
        public static bool JustUpdated;
        public const string AppName = "GameBar";
        public const string ConfigTitle = "GameBar · Ajustes";

        public static void ReleaseMutex()
        {
            try { mutex.ReleaseMutex(); mutex.Dispose(); } catch { }
        }

        public static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string GamesDir { get { return Path.Combine(BaseDir, "Juegos"); } }
        public static string ConfigPath { get { return Path.Combine(BaseDir, "config.ini"); } }

        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Directory.CreateDirectory(GamesDir);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Painter.S = UI.S = g.DpiX / 96f;

            JustUpdated = args.Any(a => a.Equals("--actualizado", StringComparison.OrdinalIgnoreCase));
            L.Init(new Settings(ConfigPath).Lang);
            if (args.Any(a => a.Equals("--config", StringComparison.OrdinalIgnoreCase)))
            {
                bool first;
                var m = new System.Threading.Mutex(true, "GameBar_Ajustes", out first);
                if (!first)
                {
                    IntPtr h = Native.FindWindow(null, ConfigTitle);
                    if (h != IntPtr.Zero) { Native.ShowWindow(h, 9); Native.SetForegroundWindow(h); }
                    return;
                }
                Application.Run(new ConfigForm());
                GC.KeepAlive(m);
                return;
            }

            bool created = false;
            for (int i = 0; i < 20 && !created; i++)
            {
                mutex = new System.Threading.Mutex(true, "GameBar_UnaSolaInstancia", out created);
                if (!created) { mutex.Dispose(); System.Threading.Thread.Sleep(150); } // espera si se está actualizando
            }
            if (!created) return;
            // la versión anterior se llamaba "BarraJuegos": si sigue abierta, se cierra (ahora es GameBar)
            try { foreach (var old in Process.GetProcessesByName("BarraJuegos")) { try { old.Kill(); old.WaitForExit(3000); } catch { } } } catch { }
            Startup.Migrate();
            Startup.FixPath();
            Startup.FixShortcuts();
            Startup.CleanLeftovers();
            var c = new Controller();
            c.Start();
            Application.Run();
            GC.KeepAlive(c);
        }

        public static void OpenConfig()
        {
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--config") { UseShellExecute = false }); } catch { }
        }
    }

    class LayeredForm : Form
    {
        public int X, Y;
        public byte A;
        public Bitmap Current;
        public float HT, DT, Vis = 1;   // animación: encima, atenuada, visible
        public float Sh;                // desplazamiento para dejar hueco al soltar un juego
        public Bitmap Scratch;          // fotograma intermedio reutilizable

        public LayeredForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void Put(Bitmap bmp, int x, int y, byte alpha)
        {
            if (bmp == Current) MoveTo(x, y, alpha); else { SetBitmap(bmp, x, y, alpha); Current = bmp; }
        }

        public void SetBitmap(Bitmap bmp, int x, int y, byte alpha)
        {
            X = x; Y = y; A = alpha;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new Native.POINT();
                var dst = new Native.POINT { X = x, Y = y };
                var blend = Blend(alpha);
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                Native.ReleaseDC(IntPtr.Zero, screenDc);
                if (hBmp != IntPtr.Zero) { Native.SelectObject(memDc, old); Native.DeleteObject(hBmp); }
                Native.DeleteDC(memDc);
            }
        }

        public void MoveTo(int x, int y, byte alpha)
        {
            if (x == X && y == Y && alpha == A) return;
            X = x; Y = y; A = alpha;
            var dst = new Native.POINT { X = x, Y = y };
            var blend = Blend(alpha);
            Native.UpdateLayeredWindowPos(Handle, IntPtr.Zero, ref dst, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, Native.ULW_ALPHA);
        }

        // lienzo propio (DIB) para los fotogramas intermedios: GDI+ pinta encima y se presenta sin copiar
        IntPtr cvDc, cvBmp, cvOld;
        Bitmap cvView;

        public Bitmap Canvas(int w, int h)
        {
            if (cvView != null && cvView.Width == w && cvView.Height == h) return cvView;
            FreeCanvas();
            try
            {
                var bi = new Native.BITMAPINFO();
                bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                bi.bmiHeader.biWidth = w;
                bi.bmiHeader.biHeight = -h;          // de arriba abajo, como GDI+
                bi.bmiHeader.biPlanes = 1;
                bi.bmiHeader.biBitCount = 32;
                IntPtr bits;
                cvBmp = Native.CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (cvBmp == IntPtr.Zero || bits == IntPtr.Zero) { FreeCanvas(); return null; }
                cvDc = Native.CreateCompatibleDC(IntPtr.Zero);
                cvOld = Native.SelectObject(cvDc, cvBmp);
                cvView = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
                return cvView;
            }
            catch { FreeCanvas(); return null; }
        }

        public void PresentCanvas(int x, int y, byte alpha)
        {
            if (cvView == null) return;
            X = x; Y = y; A = alpha;
            var size = new Native.SIZE { cx = cvView.Width, cy = cvView.Height };
            var src = new Native.POINT();
            var dst = new Native.POINT { X = x, Y = y };
            var blend = Blend(alpha);
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, cvDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            Current = cvView;
        }

        public void FreeCanvas()
        {
            if (Current != null && Current == cvView) Current = null;
            if (cvView != null) { cvView.Dispose(); cvView = null; }
            if (cvDc != IntPtr.Zero) { Native.SelectObject(cvDc, cvOld); Native.DeleteDC(cvDc); cvDc = IntPtr.Zero; }
            if (cvBmp != IntPtr.Zero) { Native.DeleteObject(cvBmp); cvBmp = IntPtr.Zero; }
        }

        public void BringToTop()
        {
            Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        static Native.BLENDFUNCTION Blend(byte alpha)
        {
            return new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
        }
    }

    class Controller
    {
        enum State { Closed, Opening, Open, Closing }

        const int IdleInterval = 50, ActiveInterval = 15;
        const float FlyMs = 210, StaggerMs = 22, StripFadeMs = 140, OutMs = 150, OutStaggerMs = 14, StepMs = 280;

        readonly string gamesDir = Program.GamesDir;
        readonly LayeredForm strip = new LayeredForm();
        readonly LayeredForm prevArrow = new LayeredForm(), nextArrow = new LayeredForm();
        readonly LayeredForm dropWin = new LayeredForm();   // casilla "+" para soltar al arrastrar
        // franja invisible en el borde (solo mientras arrastras algo cerca): Windows le dice qué llevas,
        // y la barra solo se abre si es un acceso directo (no al seleccionar en el escritorio ni con carpetas)
        readonly LayeredForm dropProbe = new LayeredForm();
        Bitmap probeBmp;
        bool probeOn, probeRejected;
        GameItem dropItem;
        bool dragMode, dropHot;
        int dropAt = -1;          // posición donde se insertará el juego que se arrastra
        float dropRel;            // posición animada de la casilla +
        DateTime lastPlace = Clock.Now;
        DateTime dragReleased = DateTime.MinValue;
        readonly List<LayeredForm> wins = new List<LayeredForm>();
        readonly Timer timer = new Timer { Interval = IdleInterval };
        readonly Timer debounce = new Timer { Interval = 400 };
        readonly Dictionary<string, GameItem> cache = new Dictionary<string, GameItem>();
        List<GameItem> items = new List<GameItem>();
        Bitmap[] arrowBmp = new Bitmap[8]; // dir*2 + hot
        string signature;
        NotifyIcon tray;
        Settings cfg;
        FileSystemWatcher watchCfg, watchGames, watchTb;
        TaskbarEngine tbEngine;
        DateTime tbFileTime;

        State state = State.Closed;
        FrameClock frames;          // fotogramas al ritmo del monitor mientras hay animación
        Screen target = Screen.PrimaryScreen;   // monitor donde está la barra
        volatile bool displayDirty;
        int idleTicks;
        bool hoverBusy;
        DateTime openStart, closeStart, lastTick = Clock.Now, lastStep;
        Rectangle screen, area, zone, prevZone, nextZone;
        Rectangle stripScreen, stripRendered;
        int stripSide = -1;
        bool horiz;
        float step, lineStart, depthC, regionStart, regionEnd;
        int per, maxScroll, scrollTarget;
        int shownCount;           // juegos no ocultos (los ocultos van al final, tras la flecha)
        // reordenar en la barra: mantener pulsada una tarjeta y moverla a un lado
        int pressIdx = -1, reorderIdx = -1, reorderSlot;
        Point pressPt;
        float grabOff, dragRel;
        DateTime? dragOutSince;   // arrastrando un acceso directo fuera de la barra: se cierra al poco
        DateTime reorderDoneAt = DateTime.MinValue;
        float scroll;
        Point probe;
        int dirX, dirY, flyDist;
        int hover = -1, arrowHot = 0; // arrowHot: -1 anterior, 1 siguiente
        bool armed = true, busy;
        DateTime? topSince;

        public Controller()
        {
            cfg = new Settings(Program.ConfigPath);
            Painter.Card = cfg.Size;
            Painter.Accent = cfg.Accent;
            Painter.Names = cfg.Names;
            Painter.Tall = cfg.Shape == 1;
        }

        public void Start()
        {
            var h = strip.Handle; h = prevArrow.Handle; h = nextArrow.Handle; h = dropWin.Handle; h = dropProbe.Handle;
            prevArrow.Owner = strip; nextArrow.Owner = strip; dropWin.Owner = strip;
            HookDrop(strip);
            HookDrop(dropWin);
            dropProbe.AllowDrop = true;
            dropProbe.DragEnter += OnProbeDrag;
            dropProbe.DragOver += OnProbeDrag;
            foreach (var a in new[] { prevArrow, nextArrow })
                a.MouseWheel += OnWheel;

            ToolStripManager.Renderer = new DarkRenderer();
            tray = new NotifyIcon();
            try { tray.Icon = Program.AppIcon(SystemInformation.SmallIconSize.Width); }   // tamaño exacto: nítido junto al reloj
            catch { tray.Icon = SystemIcons.Application; }
            tray.Text = Program.AppName;
            var m = UI.Menu();
            m.Items.Add(new ToolStripSeparator());   // se rellena al abrir (idioma e interruptor al día)
            m.Opening += delegate { HideNow(); BuildTrayMenu(m); };
            tray.ContextMenuStrip = m;
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Program.OpenConfig(); };
            tray.Visible = true;

            // Windows avisa cuando cambian los ajustes o los juegos (sin revisar nada en bucle)
            debounce.Tick += delegate { debounce.Stop(); OnFilesChanged(); };
            watchCfg = new FileSystemWatcher(Program.BaseDir, "config.ini") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            watchGames = new FileSystemWatcher(gamesDir) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            foreach (var w in new[] { watchCfg, watchGames })
            {
                w.SynchronizingObject = strip;
                w.Changed += OnFsEvent; w.Created += OnFsEvent; w.Deleted += OnFsEvent; w.Renamed += OnFsEvent;
                w.EnableRaisingEvents = true;
            }

            // actualización descargada: Windows avisa cuando aparece el archivo (nada de mirar el disco cada pocos segundos)
            CheckUpdate();
            try
            {
                updWatch = new FileSystemWatcher(Program.BaseDir, "*.update.exe") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size, SynchronizingObject = strip };
                FileSystemEventHandler onUpd = delegate { updSoon.Stop(); updSoon.Start(); };
                updWatch.Created += onUpd; updWatch.Changed += onUpd; updWatch.Renamed += (o, e) => onUpd(o, e);
                updWatch.EnableRaisingEvents = true;
            }
            catch { }
            updSoon.Tick += delegate { updSoon.Stop(); CheckUpdate(); if (UpdatePending()) updSoon.Start(); };   // si se está copiando o la barra está abierta, reintenta
            // cuando todo lo del arranque ha terminado, se deja la memoria en su punto de reposo
            var settle = new Timer { Interval = 75000 };
            settle.Tick += delegate { settle.Stop(); settle.Dispose(); TrimSoon(); };
            settle.Start();

            // actualizaciones desde GitHub: al minuto de arrancar y luego cada 6 horas (una petición pequeña)
            var online = new Timer { Interval = 60 * 1000 };
            online.Tick += delegate
            {
                online.Interval = 6 * 60 * 60 * 1000;
                if (!cfg.AutoUpdate || string.IsNullOrEmpty(Updater.Repo(cfg))) return;
                string repo = Updater.Repo(cfg);
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { string v; Updater.Check(repo, out v); });
            };
            online.Start();

            // juegos de Steam y Epic: a los 8 s de arrancar y luego cada 10 minutos (leer unos archivos pequeños)
            // juegos de Steam y Epic: una revisión al arrancar y después solo cuando Windows avisa de un cambio
            if (cfg.AutoImport) StartImportWatch(8000);
            if (Program.JustUpdated)
                tray.ShowBalloonTip(4000, Program.AppName, L.T("Actualizado a la versión ") + Updater.CurrentText + ".", ToolTipIcon.Info);

            // barra de tareas (motor propio, sin TranslucentTB)
            watchTb = new FileSystemWatcher(Program.BaseDir, "barra_tareas.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            watchTb.SynchronizingObject = strip;
            FileSystemEventHandler onTb = delegate { if (tbEngine != null && tbEngine.Active) tbEngine.Reload(); };
            watchTb.Changed += onTb; watchTb.Created += onTb; watchTb.Renamed += delegate { if (tbEngine != null && tbEngine.Active) tbEngine.Reload(); };
            watchTb.EnableRaisingEvents = true;
            Application.ApplicationExit += delegate { if (tbEngine != null) tbEngine.Dispose(); };
            if (cfg.TaskbarOn) StartTaskbarSoon(800);

            if (cfg.BarOn) { EnsureItems(); Layout(); }   // pre-renderiza todo al arrancar
            timer.Tick += OnTick;
            if (cfg.BarOn) timer.Start();
            var sh = strip.Handle;
            launcher = new LaunchListener(this);
            HookForeground();
            CheckCover();
            frames = new FrameClock(strip, delegate { OnTick(null, EventArgs.Empty); });
            Application.ApplicationExit += delegate { frames.Dispose(); };
            // cambios de pantalla: resolución, monitores, barra de tareas (zona útil), frecuencia
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { MarkDisplayDirty(); };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (o, ev) =>
            {
                if (ev.Category == Microsoft.Win32.UserPreferenceCategory.Desktop || ev.Category == Microsoft.Win32.UserPreferenceCategory.General) MarkDisplayDirty();
            };
            TrimSoon();
        }

        Importer.Watch importWatch;

        void StartImportWatch(int firstMs)
        {
            if (importWatch != null) return;
            importWatch = new Importer.Watch(gamesDir, r =>
            {
                if (r.Added > 0)
                    try { strip.BeginInvoke((MethodInvoker)delegate { tray.ShowBalloonTip(3000, Program.AppName, L.T("Juegos añadidos de Steam/Epic: ") + r.Added, ToolTipIcon.Info); }); } catch { }
            });
            importWatch.Kick(firstMs);
            Application.ApplicationExit += delegate { if (importWatch != null) importWatch.Dispose(); };
        }

        void StopImportWatch()
        {
            if (importWatch == null) return;
            importWatch.Dispose();
            importWatch = null;
        }

        void BuildTrayMenu(ContextMenuStrip m)
        {
            DarkRenderer.Light = Theme.IsLight(cfg.Theme);
            m.Items.Clear();
            var conf = UI.Item(L.T("Configurar"), "", delegate { Program.OpenConfig(); });
            conf.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(conf);
            m.Items.Add(UI.Item(cfg.BarOn ? L.T("Desactivar barra de juegos") : L.T("Activar barra de juegos"), "\uE7E8", delegate
            {
                cfg.BarOn = !cfg.BarOn;
                cfg.Save();
                OnFilesChanged();
            }));
            m.Items.Add(UI.Item(L.T("Abrir carpeta de juegos"), "", delegate { Process.Start("explorer.exe", "\"" + gamesDir + "\""); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(UI.Item(L.T("Salir"), "", delegate { tray.Visible = false; tray.Dispose(); Application.Exit(); }));
        }

        void OnFsEvent(object sender, FileSystemEventArgs e)
        {
            debounce.Stop();
            debounce.Start();
        }

        void OnFilesChanged()
        {
            var n = new Settings(Program.ConfigPath);
            bool styleChanged = n.Size != cfg.Size || n.Accent.ToArgb() != cfg.Accent.ToArgb() || n.Names != cfg.Names || n.Shape != cfg.Shape;
            bool sideChanged = n.Side != cfg.Side;
            bool tbChanged = n.TaskbarOn != cfg.TaskbarOn;
            bool barChanged = n.BarOn != cfg.BarOn;
            bool impChanged = n.AutoImport != cfg.AutoImport;
            cfg = n;
            if (impChanged) { if (cfg.AutoImport) StartImportWatch(1000); else StopImportWatch(); }
            L.Init(cfg.Lang);
            if (barChanged || !cfg.BarOn)
            {
                if (!cfg.BarOn)
                {
                    // apagada: fuera ventanas e imágenes; sin vigilar el ratón (consumo cero)
                    HideNow();
                    timer.Stop();
                    foreach (var it in cache.Values) Library.Free(it);
                    cache.Clear();
                    signature = null;
                    TrimSoon();
                }
                else
                {
                    EnsureItems(); Layout();
                    GoIdle();
                    TrimSoon();
                }
                if (tbChanged)
                {
                    if (cfg.TaskbarOn) StartTaskbarSoon(300);
                    else if (tbEngine != null) tbEngine.Stop();
                }
                return;
            }
            if (tbChanged)
            {
                if (cfg.TaskbarOn) StartTaskbarSoon(300);
                else if (tbEngine != null) tbEngine.Stop();
            }
            if (styleChanged || sideChanged) ApplySettings();
            else
            {
                signature = null;
                if (state == State.Closed) { EnsureItems(); Layout(); TrimSoon(); }
                else ShowStatic();
            }
        }

        void StartTaskbarSoon(int ms)
        {
            var t = new Timer { Interval = ms };
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (!cfg.TaskbarOn) return;
                if (Ttb.Running)
                {
                    // TranslucentTB ya no hace falta: la barra se encarga (antes se copian sus ajustes)
                    Ttb.LoadOwn(cfg);
                    Ttb.CloseTranslucentTB();
                    StartTaskbarSoon(1500);
                    return;
                }
                if (tbEngine == null) tbEngine = new TaskbarEngine(cfg);
                var mine = new List<IntPtr> { strip.Handle, prevArrow.Handle, nextArrow.Handle };
                mine.AddRange(wins.Select(w => w.Handle));
                tbEngine.SetOurWindows(mine);
                if (!tbEngine.Start())
                    tray.ShowBalloonTip(4000, L.T("Barra de tareas"), tbEngine.LastError, ToolTipIcon.Warning);
            };
            t.Start();
        }

        void ApplySettings()
        {
            HideNow();
            Painter.Card = cfg.Size;
            Painter.Accent = cfg.Accent;
            Painter.Names = cfg.Names;
            Painter.Tall = cfg.Shape == 1;
            foreach (var it in cache.Values) Library.Free(it);
            cache.Clear();
            Painter.ResetCache();
            if (dropItem != null) { Library.Free(dropItem); dropItem = null; }
            dropWin.Current = null;
            foreach (var w in wins)
            {
                w.Current = null;
                if (w.Scratch != null) { w.Scratch.Dispose(); w.Scratch = null; }
            }
            for (int i = 0; i < arrowBmp.Length; i++) if (arrowBmp[i] != null) { arrowBmp[i].Dispose(); arrowBmp[i] = null; }
            signature = null;
            stripRendered = Rectangle.Empty;
            scroll = scrollTarget = 0;
            EnsureItems();
            Layout();
            TrimSoon();
        }

        // ---------------- Bucle principal ----------------

        void OnTick(object sender, EventArgs e)
        {
            if (busy) return;
            // abierta y quieta: no hace falta ir a 144 fps, basta ~70
            if (state == State.Open && frames != null && frames.Running && !hoverBusy && scroll == scrollTarget && !dragMode
                && (Clock.Now - lastTick).TotalMilliseconds < 13.5) return;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            bool leftDown = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;
            DateTime now = Clock.Now;
            float dt = (float)(now - lastTick).TotalMilliseconds;
            lastTick = now;

            if (state == State.Closed && coverPaused)
            {
                // tapado: un vistazo por segundo (por si la ventana se movió sin avisar, o el ratón pasó a otro monitor)
                if (!screen.Contains(p.X, p.Y) || !EdgeCovered()) { coverPaused = false; timer.Interval = IdleInterval; }
                else return;
            }

            if (state == State.Closed)
            {
                // la barra sale en el monitor donde está el ratón; y se recoloca si cambia la pantalla
                if (++idleTicks >= 40)   // comprobación de respaldo cada ~2 s (sin crear objetos: datos del monitor de Windows)
                {
                    idleTicks = 0;
                    var mi = new Native.MONITORINFO { cbSize = 40 };
                    IntPtr mon = Native.MonitorFromPoint(p, 2);
                    if (Native.GetMonitorInfo(mon, ref mi) &&
                        (mi.rcMonitor.Left != screen.Left || mi.rcMonitor.Top != screen.Top || mi.rcMonitor.Right != screen.Right || mi.rcMonitor.Bottom != screen.Bottom ||
                         mi.rcWork.Left != area.Left || mi.rcWork.Top != area.Top || mi.rcWork.Right != area.Right || mi.rcWork.Bottom != area.Bottom))
                        displayDirty = true;
                    CheckCover();          // p. ej. una ventana maximizada con doble clic (Windows no avisa de eso)
                    if (coverPaused) return;
                }
                if (!screen.Contains(p.X, p.Y) || displayDirty)
                {
                    bool wasDirty = displayDirty;
                    displayDirty = false;
                    var s = Screen.FromPoint(new Point(p.X, p.Y));
                    if (s.DeviceName != target.DeviceName || s.Bounds != screen || s.WorkingArea != area)
                    {
                        bool newMonitor = s.DeviceName != target.DeviceName || wasDirty;
                        target = s;
                        Layout();
                        if (newMonitor && frames != null) frames.RefreshRate(s.DeviceName);
                    }
                }
                Rectangle b = screen;
                bool atEdge, inRange;
                Native.POINT pr;
                if (horiz)
                {
                    atEdge = cfg.Side == 0 ? p.Y <= b.Top + 1 : p.Y >= b.Bottom - 2;
                    inRange = p.X >= zone.Left && p.X <= zone.Right;
                    pr = new Native.POINT { X = p.X, Y = probe.Y };
                }
                else
                {
                    atEdge = cfg.Side == 2 ? p.X <= b.Left + 1 : p.X >= b.Right - 2;
                    inRange = p.Y >= zone.Top && p.Y <= zone.Bottom;
                    pr = new Native.POINT { X = probe.X, Y = p.Y };
                }
                if (leftDown)
                {
                    // con el botón pulsado nunca se abre sola: solo si llevas un acceso directo hacia el centro del borde
                    bool near = horiz ? (cfg.Side == 0 ? p.Y <= b.Top + ProbeReach : p.Y >= b.Bottom - 1 - ProbeReach)
                                      : (cfg.Side == 2 ? p.X <= b.Left + ProbeReach : p.X >= b.Right - 1 - ProbeReach);
                    if (!atEdge) armed = true;
                    topSince = null;
                    if (!near || !inRange || probeRejected) { HideProbe(); return; }
                    if (!probeOn && DesktopAt(pr)) ShowProbe();
                    return;
                }
                probeRejected = false;
                if (probeOn) HideProbe();
                if (!atEdge || !inRange) { armed = true; topSince = null; return; }
                if (!DesktopAt(pr)) { topSince = null; return; } // solo si ahí se ve el escritorio
                if (!armed) return;
                if (topSince == null) { topSince = now; return; }
                if ((now - topSince.Value).TotalMilliseconds >= 50) Open();
                return;
            }

            if (dragMode && !leftDown)
            {
                // se soltó el botón: espera un momento a que llegue el "soltar" antes de quitar la casilla +
                if (dragReleased == DateTime.MinValue) dragReleased = now;
                else if ((now - dragReleased).TotalMilliseconds > 450) { dragMode = false; dragReleased = DateTime.MinValue; }
            }
            else if (leftDown) dragReleased = DateTime.MinValue;

            // arrastrando un acceso directo: si te alejas de la barra, se quita el + y se cierra
            if (dragMode && state != State.Closing)
            {
                if (!OverBar(p.X, p.Y))
                {
                    if (dragOutSince == null) dragOutSince = now;
                    else if ((now - dragOutSince.Value).TotalMilliseconds > 250) { dragOutSince = null; dragMode = false; Close(); }
                }
                else dragOutSince = null;
            }
            if (state != State.Closing)
            {
                if (!leftDown && !dragMode && !zone.Contains(p.X, p.Y)) Close();
                else
                {
                    // flechas: ir a los lados para desplazar
                    int hot = maxScroll > 0 && prevZone.Contains(p.X, p.Y) && scrollTarget > 0 ? -1
                            : maxScroll > 0 && nextZone.Contains(p.X, p.Y) && scrollTarget < maxScroll ? 1 : 0;
                    if (hot != arrowHot) { arrowHot = hot; lastStep = DateTime.MinValue; }
                    if (hot != 0 && (now - lastStep).TotalMilliseconds >= StepMs)
                    {
                        scrollTarget = Math.Max(0, Math.Min(maxScroll, scrollTarget + hot));
                        lastStep = now;
                    }
                }
            }

            if (scroll != scrollTarget)
            {
                float k = Math.Min(1f, dt / 70f);
                scroll += (scrollTarget - scroll) * k;
                if (Math.Abs(scrollTarget - scroll) < 0.004f) scroll = scrollTarget;
            }

            if (pressIdx >= 0)
            {
                if (!leftDown) { if (reorderIdx >= 0) CommitReorder(); pressIdx = -1; }
                else if (reorderIdx < 0 && state == State.Open && pressIdx < wins.Count)
                {
                    float moved = horiz ? Math.Abs(p.X - pressPt.X) : Math.Abs(p.Y - pressPt.Y);
                    if (moved >= Painter.D(12)) StartReorder();
                }
            }
            if (state == State.Open || state == State.Opening) SetHover(reorderIdx >= 0 ? reorderIdx : HitTest(p.X, p.Y));
            UpdateHover(dt);
            Place(now);
        }

        // Coloca cada tarjeta según el desplazamiento y la animación
        void Place(DateTime now)
        {
            bool opening = state == State.Opening, closing = state == State.Closing;
            float t = (float)(now - (closing ? closeStart : openStart)).TotalMilliseconds;
            float dt = Math.Min(50f, (float)(now - lastPlace).TotalMilliseconds);
            lastPlace = now;
            int W = Painter.WinW, Hc = Painter.WinH;
            int first = (int)Math.Floor(scroll);
            bool done = true;
            int n = wins.Count;

            // al arrastrar un juego: hueco donde está el ratón
            bool canDrop = dragMode && n > 0 && items.Count > 0 && !items[0].IsPlaceholder && CursorOverBar();
            if (canDrop)
            {
                Native.POINT cp;
                Native.GetCursorPos(out cp);
                float alongCursor = horiz ? cp.X : cp.Y;
                float relCursor = (alongCursor - lineStart) / step + scroll;
                dropAt = Math.Max(0, Math.Min(n, (int)Math.Floor(relCursor + 0.5f)));
            }
            else dropAt = -1;
            float k2 = Math.Min(1f, dt / 70f);

            // reordenando: la tarjeta va con el ratón y las demás le dejan hueco
            bool reordering = reorderIdx >= 0 && reorderIdx < n && !canDrop;
            if (reordering)
            {
                Native.POINT cp;
                Native.GetCursorPos(out cp);
                int lo, hi;
                ReorderGroup(reorderIdx, n, out lo, out hi);
                float rc = ((horiz ? cp.X : cp.Y) - grabOff - lineStart) / step;
                float minR = Math.Max(lo - scroll, -0.35f), maxR = Math.Min(hi - scroll, per - 0.65f);
                dragRel = Math.Max(minR, Math.Min(maxR, rc));
                reorderSlot = Math.Max(lo, Math.Min(hi, (int)Math.Floor(dragRel + scroll + 0.5f)));
            }

            for (int i = 0; i < n; i++)
            {
                var w = wins[i];
                float shTarget = canDrop && i >= dropAt ? 1 : 0;
                if (reordering && i != reorderIdx)
                {
                    int pos = i - (i > reorderIdx ? 1 : 0);
                    if (pos >= reorderSlot) pos++;
                    shTarget = pos - i;
                }
                if (reordering && i == reorderIdx) w.Sh = dragRel - (i - scroll);        // pegada al ratón
                else if (w.Sh != shTarget) { w.Sh += (shTarget - w.Sh) * k2; if (Math.Abs(w.Sh - shTarget) < 0.01f) w.Sh = shTarget; }

                float rel = i - scroll + w.Sh;
                float along = lineStart + rel * step;
                float d = 0;
                int k = Math.Max(0, i - first);
                if (opening)
                {
                    float lt = (t - k * StaggerMs) / FlyMs;
                    if (lt < 1 && rel > -1.5f && rel < per + 0.5f) done = false;
                    lt = Math.Max(0, Math.Min(1, lt));
                    d = (1 - EaseOutBack(lt)) * flyDist;
                }
                else if (closing)
                {
                    float lt = (t - k * OutStaggerMs) / OutMs;
                    if (lt < 1 && rel > -1.5f && rel < per + 0.5f) done = false;
                    lt = Math.Max(0, Math.Min(1, lt));
                    d = lt * lt * lt * flyDist;
                }
                float cx = horiz ? along : depthC, cy = horiz ? depthC : along;
                int x = (int)Math.Round(cx - W / 2f + dirX * d), y = (int)Math.Round(cy - Hc / 2f + dirY * d);
                float dim = 1 - 0.28f * w.DT;

                // dentro de la fila: normal. Justo fuera: asoma desvanecido. Más lejos: oculto.
                var it = items[i];
                float outside = rel < 0 ? -rel : rel > per - 1 ? rel - (per - 1) : 0;
                if (outside <= 0.001f || maxScroll <= 0 && !canDrop)
                {
                    w.Vis = outside <= 0.001f ? 1 : Math.Max(0, 1 - outside);
                    if (w.Current != null && (w.Current == it.PeekA || w.Current == it.PeekB))
                        w.Put(w.HT >= 1 ? it.Hover : it.Normal, x, y, (byte)Math.Round(w.Vis * dim * 255));
                    else w.MoveTo(x, y, (byte)Math.Round(w.Vis * dim * 255));
                }
                else if (outside <= 0.5f)
                {
                    // entrando/saliendo: todavía la tarjeta normal, apagándose
                    w.Vis = 0.5f;
                    float a = 1 - 0.55f * (outside / 0.5f);
                    var bmp = w.HT >= 1 ? it.Hover : it.Normal;
                    if (w.Current == it.PeekA || w.Current == it.PeekB) w.Put(bmp, x, y, (byte)Math.Round(a * dim * 255));
                    else w.MoveTo(x, y, (byte)Math.Round(a * dim * 255));
                }
                else
                {
                    w.Vis = 0.3f;
                    bool start = rel < 0;
                    if (it.PeekHoriz != horiz) { if (it.PeekA != null) { it.PeekA.Dispose(); it.PeekA = null; } if (it.PeekB != null) { it.PeekB.Dispose(); it.PeekB = null; } it.PeekHoriz = horiz; }
                    if (start && it.PeekA == null) it.PeekA = Painter.Faded(it.Normal, horiz, 0);
                    if (!start && it.PeekB == null) it.PeekB = Painter.Faded(it.Normal, horiz, 1);
                    float a = outside <= 1 ? 1 : Math.Max(0, 2 - outside);   // a partir del segundo, desaparece
                    w.Put(start ? it.PeekA : it.PeekB, x, y, (byte)Math.Round(a * 255));
                }
            }

            float sa = opening ? Math.Min(1, t / StripFadeMs) : closing ? 1 - Math.Min(1, t / OutMs) : 1;
            strip.MoveTo(stripScreen.X, stripScreen.Y, (byte)Math.Round(255 * sa));
            PlaceArrow(prevArrow, -1, maxScroll > 0 && scrollTarget > 0, sa);
            PlaceArrow(nextArrow, 1, maxScroll > 0 && scrollTarget < maxScroll, sa);
            PlaceDrop(sa, canDrop, k2);

            if (opening && done && sa >= 1) state = State.Open;
            if (closing && done && sa <= 0) HideNow();
        }

        // casilla "+": en el hueco que se abre donde está el ratón
        void PlaceDrop(float alpha, bool canDrop, float k)
        {
            if (!canDrop || dropAt < 0)
            {
                if (dropWin.Visible) dropWin.Hide();
                return;
            }
            if (dropItem == null) dropItem = Library.Placeholder();
            float target = dropAt - scroll;
            if (!dropWin.Visible) dropRel = target;
            dropRel += (target - dropRel) * k;
            float along = lineStart + dropRel * step;
            float cx = horiz ? along : depthC, cy = horiz ? depthC : along;
            int W = Painter.WinW, Hc = Painter.WinH;
            Native.POINT p;
            Native.GetCursorPos(out p);
            float hw = Painter.D(Painter.Card) / 2f, hh = Painter.D(Painter.CardH) / 2f;
            dropHot = p.X >= cx - hw && p.X < cx + hw && p.Y >= cy - hh && p.Y < cy + hh;
            dropWin.Put(dropHot ? dropItem.Hover : dropItem.Normal, (int)Math.Round(cx - W / 2f), (int)Math.Round(cy - Hc / 2f), (byte)Math.Round(alpha * 255));
            if (!dropWin.Visible) { dropWin.Show(); dropWin.BringToTop(); }
        }

        void PlaceArrow(LayeredForm f, int which, bool show, float alpha)
        {
            int dir = horiz ? (which < 0 ? 0 : 1) : (which < 0 ? 2 : 3);
            bool hot = arrowHot == which;
            int idx = dir * 2 + (hot ? 1 : 0);
            if (arrowBmp[idx] == null) arrowBmp[idx] = Painter.RenderArrow(dir, hot);
            Bitmap bmp = arrowBmp[idx];
            float along = which < 0 ? regionStart - Painter.D(34) : regionEnd + Painter.D(34);
            float cx = horiz ? along : depthC, cy = horiz ? depthC : along;
            byte a = (byte)Math.Round((show ? 1 : 0) * alpha * 255);
            f.Put(bmp, (int)Math.Round(cx - bmp.Width / 2f), (int)Math.Round(cy - bmp.Height / 2f), a);
            if (!f.Visible && a > 0) f.Show();
        }

        // ¿Lo que hay en ese punto es el escritorio (fondo de pantalla / iconos)?
        // ---------- pausa cuando algo tapa el borde (juego a pantalla completa, ventana maximizada...) ----------
        // Windows avisa al cambiar de ventana; mientras el borde está tapado la barra no puede salir,
        // así que no se mira el ratón cada 50 ms: solo un vistazo por segundo por si la ventana se mueve.
        const int CoveredInterval = 1000;
        bool coverPaused;
        Native.WinEventProc fgProc;
        readonly List<IntPtr> fgHooks = new List<IntPtr>();

        void HookForeground()
        {
            fgProc = delegate { if (state == State.Closed) CheckCover(); };
            // solo tres avisos: ventana en primer plano (3), terminar de mover/redimensionar (0x0B), minimizar/restaurar (0x16-0x17)
            foreach (var r in new[] { new[] { 0x0003u, 0x0003u }, new[] { 0x000Bu, 0x000Bu }, new[] { 0x0016u, 0x0017u } })
                fgHooks.Add(Native.SetWinEventHook(r[0], r[1], IntPtr.Zero, fgProc, 0, 0, 0 /* WINEVENT_OUTOFCONTEXT */));
            Application.ApplicationExit += delegate { foreach (var h in fgHooks) if (h != IntPtr.Zero) Native.UnhookWinEvent(h); };
        }

        void CheckCover()
        {
            bool c = cfg.BarOn && EdgeCovered();
            if (c == coverPaused) return;
            coverPaused = c;
            if (state == State.Closed && cfg.BarOn) timer.Interval = c ? CoveredInterval : IdleInterval;
        }

        bool EdgeCovered()
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero || Native.IsIconic(fg) || !Native.IsWindowVisible(fg)) return false;
                if (IsDesktopClass(fg)) return false;   // el escritorio
                Native.RECT r;
                if (!Native.GetWindowRect(fg, out r)) return false;
                // ¿tapa todo el borde de la barra en este monitor?
                switch (cfg.Side)
                {
                    case 1: return r.Bottom >= screen.Bottom && r.Left <= zone.Left && r.Right >= zone.Right;
                    case 2: return r.Left <= screen.Left && r.Top <= zone.Top && r.Bottom >= zone.Bottom;
                    case 3: return r.Right >= screen.Right && r.Top <= zone.Top && r.Bottom >= zone.Bottom;
                    default: return r.Top <= screen.Top && r.Left <= zone.Left && r.Right >= zone.Right;
                }
            }
            catch { return false; }
        }

        static bool DesktopAt(Native.POINT p)
        {
            IntPtr h = Native.WindowFromPoint(p);
            if (h == IntPtr.Zero) return false;
            IntPtr root = Native.GetAncestor(h, 2 /* GA_ROOT */);
            return IsDesktopClass(root);
        }

        // sin crear textos nuevos: se compara el nombre de clase letra a letra en un búfer reutilizado
        static readonly System.Text.StringBuilder clsBuf = new System.Text.StringBuilder(64);
        static bool IsDesktopClass(IntPtr h)
        {
            clsBuf.Length = 0;
            int n = Native.GetClassName(h, clsBuf, clsBuf.Capacity);
            return Same(clsBuf, n, "Progman") || Same(clsBuf, n, "WorkerW");
        }
        static bool Same(System.Text.StringBuilder sb, int n, string s)
        {
            if (n != s.Length) return false;
            for (int i = 0; i < n; i++) if (sb[i] != s[i]) return false;
            return true;
        }

        void ShowStrip(byte alpha)
        {
            if (stripScreen != stripRendered || stripSide != cfg.Side)
            {
                using (var sb = Painter.RenderStrip(stripScreen.Width, stripScreen.Height, cfg.Side))
                    strip.SetBitmap(sb, stripScreen.X, stripScreen.Y, alpha);
                stripRendered = stripScreen;
                stripSide = cfg.Side;
            }
            else strip.MoveTo(stripScreen.X, stripScreen.Y, alpha);
            if (!strip.Visible) strip.Show();
        }

        void Open()
        {
            dragMode = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;   // se abrió arrastrando algo
            dragReleased = DateTime.MinValue;
            dragOutSince = null;
            armed = false;
            topSince = null;
            EnsureItems();
            Layout();
            if (shownCount < items.Count)
            {   // al abrir, que se vean los principales; los ocultos solo con la flecha
                int lim = Math.Max(0, shownCount - per);
                if (scrollTarget > lim) scroll = scrollTarget = lim;
            }
            ShowStrip(0);
            for (int i = 0; i < wins.Count; i++)
            {
                wins[i].HT = 0; wins[i].DT = 0;
                wins[i].Put(items[i].Normal, -30000, -30000, 0);
                wins[i].Show();
            }
            hover = -1;
            arrowHot = 0;
            state = State.Opening;
            openStart = lastTick = Clock.Now;
            Place(openStart);
            GoActive();
        }

        static float EaseOutBack(float t)
        {
            const float c1 = 1.25f, c3 = c1 + 1;
            float u = t - 1;
            return 1 + c3 * u * u * u + c1 * u * u;
        }

        // activo: fotogramas sincronizados con el monitor; en reposo: un vistazo al ratón cada 50 ms
        void GoActive()
        {
            if (frames == null) { timer.Interval = ActiveInterval; return; }
            timer.Stop();
            frames.Start();
        }

        void GoIdle()
        {
            if (frames != null) frames.Stop();
            timer.Interval = coverPaused ? CoveredInterval : IdleInterval;
            if (!cfg.BarOn) { timer.Stop(); return; }
            if (!timer.Enabled) timer.Start();
        }

        void MarkDisplayDirty()
        {
            displayDirty = true;
        }

        static Screen FindScreen(string device)
        {
            try
            {
                foreach (var s in Screen.AllScreens) if (s.DeviceName == device) return s;
            }
            catch { }
            return Screen.PrimaryScreen;
        }

        void Close()
        {
            if (state == State.Closed || state == State.Closing) return;
            SetHover(-1);
            arrowHot = 0;
            state = State.Closing;
            closeStart = Clock.Now;
            GoActive();
        }

        void HideNow()
        {
            if (state == State.Closed) return;
            state = State.Closed;
            hover = -1;
            arrowHot = 0;
            foreach (var w in wins)
            {
                w.Hide();
                w.HT = 0; w.DT = 0; w.Sh = 0;
                if (w.Scratch != null) { if (w.Current == w.Scratch) w.Current = null; w.Scratch.Dispose(); w.Scratch = null; }
                w.FreeCanvas();
            }
            prevArrow.Hide(); nextArrow.Hide(); dropWin.Hide();
            HideProbe();
            dragMode = false;
            pressIdx = reorderIdx = -1;
            strip.Hide();
            GoIdle();
            TrimSoon();
        }

        // Muestra todo en su sitio sin animación (tras añadir o quitar un juego)
        void ShowStatic()
        {
            EnsureItems();
            Layout();
            ShowStrip(255);
            for (int i = 0; i < wins.Count; i++)
            {
                wins[i].Put(items[i].Normal, wins[i].X, wins[i].Y, wins[i].A);
                if (!wins[i].Visible) wins[i].Show();
            }
            hover = -1;
            state = State.Open;
            Place(Clock.Now);
            GoActive();
        }

        void Layout()
        {
            target = FindScreen(target.DeviceName);   // datos al día (resolución, barra de tareas)
            screen = target.Bounds;
            area = target.WorkingArea;
            int n = wins.Count;
            int side = cfg.Side;
            horiz = side <= 1;
            float cw = Painter.D(Painter.Card), ch = Painter.D(Painter.CardH);
            float card = horiz ? cw : ch;          // tamaño a lo largo de la fila
            float depthSz = horiz ? ch : cw;       // tamaño hacia dentro de la pantalla
            float gap = Painter.D(Painter.Gap), m = Painter.D(Painter.Margin);
            float nh = Painter.NameHPx;
            step = card + gap + (horiz ? 0 : nh);
            float areaStart = horiz ? area.Left : area.Top, areaLen = horiz ? area.Width : area.Height;
            float avail = areaLen - Painter.D(60);
            float arrowSpace = Painter.D(68);
            if (n * step - (step - card) <= avail) per = Math.Max(1, n);
            else per = Math.Max(1, (int)((avail - 2 * arrowSpace + gap) / step));
            if (cfg.Visible > 0 && per > cfg.Visible) per = cfg.Visible;   // límite elegido por el usuario
            if (shownCount < n && per > shownCount) per = Math.Max(1, shownCount);   // los ocultos, siempre tras la flecha
            maxScroll = Math.Max(0, n - per);
            scrollTarget = Math.Max(0, Math.Min(maxScroll, scrollTarget));
            scroll = Math.Max(0, Math.Min(maxScroll, scroll));

            float visLen = per * step - (step - card) + (horiz ? 0 : nh);
            regionStart = areaStart + (areaLen - visLen) / 2f;
            regionEnd = regionStart + visLen;
            lineStart = regionStart + card / 2f;
            float dc = m + depthSz / 2f;
            depthC = side == 0 ? area.Top + dc : side == 1 ? area.Bottom - dc - nh : side == 2 ? area.Left + dc : area.Right - dc;

            float pad = Painter.D(20), inner = Painter.D(30);
            float a0 = regionStart - (maxScroll > 0 ? arrowSpace : 0) - pad;
            float a1 = regionEnd + (maxScroll > 0 ? arrowSpace : 0) + pad;
            float c0 = depthC - depthSz / 2f, c1 = depthC + depthSz / 2f;
            float e0, e1; // de borde de pantalla hasta un poco más allá de las tarjetas
            switch (side)
            {
                case 1: e0 = c0 - inner; e1 = screen.Bottom; break;
                case 2: e0 = screen.Left; e1 = c1 + inner; break;
                case 3: e0 = c0 - inner; e1 = screen.Right; break;
                default: e0 = screen.Top; e1 = c1 + inner + nh; break;
            }
            zone = horiz ? Rectangle.FromLTRB((int)a0, (int)e0, (int)a1 + 1, (int)e1 + 1)
                         : Rectangle.FromLTRB((int)e0, (int)a0, (int)e1 + 1, (int)a1 + 1);
            float pz0 = regionStart - arrowSpace - pad, pz1 = regionStart;
            float nz0 = regionEnd, nz1 = regionEnd + arrowSpace + pad;
            prevZone = horiz ? Rectangle.FromLTRB((int)pz0, (int)e0, (int)pz1, (int)e1) : Rectangle.FromLTRB((int)e0, (int)pz0, (int)e1, (int)pz1);
            nextZone = horiz ? Rectangle.FromLTRB((int)nz0, (int)e0, (int)nz1, (int)e1) : Rectangle.FromLTRB((int)e0, (int)nz0, (int)e1, (int)nz1);

            probe = horiz ? new Point(0, (int)depthC) : new Point((int)depthC, 0);
            switch (side)
            {
                case 1: dirX = 0; dirY = 1; break;
                case 2: dirX = -1; dirY = 0; break;
                case 3: dirX = 1; dirY = 0; break;
                default: dirX = 0; dirY = -1; break;
            }
            float edgeGap = side == 0 ? area.Top - screen.Top : side == 1 ? screen.Bottom - area.Bottom
                          : side == 2 ? area.Left - screen.Left : screen.Right - area.Right;
            flyDist = (int)(edgeGap + m + depthSz + nh + Painter.D(40));

            int depthPx = (int)(edgeGap + m + depthSz + nh + Painter.D(90));
            switch (side)
            {
                case 1: stripScreen = new Rectangle(screen.X, screen.Bottom - depthPx, screen.Width, depthPx); break;
                case 2: stripScreen = new Rectangle(screen.X, screen.Y, depthPx, screen.Height); break;
                case 3: stripScreen = new Rectangle(screen.Right - depthPx, screen.Y, depthPx, screen.Height); break;
                default: stripScreen = new Rectangle(screen.X, screen.Y, screen.Width, depthPx); break;
            }
        }

        int HitTest(int x, int y)
        {
            float hw = Painter.D(Painter.Card) / 2f, hh = Painter.D(Painter.CardH) / 2f;
            int W = Painter.WinW, Hc = Painter.WinH;
            for (int i = 0; i < wins.Count; i++)
            {
                if (wins[i].Vis < 0.6f) continue;
                float cx = wins[i].X + W / 2f, cy = wins[i].Y + Hc / 2f;
                if (x >= cx - hw && x < cx + hw && y >= cy - hh && y < cy + hh) return i;
            }
            return -1;
        }

        void SetHover(int i)
        {
            if (i == hover) return;
            hover = i;
            if (hover >= 0) wins[hover].BringToTop();
        }

        // crecer suave la tarjeta con el ratón encima y atenuar las demás
        void UpdateHover(float dt)
        {
            hoverBusy = false;
            for (int i = 0; i < wins.Count && i < items.Count; i++)
            {
                var w = wins[i];
                float tgt = i == hover ? 1 : 0;
                if (w.HT != tgt)
                {
                    hoverBusy = true;
                    w.HT = tgt > w.HT ? Math.Min(tgt, w.HT + dt / 130f) : Math.Max(tgt, w.HT - dt / 110f);
                    if (w.HT <= 0) w.Put(items[i].Normal, w.X, w.Y, w.A);
                    else if (w.HT >= 1) w.Put(items[i].Hover, w.X, w.Y, w.A);
                    else
                    {
                        // fotograma intermedio dibujado directamente en la memoria de la ventana (sin copias)
                        var canvas = w.Canvas(Painter.WinW, Painter.WinH + Painter.NameHPx);
                        if (canvas != null)
                        {
                            Painter.RenderFrame(items[i], w.HT, canvas);
                            w.PresentCanvas(w.X, w.Y, w.A);
                        }
                        else
                        {
                            var nb = Painter.RenderFrame(items[i], w.HT, w.Scratch);
                            if (nb != w.Scratch && w.Scratch != null) w.Scratch.Dispose();
                            w.Scratch = nb;
                            w.SetBitmap(nb, w.X, w.Y, w.A);
                            w.Current = nb;
                        }
                    }
                }
                float dt2 = hover >= 0 && i != hover ? 1 : 0;
                if (w.DT != dt2) hoverBusy = true;
                if (w.DT != dt2) w.DT = dt2 > w.DT ? Math.Min(dt2, w.DT + dt / 140f) : Math.Max(dt2, w.DT - dt / 140f);
            }
        }

        void OnWheel(object sender, MouseEventArgs e)
        {
            if (maxScroll <= 0) return;
            scrollTarget = Math.Max(0, Math.Min(maxScroll, scrollTarget + (e.Delta > 0 ? -1 : 1)));
        }

        // ---------------- Clic ----------------

        void OnCardMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || state != State.Open) return;
            Point p = Cursor.Position;
            int i = HitTest(p.X, p.Y);
            if (i < 0 || i >= items.Count || items[i].IsPlaceholder) return;
            pressIdx = i;
            pressPt = p;
        }

        void StartReorder()
        {
            reorderIdx = pressIdx;
            var w = wins[reorderIdx];
            float center = lineStart + (reorderIdx - scroll + w.Sh) * step;
            grabOff = (horiz ? pressPt.X : pressPt.Y) - center;      // se agarra por donde la cogiste
            reorderSlot = reorderIdx;
            dragRel = reorderIdx - scroll;
            w.BringToTop();
            GoActive();
        }

        // los ocultos van siempre detrás de la flecha: cada tarjeta se mueve solo entre las de su grupo
        void ReorderGroup(int i, int n, out int lo, out int hi)
        {
            int shown = Math.Min(shownCount, n);
            if (i < shown) { lo = 0; hi = shown - 1; } else { lo = shown; hi = n - 1; }
        }

        void CommitReorder()
        {
            int d = reorderIdx, slot = reorderSlot;
            float rel = dragRel;
            reorderIdx = -1;
            pressIdx = -1;
            reorderDoneAt = Clock.Now;
            if (d < 0 || d >= items.Count || d >= wins.Count) return;
            if (slot == d) return;                                   // se queda donde estaba (vuelve suave a su sitio)
            int lo, hi;
            ReorderGroup(d, items.Count, out lo, out hi);
            var bar = items.Select(x => Path.GetFileName(x.Path)).ToList();
            var names = Library.MoveInOrder(Library.Files(gamesDir).Select(f => f.Name).ToList(), bar, d, slot, lo, hi);
            Library.SaveOrder(gamesDir, names);
            signature = null;
            float keepScroll = scroll;
            ShowStatic();
            scroll = keepScroll;
            // todas ya están en su sitio; la que soltaste baja suave desde donde la dejaste
            foreach (var w in wins) w.Sh = 0;
            if (slot < wins.Count) wins[slot].Sh = rel - (slot - scroll);
            Place(Clock.Now);
        }

        void OnCardMouseUp(object sender, MouseEventArgs e)
        {
            if (reorderIdx >= 0) { CommitReorder(); return; }
            pressIdx = -1;
            if ((Clock.Now - reorderDoneAt).TotalMilliseconds < 400) return;   // acabas de soltar una que movías: no se abre
            Point p = Cursor.Position;
            int i = HitTest(p.X, p.Y);
            if (i < 0 || i >= items.Count) return;
            var it = items[i];
            if (it.IsPlaceholder) { if (e.Button == MouseButtons.Left) { HideNow(); Program.OpenConfig(); } return; }
            if (e.Button == MouseButtons.Left)
            {
                Close();
                LaunchGame(it.Path);
            }
            else if (e.Button == MouseButtons.Right)
            {
                HideNow();
                Program.OpenConfig();
            }
        }

        // abre el juego y apunta el tiempo cuando se cierre (sin vigilar nada mientras tanto)
        public void LaunchGame(string path)
        {
            if (GameLauncher.Start(path, gamesDir, strip.Handle)) Playtime.Track(gamesDir, path);
        }


        // la ventana de ajustes le pide a la barra que abra los juegos (así el tiempo se cuenta aunque cierres la ventana)
        sealed class LaunchListener : NativeWindow
        {
            public const string Title = "GameBar_Lanzar";
            readonly Controller c;
            public LaunchListener(Controller c)
            {
                this.c = c;
                CreateHandle(new CreateParams { Caption = Title, Parent = (IntPtr)(-3) });   // ventana solo de mensajes
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x004A)   // WM_COPYDATA
                {
                    try
                    {
                        var cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                        string path = Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2).TrimEnd('\0');
                        // "T|ruta": la ventana ya abrió el juego (como administrador); aquí solo se cuenta el tiempo
                        bool trackOnly = path.StartsWith("T|");
                        if (trackOnly) path = path.Substring(2);
                        if (File.Exists(path) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)).TrimEnd('\\'), Path.GetFullPath(c.gamesDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        {
                            var p = path;
                            if (trackOnly) c.strip.BeginInvoke((MethodInvoker)delegate { Playtime.Track(c.gamesDir, p); });
                            else c.strip.BeginInvoke((MethodInvoker)delegate { c.LaunchGame(p); });
                            m.Result = (IntPtr)1;
                        }
                    }
                    catch { }
                    return;
                }
                base.WndProc(ref m);
            }
        }
        LaunchListener launcher;

        // ---------------- Arrastrar y soltar ----------------

        const int ProbeReach = 260;   // a esta distancia del borde ya se pone la franja (así la cruzas al subir)

        void ShowProbe()
        {
            int t = Math.Max(4, (int)Math.Round(6 * UI.S));
            Rectangle r = zone, b = screen;
            switch (cfg.Side)
            {
                case 1: r = new Rectangle(zone.Left, b.Bottom - t, zone.Width, t); break;
                case 2: r = new Rectangle(b.Left, zone.Top, t, zone.Height); break;
                case 3: r = new Rectangle(b.Right - t, zone.Top, t, zone.Height); break;
                default: r = new Rectangle(zone.Left, b.Top, zone.Width, t); break;
            }
            if (r.Width <= 0 || r.Height <= 0) return;
            if (probeBmp == null || probeBmp.Size != r.Size)
            {
                if (probeBmp != null) probeBmp.Dispose();
                probeBmp = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(probeBmp)) g.Clear(Color.FromArgb(1, 0, 0, 0));   // casi transparente: invisible, pero recibe el arrastre
                dropProbe.Current = null;
            }
            dropProbe.Put(probeBmp, r.X, r.Y, 255);
            if (!dropProbe.Visible) dropProbe.Show();
            dropProbe.BringToTop();
            probeOn = true;
        }

        void HideProbe()
        {
            if (!probeOn) return;
            probeOn = false;
            dropProbe.Hide();
        }

        void OnProbeDrag(object sender, DragEventArgs e)
        {
            if (Dropped(e.Data).Length > 0 && cfg.BarOn)
            {
                e.Effect = DragDropEffects.Copy;
                HideProbe();
                if (state == State.Closed) Open();          // se abre ya en modo "soltar aquí"
                dragMode = true; dragReleased = DateTime.MinValue;
            }
            else
            {
                // carpetas, textos, archivos que no son juegos: se aparta y el escritorio funciona como siempre
                e.Effect = DragDropEffects.None;
                probeRejected = true;
                HideProbe();
            }
        }

        void HookDrop(LayeredForm f)
        {
            f.AllowDrop = true;
            f.DragEnter += OnDragOver;
            f.DragOver += OnDragOver;
            f.DragDrop += OnDragDrop;
        }

        static string[] Dropped(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
            var files = data.GetData(DataFormats.FileDrop) as string[];
            return files == null ? new string[0] : files.Where(Library.IsGameFile).ToArray();
        }

        // ¿el ratón está encima de la barra (la fila de juegos)? Solo ahí sale el + para soltar
        bool OverBar(int x, int y)
        {
            int tol = (int)Painter.D(14);
            var r = zone;
            r.Inflate(tol, tol);
            return r.Contains(x, y);
        }

        bool CursorOverBar()
        {
            Native.POINT cp;
            return Native.GetCursorPos(out cp) && OverBar(cp.X, cp.Y);
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            bool ok = Dropped(e.Data).Length > 0 && OverBar(e.X, e.Y);
            e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
            if (ok && !dragMode) { dragMode = true; dragReleased = DateTime.MinValue; }
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            int at = dropAt;
            dragMode = false;
            var dropped = Dropped(e.Data);
            Library.AddFiles(gamesDir, dropped);
            // el juego nuevo va justo en el hueco donde se soltó (la barra pone los ocultos al final,
            // así que el hueco se traduce al orden real: justo después del juego que tenía a la izquierda)
            var bar = items.Where(x => !x.IsPlaceholder).Select(x => Path.GetFileName(x.Path)).ToList();
            var names = Library.Files(gamesDir).Select(f => f.Name).ToList();
            var added = dropped.Select(Path.GetFileName).ToList();
            Func<string, bool> isAdded = nm => added.Any(a2 => a2.Equals(nm, StringComparison.OrdinalIgnoreCase));
            names.RemoveAll(nm => isAdded(nm));
            int shownBefore = Math.Min(shownCount, bar.Count);
            int prev = (at < 0 ? shownBefore : Math.Min(at, shownBefore)) - 1;
            while (prev >= 0 && isAdded(bar[prev])) prev--;
            int pos = prev < 0 ? (shownBefore > 0 && !isAdded(bar[0]) ? Math.Max(0, names.FindIndex(nm => nm.Equals(bar[0], StringComparison.OrdinalIgnoreCase))) : 0)
                               : names.FindIndex(nm => nm.Equals(bar[prev], StringComparison.OrdinalIgnoreCase)) + 1;
            if (pos <= 0 && prev >= 0) pos = names.Count;
            pos = Math.Max(0, Math.Min(names.Count, pos));
            names.InsertRange(pos, added);
            foreach (var a2 in added) Library.SetHidden(gamesDir, a2, false);   // un juego que arrastras se ve
            if (added.Count > 0) Library.SaveOrder(gamesDir, names);
            signature = null;
            var t = new Timer { Interval = 1 };
            t.Tick += delegate { t.Stop(); t.Dispose(); ShowStatic(); };
            t.Start();
        }

        // ---------------- Juegos ----------------

        void EnsureItems()
        {
            int shown;
            var files = Library.BarFiles(gamesDir, out shown);
            shownCount = shown;
            var names = Library.ReadNames(gamesDir);
            var disp = files.Select(f => Library.DisplayName(names, f.Name)).ToList();
            var keys = files.Select((f, i) => Library.Key(gamesDir, f, disp[i])).ToList();
            string sig = string.Join("\n", keys) + "#" + shown + "#" + Painter.S + "#" + Painter.Card + "#" + Painter.Accent.ToArgb() + "#" + Painter.Tall + "#" + Painter.Names;
            if (sig == signature) return;
            signature = sig;

            var list = new List<GameItem>();
            for (int i = 0; i < files.Count; i++)
            {
                GameItem it;
                if (!cache.TryGetValue(keys[i], out it))
                {
                    it = Library.Build(gamesDir, files[i], disp[i]);
                    cache[keys[i]] = it;
                }
                list.Add(it);
            }
            var keep = new HashSet<string>(keys);
            keep.Add("#placeholder");
            foreach (var k in cache.Keys.Where(k => !keep.Contains(k)).ToList())
            {
                Library.Free(cache[k]);
                cache.Remove(k);
            }
            if (list.Count == 0)
            {
                GameItem ph;
                if (!cache.TryGetValue("#placeholder", out ph)) { ph = Library.Placeholder(); cache["#placeholder"] = ph; }
                list.Add(ph);
            }
            items = list;

            while (wins.Count < items.Count)
            {
                var w = new LayeredForm();
                var h = w.Handle;
                w.Owner = strip;
                w.MouseDown += OnCardMouseDown;
                w.MouseUp += OnCardMouseUp;
                w.MouseWheel += OnWheel;
                HookDrop(w);
                wins.Add(w);
            }
            while (wins.Count > items.Count)
            {
                var w = wins[wins.Count - 1];
                wins.RemoveAt(wins.Count - 1);
                w.Close();
                w.Dispose();
            }
        }

        // ---------------- Actualización y memoria ----------------

        // Autoactualización: si aparece BarraJuegos.update.exe al lado, se reemplaza y se reinicia sola.
        bool oldCleaned;
        FileSystemWatcher updWatch;
        readonly Timer updSoon = new Timer { Interval = 1500 };

        static bool UpdatePending()
        {
            try { return File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), Path.GetFileNameWithoutExtension(Application.ExecutablePath) + ".update.exe")); }
            catch { return false; }
        }

        void CheckUpdate()
        {
            string exe = Application.ExecutablePath;
            string dir = Path.GetDirectoryName(exe);
            string baseName = Path.GetFileNameWithoutExtension(exe);
            string old = Path.Combine(dir, baseName + ".old.exe");
            string upd = Path.Combine(dir, baseName + ".update.exe");
            // restos de actualizaciones anteriores (si alguno sigue en uso, se aparta con otro nombre)
            if (!oldCleaned || File.Exists(upd))
            {
                oldCleaned = true;
                try { foreach (var f in Directory.GetFiles(dir, baseName + ".old*.exe")) try { File.Delete(f); } catch { } } catch { }
            }
            if (state != State.Closed || !File.Exists(upd)) return;
            if (File.Exists(old))
                try { File.Move(old, Path.Combine(dir, baseName + ".old" + DateTime.Now.Ticks + ".exe")); } catch { return; }
            try { using (new FileStream(upd, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
            catch { return; } // todavía se está copiando
            try
            {
                File.Move(exe, old);
                File.Move(upd, exe);
            }
            catch
            {
                try { if (!File.Exists(exe) && File.Exists(old)) File.Move(old, exe); } catch { }
                return;
            }
            tray.Visible = false;
            if (tbEngine != null) tbEngine.Stop();
            Program.ReleaseMutex();
            Process.Start(new ProcessStartInfo(exe, "--actualizado") { UseShellExecute = true, WorkingDirectory = dir });
            Application.Exit();
        }

        void TrimSoon()
        {
            var t = new Timer { Interval = 2500 };
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                if (state != State.Closed) return;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                try { Native.SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1)); } catch { }
            };
            t.Start();
        }
    }

    static class Native
    {
        public const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
        public const int ULW_ALPHA = 2;
        public const int SIIGBF_BIGGERSIZEOK = 0x1, SIIGBF_ICONONLY = 0x4;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref COPYDATASTRUCT l);
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP
        {
            public int bmType; public int bmWidth; public int bmHeight; public int bmWidthBytes;
            public ushort bmPlanes; public ushort bmBitsPixel; public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
            public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
            public uint biClrUsed; public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint c0, c1, c2, c3; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        public static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow", SetLastError = true)]
        public static extern bool UpdateLayeredWindowPos(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, IntPtr psize,
            IntPtr hdcSrc, IntPtr pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int c, ref BITMAP bm);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFO bi, uint usage);
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    }
}
