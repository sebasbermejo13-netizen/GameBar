// Ventana de inicio estilo consola (proceso aparte: al cerrarla no queda nada en memoria).
// Fondo difuminado según el juego, píldora superior con la hora, título grande con "Jugar",
// carrusel de tarjetas de cristal y panel de ajustes deslizante.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace BarraJuegos
{
    class ConfigForm : Form
    {
        // ---------------- Datos ----------------

        class Entry
        {
            public string Name, Path;
            public Bitmap Art;          // portada o icono original
            public bool IsCover, Tile;  // Tile: el icono ya es un cuadro opaco
            public bool Hidden;         // oculto: en la barra solo aparece tras la flecha
            public bool Admin;          // se abre como administrador
            public Rectangle Bounds;    // zona visible del icono (sin márgenes transparentes)
            public Color Tint;          // color dominante
            public Bitmap Card, CardSel, CardDim;
        }

        // ---------- tema claro / oscuro ----------
        static bool light;
        static Color C(int r, int g, int b) { return Color.FromArgb(255, r, g, b); }
        static Color Txt { get { return light ? C(22, 22, 30) : C(246, 246, 250); } }
        static Color Dim { get { return light ? C(96, 96, 112) : C(178, 178, 192); } }
        static Color Ink(int a) { return light ? Color.FromArgb(Math.Min(255, a * 3 / 4), 20, 20, 32) : Color.FromArgb(Math.Min(255, a), 255, 255, 255); }   // líneas y velos
        static Color Ring { get { return light ? C(22, 22, 30) : Color.White; } }          // aro de selección
        static Color PanelBg { get { return light ? C(248, 248, 251) : C(20, 20, 27); } }
        static Color SegBg { get { return light ? C(230, 230, 237) : C(40, 40, 50); } }
        static Color SegHot { get { return light ? C(216, 216, 226) : C(58, 58, 70); } }
        static Color SegSel { get { return light ? C(24, 24, 32) : C(246, 246, 250); } }
        static Color SegSelTxt { get { return light ? C(250, 250, 252) : C(20, 20, 26); } }
        static Color Track { get { return light ? C(214, 214, 222) : C(48, 48, 58); } }
        static Color KnobOff { get { return light ? Color.White : C(175, 175, 185); } }
        static readonly Color[] Palette =
        {
            Color.FromArgb(255, 222, 140, 170), Color.FromArgb(255, 236, 236, 242), Color.FromArgb(255, 90, 150, 255),
            Color.FromArgb(255, 170, 110, 255), Color.FromArgb(255, 90, 210, 130), Color.FromArgb(255, 240, 80, 90),
            Color.FromArgb(255, 255, 150, 60)
        };
        static string[] Sides { get { return new[] { L.T("Arriba"), L.T("Abajo"), L.T("Izquierda"), L.T("Derecha") }; } }   // según el idioma
        static string[] NameModes { get { return new[] { L.T("Nunca"), L.T("Al pasar"), L.T("Siempre") }; } }   // según el idioma
        static string[] Shapes { get { return new[] { L.T("Cuadrado"), L.T("Rectangular") }; } }   // según el idioma
        const int MinSize = 80, MaxSize = 260;

        readonly string dir = Program.GamesDir;
        Settings cfg;
        bool startupOn;
        int sizeLive;
        List<Entry> games = new List<Entry>();
        int sel;

        // ---------------- Estado visual ----------------

        Bitmap bg, bgOld;
        float bgFade = 1;
        Size bgSize, cardSize;
        float offset, offsetTarget, step;
        bool settingsOpen;
        float settingsT;
        bool resizing, dragSlider;
        string hot = "";
        int hotIdx = -1;
        readonly Timer anim = new Timer { Interval = 15 };
        readonly Timer clock = new Timer { Interval = 10000 };
        DateTime lastAnim = Clock.Now;
        FrameClock animClock;       // fotogramas al ritmo del monitor (solo mientras anima)
        RectangleF rCarouselBand;   // zona de la fila de juegos (para repintar solo eso)

        // zonas (se guardan al pintar, se usan para el ratón)
        RectangleF rPill, rTitleArea, rTitleText;
        // renombrar en el sitio: el título se edita tal cual, con una rayita parpadeante (clic en el título o F2)
        bool renaming, renameSelAll, caretOn;
        string renameText = "";
        int caret;
        readonly Timer caretTimer = new Timer { Interval = 530 };
        string updStatus = "";      // texto bajo "Buscar actualizaciones"
        bool updBusy;
        string impStatus = "";      // texto bajo "Buscar juegos ahora"
        string playFor, playText = "";  // tiempo de juego del elegido (se calcula al elegirlo)
        bool impBusy;
        FileSystemWatcher watchGames;   // si la barra añade juegos (Steam/Epic) con la ventana abierta
        Timer gamesDebounce;
        readonly Dictionary<string, RectangleF> btn = new Dictionary<string, RectangleF>();
        readonly List<RectangleF> rCards = new List<RectangleF>();
        RectangleF rPanel, rSlider;
        readonly RectangleF[] rSides = new RectangleF[4], rNames = new RectangleF[3], rSw = new RectangleF[8], rShapes = new RectangleF[2];
        RectangleF rToggle;

        readonly Font fClock, fPill, fPillB, fTitle, fTitleS, fTitleL, fTitle2, fTag, fBtn, fName, fHint, fLabel, fSmall, fIcon, fIconBig, fIconSm;
        static readonly CultureInfo Es = new CultureInfo("es-ES");

        static int P(float v) { return UI.P(v); }

        // rejilla de diseño: margen exterior igual en todos los lados y una línea de contenido
        const float Outer = 28, Inset = 58;

        static Bitmap logo;
        static Bitmap Logo
        {
            get
            {
                if (logo == null)
                    try { using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo")) if (st != null) logo = new Bitmap(st); } catch { }
                return logo;
            }
        }
        static float F(float v) { return v * UI.S; }
        static string G(string glyph, string fallback) { return UI.IconFont() == "" ? fallback : glyph; }

        public ConfigForm()
        {
            Text = Program.ConfigTitle;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(255, 10, 10, 14);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(P(1240), P(760));
            MinimumSize = new Size(P(760), P(560));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            try { Icon = Program.AppIcon(0); } catch { }

            string ic = UI.IconFont();
            fClock = new Font("Segoe UI Semibold", F(27), FontStyle.Regular, GraphicsUnit.Pixel);
            fPill = new Font("Segoe UI", F(16), FontStyle.Regular, GraphicsUnit.Pixel);
            fPillB = new Font("Segoe UI Semibold", F(16), FontStyle.Regular, GraphicsUnit.Pixel);
            fTitle = Fonts.Title(F(58));
            fTitleS = Fonts.Title(F(44));   // ventanas bajas
            fTitleL = Fonts.Title(F(72));   // ventanas grandes (pantalla completa)
            fTitle2 = Fonts.Title(F(32));
            fTag = new Font("Segoe UI Semibold", F(13), FontStyle.Regular, GraphicsUnit.Pixel);
            fBtn = new Font("Segoe UI Semibold", F(16), FontStyle.Regular, GraphicsUnit.Pixel);
            fName = Fonts.Name(F(18));
            fHint = new Font("Segoe UI Semibold", F(15), FontStyle.Regular, GraphicsUnit.Pixel);
            fLabel = new Font("Segoe UI Semibold", F(14.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fSmall = new Font("Segoe UI", F(13), FontStyle.Regular, GraphicsUnit.Pixel);
            fIcon = new Font(ic == "" ? "Segoe UI" : ic, F(15), FontStyle.Regular, GraphicsUnit.Pixel);
            fIconSm = new Font(ic == "" ? "Segoe UI" : ic, F(11), FontStyle.Regular, GraphicsUnit.Pixel);
            fIconBig = new Font(ic == "" ? "Segoe UI" : ic, F(30), FontStyle.Regular, GraphicsUnit.Pixel);

            AllowDrop = true;
            DragEnter += delegate (object s, DragEventArgs e) { e.Effect = Dropped(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate (object s, DragEventArgs e)
            {
                if (Library.AddFiles(dir, Dropped(e.Data)) > 0) { LoadGames(); SelectIndex(games.Count - 1, false); }
            };

            anim.Tick += OnAnim;
            animClock = new FrameClock(this, delegate { OnAnim(null, EventArgs.Empty); });
            clock.Tick += delegate { Invalidate(Rectangle.Round(rPill)); };
            caretTimer.Tick += delegate { caretOn = !caretOn; Invalidate(Rectangle.Round(RectangleF.Inflate(rTitleArea, F(20), F(10)))); };
            clock.Start();

            cfg = new Settings(Program.ConfigPath);
            light = Theme.IsLight(cfg.Theme);
            BackColor = light ? C(236, 236, 242) : C(10, 10, 14);
            // en automático, si cambias el modo de Windows la ventana cambia al momento
            Microsoft.Win32.UserPreferenceChangedEventHandler onPref = (o, ev) =>
            {
                if (cfg.Theme != "") return;
                try { BeginInvoke((Action)delegate { if (Theme.IsLight(cfg.Theme) != light) ApplyTheme(); }); } catch { }
            };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += onPref;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= onPref; };
            sizeLive = cfg.Size;
            startupOn = Startup.Enabled;
            LoadGames();

            // juegos que aparecen o desaparecen solos (Steam/Epic) con la ventana abierta
            try
            {
                gamesDebounce = new Timer { Interval = 700 };
                gamesDebounce.Tick += delegate
                {
                    if (renaming || reorderDrag || pressIdx >= 0) return;   // se reintenta en el siguiente tic
                    gamesDebounce.Stop();
                    LoadGames();
                };
                watchGames = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName, SynchronizingObject = this };
                FileSystemEventHandler onGame = (o, ev) => { string n = ev.Name ?? ""; if (Library.IsGameFile(n) || Library.CoverExts.Contains(Path.GetExtension(n).ToLowerInvariant())) { gamesDebounce.Stop(); gamesDebounce.Start(); } };   // juegos nuevos y portadas nuevas
                watchGames.Created += onGame; watchGames.Deleted += onGame;
                watchGames.Renamed += (o, ev) => onGame(o, ev);
                watchGames.EnableRaisingEvents = true;
            }
            catch { }
        }

        // ---------------- Ventana sin bordes ----------------

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;  // CS_DROPSHADOW
                cp.Style |= 0x20000;       // WS_MINIMIZEBOX (minimizar desde la barra de tareas)
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1, round = 2;
            try { Native.DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
            try { Native.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) // WM_NCHITTEST: arrastrar desde la píldora y redimensionar desde los bordes
            {
                base.WndProc(ref m);
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int b = P(7);
                if (WindowState == FormWindowState.Normal)
                {
                    bool l = p.X < b, r = p.X >= ClientSize.Width - b, t = p.Y < b, bt = p.Y >= ClientSize.Height - b;
                    if (t && l) { m.Result = (IntPtr)13; return; }
                    if (t && r) { m.Result = (IntPtr)14; return; }
                    if (bt && l) { m.Result = (IntPtr)16; return; }
                    if (bt && r) { m.Result = (IntPtr)17; return; }
                    if (l) { m.Result = (IntPtr)10; return; }
                    if (r) { m.Result = (IntPtr)11; return; }
                    if (t) { m.Result = (IntPtr)12; return; }
                    if (bt) { m.Result = (IntPtr)15; return; }
                }
                if (!settingsOpen && (rPill.Contains(p) || p.Y < rPill.Top) && FindHot(p) == "") m.Result = (IntPtr)2; // HTCAPTION
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResizeBegin(EventArgs e) { base.OnResizeBegin(e); resizing = true; }
        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); resizing = false; Invalidate(); }

        void ToggleMax()
        {
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            else
            {
                MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            anim.Stop(); clock.Stop();
            if (animClock != null) animClock.Dispose();
            FreeGames();
            if (bg != null) bg.Dispose();
            if (bgOld != null) bgOld.Dispose();
            base.OnFormClosed(e);
        }

        // ---------------- Juegos ----------------

        static string[] Dropped(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
            var files = data.GetData(DataFormats.FileDrop) as string[];
            return files == null ? new string[0] : files.Where(Library.IsGameFile).ToArray();
        }

        void FreeGames()
        {
            foreach (var e in games)
            {
                if (e.Art != null) e.Art.Dispose();
                if (e.Card != null) e.Card.Dispose();
                if (e.CardSel != null) e.CardSel.Dispose();
                if (e.CardDim != null) e.CardDim.Dispose();
            }
            games.Clear();
        }

        void LoadGames()
        {
            string selPath = sel >= 0 && sel < games.Count ? games[sel].Path : null;
            FreeGames();
            var hiddenSet = Library.ReadHidden(dir);
            var adminSet = Library.ReadAdmin(dir);
            var names = Library.ReadNames(dir);
            foreach (var f in Library.Files(dir))
            {
                bool isCover;
                var e = new Entry { Name = Library.DisplayName(names, f.Name), Path = f.FullName, Hidden = hiddenSet.Contains(f.Name), Admin = adminSet.Contains(f.Name) };
                e.Art = Library.LoadArt(dir, f, P(520), out isCover);
                e.IsCover = isCover && e.Art != null;
                if (e.Art != null && !e.IsCover)
                {
                    float cov;
                    e.Bounds = Painter.OpaqueBounds(e.Art, out cov);
                    float ar = (float)e.Bounds.Width / e.Bounds.Height;
                    e.Tile = cov > 0.85f && ar > 0.8f && ar < 1.25f;
                }
                else if (e.Art != null) e.Bounds = new Rectangle(0, 0, e.Art.Width, e.Art.Height);
                e.Tint = Dominant(e.Art);
                games.Add(e);
            }
            int idx = selPath == null ? 0 : games.FindIndex(x => x.Path == selPath);
            sel = Math.Max(0, Math.Min(games.Count, idx < 0 ? Math.Min(sel, games.Count) : idx));
            if (games.Count > 0 && sel >= games.Count) sel = games.Count - 1;
            cardSize = Size.Empty; // volver a dibujar tarjetas
            RebuildBackground(false);
            Invalidate();
        }

        // color dominante: media de los píxeles con más color
        static Color Dominant(Bitmap art)
        {
            if (art == null) return Color.FromArgb(255, 70, 70, 90);
            using (var small = new Bitmap(16, 16, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(art, 0, 0, 16, 16);
                }
                double r = 0, gg = 0, b = 0, w = 0;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        var c = small.GetPixel(x, y);
                        if (c.A < 40) continue;
                        float sat = c.GetSaturation(), bri = c.GetBrightness();
                        double wt = (0.08 + sat * sat) * (bri > 0.08 && bri < 0.95 ? 1 : 0.15) * c.A / 255.0;
                        r += c.R * wt; gg += c.G * wt; b += c.B * wt; w += wt;
                    }
                if (w < 0.5) return Color.FromArgb(255, 70, 70, 90);
                var res = Color.FromArgb(255, (int)(r / w), (int)(gg / w), (int)(b / w));
                if (res.GetSaturation() < 0.12f) return Color.FromArgb(255, 72, 72, 92);
                return res;
            }
        }

        static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        void SelectIndex(int i, bool fade)
        {
            int max = games.Count; // la última posición es la tarjeta "Añadir"
            i = Math.Max(0, Math.Min(max, i));
            if (i == sel) return;
            bool changedGame = (i < games.Count) != (sel < games.Count) || i != sel;
            sel = i;
            if (changedGame) RebuildBackground(fade);
            StartAnim();
            Invalidate();
        }

        Entry Current { get { return sel >= 0 && sel < games.Count ? games[sel] : null; } }

        // ---------------- Fondo ----------------

        void RebuildBackground(bool fade)
        {
            var size = ClientSize;
            if (size.Width < 10 || size.Height < 10) return;
            var e = Current;
            Color tint = e != null ? e.Tint : Mix(cfg.Accent, Color.FromArgb(255, 60, 60, 80), 0.4f);
            Color accent = cfg.Accent;

            const int sw = 48, sh = 28;
            var small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small))
            {
                g.Clear(light ? C(236, 236, 242) : C(9, 9, 14));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (e != null && e.Art != null && e.IsCover)
                {
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = e.IsCover ? 0.55f : 0.30f });
                        var src = e.IsCover ? new Rectangle(0, 0, e.Art.Width, e.Art.Height) : e.Bounds;
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(e.Art, new Rectangle(sw / 3, -sh / 4, sw, (int)(sh * 1.5f)), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                // si el juego no tiene color (logos blanco y negro), manda el color de acento
                bool neutral = e == null || e.Tint.GetSaturation() < 0.15f;
                Color main = neutral ? accent : tint;
                Color second = neutral ? Mix(accent, Color.FromArgb(255, 70, 60, 200), 0.55f) : Mix(tint, accent, 0.45f);
                Blob(g, sw * 0.82f, sh * 0.10f, sw * 0.60f, A(Mix(main, Color.White, 0.10f), 235));
                Blob(g, sw * 0.10f, sh * 1.05f, sw * 0.55f, A(second, 190));
                Blob(g, sw * 0.55f, sh * 0.85f, sw * 0.40f, A(Mix(main, second, 0.5f), 140));
                Blob(g, sw * 0.30f, sh * 0.05f, sw * 0.30f, A(Mix(second, Color.Black, 0.3f), 120));
            }
            var big = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(big))
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, size.Width, size.Height), 0, 0, sw, sh, GraphicsUnit.Pixel, ia);
                // legibilidad: oscurecer izquierda (texto) y abajo (tarjetas)
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, size.Width, size.Height), light ? Color.FromArgb(170, 248, 248, 251) : Color.FromArgb(125, 6, 6, 10), light ? Color.FromArgb(40, 248, 248, 251) : Color.FromArgb(0, 6, 6, 10), 0f))
                {
                    var bl = new Blend { Positions = new[] { 0f, 0.55f, 1f }, Factors = new[] { 0f, 1f, 1f } };
                    b.Blend = bl;
                    g.FillRectangle(b, 0, 0, size.Width, size.Height);
                }
                using (var b = new LinearGradientBrush(new Rectangle(0, -1, size.Width, size.Height + 2), light ? Color.FromArgb(60, 248, 248, 251) : Color.FromArgb(10, 0, 0, 0), light ? Color.FromArgb(190, 248, 248, 251) : Color.FromArgb(135, 0, 0, 0), 90f))
                    g.FillRectangle(b, 0, 0, size.Width, size.Height);
            }
            small.Dispose();

            if (fade && bg != null)
            {
                if (bgOld != null) bgOld.Dispose();
                bgOld = bg;
                bgFade = 0;
                StartAnim();
            }
            else
            {
                if (bg != null) bg.Dispose();
                if (bgOld != null) { bgOld.Dispose(); bgOld = null; }
                bgFade = 1;
            }
            bg = big;
            bgSize = size;
        }

        static void Blob(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (var b = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c.R, c.G, c.B) } })
                    g.FillPath(b, path);
            }
        }

        // ---------------- Tarjetas ----------------

        Size ComputeCardSize()
        {
            // lo que queda entre los botones y el borde de abajo (nombre + rayita + margen)
            float avail = ClientSize.Height - HeroBottomCalc - F(40) - (F(Outer) * 2 + F(60));
            float byWidth = (ClientSize.Width - F(Inset) * 2) / 2.3f / 0.80f;   // que quepan al menos ~2 y pico
            int h = (int)Math.Max(P(140), Math.Min(P(480), Math.Min(avail, byWidth)));
            return new Size((int)(h * 0.80f), h);
        }

        int CardMargin { get { return P(18); } }

        void EnsureCards()
        {
            var cs = ComputeCardSize();
            if (cs == cardSize) return;
            cardSize = cs;
            foreach (var e in games)
            {
                if (e.Card != null) e.Card.Dispose();
                if (e.CardSel != null) e.CardSel.Dispose();
                if (e.CardDim != null) e.CardDim.Dispose();
                e.Card = RenderCard(e, false);
                e.CardSel = RenderCard(e, true);
                e.CardDim = Faded(e.Card, 0.80f);
            }
        }

        static Bitmap Faded(Bitmap src, float a)
        {
            var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = a });
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return bmp;
        }

        Bitmap RenderCard(Entry e, bool selected)
        {
            int m = CardMargin, w = cardSize.Width, h = cardSize.Height;
            var bmp = new Bitmap(w + 2 * m, h + 2 * m, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var r = new RectangleF(m, m, w, h);
                float rad = F(26);

                SoftShadow(g, bmp.Size, r, rad, F(10), Color.FromArgb(selected ? 150 : 110, 0, 0, 0));

                using (var face = Painter.Round(r, rad))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(face);
                    if (e.IsCover && e.Art != null)
                    {
                        float ar = (float)e.Art.Width / e.Art.Height;
                        float dw = r.Width, dh = r.Width / ar;
                        if (dh < r.Height) { dh = r.Height; dw = dh * ar; }
                        g.DrawImage(e.Art, r.X + (r.Width - dw) / 2, r.Y + (r.Height - dh) / 2, dw, dh);
                    }
                    else
                    {
                        // cristal teñido con el color del juego
                        using (var b = new LinearGradientBrush(r, A(Mix(e.Tint, Color.White, 0.30f), 95), A(Mix(e.Tint, Color.Black, 0.35f), 150), 90f))
                            g.FillRectangle(b, r);
                        if (e.Art != null)
                        {
                            float iw = w * 0.56f;
                            var ir = new RectangleF(r.X + (w - iw) / 2, r.Y + (h - iw) / 2, iw, iw);
                            if (e.Tile)
                            {
                                SoftShadow(g, bmp.Size, ir, iw * 0.23f, F(8), Color.FromArgb(120, 0, 0, 0));
                                using (var ipath = Painter.Round(ir, iw * 0.23f))
                                {
                                    GraphicsState s2 = g.Save();
                                    g.SetClip(ipath, CombineMode.Intersect);
                                    g.DrawImage(e.Art, ir, e.Bounds, GraphicsUnit.Pixel);
                                    g.Restore(s2);
                                    using (var pen = new Pen(Color.FromArgb(50, 255, 255, 255), 1)) g.DrawPath(pen, ipath);
                                }
                            }
                            else
                            {
                                float ar = (float)e.Bounds.Width / e.Bounds.Height;
                                float dw = iw, dh = iw / ar;
                                if (dh > iw) { dh = iw; dw = dh * ar; }
                                var dst = new RectangleF(r.X + (w - dw) / 2, r.Y + (h - dh) / 2, dw, dh);
                                ImageShadow(g, bmp.Size, e.Art, e.Bounds, dst, F(6));
                                g.DrawImage(e.Art, dst, e.Bounds, GraphicsUnit.Pixel);
                            }
                        }
                        else
                        {
                            using (var f = Fonts.Title(w * 0.4f))
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            using (var b = new SolidBrush(Color.White))
                                g.DrawString(e.Name.Length > 0 ? e.Name.Substring(0, 1).ToUpper() : "?", f, b, r, sf);
                        }
                    }
                    // brillo de cristal arriba
                    using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, w, h * 0.5f + 2), Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillRectangle(b, r.X, r.Y, w, h * 0.5f);
                    g.Restore(st);
                }
                if (selected)
                {
                    using (var path = Painter.Round(Grow(r, F(2)), rad + F(2)))
                    using (var pen = new Pen(Ring, F(6)))
                        g.DrawPath(pen, path);
                }
                else
                {
                    using (var path = Painter.Round(Grow(r, -F(0.5f)), rad))
                    using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(1f, F(1.2f))))
                        g.DrawPath(pen, path);
                }
            }
            return bmp;
        }

        static RectangleF Grow(RectangleF r, float by) { return new RectangleF(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by); }

        // sombra difuminada (se dibuja pequeña y se amplía)
        static void SoftShadow(Graphics g, Size canvas, RectangleF r, float rad, float dy, Color c)
        {
            const int f = 4;
            using (var small = new Bitmap(canvas.Width / f + 2, canvas.Height / f + 2, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(small))
                using (var path = Painter.Round(new RectangleF(r.X / f, (r.Y + dy) / f, r.Width / f, r.Height / f), rad / f))
                using (var b = new SolidBrush(c))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.FillPath(b, path);
                }
                var old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, small.Width * f, small.Height * f));
                g.InterpolationMode = old;
            }
        }

        // sombra con la forma del logo
        static void ImageShadow(Graphics g, Size canvas, Bitmap art, Rectangle src, RectangleF dst, float dy)
        {
            const int f = 5;
            using (var small = new Bitmap(canvas.Width / f + 2, canvas.Height / f + 2, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(small))
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
                        new float[] { 0, 0, 0, 0.55f, 0 }, new float[] { 0, 0, 0, 0, 1 }
                    }));
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    var d = new Rectangle((int)(dst.X / f), (int)((dst.Y + dy) / f), (int)(dst.Width / f), (int)(dst.Height / f));
                    sg.DrawImage(art, d, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
                var old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, small.Width * f, small.Height * f));
                g.InterpolationMode = old;
            }
        }

        // ---------------- Animación ----------------

        void StartAnim()
        {
            if (!AnimRunning) { lastAnim = Clock.Now; if (animClock != null) animClock.Start(); else anim.Start(); }
        }

        bool AnimRunning { get { return animClock != null ? animClock.Running : anim.Enabled; } }

        void StopAnim() { if (animClock != null) animClock.Stop(); anim.Stop(); }

        void OnAnim(object sender, EventArgs e)
        {
            var now = Clock.Now;
            float dt = Math.Min(50f, (float)(now - lastAnim).TotalMilliseconds);
            lastAnim = now;
            bool busy = false;

            bool carBusy = false, fullBusy = false;
            if (reorderDrag)
            {
                // al llevar el juego a los bordes, la fila se desplaza
                float edge = F(90);
                carBusy = true;
                if (dragX < edge) { dragOff = Math.Max(0, dragOff - dt * 0.7f); offsetTarget = dragOff; busy = true; }
                else if (dragX > ClientSize.Width - edge) { dragOff = Math.Min(carMaxOff, dragOff + dt * 0.7f); offsetTarget = dragOff; busy = true; }
            }

            if (Math.Abs(offset - offsetTarget) > 0.5f)
            {
                offset += (offsetTarget - offset) * Math.Min(1f, dt / 75f);
                busy = true; carBusy = true;
            }
            else offset = offsetTarget;

            if (bgFade < 1)
            {
                bgFade = Math.Min(1, bgFade + dt / 260f);
                if (bgFade >= 1 && bgOld != null) { bgOld.Dispose(); bgOld = null; }
                busy = true; fullBusy = true;
            }

            float target = settingsOpen ? 1 : 0;
            if (settingsT != target)
            {
                settingsT = target > settingsT ? Math.Min(1, settingsT + dt / 200f) : Math.Max(0, settingsT - dt / 160f);
                busy = true; fullBusy = true;
            }

            // solo se repinta lo que se mueve: la fila de juegos, o todo si cambia el fondo o el panel
            if (fullBusy || rCarouselBand.IsEmpty || !busy) Invalidate();
            else if (carBusy) Invalidate(Rectangle.Round(rCarouselBand));
            if (!busy) StopAnim(); // sin animaciones: cero trabajo
        }

        static float EaseOut(float t) { return 1 - (1 - t) * (1 - t) * (1 - t); }

        // ---------------- Pintado ----------------

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            int W = ClientSize.Width, H = ClientSize.Height;
            if (!resizing && bgSize != ClientSize) RebuildBackground(false);
            if (!resizing) EnsureCards();
            if (cardSize.IsEmpty) EnsureCards();

            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.Bilinear;
            if (bgOld != null && bgFade < 1)
            {
                g.DrawImage(bgOld, 0, 0, W, H);
                g.CompositingMode = CompositingMode.SourceOver;
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = EaseOut(bgFade) });
                    g.DrawImage(bg, new Rectangle(0, 0, W, H), 0, 0, bg.Width, bg.Height, GraphicsUnit.Pixel, ia);
                }
            }
            else if (bg != null)
            {
                if (bg.Width == W && bg.Height == H) g.DrawImageUnscaled(bg, 0, 0);
                else g.DrawImage(bg, 0, 0, W, H);
            }
            else g.Clear(BackColor);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;

            // si solo hay que repintar un trozo (ratón encima, la fila desplazándose...), se salta lo demás
            var clip = pe.ClipRectangle;
            bool full = clip.Contains(ClientRectangle) || rPill.IsEmpty;
            if (full) btn.Clear();
            if (full || clip.IntersectsWith(Rectangle.Round(RectangleF.Inflate(rPill, F(8), F(8))))) DrawPill(g, W);
            if (full || clip.IntersectsWith(Rectangle.Round(new RectangleF(0, rPill.Bottom, W, heroBottom - rPill.Bottom + F(12))))) DrawHero(g, W);
            if (full || rCarouselBand.IsEmpty || clip.IntersectsWith(Rectangle.Round(rCarouselBand))) DrawCarousel(g, W, H);
            if (settingsT > 0) DrawSettings(g, W, H);
        }

        void DrawPill(Graphics g, int W)
        {
            rPill = new RectangleF(F(Outer), F(Outer), W - F(2 * Outer), F(62));
            Glass(g, rPill, rPill.Height / 2, 1f);
            float cy = rPill.Y + rPill.Height / 2;
            float lsz = F(34);
            if (Logo != null)
            {
                var oldI = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Logo, new RectangleF(rPill.X + F(14), rPill.Y + (rPill.Height - lsz) / 2, lsz, lsz));
                g.InterpolationMode = oldI;
            }
            float x = rPill.X + F(14) + lsz + F(14);
            var fmt = StringFormat.GenericTypographic;
            var now = DateTime.Now;
            string time = now.ToString("HH:mm");
            x = DrawT(g, time, fClock, Txt, x, cy) + F(22);
            var cu = L.Culture;
            string date = now.ToString("dddd", cu);
            date = char.ToUpper(date[0]) + date.Substring(1) + " · " + now.ToString(L.En ? "MMM d" : "d MMM", cu).Replace(".", "") + " · ";
            x = DrawT(g, date, fPill, Dim, x, cy) + F(5);
            x = DrawT(g, Program.AppName, fPillB, Txt, x, cy);
            DrawT(g, "  " + games.Count + (games.Count == 1 ? L.T(" juego") : L.T(" juegos")), fPill, Dim, x, cy);

            // botones a la derecha
            float d = F(40), gap = F(10);
            float bx = rPill.Right - (rPill.Height - d) / 2 - d;   // mismo margen arriba, abajo y a la derecha
            RoundBtn(g, "close", new RectangleF(bx, cy - d / 2, d, d), G("", "✕"), fIconSm, false); bx -= d + F(4);
            RoundBtn(g, "max", new RectangleF(bx, cy - d / 2, d, d), G(WindowState == FormWindowState.Maximized ? "" : "", "□"), fIconSm, false); bx -= d + F(4);
            RoundBtn(g, "min", new RectangleF(bx, cy - d / 2, d, d), G("", "–"), fIconSm, false); bx -= gap + F(6);
            using (var pen = new Pen(Ink(60), 1)) g.DrawLine(pen, bx, cy - F(14), bx, cy + F(14));
            bx -= gap + d;
            RoundBtn(g, "gear", new RectangleF(bx, cy - d / 2, d, d), G("", "⚙"), fIcon, settingsOpen); bx -= d + gap;
            RoundBtn(g, "add", new RectangleF(bx, cy - d / 2, d, d), G("", "+"), fIcon, false);
        }

        float heroBottom;

        // ---------- tamaño adaptable ----------
        bool ShortWin { get { return ClientSize.Height < P(700); } }
        bool TallWin { get { return ClientSize.Height >= P(1000) && ClientSize.Width >= P(1500); } }
        bool Compact { get { return ClientSize.Width < P(1080); } }       // botones solo con icono
        float HeroGap { get { return ShortWin ? F(26) : TallWin ? F(64) : F(46); } }
        Font TitleFont { get { return ShortWin ? fTitleS : TallWin ? fTitleL : fTitle; } }
        float TitleH { get { return ShortWin ? F(66) : TallWin ? F(102) : F(84); } }
        float HeroBottomCalc { get { return F(Outer) + F(62) + HeroGap + F(38) + TitleH + F(46); } }
        static readonly string[] HeroIds = { "addbig", "play", "edit", "hide", "admin", "reset", "remove", "folder", "mleft", "mright" };

        void DrawHero(Graphics g, int W)
        {
            foreach (var id in HeroIds) btn.Remove(id);
            float x = F(Inset), y = rPill.Bottom + HeroGap;
            var e = Current;
            if (e == null)
            {
                string t1 = games.Count == 0 ? L.T("Tu biblioteca está vacía") : L.T("Añadir juegos");
                string t2 = games.Count == 0 ? L.T("Arrastra aquí accesos directos de tus juegos o pulsa el botón.") : L.T("Elige accesos directos o programas para tu barra.");
                DrawTag(g, L.T("Biblioteca"), x, y);
                y += F(38);
                using (var b = new SolidBrush(Txt)) g.DrawString(t1, TitleFont, b, x - F(4), y);
                y += TitleH - F(6);
                using (var b = new SolidBrush(Dim)) g.DrawString(t2, fPill, b, x, y);
                y += F(44);
                PillButton(g, "addbig", x, y, G("", "+"), L.T("Añadir juego"), true);
                rTitleArea = RectangleF.Empty;
                heroBottom = y + F(46);
                return;
            }
            string ext = Path.GetExtension(e.Path).ToLowerInvariant();
            string kind = ext == ".exe" ? L.T("Programa") : ext == ".url" ? L.T("Enlace") : L.T("Acceso directo");
            float tx = DrawTag(g, kind, x, y);
            using (var b = new SolidBrush(Dim))
            {
                if (playFor != e.Path) { playFor = e.Path; playText = Playtime.Describe(dir, e.Path); }   // una vez por juego elegido
                g.DrawString(renaming ? L.T("Escribe el nombre   ·   Enter guarda   ·   Esc cancela")
                    : (sel + 1) + L.T(" de ") + games.Count + "   ·   " + (playText.Length > 0 ? playText : (e.IsCover ? L.T("Imagen personalizada") : L.T("Icono original")))
                    + (e.Hidden ? L.T("   ·   Oculto tras la flecha") : ""), fTag, b, tx + F(12), y + F(5));
            }
            y += F(38);

            float maxW = W * 0.62f;
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var sh = new SolidBrush(Color.FromArgb(light ? 0 : 90, 0, 0, 0)))
            using (var b = new SolidBrush(Txt))
            {
                var tr = new RectangleF(x - F(4), y, maxW, TitleH - F(4));
                var ts = g.MeasureString(e.Name, TitleFont, (int)maxW, sf);
                rTitleArea = tr;
                rTitleText = new RectangleF(tr.X, tr.Y + F(4), Math.Min(maxW, ts.Width), TitleH - F(12));
                string shown = renaming ? renameText : e.Name;
                bool placeholder = renaming && shown.Length == 0;
                if (placeholder) shown = Path.GetFileNameWithoutExtension(e.Path);   // vacío: se ve el original, apagado
                if (renaming)
                {
                    sf.Trimming = StringTrimming.None;
                    sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                }
                if (renaming && renameSelAll && !placeholder && shown.Length > 0)
                {
                    float sx = CaretX(g, shown, shown.Length, tr, sf);
                    Fill(g, new RectangleF(tr.X + F(4), tr.Y + TitleH * 0.12f, sx - tr.X - F(2), TitleH * 0.74f), F(10), Ink(70));
                }
                {
                    g.DrawString(shown, TitleFont, sh, new RectangleF(tr.X + F(2), tr.Y + F(3), tr.Width, tr.Height), sf);
                    using (var pb = new SolidBrush(placeholder ? Ink(70) : Txt))
                        g.DrawString(shown, TitleFont, pb, tr, sf);
                    if (renaming && caretOn && !renameSelAll)
                    {
                        // rayita inclinada como la letra cursiva
                        float cxp = placeholder ? tr.X + F(8) : CaretX(g, shown, caret, tr, sf);
                        float top = tr.Y + TitleH * 0.14f, bot = tr.Y + TitleH * 0.83f, slant = TitleH * 0.13f;
                        using (var pen = new Pen(Txt, F(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawLine(pen, cxp + slant + F(3), top, cxp + F(3), bot);
                    }
                    if (!renaming && hot == "title")   // lápiz al pasar el ratón: se puede renombrar
                        using (var pb = new SolidBrush(Ink(200)))
                        using (var cf = new StringFormat { LineAlignment = StringAlignment.Center })
                            g.DrawString(G("\uE70F", "\u270E"), fIcon, pb, new RectangleF(rTitleText.Right + F(10), rTitleText.Y, F(30), rTitleText.Height), cf);
                }
            }
            y += TitleH;
            float bx = PillButton(g, "play", x, y, G("", "▶"), L.T("Jugar"), true) + F(12);
            float d = F(46);
            bool compact = Compact;
            if (compact) { RoundBtn(g, "edit", new RectangleF(bx, y, d, d), G("", "\u270E"), fIcon, false); bx += d + F(12); }
            else bx = PillButton(g, "edit", bx, y, G("", "✎"), L.T("Cambiar imagen"), false) + F(12);
            if (compact) { RoundBtn(g, "hide", new RectangleF(bx, y, d, d), e.Hidden ? G("\uE890", "\u25C9") : G("\uED1A", "\u2298"), fIcon, e.Hidden); bx += d + F(12); }
            else bx = PillButton(g, "hide", bx, y, e.Hidden ? G("\uE890", "\u25C9") : G("\uED1A", "\u2298"), e.Hidden ? L.T("Mostrar") : L.T("Ocultar"), false) + F(12);
            // abrir como administrador (solo este juego); los de Steam/Epic los abre su launcher, así que no lleva
            if (Library.CanRunAsAdmin(e.Path))
            {
                if (compact) { RoundBtn(g, "admin", new RectangleF(bx, y, d, d), G("\uEA18", "\u25C8"), fIcon, e.Admin); bx += d + F(12); }
                else bx = PillButton(g, "admin", bx, y, G("\uEA18", "\u25C8"), L.T("Admin"), e.Admin) + F(12);
            }
            if (e.IsCover)
            {
                RoundBtn(g, "reset", new RectangleF(bx, y, d, d), G("", "↺"), fIcon, false);
                bx += d + F(12);
            }
            RoundBtn(g, "remove", new RectangleF(bx, y, d, d), G("", "✕"), fIcon, false);
            bx += d + F(12);
            RoundBtn(g, "folder", new RectangleF(bx, y, d, d), G("", "▤"), fIcon, false);
            bx += d + F(22);
            if (sel > 0) RoundBtn(g, "mleft", new RectangleF(bx, y, d, d), G("\uE76B", "\u2039"), fIcon, false);
            bx += d + F(8);
            if (sel < games.Count - 1) RoundBtn(g, "mright", new RectangleF(bx, y, d, d), G("\uE76C", "\u203A"), fIcon, false);
            bx += d + F(12);
            if (!compact)
                using (var b = new SolidBrush(Color.FromArgb(200, Dim)))
                    g.DrawString(L.T("Mover"), fTag, b, bx, y + d / 2 - F(9));
            heroBottom = y + d;
        }

        // reordenar arrastrando
        float dragOff, carMaxOff;
        int pressIdx = -1, dropIndex = -1;
        Point pressPt;
        bool reorderDrag;
        float dragX;

        void DrawCarousel(Graphics g, int W, int H)
        {
            EnsureCardsIfEmpty();
            int cw = cardSize.Width, ch = cardSize.Height, m = CardMargin;
            float gap = F(30);
            step = cw + gap;
            float left = F(Inset);
            float y0 = H - F(Outer) * 2 - F(60) - ch;   // nombre + rayita debajo, y el mismo margen que arriba
            int n = games.Count + 1;
            rCarouselBand = new RectangleF(0, y0 - m - F(20), W, H - (y0 - m - F(20)));

            // orden en pantalla (durante el arrastre deja un hueco donde caerá el juego)
            var slots = new List<int>();
            for (int i = 0; i < games.Count; i++) if (!(reorderDrag && i == pressIdx)) slots.Add(i);
            if (reorderDrag)
            {
                dropIndex = Math.Max(0, Math.Min(games.Count - 1, (int)Math.Round((dragX - left + offset - cw / 2f) / step)));
                slots.Insert(dropIndex, -1);
            }
            slots.Add(games.Count); // tarjeta "Añadir"

            float total = n * step - gap;
            float maxOff = Math.Max(0, total - (W - 2 * left));
            carMaxOff = maxOff;
            if (reorderDrag) offsetTarget = Math.Max(0, Math.Min(maxOff, dragOff)); // quieta; solo se mueve en los bordes
            else offsetTarget = Math.Max(0, Math.Min(maxOff, (sel - 1) * step));
            if (!AnimRunning && Math.Abs(offset - offsetTarget) > 0.5f) StartAnim();

            rCards.Clear();
            for (int i = 0; i < n; i++) rCards.Add(RectangleF.Empty);
            for (int k = 0; k < slots.Count; k++)
                if (slots[k] >= 0) rCards[slots[k]] = new RectangleF(left + k * step - offset, y0, cw, ch);

            using (var dim = new ImageAttributes())
            using (var dimHidden = new ImageAttributes())
            {
                dim.SetColorMatrix(new ColorMatrix { Matrix33 = reorderDrag ? 0.6f : 0.80f });
                dimHidden.SetColorMatrix(new ColorMatrix { Matrix33 = reorderDrag ? 0.35f : 0.45f });
                for (int pass = 0; pass < 2; pass++)
                    foreach (int i in slots)
                    {
                        if (i < 0) continue;
                        bool isSel = !reorderDrag && i == sel;
                        if ((pass == 0) == isSel) continue; // la seleccionada al final
                        var r = rCards[i];
                        if (r.Right < -m || r.Left > W + m) continue;
                        bool isHot = !reorderDrag && hot == "card" && hotIdx == i;
                        if (i == games.Count) { DrawAddCard(g, r, isSel, isHot); continue; }
                        var e = games[i];
                        var bmp = isSel ? e.CardSel : e.Card;
                        if (bmp == null) continue;
                        var dst = new Rectangle((int)Math.Round(r.X - m), (int)Math.Round(r.Y - m), bmp.Width, bmp.Height);
                        if (e.Hidden && !isSel && !isHot) g.DrawImage(bmp, dst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, dimHidden);
                        else if (isSel || isHot) g.DrawImage(bmp, dst);
                        else if (!reorderDrag && e.CardDim != null) g.DrawImage(e.CardDim, dst);   // ya atenuada: rápido
                        else g.DrawImage(bmp, dst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, dim);
                        if (e.Hidden) DrawHiddenBadge(g, r);
                    }
            }

            // hueco donde caerá el juego arrastrado
            if (reorderDrag)
            {
                var hr = new RectangleF(left + dropIndex * step - offset, y0, cw, ch);
                using (var path = Painter.Round(Grow(hr, -F(2)), F(26)))
                {
                    using (var b = new SolidBrush(Ink(28))) g.FillPath(b, path);
                    using (var pen = new Pen(Ink(150), F(2)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
                }
            }

            // nombres debajo
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                foreach (int i in slots)
                {
                    if (i < 0) continue;
                    var r = rCards[i];
                    if (r.Right < 0 || r.Left > W) continue;
                    bool isSel = !reorderDrag && i == sel;
                    string name = i == games.Count ? L.T("Añadir juego") : games[i].Name;
                    var tr = new RectangleF(r.X - gap / 2, r.Bottom + F(20), r.Width + gap, F(28));
                    using (var sh = new SolidBrush(Color.FromArgb(light ? 0 : isSel ? 120 : 70, 0, 0, 0)))
                        g.DrawString(name, fName, sh, new RectangleF(tr.X + F(1), tr.Y + F(2), tr.Width, tr.Height), sf);
                    using (var b = new SolidBrush(isSel ? Txt : light ? Color.FromArgb(210, 44, 44, 56) : Color.FromArgb(210, 225, 225, 235)))
                        g.DrawString(name, fName, b, tr, sf);
                    if (isSel)
                        Fill(g, new RectangleF(r.X + r.Width / 2 - F(14), tr.Bottom + F(8), F(28), F(4)), F(2), Txt);
                }

            // el juego que se arrastra, encima de todo y siguiendo al ratón
            if (reorderDrag && pressIdx >= 0 && pressIdx < games.Count && games[pressIdx].CardSel != null)
            {
                var bmp = games[pressIdx].CardSel;
                float dx = dragX - cw / 2f;
                g.DrawImage(bmp, new Rectangle((int)Math.Round(dx - m), (int)Math.Round(y0 - F(14) - m), bmp.Width, bmp.Height));
            }
        }

        // marca de "oculto": círculo oscuro con el ojo tachado, en la esquina superior derecha
        void DrawHiddenBadge(Graphics g, RectangleF r)
        {
            float d = F(34), pad = F(10);
            var br = new RectangleF(r.Right - pad - d, r.Top + pad, d, d);
            Fill(g, br, d / 2, Color.FromArgb(215, 12, 12, 16));
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), F(1))) using (var path = Painter.Round(br, d / 2)) g.DrawPath(pen, path);
            using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(G("\uED1A", "\u2298"), fIconSm, b, new RectangleF(br.X, br.Y + F(1), br.Width, br.Height), sf);
        }

        // ---------- Renombrar (en el sitio) ----------
        // x de la rayita: final del carácter caret-1, medido con el mismo formato con el que se dibuja
        float CaretX(Graphics g, string text, int pos, RectangleF tr, StringFormat sf)
        {
            if (pos <= 0 || text.Length == 0) return tr.X + F(8);
            pos = Math.Min(pos, text.Length);
            using (var f2 = (StringFormat)sf.Clone())
            {
                f2.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, pos) });
                var regs = g.MeasureCharacterRanges(text, TitleFont, tr, f2);
                if (regs.Length == 0) return tr.X;
                float r = regs[0].GetBounds(g).Right;
                foreach (var rg in regs) rg.Dispose();
                return r;
            }
        }

        void StartRename()
        {
            var e = Current;
            if (e == null || renaming || settingsOpen) return;
            renaming = true;
            renameText = e.Name;
            caret = renameText.Length;   // la rayita al final, lista para escribir
            renameSelAll = false;
            caretOn = true;
            caretTimer.Stop(); caretTimer.Start();
            hot = "";
            Cursor = Cursors.Default;
            Invalidate();
        }

        void Blink() { caretOn = true; caretTimer.Stop(); caretTimer.Start(); }

        void CommitRename() { EndRename(true); }
        void CancelRename() { EndRename(false); }

        void EndRename(bool save)
        {
            if (!renaming) return;
            renaming = false;
            caretTimer.Stop();
            string text = renameText.Trim();
            var e = Current;
            if (save && e != null && text != e.Name)
            {
                Library.SetName(dir, Path.GetFileName(e.Path), text);   // vacío = nombre original
                LoadGames();
            }
            Invalidate();
        }

        // teclas de edición; devuelve true si la usó
        bool RenameKey(Keys k)
        {
            switch (k)
            {
                case Keys.Enter: CommitRename(); return true;
                case Keys.Escape: CancelRename(); return true;
                case Keys.Back:
                    if (renameSelAll) { renameText = ""; caret = 0; renameSelAll = false; }
                    else if (caret > 0) { renameText = renameText.Remove(caret - 1, 1); caret--; }
                    break;
                case Keys.Control | Keys.Back:
                    renameText = renameText.Substring(caret); caret = 0; renameSelAll = false; break;
                case Keys.Delete:
                    if (renameSelAll) { renameText = ""; caret = 0; renameSelAll = false; }
                    else if (caret < renameText.Length) renameText = renameText.Remove(caret, 1);
                    break;
                case Keys.Left: if (renameSelAll) { caret = 0; renameSelAll = false; } else caret = Math.Max(0, caret - 1); break;
                case Keys.Right: if (renameSelAll) renameSelAll = false; else caret = Math.Min(renameText.Length, caret + 1); break;
                case Keys.Home: caret = 0; renameSelAll = false; break;
                case Keys.End: caret = renameText.Length; renameSelAll = false; break;
                case Keys.Control | Keys.A: renameSelAll = renameText.Length > 0; caret = renameText.Length; break;
                case Keys.Control | Keys.V:
                    try { InsertRename(Clipboard.GetText()); } catch { }
                    break;
                case Keys.Control | Keys.C:
                    try { if (renameText.Length > 0) Clipboard.SetText(renameText); } catch { }
                    break;
                default: return false;
            }
            Blink();
            Invalidate();
            return true;
        }

        void InsertRename(string t)
        {
            if (string.IsNullOrEmpty(t)) return;
            t = t.Replace("\r", " ").Replace("\n", " ").Replace("|", "");
            if (renameSelAll) { renameText = ""; caret = 0; renameSelAll = false; }
            int room = 60 - renameText.Length;
            if (room <= 0) return;
            if (t.Length > room) t = t.Substring(0, room);
            renameText = renameText.Insert(caret, t);
            caret += t.Length;
            Blink();
            Invalidate();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (renaming && !char.IsControl(e.KeyChar)) { InsertRename(e.KeyChar.ToString()); e.Handled = true; return; }
            base.OnKeyPress(e);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            playFor = null;   // al volver a la ventana (p. ej. tras jugar), el tiempo se lee de nuevo
            Invalidate();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (renaming) CommitRename();   // si cambias de ventana, se guarda
        }

        void ToggleAdmin()
        {
            var e = Current;
            if (e == null || !Library.CanRunAsAdmin(e.Path)) return;
            Library.SetAdmin(dir, Path.GetFileName(e.Path), !e.Admin);
            e.Admin = !e.Admin;
            Invalidate();
        }

        void ToggleHidden()
        {
            var e = Current;
            if (e == null) return;
            Library.SetHidden(dir, Path.GetFileName(e.Path), !e.Hidden);
            e.Hidden = !e.Hidden;   // al instante; el resto no cambia
            Invalidate();
        }

        void MoveSel(int d)
        {
            if (Current == null) return;
            int j = sel + d;
            if (j < 0 || j >= games.Count) return;
            var e = games[sel];
            games.RemoveAt(sel);
            games.Insert(j, e);
            sel = j;
            SaveOrder();
            StartAnim();
            Invalidate();
        }

        void SaveOrder()
        {
            Library.SaveOrder(dir, games.Select(x => Path.GetFileName(x.Path)));
        }

        void EnsureCardsIfEmpty() { if (cardSize.IsEmpty) EnsureCards(); }

        void DrawAddCard(Graphics g, RectangleF r, bool isSel, bool isHot)
        {
            Glass(g, r, F(26), isHot || isSel ? 1.6f : 1f);
            using (var path = Painter.Round(Grow(r, -F(10)), F(18)))
            using (var pen = new Pen(Ink(90), F(1.5f)) { DashStyle = DashStyle.Dash })
                g.DrawPath(pen, path);
            float d = F(64);
            var c = new RectangleF(r.X + r.Width / 2 - d / 2, r.Y + r.Height / 2 - d / 2, d, d);
            using (var b = new SolidBrush(Color.FromArgb(isHot || isSel ? 255 : 220, light ? C(24, 24, 32) : Color.White))) g.FillEllipse(b, c);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(light ? Color.White : C(20, 20, 26)))
                g.DrawString(G("", "+"), fIconBig, b, new RectangleF(c.X, c.Y + F(1), c.Width, c.Height), sf);
            if (isSel)
                using (var path = Painter.Round(Grow(r, F(2)), F(28)))
                using (var pen = new Pen(Ring, F(6)))
                    g.DrawPath(pen, path);
        }

        // ---------------- Panel de ajustes (pestañas Juegos / Barra de tareas) ----------------

        class Zone { public string Id; public int Idx; public RectangleF R; }
        readonly List<Zone> zones = new List<Zone>();
        RectangleF clipArea;
        int settingsTab;
        float panelScroll, panelMaxScroll;

        // TranslucentTB
        string ttbPath;
        Dictionary<string, object> ttbDoc;
        bool ttbRunning;
        int ttbState;
        RectangleF rTtbAlpha;
        bool dragAlpha;
        int alphaLive = -1;
        static readonly Color[] TbColors =
        {
            Color.FromArgb(255, 0, 0, 0), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 222, 140, 170),
            Color.FromArgb(255, 90, 150, 255), Color.FromArgb(255, 170, 110, 255), Color.FromArgb(255, 90, 210, 130),
            Color.FromArgb(255, 240, 80, 90)
        };

        void LoadTtb()
        {
            ttbPath = Ttb.OwnPath;
            ttbDoc = Ttb.LoadOwn(cfg);
            ttbRunning = Ttb.Running;
            alphaLive = -1;
        }

        void SaveTtb() { if (ttbPath != null) Ttb.Save(ttbPath, ttbDoc); }

        void AddZone(string id, int idx, RectangleF r)
        {
            if (r.Bottom > clipArea.Top && r.Top < clipArea.Bottom)
                zones.Add(new Zone { Id = id, Idx = idx, R = RectangleF.Intersect(r, clipArea) });
        }

        void DrawSettings(Graphics g, int W, int H)
        {
            float t = EaseOut(settingsT);
            using (var b = new SolidBrush(Color.FromArgb((int)((light ? 70 : 120) * t), 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
            float pw = Math.Min(F(450), W - F(2 * Outer) - F(40));
            rPanel = new RectangleF(W - (pw + F(Outer)) * t, F(Outer), pw, H - F(2 * Outer));
            zones.Clear();
            if (rPanel.Left > W) return;
            Fill(g, rPanel, F(28), PanelBg);
            using (var path = Painter.Round(rPanel, F(28)))
            using (var pen = new Pen(Ink(55), 1)) g.DrawPath(pen, path);
            using (var b = new LinearGradientBrush(new RectangleF(rPanel.X, rPanel.Y - 2, pw, F(160) + 4), Color.FromArgb(28, cfg.Accent), Color.FromArgb(0, cfg.Accent), 90f))
            using (var path = Painter.Round(new RectangleF(rPanel.X, rPanel.Y, pw, F(160)), F(28)))
                g.FillPath(b, path);

            float x = rPanel.X + F(Outer), w = pw - F(2 * Outer), y = rPanel.Y + F(Outer) - F(4);
            using (var b = new SolidBrush(Txt)) g.DrawString(L.T("Ajustes"), fTitle2, b, x - F(2), y);
            float d = F(40);
            clipArea = rPanel;
            RoundBtn(g, "sclose", new RectangleF(rPanel.Right - F(Outer) - d, y + F(2), d, d), G("", "✕"), fIconSm, false);
            AddZone("sclose", -1, btn["sclose"]);
            y += F(62);

            // pestañas
            var tabBox = new RectangleF(x, y, w, F(44));
            SegZ(g, new[] { "GameBar", L.T("Barra de tareas"), L.T("Aplicación") }, settingsTab, "stab", tabBox, true);
            y += F(62);

            float top = y;
            clipArea = new RectangleF(rPanel.X, top, pw, rPanel.Bottom - top - F(14));
            GraphicsState st = g.Save();
            g.SetClip(clipArea);
            y = top - panelScroll;
            y = settingsTab == 0 ? DrawGamesTab(g, x, w, y) : settingsTab == 1 ? DrawTaskbarTab(g, x, w, y) : DrawAppTab(g, x, w, y);
            float contentH = y + panelScroll - top + F(10);
            panelMaxScroll = Math.Max(0, contentH - clipArea.Height);
            if (panelScroll > panelMaxScroll) panelScroll = panelMaxScroll;
            g.Restore(st);

            if (panelMaxScroll > 0)
            {
                float th = Math.Max(F(40), clipArea.Height * clipArea.Height / contentH);
                float ty2 = clipArea.Y + (clipArea.Height - th) * (panelScroll / panelMaxScroll);
                Fill(g, new RectangleF(rPanel.Right - F(10), ty2, F(4), th), F(2), Ink(80));
            }
        }

        float DrawGamesTab(Graphics g, float x, float w, float y)
        {
            // interruptor general, como el de la barra de tareas
            y = ToggleRow(g, L.T("Barra de juegos"), cfg.BarOn, "baron", x, w, y);
            if (!cfg.BarOn)
            {
                using (var b = new SolidBrush(Dim))
                    g.DrawString(L.T("La barra no saldrá al llevar el ratón al borde.\nTus juegos siguen aquí, en esta ventana."), fSmall, b, new RectangleF(x, y, w, F(60)));
                y += F(70);
            }
            else
            {
            y += F(8);
            Label(g, L.T("Posición de la barra"), x, y); y += F(28);
            SegZ(g, Sides, cfg.Side, "side", new RectangleF(x, y, w, F(42)), false);
            y += F(64);

            Label(g, L.T("Tamaño"), x, y);
            using (var b = new SolidBrush(Dim))
            {
                string v = sizeLive + " px";
                var vs = g.MeasureString(v, fLabel, 500, StringFormat.GenericTypographic);
                g.DrawString(v, fLabel, b, x + w - vs.Width, y, StringFormat.GenericTypographic);
            }
            y += F(34);
            rSlider = new RectangleF(x + F(10), y, w - F(20), F(24));
            Slider(g, rSlider, (sizeLive - MinSize) / (float)(MaxSize - MinSize), hot == "slider" || dragSlider, cfg.Accent);
            AddZone("slider", -1, Grow(rSlider, F(10)));
            y += F(56);

            Label(g, L.T("Juegos visibles a la vez"), x, y);
            int vv = visLive >= 0 ? visLive : cfg.Visible;
            using (var b = new SolidBrush(Dim))
            {
                string v = vv == 0 ? L.T("Todos") : vv.ToString();
                var vs = g.MeasureString(v, fLabel, 500, StringFormat.GenericTypographic);
                g.DrawString(v, fLabel, b, x + w - vs.Width, y, StringFormat.GenericTypographic);
            }
            y += F(34);
            rVis = new RectangleF(x + F(10), y, w - F(20), F(24));
            Slider(g, rVis, vv == 0 ? 1f : (vv - VisMin) / (float)(VisMax + 1 - VisMin), hot == "vslider" || dragVis, cfg.Accent);
            AddZone("vslider", -1, Grow(rVis, F(10)));
            y += F(56);

            Label(g, L.T("Forma"), x, y); y += F(28);
            SegZ(g, Shapes, cfg.Shape, "shape", new RectangleF(x, y, w, F(42)), false);
            y += F(64);

            Label(g, L.T("Nombres de los juegos"), x, y); y += F(28);
            SegZ(g, NameModes, cfg.Names, "names", new RectangleF(x, y, w, F(42)), false);
            y += F(64);

            Label(g, L.T("Color"), x, y); y += F(30);
            bool inPal = Palette.Any(c => c.ToArgb() == cfg.Accent.ToArgb());
            Color[] cols = Palette.Concat(new[] { cfg.Accent }).ToArray();
            y = Swatches(g, cols, x, w, y, "sw", i => i < 7 ? Palette[i].ToArgb() == cfg.Accent.ToArgb() : !inPal, inPal);
            y += F(22);
            }

            // juegos de Steam y Epic
            y += F(14);
            using (var pen = new Pen(Ink(40), 1)) g.DrawLine(pen, x, y, x + w, y);
            y += F(20);
            Label(g, L.T("Steam y Epic Games"), x, y); y += F(36);
            y = ToggleRow(g, L.T("Añadir solos los juegos instalados"), cfg.AutoImport, "autoimp", x, w, y);
            var ri = PillButtonAt(g, "simp", x, y, G("\uE896", "\u2193"), impBusy ? L.T("Buscando…") : L.T("Buscar juegos ahora"), false);
            AddZone("simp", -1, ri);
            y += F(46);
            y = StatusText(g, impStatus, x, w, y);
            y += F(26);

            var r = PillButtonAt(g, "sfolder", x, y, G("", "▤"), L.T("Abrir carpeta de juegos"), false);
            AddZone("sfolder", -1, r);
            return y + F(56);
        }

        float StatusText(Graphics g, string text, float x, float w, float y)
        {
            if (string.IsNullOrEmpty(text)) return y;
            y += F(12);
            using (var b = new SolidBrush(Txt))
            {
                var sz = g.MeasureString(text, fTag, (int)w);
                g.DrawString(text, fTag, b, new RectangleF(x, y, w, sz.Height + F(4)));
                y += sz.Height;
            }
            return y;
        }

        void ApplyTheme()
        {
            light = Theme.IsLight(cfg.Theme);
            BackColor = light ? C(236, 236, 242) : C(10, 10, 14);
            cardSize = Size.Empty;          // las tarjetas llevan el aro del tema
            RebuildBackground(true);
            Invalidate();
        }

        // ---------- pestaña Aplicación: lo que no es ni la barra de juegos ni la de tareas ----------
        float DrawAppTab(Graphics g, float x, float w, float y)
        {
            Label(g, L.T("Tema"), x, y); y += F(28);
            SegZ(g, new[] { L.T("Automático"), L.T("Oscuro"), L.T("Claro") }, cfg.Theme == "dark" ? 1 : cfg.Theme == "light" ? 2 : 0, "theme", new RectangleF(x, y, w, F(42)), false);
            y += F(64);

            Label(g, L.T("Idioma"), x, y); y += F(28);
            SegZ(g, new[] { L.T("Automático"), "Español", "English" }, cfg.Lang == "es" ? 1 : cfg.Lang == "en" ? 2 : 0, "lang", new RectangleF(x, y, w, F(42)), false);
            y += F(64);

            y = ToggleRow(g, L.T("Abrir al iniciar Windows"), startupOn, "toggle", x, w, y);
            y += F(18);

            // actualizaciones
            y = ToggleRow(g, L.T("Actualizar automáticamente"), cfg.AutoUpdate, "autoupd", x, w, y);
            string repo = Updater.Repo(cfg);
            string info = L.T("Versión ") + Updater.CurrentText + (repo.Length > 0 ? "  ·  github.com/" + repo : L.T("  ·  falta el repositorio de GitHub"));
            using (var b = new SolidBrush(Dim)) g.DrawString(info, fTag, b, x, y - F(6), StringFormat.GenericTypographic);
            y += F(26);
            var ru = PillButtonAt(g, "supd", x, y, G("\uE895", "\u21BB"), updBusy ? L.T("Buscando…") : L.T("Buscar actualizaciones"), false);
            AddZone("supd", -1, ru);
            y += F(46);
            y = StatusText(g, updStatus, x, w, y);
            return y + F(10);
        }

        float DrawTaskbarTab(Graphics g, float x, float w, float y)
        {
            if (ttbDoc == null) LoadTtb();

            y = ToggleRow(g, L.T("Personalizar la barra de tareas"), cfg.TaskbarOn, "tmaster", x, w, y);
            if (!cfg.TaskbarOn)
            {
                using (var b = new SolidBrush(Dim))
                    g.DrawString(L.T("Tu barra se encarga de la barra de tareas: transparente, acrílico, color…\nYa no necesitas tener TranslucentTB abierto."), fSmall, b, new RectangleF(x, y, w, F(60)));
                return y + F(60);
            }
            if (ttbRunning)
            {
                var card = new RectangleF(x, y, w, F(62));
                Fill(g, card, F(16), Color.FromArgb(40, 240, 170, 60));
                using (var b = new SolidBrush(Txt)) g.DrawString(L.T("TranslucentTB también está abierto"), fLabel, b, card.X + F(16), card.Y + F(10));
                using (var b = new SolidBrush(Dim)) g.DrawString(L.T("Ciérralo para que no choquen"), fSmall, b, card.X + F(16), card.Y + F(34));
                AddZone("tkill", -1, SmallPill(g, "tkill", L.T("Cerrar"), card.Right - F(14), card.Y + card.Height / 2));
                y += F(78);
            }

            Label(g, L.T("Situación"), x, y); y += F(28);
            y = ChipGrid(g, Ttb.StateNames, ttbState, "tstate", x, w, y, 3);
            y += F(10);
            if (ttbState > 0)
                y = ToggleRow(g, L.T("Estilo propio en esta situación"), Ttb.GetEnabled(ttbDoc, ttbState), "tenabled", x, w, y);
            else
            {
                using (var b = new SolidBrush(Dim)) g.DrawString(L.T("Cuando no hay ventanas encima de la barra."), fSmall, b, x, y);
                y += F(30);
            }
            y += F(6);

            int accent = Ttb.GetAccent(ttbDoc, ttbState);
            Label(g, L.T("Estilo"), x, y); y += F(28);
            y = ChipGrid(g, Ttb.AccentNames, accent, "tstyle", x, w, y, 3);
            y += F(16);

            Color c = Ttb.GetColor(ttbDoc, ttbState);
            bool colorUsed = accent != 0;           // en Normal no se usa el color
            bool alphaUsed = accent != 0 && accent != 1; // en Opaco siempre es 100 %
            Label(g, L.T("Color"), x, y, colorUsed);
            if (!colorUsed)
                using (var b = new SolidBrush(Dim)) g.DrawString(L.T("No se usa con el estilo Normal"), fSmall, b, x + F(60), y + F(1));
            y += F(30);
            bool inList = TbColors.Any(k => k.R == c.R && k.G == c.G && k.B == c.B);
            Color[] cols = TbColors.Concat(new[] { Color.FromArgb(255, c.R, c.G, c.B) }).ToArray();
            y = Swatches(g, cols, x, w, y, colorUsed ? "tsw" : null, i => colorUsed && (i < 7 ? (TbColors[i].R == c.R && TbColors[i].G == c.G && TbColors[i].B == c.B) : !inList), inList, colorUsed);
            y += F(20);

            int alpha = !alphaUsed && accent == 1 ? 100 : alphaLive >= 0 ? alphaLive : (int)Math.Round(c.A / 255f * 100);
            Label(g, L.T("Opacidad"), x, y, alphaUsed);
            using (var b = new SolidBrush(alphaUsed ? Dim : Color.FromArgb(110, Dim)))
            {
                string v = alpha + " %";
                var vs = g.MeasureString(v, fLabel, 500, StringFormat.GenericTypographic);
                g.DrawString(v, fLabel, b, x + w - vs.Width, y, StringFormat.GenericTypographic);
            }
            if (accent == 1)
                using (var b = new SolidBrush(Dim)) g.DrawString(L.T("Opaco siempre es 100 %"), fSmall, b, x + F(84), y + F(1));
            y += F(34);
            rTtbAlpha = new RectangleF(x + F(10), y, w - F(20), F(24));
            Slider(g, rTtbAlpha, alpha / 100f, alphaUsed && (hot == "talpha" || dragAlpha), alphaUsed ? cfg.Accent : (light ? C(196, 196, 206) : C(70, 70, 80)), alphaUsed);
            if (alphaUsed) AddZone("talpha", -1, Grow(rTtbAlpha, F(10)));
            y += F(54);

            y = ToggleRow(g, L.T("Línea de la barra de tareas"), Ttb.GetLine(ttbDoc), "tline", x, w, y);
            using (var b = new SolidBrush(Color.FromArgb(170, Dim)))
                g.DrawString(L.T("Motor: ExplorerTAP de TranslucentTB (código abierto, GPLv3)."), fSmall, b, x, y + F(4));
            return y + F(34);
        }

        // ---------- piezas del panel ----------

        void SegZ(Graphics g, string[] labels, int value, string id, RectangleF box, bool big)
        {
            Fill(g, box, box.Height / 2, SegBg);
            float sw = box.Width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                var r = new RectangleF(box.X + i * sw + F(4), box.Y + F(4), sw - F(8), box.Height - F(8));
                bool isSel = value == i, isHot = hot == id && hotIdx == i;
                if (isSel) Fill(g, r, r.Height / 2, SegSel);
                else if (isHot) Fill(g, r, r.Height / 2, SegHot);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(isSel ? SegSelTxt : Txt))
                {
                    var fnt = big ? fBtn : fTag;
                    if (big && g.MeasureString(labels[i], fnt).Width > r.Width - F(10)) fnt = fHint;   // que quepa
                    if (g.MeasureString(labels[i], fnt).Width > r.Width - F(6)) fnt = fTag;
                    g.DrawString(labels[i], fnt, b, r, sf);
                }
                if (id == "stab") zones.Add(new Zone { Id = id, Idx = i, R = r }); else AddZone(id, i, r);
            }
        }

        float ChipGrid(Graphics g, string[] labels, int value, string id, float x, float w, float y, int cols)
        {
            float gap = F(8), ch = F(38);
            float cw = (w - gap * (cols - 1)) / cols;
            for (int i = 0; i < labels.Length; i++)
            {
                int row = i / cols, col = i % cols;
                var r = new RectangleF(x + col * (cw + gap), y + row * (ch + gap), cw, ch);
                bool isSel = value == i, isHot = hot == id && hotIdx == i;
                Fill(g, r, ch / 2, isSel ? SegSel : isHot ? SegHot : SegBg);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(isSel ? SegSelTxt : Txt))
                    g.DrawString(labels[i], fTag, b, r, sf);
                AddZone(id, i, r);
            }
            int rows = (labels.Length + cols - 1) / cols;
            return y + rows * (ch + gap) - gap + F(8);
        }

        float Swatches(Graphics g, Color[] cols, float x, float w, float y, string id, Func<int, bool> isSel, bool lastIsPlus)
        {
            return Swatches(g, cols, x, w, y, id, isSel, lastIsPlus, true);
        }

        float Swatches(Graphics g, Color[] cols, float x, float w, float y, string id, Func<int, bool> isSel, bool lastIsPlus, bool enabled)
        {
            int n = cols.Length;
            float sd = Math.Min(F(32), (w - (n - 1) * F(8)) / n);
            float sg = n > 1 ? (w - n * sd) / (n - 1) : 0;
            for (int i = 0; i < n; i++)
            {
                var r = new RectangleF(x + i * (sd + sg), y, sd, sd);
                bool last = i == n - 1;
                bool sel = isSel(i), isHot = id != null && hot == id && hotIdx == i;
                if (sel || isHot)
                    using (var pen = new Pen(sel ? Ring : Ink(120), F(2)))
                        g.DrawEllipse(pen, Grow(r, F(4)));
                bool plus = last && lastIsPlus;
                Color c = plus ? (light ? C(226, 226, 234) : C(44, 44, 54)) : cols[i];
                if (!enabled) c = Color.FromArgb(90, c.R, c.G, c.B);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
                if (plus || (c.R < 40 && c.G < 40 && c.B < 40))
                    using (var pen = new Pen(Ink(plus ? 120 : 70), Math.Max(1f, F(1.2f)))) g.DrawEllipse(pen, r);
                if (plus)
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var b = new SolidBrush(enabled ? Txt : Dim))
                        g.DrawString(G("\uE710", "+"), fIcon, b, new RectangleF(r.X, r.Y + F(1), r.Width, r.Height), sf);
                if (id != null) AddZone(id, i, Grow(r, F(4)));
            }
            return y + sd;
        }

        void Slider(Graphics g, RectangleF r, float frac, bool isHot, Color fillC)
        {
            Slider(g, r, frac, isHot, fillC, true);
        }

        void Slider(Graphics g, RectangleF r, float frac, bool isHot, Color fillC, bool enabled)
        {
            frac = Math.Max(0, Math.Min(1, frac));
            float ty = r.Y + r.Height / 2, kx = r.X + frac * r.Width;
            Fill(g, new RectangleF(r.X, ty - F(3), r.Width, F(6)), F(3), Track);
            Fill(g, new RectangleF(r.X, ty - F(3), kx - r.X, F(6)), F(3), fillC);
            float kr = F(isHot ? 12 : 11);
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(b, kx - kr, ty - kr + F(2), 2 * kr, 2 * kr);
            using (var b = new SolidBrush(enabled ? Color.White : (light ? C(190, 190, 198) : C(110, 110, 120)))) g.FillEllipse(b, kx - kr, ty - kr, 2 * kr, 2 * kr);
        }

        float ToggleRow(Graphics g, string label, bool on, string id, float x, float w, float y)
        {
            Label(g, label, x, y + F(4));
            var r = new RectangleF(x + w - F(52), y, F(52), F(28));
            Fill(g, r, r.Height / 2, on ? cfg.Accent : Track);
            float k = F(10), kcx = on ? r.Right - F(14) : r.X + F(14);
            using (var b = new SolidBrush(on ? Color.White : KnobOff))
                g.FillEllipse(b, kcx - k, r.Y + r.Height / 2 - k, 2 * k, 2 * k);
            AddZone(id, -1, new RectangleF(x, y - F(4), w, F(36)));
            return y + F(46);
        }

        RectangleF SmallPill(Graphics g, string id, string text, float right, float cy)
        {
            var ts = g.MeasureString(text, fTag, 300, StringFormat.GenericTypographic);
            var r = new RectangleF(right - ts.Width - F(30), cy - F(16), ts.Width + F(30), F(32));
            bool isHot = hot == id;
            Fill(g, r, r.Height / 2, isHot ? Mix(cfg.Accent, Color.White, 0.2f) : cfg.Accent);
            using (var b = new SolidBrush(cfg.Accent.GetBrightness() > 0.6f ? Color.FromArgb(255, 25, 20, 28) : Color.White))
                g.DrawString(text, fTag, b, r.X + F(15), r.Y + (r.Height - ts.Height) / 2, StringFormat.GenericTypographic);
            return r;
        }

        RectangleF PillButtonAt(Graphics g, string id, float x, float y, string glyph, string text, bool primary)
        {
            PillButton(g, id, x, y, glyph, text, primary);
            var r = btn[id];
            btn.Remove(id);
            return r;
        }

        // ---------------- Piezas de dibujo ----------------

        float DrawT(Graphics g, string s, Font f, Color c, float x, float cy)
        {
            var sz = g.MeasureString(s, f, 2000, StringFormat.GenericTypographic);
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, cy - sz.Height / 2, StringFormat.GenericTypographic);
            return x + sz.Width;
        }

        void Label(Graphics g, string s, float x, float y, bool enabled)
        {
            using (var b = new SolidBrush(enabled ? Txt : Color.FromArgb(110, Txt))) g.DrawString(s, fLabel, b, x - F(1), y - F(2));
        }

        void Label(Graphics g, string s, float x, float y)
        {
            using (var b = new SolidBrush(Txt)) g.DrawString(s, fLabel, b, x - F(1), y - F(2));
        }

        static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = Painter.Round(r, rad))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);
        }

        static void Glass(Graphics g, RectangleF r, float rad, float strength)
        {
            using (var path = Painter.Round(r, rad))
            {
                using (var b = new SolidBrush(Color.FromArgb((int)Math.Min(255, (light ? 120 : 26) * strength), 255, 255, 255))) g.FillPath(b, path);
                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height * 0.6f + 2), Color.FromArgb(22, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    g.FillRectangle(b, r.X, r.Y, r.Width, r.Height * 0.6f);
                    g.Restore(st);
                }
                using (var pen = new Pen(light ? Color.FromArgb((int)Math.Min(255, 34 * strength), 0, 0, 0) : Color.FromArgb((int)Math.Min(255, 75 * strength), 255, 255, 255), Math.Max(1f, F(1.2f)))) g.DrawPath(pen, path);
            }
        }

        float DrawTag(Graphics g, string s, float x, float y)
        {
            var sz = g.MeasureString(s, fTag, 500, StringFormat.GenericTypographic);
            var r = new RectangleF(x, y, sz.Width + F(22), F(26));
            Fill(g, r, r.Height / 2, cfg.Accent);
            bool light = cfg.Accent.GetBrightness() > 0.6f;
            using (var b = new SolidBrush(light ? Color.FromArgb(255, 25, 20, 28) : Color.White))
                g.DrawString(s, fTag, b, r.X + F(11), r.Y + (r.Height - sz.Height) / 2, StringFormat.GenericTypographic);
            return r.Right;
        }

        float PillButton(Graphics g, string id, float x, float y, string glyph, string text, bool primary)
        {
            var ts = g.MeasureString(text, fBtn, 500, StringFormat.GenericTypographic);
            float h = F(46), w = ts.Width + F(primary ? 70 : 64);
            var r = new RectangleF(x, y, w, h);
            bool isHot = hot == id;
            Color fg;
            if (primary)
            {
                Fill(g, r, h / 2, isHot ? Mix(cfg.Accent, Color.White, 0.18f) : cfg.Accent);
                fg = cfg.Accent.GetBrightness() > 0.6f ? Color.FromArgb(255, 25, 20, 28) : Color.White;
            }
            else
            {
                Glass(g, r, h / 2, isHot ? 1.9f : 1.2f);
                fg = Txt;
            }
            using (var b = new SolidBrush(fg))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
            {
                g.DrawString(glyph, fIcon, b, new RectangleF(r.X + F(20), r.Y + F(1), F(24), h), sf);
                g.DrawString(text, fBtn, b, r.X + F(48), r.Y + (h - ts.Height) / 2, StringFormat.GenericTypographic);
            }
            btn[id] = r;
            return r.Right;
        }

        void RoundBtn(Graphics g, string id, RectangleF r, string glyph, Font f, bool active)
        {
            bool isHot = hot == id;
            if (id == "close" && isHot) Fill(g, r, r.Width / 2, Color.FromArgb(255, 220, 60, 70));
            else if (active) Fill(g, r, r.Width / 2, light ? C(24, 24, 32) : Color.FromArgb(235, 255, 255, 255));
            else Glass(g, r, r.Width / 2, isHot ? 2.0f : 1.0f);
            using (var b = new SolidBrush(active ? (light ? Color.White : C(20, 20, 26)) : Txt))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(glyph, f, b, new RectangleF(r.X, r.Y + F(1), r.Width, r.Height), sf);
            btn[id] = r;
        }

        void Segmented(Graphics g, RectangleF[] rects, string[] labels, int value, string id, RectangleF box)
        {
            Fill(g, box, box.Height / 2, SegBg);
            float sw = box.Width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                rects[i] = new RectangleF(box.X + i * sw + F(4), box.Y + F(4), sw - F(8), box.Height - F(8));
                bool isSel = value == i, isHot = hot == id && hotIdx == i;
                if (isSel) Fill(g, rects[i], rects[i].Height / 2, SegSel);
                else if (isHot) Fill(g, rects[i], rects[i].Height / 2, SegHot);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var b = new SolidBrush(isSel ? SegSelTxt : Txt))
                    g.DrawString(labels[i], fTag, b, rects[i], sf);
            }
        }

        // ---------------- Ratón y teclado ----------------

        string FindHot(Point p) { int i; return FindHot(p, out i); }

        string FindHot(Point pt, out int idx)
        {
            idx = -1;
            var p = new PointF(pt.X, pt.Y);
            if (settingsOpen)
            {
                for (int i = zones.Count - 1; i >= 0; i--)
                    if (zones[i].R.Contains(p)) { idx = zones[i].Idx; return zones[i].Id; }
                if (!rPanel.Contains(p)) return "outside";
                return "";
            }
            foreach (var kv in btn) if (kv.Key != "sclose" && kv.Key != "sfolder" && kv.Key != "supd" && kv.Value.Contains(p)) return kv.Key;
            if (!renaming && Current != null && !rTitleText.IsEmpty && new RectangleF(rTitleText.X, rTitleText.Y, rTitleText.Width + F(44), rTitleText.Height).Contains(p)) return "title";
            for (int i = 0; i < rCards.Count; i++) if (rCards[i].Contains(p)) { idx = i; return "card"; }
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragSlider) { SetSizeFromX(e.X); return; }
            if (dragAlpha) { SetAlphaFromX(e.X); return; }
            if (dragVis) { SetVisFromX(e.X); return; }
            if (pressIdx >= 0 && (MouseButtons & MouseButtons.Left) != 0)
            {
                if (!reorderDrag && Math.Abs(e.X - pressPt.X) > P(10)) { reorderDrag = true; Capture = true; Cursor = Cursors.SizeWE; dragOff = offsetTarget; }
                if (reorderDrag) { dragX = e.X; StartAnim(); Invalidate(); return; }
            }
            int idx;
            string h = FindHot(e.Location, out idx);
            if (h == "outside") h = "";
            if (h != hot || idx != hotIdx)
            {
                InvalidateHot(hot, hotIdx);
                hot = h; hotIdx = idx;
                Cursor = h == "" ? Cursors.Default : h == "title" ? Cursors.IBeam : Cursors.Hand;
                InvalidateHot(hot, hotIdx);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (dragSlider || dragAlpha || dragVis || reorderDrag) return;
            InvalidateHot(hot, hotIdx);
            hot = ""; hotIdx = -1;
        }

        // repinta solo el elemento que cambia al pasar el ratón
        void InvalidateHot(string id, int idx)
        {
            if (string.IsNullOrEmpty(id)) return;
            RectangleF r = RectangleF.Empty;
            if (settingsOpen) r = RectangleF.Inflate(rPanel, F(4), F(4));
            else if (id == "card" && idx >= 0 && idx < rCards.Count) r = RectangleF.Inflate(rCards[idx], CardMargin + F(4), CardMargin + F(4));
            else if (id == "title") r = new RectangleF(rTitleText.X - F(10), rTitleText.Y - F(10), rTitleText.Width + F(80), rTitleText.Height + F(20));
            else if (btn.ContainsKey(id)) r = RectangleF.Inflate(btn[id], F(8), F(8));
            if (r.IsEmpty) Invalidate(); else Invalidate(Rectangle.Round(r));
        }

        void SetSizeFromX(int x)
        {
            float f = Math.Max(0, Math.Min(1, (x - rSlider.X) / rSlider.Width));
            int v = (int)Math.Round((MinSize + f * (MaxSize - MinSize)) / 2f) * 2;
            if (v != sizeLive) { sizeLive = v; Invalidate(); }
        }

        DateTime lastAlphaSave;

        const int VisMin = 3, VisMax = 15;   // más allá de 15 = "Todos"
        RectangleF rVis;
        bool dragVis;
        int visLive = -1;

        void SetVisFromX(int x)
        {
            float f = Math.Max(0, Math.Min(1, (x - rVis.X) / rVis.Width));
            int v = (int)Math.Round(VisMin + f * (VisMax + 1 - VisMin));
            if (v > VisMax) v = 0;
            if (v != visLive) { visLive = v; Invalidate(); }
        }

        void SetAlphaFromX(int x)
        {
            int v = (int)Math.Round(Math.Max(0, Math.Min(1, (x - rTtbAlpha.X) / rTtbAlpha.Width)) * 100);
            if (v == alphaLive) return;
            alphaLive = v;
            Invalidate();
            // vista previa en la barra de tareas mientras se arrastra (como mucho ~8 veces por segundo)
            if ((DateTime.Now - lastAlphaSave).TotalMilliseconds > 120)
            {
                lastAlphaSave = DateTime.Now;
                ApplyAlpha();
            }
        }

        void ApplyAlpha()
        {
            if (alphaLive < 0 || ttbDoc == null) return;
            var c0 = Ttb.GetColor(ttbDoc, ttbState);
            Ttb.SetColor(ttbDoc, ttbState, Color.FromArgb((int)Math.Round(alphaLive * 2.55f), c0.R, c0.G, c0.B));
            AutoEnable();
            SaveTtb();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (renaming)
            {
                if (rTitleArea.Contains(e.Location)) { caret = renameText.Length; renameSelAll = false; Blink(); Invalidate(); return; }
                CommitRename(); return;
            }
            if (e.Button == MouseButtons.Left && !settingsOpen)
            {
                int idx;
                if (FindHot(e.Location, out idx) == "card" && idx >= 0 && idx < games.Count) { pressIdx = idx; pressPt = e.Location; }
                return;
            }
            if (e.Button != MouseButtons.Left || !settingsOpen) return;
            string h = FindHot(e.Location);
            if (h == "slider") { dragSlider = true; Capture = true; SetSizeFromX(e.X); }
            else if (h == "vslider") { dragVis = true; Capture = true; SetVisFromX(e.X); }
            else if (h == "talpha") { dragAlpha = true; Capture = true; SetAlphaFromX(e.X); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (reorderDrag)
            {
                // soltar: el juego pasa a la posición del hueco
                reorderDrag = false; Capture = false; Cursor = Cursors.Default;
                if (pressIdx >= 0 && pressIdx < games.Count && dropIndex >= 0)
                {
                    var moved = games[pressIdx];
                    games.RemoveAt(pressIdx);
                    games.Insert(Math.Min(dropIndex, games.Count), moved);
                    bool selChanged = games.IndexOf(moved) != sel || moved != Current;
                    sel = games.IndexOf(moved);
                    SaveOrder();
                    RebuildBackground(selChanged);
                }
                pressIdx = -1;
                Invalidate();
                return;
            }
            pressIdx = -1;
            if (dragVis)
            {
                dragVis = false; Capture = false;
                if (visLive >= 0 && cfg.Visible != visLive) { cfg.Visible = visLive; cfg.Save(); }
                visLive = -1;
                Invalidate();
                return;
            }
            if (dragSlider)
            {
                dragSlider = false; Capture = false;
                if (cfg.Size != sizeLive) { cfg.Size = sizeLive; cfg.Save(); }
                Invalidate();
                return;
            }
            if (dragAlpha)
            {
                dragAlpha = false; Capture = false;
                ApplyAlpha();
                alphaLive = -1;
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            int idx;
            string h = FindHot(e.Location, out idx);
            switch (h)
            {
                case "close": Close(); break;
                case "min": WindowState = FormWindowState.Minimized; break;
                case "max": ToggleMax(); break;
                case "gear": OpenSettings(!settingsOpen); break;
                case "sclose": case "outside": OpenSettings(false); break;
                case "add": case "addbig": AddGames(); break;
                case "play": if (Current != null) Launch(Current); break;
                case "edit": if (Current != null) PickCover(Current); break;
                case "reset": if (Current != null) { Library.RemoveCovers(dir, Path.GetFileNameWithoutExtension(Current.Path)); LoadGames(); } break;
                case "title": StartRename(); break;
                case "remove": RemoveCurrent(); break;
                case "hide": ToggleHidden(); break;
                case "folder": if (Current != null) OpenLocation(Current); break;
                case "mleft": MoveSel(-1); break;
                case "mright": MoveSel(1); break;
                case "card":
                    if (idx == sel) { if (idx == games.Count) AddGames(); else Launch(games[idx]); }
                    else SelectIndex(idx, true);
                    break;
                case "side": cfg.Side = idx; cfg.Save(); break;
                case "names": cfg.Names = idx; cfg.Save(); break;
                case "shape": cfg.Shape = idx; cfg.Save(); break;
                case "sw":
                    if (idx < 7) cfg.Accent = Palette[idx];
                    else
                    {
                        using (var dlg = new ColorDialog { Color = cfg.Accent, FullOpen = true })
                        {
                            if (dlg.ShowDialog(this) != DialogResult.OK) break;
                            cfg.Accent = Color.FromArgb(255, dlg.Color);
                        }
                    }
                    cfg.Save();
                    RebuildBackground(true);
                    break;
                case "toggle": Startup.Enabled = !startupOn; startupOn = Startup.Enabled; break;
                case "autoupd": cfg.AutoUpdate = !cfg.AutoUpdate; cfg.Save(); break;
                case "autoimp": cfg.AutoImport = !cfg.AutoImport; cfg.Save(); if (cfg.AutoImport) ImportNow(); break;
                case "admin": ToggleAdmin(); break;
                case "simp": ImportNow(); break;
                case "baron": cfg.BarOn = !cfg.BarOn; cfg.Save(); panelScroll = 0; break;
                case "theme":
                    cfg.Theme = idx == 1 ? "dark" : idx == 2 ? "light" : "";
                    cfg.Save();
                    ApplyTheme();
                    break;
                case "lang":
                    cfg.Lang = idx == 1 ? "es" : idx == 2 ? "en" : "";
                    cfg.Save();
                    L.Init(cfg.Lang);
                    cardSize = Size.Empty;   // los textos cambian de ancho
                    Invalidate();
                    break;
                case "supd": CheckUpdatesNow(); break;
                case "sfolder": try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } break;
                case "stab":
                    settingsTab = idx; panelScroll = 0;
                    if (idx == 1) LoadTtb();
                    break;
                case "tstate": ttbState = idx; alphaLive = -1; break;
                case "tenabled": Ttb.SetEnabled(ttbDoc, ttbState, !Ttb.GetEnabled(ttbDoc, ttbState)); SaveTtb(); break;
                case "tstyle": Ttb.SetAccent(ttbDoc, ttbState, idx); AutoEnable(); SaveTtb(); break;
                case "tsw":
                    {
                        var c0 = Ttb.GetColor(ttbDoc, ttbState);
                        int a = c0.A == 0 && Ttb.GetAccent(ttbDoc, ttbState) != 0 ? 128 : c0.A;
                        Color nc;
                        if (idx < 7) nc = TbColors[idx];
                        else
                        {
                            using (var dlg = new ColorDialog { Color = Color.FromArgb(255, c0), FullOpen = true })
                            {
                                if (dlg.ShowDialog(this) != DialogResult.OK) break;
                                nc = dlg.Color;
                            }
                        }
                        Ttb.SetColor(ttbDoc, ttbState, Color.FromArgb(a, nc.R, nc.G, nc.B));
                        AutoEnable();
                        SaveTtb();
                    }
                    break;
                case "tline": Ttb.SetLine(ttbDoc, !Ttb.GetLine(ttbDoc)); SaveTtb(); break;
                case "tmaster":
                    cfg.TaskbarOn = !cfg.TaskbarOn;
                    if (cfg.TaskbarOn && Ttb.Running) Ttb.CloseTranslucentTB();
                    cfg.Save();
                    RefreshTtbSoon();
                    break;
                case "tkill": Ttb.CloseTranslucentTB(); RefreshTtbSoon(); break;
                case "thide": Ttb.SetHideTray(ttbDoc, !Ttb.GetHideTray(ttbDoc)); SaveTtb(); break;
                case "tauto":
                    cfg.TtbAuto = !cfg.TtbAuto; cfg.Save();
                    if (cfg.TtbAuto) { Ttb.Start(cfg); RefreshTtbSoon(); }
                    break;
                case "topen": Ttb.Start(cfg); RefreshTtbSoon(); break;
                case "tfind":
                    using (var dlg = new OpenFileDialog { Title = L.T("¿Dónde está TranslucentTB.exe?"), Filter = "TranslucentTB|TranslucentTB.exe|Programas|*.exe" })
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK)
                        {
                            cfg.TtbPath = dlg.FileName; cfg.Save();
                            LoadTtb();
                        }
                    }
                    break;
                case "tdl": try { Process.Start("https://translucenttb.github.io"); } catch { } break;
            }
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
        }

        // si se cambia el estilo de una situación, se activa sola
        void AutoEnable()
        {
            if (ttbState > 0 && !Ttb.GetEnabled(ttbDoc, ttbState)) Ttb.SetEnabled(ttbDoc, ttbState, true);
        }

        void RefreshTtbSoon()
        {
            var t = new Timer { Interval = 1500 };
            t.Tick += delegate { t.Stop(); t.Dispose(); if (!IsDisposed) { LoadTtb(); Invalidate(); } };
            t.Start();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (settingsOpen)
            {
                panelScroll = Math.Max(0, Math.Min(panelMaxScroll, panelScroll - e.Delta / 120f * F(60)));
                Invalidate();
                return;
            }
            SelectIndex(sel + (e.Delta > 0 ? -1 : 1), true);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (renaming)
            {
                if (RenameKey(keyData)) return true;
                return base.ProcessCmdKey(ref msg, keyData);   // letras: llegan por OnKeyPress
            }
            if (settingsOpen)
            {
                if (keyData == Keys.Escape) { OpenSettings(false); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            switch (keyData)
            {
                case Keys.Control | Keys.Left: MoveSel(-1); return true;
                case Keys.Control | Keys.Right: MoveSel(1); return true;
                case Keys.Left: SelectIndex(sel - 1, true); return true;
                case Keys.Right: SelectIndex(sel + 1, true); return true;
                case Keys.Home: SelectIndex(0, true); return true;
                case Keys.End: SelectIndex(games.Count, true); return true;
                case Keys.Enter:
                    if (Current != null) Launch(Current); else AddGames();
                    return true;
                case Keys.E: if (Current != null) PickCover(Current); return true;
                case Keys.Delete: RemoveCurrent(); return true;
                case Keys.O: ToggleHidden(); return true;
                case Keys.F2: StartRename(); return true;
                case Keys.Escape: Close(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void ImportNow()
        {
            if (impBusy) return;
            impBusy = true; impStatus = ""; Invalidate();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var r = Importer.Run(dir);
                string msg = !r.SteamFound && !r.EpicFound ? L.T("No se encontró Steam ni Epic Games en este PC.")
                           : r.Added > 0 ? r.Added + (r.Added == 1 ? L.T(" juego añadido.") : L.T(" juegos añadidos.")) + (r.Removed > 0 ? " " + r.Removed + L.T(" quitados (desinstalados).") : "")
                           : r.Removed > 0 ? r.Removed + L.T(" quitados (desinstalados).")
                           : L.T("No hay juegos nuevos.");
                try { BeginInvoke((Action)delegate { impBusy = false; impStatus = msg; if (r.Added > 0 || r.Removed > 0) LoadGames(); Invalidate(); }); } catch { }
            });
        }

        void CheckUpdatesNow()
        {
            if (updBusy) return;
            string repo = Updater.Repo(cfg);
            if (repo.Length == 0) { updStatus = L.T("Falta el repositorio: en config.ini pon github=usuario/GameBar"); Invalidate(); return; }
            updBusy = true; updStatus = ""; Invalidate();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string v;
                var res = Updater.Check(repo, out v);
                string msg = res == Updater.Result.UpToDate ? L.T("Tienes la última versión (") + Updater.CurrentText + ")."
                           : res == Updater.Result.Downloaded ? L.T("Versión ") + v + L.T(" descargada. Se instala sola en unos segundos.")
                           : L.T("No se pudo comprobar: ") + Updater.LastError + ".";
                try { BeginInvoke((Action)delegate { updBusy = false; updStatus = msg; Invalidate(); }); } catch { }
            });
        }

        void OpenSettings(bool open)
        {
            settingsOpen = open;
            hot = ""; hotIdx = -1;
            StartAnim();
            Invalidate();
        }

        // ---------------- Acciones ----------------

        void Launch(Entry e)
        {
            // Los marcados "Admin" los abre esta ventana (está delante, así el aviso de Windows sale encima);
            // el resto lo abre la barra. En los dos casos la barra apunta el tiempo aunque cierres esta ventana.
            bool admin = Library.IsAdmin(dir, e.Path);
            if (admin)
            {
                if (!GameLauncher.Start(e.Path, dir, Handle)) return;
                playFor = null;
                if (!TellBar("T|" + e.Path)) Playtime.Track(dir, e.Path);
                return;
            }
            if (TellBar(e.Path)) { playFor = null; return; }
            if (GameLauncher.Start(e.Path, dir, Handle)) Playtime.Track(dir, e.Path);
        }

        // le manda un mensaje a la barra (si está abierta)
        bool TellBar(string msg)
        {
            try
            {
                IntPtr w = Native.FindWindowEx((IntPtr)(-3), IntPtr.Zero, null, "GameBar_Lanzar");
                if (w == IntPtr.Zero) return false;
                IntPtr mem = System.Runtime.InteropServices.Marshal.StringToHGlobalUni(msg);
                try
                {
                    var cds = new Native.COPYDATASTRUCT { dwData = IntPtr.Zero, cbData = (msg.Length + 1) * 2, lpData = mem };
                    return Native.SendMessage(w, 0x004A, Handle, ref cds) == (IntPtr)1;
                }
                finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(mem); }
            }
            catch { return false; }
        }

        void OpenLocation(Entry e)
        {
            try { Process.Start("explorer.exe", "/select,\"" + e.Path + "\""); } catch { }
        }

        void PickCover(Entry e)
        {
            using (var dlg = new OpenFileDialog { Title = L.T("Imagen para ") + e.Name, Filter = L.T("Imágenes|*.jpg;*.jpeg;*.png;*.bmp") })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { Library.SetCover(dir, Path.GetFileNameWithoutExtension(e.Path), dlg.FileName); }
                catch (Exception ex) { MessageBox.Show(this, L.T("No se pudo usar esa imagen:\n") + ex.Message, Program.AppName); return; }
            }
            LoadGames();
        }

        void RemoveCurrent()
        {
            var e = Current;
            if (e == null) return;
            if (MessageBox.Show(this, L.T("¿Quitar \"") + e.Name + L.T("\" de la barra?"), Program.AppName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { File.Delete(e.Path); } catch { }
            Library.RemoveCovers(dir, Path.GetFileNameWithoutExtension(e.Path));
            Library.SetName(dir, Path.GetFileName(e.Path), "");
            Library.SetHidden(dir, Path.GetFileName(e.Path), false);
            Library.SetAdmin(dir, Path.GetFileName(e.Path), false);
            LoadGames();
        }

        void AddGames()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = L.T("Añadir juegos"),
                Filter = L.T("Juegos (accesos directos o .exe)|*.lnk;*.url;*.exe"),
                Multiselect = true,
                DereferenceLinks = false,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (Library.AddFiles(dir, dlg.FileNames) > 0) { LoadGames(); SelectIndex(games.Count - 1, true); }
            }
        }
    }
}
