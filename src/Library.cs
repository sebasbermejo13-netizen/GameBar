// Juegos de la carpeta "Juegos": lectura, iconos, portadas. Lo usan la barra y la ventana de ajustes.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace BarraJuegos
{
    static class Library
    {
        public static readonly string[] CoverExts = { ".jpg", ".jpeg", ".png", ".bmp" };

        public static bool IsGameFile(string f)
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            return ext == ".lnk" || ext == ".url" || ext == ".exe";
        }

        public const string OrderFile = "orden.txt";

        // Juegos en el orden elegido por el usuario (orden.txt); los nuevos van al final
        public static List<FileInfo> Files(string dir)
        {
            try
            {
                var all = new DirectoryInfo(dir).GetFiles()
                    .Where(f => IsGameFile(f.Name))
                    .OrderBy(f => f.CreationTimeUtc).ThenBy(f => f.Name)
                    .ToList();
                var order = ReadOrder(dir);
                if (order.Count == 0) return all;
                return all.OrderBy(f =>
                {
                    int i = order.FindIndex(n => n.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
                    return i < 0 ? int.MaxValue : i;
                }).ThenBy(f => f.CreationTimeUtc).ToList();
            }
            catch { return new List<FileInfo>(); }
        }

        static List<string> ReadOrder(string dir) { return ReadLines(dir, OrderFile); }

        public static void SaveOrder(string dir, IEnumerable<string> fileNames) { SaveLines(dir, OrderFile, fileNames); }

        // mover en la barra la tarjeta d al hueco slot (lo..hi: su grupo, visibles u ocultos) y pasarlo al orden real:
        // justo detrás del juego que le queda a la izquierda, o delante del de la derecha
        public static List<string> MoveInOrder(List<string> names, List<string> bar, int d, int slot, int lo, int hi)
        {
            bar = new List<string>(bar);
            names = new List<string>(names);
            string moved = bar[d];
            bar.RemoveAt(d);
            bar.Insert(slot, moved);
            Func<string, string, bool> eq = (a, b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
            names.RemoveAll(nm => eq(nm, moved));
            int at = -1;
            if (slot - 1 >= lo) { int li = names.FindIndex(nm => eq(nm, bar[slot - 1])); if (li >= 0) at = li + 1; }
            if (at < 0 && slot + 1 <= hi) { int ri = names.FindIndex(nm => eq(nm, bar[slot + 1])); if (ri >= 0) at = ri; }
            if (at < 0) at = names.Count;
            names.Insert(Math.Min(at, names.Count), moved);
            return names;
        }

        // Juegos que se abren como administrador (uno por línea, el nombre del archivo)
        public const string AdminFile = "administrador.txt";

        public static HashSet<string> ReadAdmin(string dir)
        {
            return new HashSet<string>(ReadLines(dir, AdminFile), StringComparer.OrdinalIgnoreCase);
        }

        public static void SetAdmin(string dir, string fileName, bool on)
        {
            var set = ReadAdmin(dir);
            if (on) set.Add(fileName); else set.Remove(fileName);
            var exist = new HashSet<string>(Files(dir).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var keep = set.Where(exist.Contains).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            string p = Path.Combine(dir, AdminFile);
            if (keep.Count == 0) { try { if (File.Exists(p)) File.Delete(p); } catch { } return; }
            SaveLines(dir, AdminFile, keep);
        }

        // los .url (Steam, Epic, webs) los abre su launcher: Windows no deja abrirlos "como administrador"
        public static bool CanRunAsAdmin(string path)
        {
            return !Path.GetExtension(path).Equals(".url", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAdmin(string dir, string path)
        {
            return CanRunAsAdmin(path) && ReadAdmin(dir).Contains(Path.GetFileName(path));
        }

        // Juegos ocultos: siguen en la barra, pero siempre detrás de la flecha (al final)
        public const string HiddenFile = "ocultos.txt";

        public static HashSet<string> ReadHidden(string dir)
        {
            return new HashSet<string>(ReadLines(dir, HiddenFile), StringComparer.OrdinalIgnoreCase);
        }

        public static void SetHidden(string dir, string fileName, bool hidden)
        {
            var set = ReadHidden(dir);
            if (hidden) set.Add(fileName); else set.Remove(fileName);
            // solo se guardan los que siguen existiendo
            var exist = new HashSet<string>(Files(dir).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var keep = set.Where(exist.Contains).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            string p = Path.Combine(dir, HiddenFile);
            if (keep.Count == 0) { try { if (File.Exists(p)) File.Delete(p); } catch { } return; }
            SaveLines(dir, HiddenFile, keep);
        }

        // Orden de la barra: primero los normales, después los ocultos (cada grupo en su orden)
        public static List<FileInfo> BarFiles(string dir, out int shown)
        {
            var all = Files(dir);
            var hidden = ReadHidden(dir);
            var a = all.Where(f => !hidden.Contains(f.Name)).ToList();
            shown = a.Count;
            a.AddRange(all.Where(f => hidden.Contains(f.Name)));
            return a;
        }

        // Nombres personalizados: "archivo|Nombre" (| no puede ir en un nombre de archivo de Windows)
        public const string NamesFile = "nombres.txt";

        public static Dictionary<string, string> ReadNames(string dir)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in ReadLines(dir, NamesFile))
            {
                int i = l.IndexOf('|');
                if (i > 0 && i < l.Length - 1) d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
            }
            return d;
        }

        public static string DisplayName(Dictionary<string, string> names, string fileName)
        {
            string v;
            return names != null && names.TryGetValue(fileName, out v) && v.Length > 0 ? v : Path.GetFileNameWithoutExtension(fileName);
        }

        public static void SetName(string dir, string fileName, string name)
        {
            var d = ReadNames(dir);
            name = (name ?? "").Replace("|", "").Replace("\r", "").Replace("\n", "").Trim();
            if (name.Length == 0 || name == Path.GetFileNameWithoutExtension(fileName)) d.Remove(fileName);
            else d[fileName] = name;
            var exist = new HashSet<string>(Files(dir).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var keep = d.Where(kv => exist.Contains(kv.Key)).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "|" + kv.Value).ToList();
            string p = Path.Combine(dir, NamesFile);
            if (keep.Count == 0) { try { if (File.Exists(p)) File.Delete(p); } catch { } return; }
            SaveLines(dir, NamesFile, keep);
        }

        static List<string> ReadLines(string dir, string file)
        {
            try
            {
                string p = Path.Combine(dir, file);
                if (!File.Exists(p)) return new List<string>();
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                    return sr.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            }
            catch { return new List<string>(); }
        }

        static void SaveLines(string dir, string file, IEnumerable<string> lines)
        {
            string p = Path.Combine(dir, file);
            var arr = lines.ToArray();
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    string tmp = p + ".tmp";
                    File.WriteAllLines(tmp, arr);
                    if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
                    return;
                }
                catch { System.Threading.Thread.Sleep(30); }
            }
        }

        public static string FindCover(string dir, string name)
        {
            foreach (string ext in CoverExts)
            {
                string p = Path.Combine(dir, name + ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static void RemoveCovers(string dir, string name)
        {
            foreach (string ext in CoverExts)
            {
                string p = Path.Combine(dir, name + ext);
                try { if (File.Exists(p)) File.Delete(p); } catch { }
            }
        }

        public static void SetCover(string dir, string name, string image)
        {
            RemoveCovers(dir, name);
            string ext = Path.GetExtension(image).ToLowerInvariant();
            File.Copy(image, Path.Combine(dir, name + ext), true);
        }

        public static int AddFiles(string dir, IEnumerable<string> files)
        {
            int n = 0;
            foreach (string f in files)
            {
                if (!IsGameFile(f)) continue;
                try
                {
                    string dest = Path.Combine(dir, Path.GetFileName(f));
                    File.Copy(f, dest, true);
                    File.SetCreationTimeUtc(dest, DateTime.UtcNow);
                    n++;
                }
                catch { }
            }
            return n;
        }

        public static string Key(string dir, FileInfo f) { return Key(dir, f, null); }

        public static string Key(string dir, FileInfo f, string display)
        {
            string name = Path.GetFileNameWithoutExtension(f.Name);
            string cover = FindCover(dir, name);
            return f.FullName + "|" + f.LastWriteTimeUtc.Ticks + "|" +
                   (cover == null ? "" : cover + File.GetLastWriteTimeUtc(cover).Ticks) + "|" + display;
        }

        // Carga el icono/portada y dibuja las dos versiones (normal y con el mouse encima)
        public static GameItem Build(string dir, FileInfo f) { return Build(dir, f, null); }

        public static GameItem Build(string dir, FileInfo f, string display)
        {
            string name = Path.GetFileNameWithoutExtension(f.Name);
            var it = new GameItem { Name = string.IsNullOrEmpty(display) ? name : display, Path = f.FullName };
            string cover = FindCover(dir, name);
            if (cover != null) { it.Art = LoadCover(cover); it.IsCover = it.Art != null; }
            if (it.Art == null) it.Art = LoadIcon(f.FullName);
            Painter.Prepare(it);
            if (it.Art != null) { it.Art.Dispose(); it.Art = null; }
            it.Normal = Painter.RenderFrame(it, 0, null);
            it.Hover = Painter.RenderFrame(it, 1, null);
            return it;
        }

        public static GameItem Placeholder()
        {
            var ph = new GameItem { Name = "", IsPlaceholder = true };
            Painter.Prepare(ph);
            ph.Normal = Painter.RenderFrame(ph, 0, null);
            ph.Hover = Painter.RenderFrame(ph, 1, null);
            return ph;
        }

        public static void Free(GameItem it)
        {
            if (it == null) return;
            if (it.Normal != null) { it.Normal.Dispose(); it.Normal = null; }
            if (it.Hover != null) { it.Hover.Dispose(); it.Hover = null; }
            if (it.Face != null) { it.Face.Dispose(); it.Face = null; }
            if (it.NameBmp != null) { it.NameBmp.Dispose(); it.NameBmp = null; }
            if (it.PeekA != null) { it.PeekA.Dispose(); it.PeekA = null; }
            if (it.PeekB != null) { it.PeekB.Dispose(); it.PeekB = null; }
        }

        // Imagen original del juego (portada o icono) para la ventana de inicio
        public static Bitmap LoadArt(string dir, FileInfo f, int coverPx, out bool isCover)
        {
            isCover = false;
            string cover = FindCover(dir, Path.GetFileNameWithoutExtension(f.Name));
            if (cover != null)
            {
                var c = LoadCover(cover, coverPx);
                if (c != null) { isCover = true; return c; }
            }
            return LoadIcon(f.FullName);
        }

        static Bitmap LoadCover(string path)
        {
            return LoadCover(path, (int)Math.Ceiling(Painter.D(Painter.CardH) * Painter.HoverScale));
        }

        static Bitmap LoadCover(string path, int target)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs))
                {
                    float sc = Math.Min(1f, Math.Max((float)target / img.Width, (float)target / img.Height));
                    var bmp = new Bitmap(Math.Max(1, (int)(img.Width * sc)), Math.Max(1, (int)(img.Height * sc)), PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, bmp.Width, bmp.Height);
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        static Bitmap LoadIcon(string path)
        {
            string test = Environment.GetEnvironmentVariable("BARRA_TEST_ICONS"); // solo para pruebas
            if (test != null)
            {
                string p = Path.Combine(test, Path.GetFileNameWithoutExtension(path) + ".png");
                if (File.Exists(p)) return new Bitmap(p);
            }
            try { Bitmap b = ShellIcon(path, 256); if (b != null) return b; } catch { }
            try { using (var ico = Icon.ExtractAssociatedIcon(path)) return ico.ToBitmap(); }
            catch { return null; }
        }

        static Bitmap ShellIcon(string path, int size)
        {
            Native.IShellItemImageFactory factory;
            Guid iid = typeof(Native.IShellItemImageFactory).GUID;
            Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
            IntPtr hbmp;
            int hr = factory.GetImage(new Native.SIZE { cx = size, cy = size }, Native.SIIGBF_ICONONLY | Native.SIIGBF_BIGGERSIZEOK, out hbmp);
            Marshal.ReleaseComObject(factory);
            if (hr != 0 || hbmp == IntPtr.Zero) return null;
            try
            {
                var bm = new Native.BITMAP();
                Native.GetObject(hbmp, Marshal.SizeOf(typeof(Native.BITMAP)), ref bm);
                int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
                if (w <= 0 || h <= 0) return null;
                var bi = new Native.BITMAPINFO();
                bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                bi.bmiHeader.biWidth = w;
                bi.bmiHeader.biHeight = -h;
                bi.bmiHeader.biPlanes = 1;
                bi.bmiHeader.biBitCount = 32;
                byte[] px = new byte[w * h * 4];
                IntPtr dc = Native.GetDC(IntPtr.Zero);
                int lines = Native.GetDIBits(dc, hbmp, 0, (uint)h, px, ref bi, 0);
                Native.ReleaseDC(IntPtr.Zero, dc);
                if (lines == 0) return null;
                bool anyAlpha = false;
                for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
                if (!anyAlpha)
                {
                    // Windows a veces da el icono sin transparencia (fondo negro): el negro pasa a ser transparente
                    bool blackCorners = true;
                    foreach (int idx in new[] { 0, (w - 1) * 4, (h - 1) * w * 4, ((h - 1) * w + w - 1) * 4 })
                        if (px[idx] > 12 || px[idx + 1] > 12 || px[idx + 2] > 12) blackCorners = false;
                    for (int i = 0; i < px.Length; i += 4)
                        px[i + 3] = blackCorners ? Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) : (byte)255;
                }
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                for (int y = 0; y < h; y++)
                    Marshal.Copy(px, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
                bmp.UnlockBits(data);
                return bmp;
            }
            finally { Native.DeleteObject(hbmp); }
        }
    }

    // Abre un juego: normal o, si lo marcaste con "Admin", como administrador.
    // owner = una ventana tuya que esté delante: así el aviso de Windows sale encima y no escondido en la barra de tareas.
    static class GameLauncher
    {
        public static bool Start(string path, string gamesDir, IntPtr owner)
        {
            bool admin = Library.IsAdmin(gamesDir, path);
            var psi = new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) };
            if (admin) { psi.Verb = "runas"; psi.ErrorDialog = false; psi.ErrorDialogParentHandle = owner; }
            try { System.Diagnostics.Process.Start(psi); return true; }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return false;      // dijiste "No" al aviso de Windows: no se abre
                if (!admin) { Fail(path, ex); return false; }
                // este no se deja abrir como administrador: se abre normal
                try { psi.Verb = ""; System.Diagnostics.Process.Start(psi); return true; }
                catch (Exception ex2) { Fail(path, ex2); return false; }
            }
            catch (Exception ex) { Fail(path, ex); return false; }
        }

        static void Fail(string path, Exception ex)
        {
            System.Windows.Forms.MessageBox.Show(L.T("No se pudo abrir:\n") + path + "\n\n" + ex.Message, Program.AppName);
        }
    }
}
