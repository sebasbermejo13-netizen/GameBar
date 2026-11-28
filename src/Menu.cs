// Ajustes guardados + menú oscuro estilo Windows 11 / TranslucentTB.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BarraJuegos
{
    // 0=arriba 1=abajo 2=izquierda 3=derecha
    class Settings
    {
        public int Side = 0;
        public int Size = 150;
        public int Names = 0; // 0 nunca, 1 al pasar el mouse, 2 siempre
        public int Shape = 0; // 0 cuadrado, 1 rectangular
        public int Visible = 0; // juegos visibles a la vez (0 = todos)
        public string TtbPath = "";  // TranslucentTB.exe
        public bool TtbAuto = false; // (antiguo) abrir TranslucentTB con la barra
        public bool TaskbarOn = false; // personalizar la barra de tareas desde aquí
        public bool AutoUpdate = true; // buscar e instalar actualizaciones de GitHub
        public bool BarOn = true;      // la barra de juegos sale al llevar el ratón al borde
        public bool AutoImport = true; // añadir solos los juegos instalados de Steam y Epic
        public string Theme = "";      // "" automático (como Windows), "dark", "light"
        public string Lang = "";       // "" automático (idioma de Windows), "es", "en"
        public string Repo = "";       // usuario/repositorio de GitHub
        public Color Accent = Color.FromArgb(255, 222, 140, 170);

        readonly string path;

        public Settings(string path) { this.path = path; Load(); }

        void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant();
                    string v = line.Substring(i + 1).Trim();
                    int n;
                    if (k == "lado" && int.TryParse(v, out n) && n >= 0 && n <= 3) Side = n;
                    else if (k == "tamano" && int.TryParse(v, out n) && n >= 80 && n <= 300) Size = n;
                    else if (k == "nombres" && int.TryParse(v, out n) && n >= 0 && n <= 2) Names = n;
                    else if (k == "forma" && int.TryParse(v, out n) && n >= 0 && n <= 1) Shape = n;
                    else if (k == "visibles" && int.TryParse(v, out n) && n >= 0 && n <= 50) Visible = n;
                    else if (k == "translucenttb") TtbPath = v;
                    else if (k == "translucenttb_con_barra") TtbAuto = v == "1";
                    else if (k == "barra_tareas") TaskbarOn = v == "1";
                    else if (k == "actualizar") AutoUpdate = v != "0";
                    else if (k == "barra_juegos") BarOn = v != "0";
                    else if (k == "importar") AutoImport = v != "0";
                    else if (k == "tema") Theme = v == "dark" || v == "light" ? v : "";
                    else if (k == "idioma") Lang = v == "es" || v == "en" ? v : "";
                    else if (k == "github") Repo = v;
                    else if (k == "color" && v.StartsWith("#") && v.Length == 7)
                        Accent = Color.FromArgb(255, int.Parse(v.Substring(1, 2), NumberStyles.HexNumber),
                            int.Parse(v.Substring(3, 2), NumberStyles.HexNumber), int.Parse(v.Substring(5, 2), NumberStyles.HexNumber));
                }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "# Ajustes de GameBar",
                    "lado=" + Side,
                    "tamano=" + Size,
                    "nombres=" + Names,
                    "forma=" + Shape,
                    "visibles=" + Visible,
                    "translucenttb=" + TtbPath,
                    "barra_tareas=" + (TaskbarOn ? "1" : "0"),
                    "actualizar=" + (AutoUpdate ? "1" : "0"),
                    "barra_juegos=" + (BarOn ? "1" : "0"),
                    "importar=" + (AutoImport ? "1" : "0"),
                    "tema=" + Theme,
                    "idioma=" + Lang,
                    "github=" + Repo,
                    "color=#" + Accent.R.ToString("X2") + Accent.G.ToString("X2") + Accent.B.ToString("X2")
                });
            }
            catch { }
        }
    }

    // Fuente Plus Jakarta Sans (licencia OFL) incluida dentro del programa
    static class Fonts
    {
        static System.Drawing.Text.PrivateFontCollection pfc;
        static FontFamily bold, xbold;
        static readonly List<IntPtr> mem = new List<IntPtr>();

        static void Init()
        {
            if (pfc != null) return;
            pfc = new System.Drawing.Text.PrivateFontCollection();
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            foreach (string res in new[] { "JakartaBold", "JakartaXBold" })
            {
                try
                {
                    using (var st = asm.GetManifestResourceStream(res))
                    {
                        if (st == null) continue;
                        var data = new byte[st.Length];
                        int read = 0;
                        while (read < data.Length) { int r = st.Read(data, read, data.Length - read); if (r <= 0) break; read += r; }
                        IntPtr ptr = Marshal.AllocCoTaskMem(data.Length);
                        Marshal.Copy(data, 0, ptr, data.Length);
                        pfc.AddMemoryFont(ptr, data.Length);
                        mem.Add(ptr);
                    }
                }
                catch { }
            }
            if (pfc.Families.Length == 0)
            {
                // alternativa: escribir la fuente en la carpeta temporal y cargarla desde archivo
                foreach (string res in new[] { "JakartaBold", "JakartaXBold" })
                {
                    try
                    {
                        string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BarraJuegos-" + res + ".ttf");
                        if (!File.Exists(tmp))
                            using (var st = asm.GetManifestResourceStream(res))
                            using (var fs = File.Create(tmp)) st.CopyTo(fs);
                        pfc.AddFontFile(tmp);
                    }
                    catch { }
                }
            }
            Pick();
        }

        // solo para pruebas: usar la fuente instalada en el sistema
        public static void UseSystem()
        {
            pfc = new System.Drawing.Text.PrivateFontCollection();
            bold = new FontFamily("Jakarta Barra Bold");
            xbold = new FontFamily("Jakarta Barra ExtraBold");
        }

        static void Pick()
        {
            foreach (var f in pfc.Families)
            {
                if (f.Name.IndexOf("ExtraBold", StringComparison.OrdinalIgnoreCase) >= 0) xbold = f;
                else if (f.Name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0) bold = f;
            }
        }

        static Font Make(FontFamily fam, float px)
        {
            px = Math.Max(1f, px);
            if (fam == null) return new Font("Segoe UI", px, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
            FontStyle st = fam.IsStyleAvailable(FontStyle.Italic) ? FontStyle.Italic
                         : fam.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular
                         : fam.IsStyleAvailable(FontStyle.Bold | FontStyle.Italic) ? FontStyle.Bold | FontStyle.Italic : FontStyle.Bold;
            return new Font(fam, px, st, GraphicsUnit.Pixel);
        }

        public static Font Name(float px) { Init(); return Make(bold, px); }
        public static Font Title(float px) { Init(); return Make(xbold ?? bold, px); }
    }

    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "GameBar";
        const string OldName = "BarraJuegos";

        // si estaba activado con el nombre antiguo, se pasa al nuevo (GameBar.exe)
        public static void Migrate()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    if (k == null || k.GetValue(OldName) == null) return;
                    k.DeleteValue(OldName, false);
                    k.SetValue(Name, "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch { }
        }

        // Accesos directos (escritorio, menú Inicio, barra de tareas, Inicio automático) que todavía
        // apuntan al programa viejo: se cambian a GameBar. Se hace una vez, en segundo plano, y es barato:
        // solo se abren con COM los .lnk que contienen el nombre viejo.
        public static void FixShortcuts()
        {
            var t = new System.Threading.Thread(delegate ()
            {
                try
                {
                    string ad = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    var dirs = new List<KeyValuePair<string, bool>>   // carpeta, ¿recursiva?
                    {
                        new KeyValuePair<string, bool>(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false),
                        new KeyValuePair<string, bool>(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false),
                        new KeyValuePair<string, bool>(Environment.GetFolderPath(Environment.SpecialFolder.Programs), true),
                        new KeyValuePair<string, bool>(Environment.GetFolderPath(Environment.SpecialFolder.Startup), false),
                        new KeyValuePair<string, bool>(Path.Combine(ad, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"), false),
                        new KeyValuePair<string, bool>(Path.Combine(ad, @"Microsoft\Internet Explorer\Quick Launch"), false),
                    };
                    bool changed = false;
                    foreach (var d in dirs)
                    {
                        if (string.IsNullOrEmpty(d.Key) || !Directory.Exists(d.Key)) continue;
                        string[] files;
                        try { files = Directory.GetFiles(d.Key, "*.lnk", d.Value ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly); }
                        catch { continue; }
                        bool pinned = d.Key.EndsWith("TaskBar", StringComparison.OrdinalIgnoreCase);
                        foreach (var f in files)
                            if (Retarget(f, !pinned)) changed = true;
                    }
                    if (changed) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);   // refrescar iconos
                }
                catch { }
            });
            t.IsBackground = true;
            t.Priority = System.Threading.ThreadPriority.BelowNormal;
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.Start();
        }

        static bool Retarget(string lnk, bool rename)
        {
            try
            {
                var raw = File.ReadAllBytes(lnk);
                if (raw.Length > 1 << 20) return false;
                string a = System.Text.Encoding.Default.GetString(raw), u = System.Text.Encoding.Unicode.GetString(raw);
                if (a.IndexOf(OldName + ".exe", StringComparison.OrdinalIgnoreCase) < 0 && u.IndexOf(OldName + ".exe", StringComparison.OrdinalIgnoreCase) < 0) return false;

                var link = (IShellLinkW)new ShellLink();
                var pf = (System.Runtime.InteropServices.ComTypes.IPersistFile)link;
                pf.Load(lnk, 2);
                var sb = new System.Text.StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                string target = sb.ToString();
                if (!Path.GetFileName(target).Equals(OldName + ".exe", StringComparison.OrdinalIgnoreCase)) return false;
                string exe = Application.ExecutablePath;
                link.SetPath(exe);
                link.SetWorkingDirectory(Path.GetDirectoryName(exe));
                link.SetIconLocation(exe, 0);
                link.SetDescription(Program.AppName);
                pf.Save(lnk, true);
                Marshal.ReleaseComObject(link);

                string nm = Path.GetFileNameWithoutExtension(lnk);
                if (rename && (nm.IndexOf("BarraJuegos", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Barra de juegos", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    string dest = Path.Combine(Path.GetDirectoryName(lnk), Program.AppName + ".lnk");
                    if (!File.Exists(dest)) File.Move(lnk, dest);
                }
                return true;
            }
            catch { return false; }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] internal class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        internal interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        // restos que Windows tenía bloqueados (p. ej. la DLL de la barra de tareas antigua): se borran cuando ya se puede
        public static void CleanLeftovers()
        {
            try
            {
                string comp = Path.Combine(Program.BaseDir, "Componentes");
                if (Directory.Exists(comp))
                    foreach (var f in Directory.GetFiles(comp, "*.old.dll")) { try { File.Delete(f); } catch { } }
            }
            catch { }
        }

        // Windows guarda aparte si el usuario lo desactivó (Administrador de tareas → Aplicaciones de arranque)
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        static bool DisabledByWindows()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var b = k == null ? null : k.GetValue(Name) as byte[];
                    return b != null && b.Length > 0 && (b[0] & 1) == 1;   // 02 = activado, 03 = desactivado
                }
            }
            catch { return false; }
        }

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key))
                    {
                        var v = k == null ? null : k.GetValue(Name) as string;
                        return v != null && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0 && !DisabledByWindows();
                    }
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
                    {
                        if (value) k.SetValue(Name, "\"" + Application.ExecutablePath + "\"");
                        else k.DeleteValue(Name, false);
                    }
                    // al activarlo aquí, también queda activado en Windows
                    using (var a = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ApprovedKey))
                    {
                        if (value) a.SetValue(Name, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, Microsoft.Win32.RegistryValueKind.Binary);
                        else a.DeleteValue(Name, false);
                    }
                }
                catch { }
            }
        }

        // si moviste la carpeta de GameBar, el arranque con Windows se corrige solo a la ruta nueva
        public static void FixPath()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    var v = k == null ? null : k.GetValue(Name) as string;
                    if (v == null || v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0) return;
                    k.SetValue(Name, "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch { }
        }
    }

    static class UI
    {
        public static float S = 1f;
        static string iconFont;

        public static int P(float v) { return (int)Math.Round(v * S); }

        public static string IconFont()
        {
            if (iconFont != null) return iconFont;
            iconFont = "";
            using (var fonts = new InstalledFontCollection())
                foreach (var f in fonts.Families)
                {
                    if (f.Name == "Segoe Fluent Icons") { iconFont = f.Name; break; }
                    if (f.Name == "Segoe MDL2 Assets") iconFont = f.Name;
                }
            return iconFont;
        }

        // Icono a partir de un símbolo de la fuente de iconos de Windows
        public static Bitmap Glyph(string ch)
        {
            int sz = P(20);
            var bmp = new Bitmap(sz, sz);
            string fam = IconFont();
            if (fam == "") return bmp;
            using (var g = Graphics.FromImage(bmp))
            using (var f = new Font(fam, P(15), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(DarkRenderer.Light ? Color.FromArgb(40, 40, 48) : Color.FromArgb(235, 235, 235)))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(ch, f, b, new RectangleF(0, 0, sz, sz), sf);
            }
            return bmp;
        }

        public static Bitmap Swatch(Color c, bool active)
        {
            int sz = P(20);
            var bmp = new Bitmap(sz, sz);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new RectangleF(P(2), P(2), sz - P(4), sz - P(4));
                using (var path = Painter.Round(r, P(5)))
                using (var b = new SolidBrush(c))
                using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1))
                {
                    g.FillPath(b, path);
                    g.DrawPath(pen, path);
                }
                if (active)
                {
                    bool light = c.R * 0.3 + c.G * 0.59 + c.B * 0.11 > 150;
                    using (var pen = new Pen(light ? Color.Black : Color.White, P(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLines(pen, new[] { new PointF(sz * 0.3f, sz * 0.52f), new PointF(sz * 0.45f, sz * 0.66f), new PointF(sz * 0.72f, sz * 0.36f) });
                }
            }
            return bmp;
        }

        public static Bitmap Thumb(Bitmap src)
        {
            int sz = P(20);
            var bmp = new Bitmap(sz, sz);
            if (src == null) return bmp;
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float inset = src.Width * 0.12f; // quita el margen de sombra de la tarjeta
                g.DrawImage(src, new Rectangle(0, 0, sz, sz), inset, inset, src.Width - 2 * inset, src.Height - 2 * inset, GraphicsUnit.Pixel);
            }
            return bmp;
        }

        public static ToolStripMenuItem Item(string text, string glyph, EventHandler onClick)
        {
            var it = new ToolStripMenuItem(text);
            if (glyph != null) it.Image = Glyph(glyph);
            if (onClick != null) it.Click += onClick;
            Style(it);
            return it;
        }

        public static void Style(ToolStripItem it)
        {
            it.Padding = new Padding(P(2), P(5), P(2), P(5));
            it.ImageScaling = ToolStripItemImageScaling.None;
        }

        public static ContextMenuStrip Menu()
        {
            var m = new ContextMenuStrip();
            PrepDropDown(m);
            return m;
        }

        public static void PrepDropDown(ToolStripDropDown dd)
        {
            dd.Font = new Font("Segoe UI", 10f);
            dd.Padding = new Padding(P(4), P(4), P(4), P(4));
            dd.DropShadowEnabled = true;
            dd.Opening += delegate { RoundCorners(dd.Handle); };
            var menu = dd as ToolStripDropDownMenu;
            if (menu != null) { menu.ShowImageMargin = true; menu.ShowCheckMargin = false; }
        }

        // Prepara el desplegable de un submenú (se llama una vez por submenú)
        public static void PrepSub(ToolStripMenuItem parent)
        {
            PrepDropDown(parent.DropDown);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        public static void RoundCorners(IntPtr h)
        {
            try { int pref = 2; DwmSetWindowAttribute(h, 33, ref pref, 4); } catch { } // Windows 11: esquinas redondeadas
        }
    }

    // Colores y formas del menú
    class DarkRenderer : ToolStripRenderer
    {
        public static bool Light;   // tema claro (menú del icono)
        static Color Bg { get { return Light ? Color.FromArgb(255, 249, 249, 251) : Color.FromArgb(255, 43, 43, 45); } }
        static Color Hot { get { return Light ? Color.FromArgb(255, 232, 232, 238) : Color.FromArgb(255, 60, 60, 64); } }
        static Color Txt { get { return Light ? Color.FromArgb(255, 24, 24, 30) : Color.FromArgb(255, 242, 242, 242); } }
        static Color Dim { get { return Light ? Color.FromArgb(255, 110, 110, 120) : Color.FromArgb(255, 150, 150, 155); } }
        static Color Line { get { return Light ? Color.FromArgb(255, 222, 222, 228) : Color.FromArgb(255, 64, 64, 68); } }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Bg);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Line))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(UI.P(2), UI.P(1), e.Item.Width - UI.P(4), e.Item.Height - UI.P(2));
            using (var path = Painter.Round(r, UI.P(5)))
            using (var b = new SolidBrush(Hot))
                g.FillPath(b, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Txt : Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ArrowRectangle;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = UI.P(3.5f);
            using (var pen = new Pen(Dim, UI.P(1.4f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(cx - a / 2, cy - a), new PointF(cx + a / 2, cy), new PointF(cx - a / 2, cy + a) });
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Line))
                e.Graphics.DrawLine(pen, UI.P(8), y, e.Item.Width - UI.P(8), y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f, s = UI.P(5);
            using (var pen = new Pen(Txt, UI.P(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(x - s, y), new PointF(x - s * 0.3f, y + s * 0.7f), new PointF(x + s, y - s * 0.75f) });
        }
    }
}
