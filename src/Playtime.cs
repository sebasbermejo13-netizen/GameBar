// Tiempo de juego, sin vigilar nada en segundo plano:
// - Steam ya lo cuenta: se lee su número (localconfig.vdf) solo cuando abres la ventana de GameBar.
// - Epic (launcher nuevo) también: playtime-cache.json, leído igual, solo al abrir la ventana.
// - El resto: al abrir un juego desde GameBar se le pide a Windows que avise cuando se cierre
//   (espera del sistema, cero CPU mientras juegas) y entonces se apunta la partida en tiempo.txt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BarraJuegos
{
    static class Playtime
    {
        public const string FileName = "tiempo.txt";

        public class Info
        {
            public long Seconds;
            public DateTime Last;   // última vez (hora local); MinValue si no se sabe
        }

        // ---------------- texto para la ventana ----------------

        public static string Describe(string dir, string gamePath)
        {
            var i = For(dir, gamePath);
            if (i == null || (i.Seconds < 60 && i.Last == DateTime.MinValue)) return "";
            var parts = new List<string>();
            if (i.Seconds >= 60)
            {
                double h = i.Seconds / 3600.0;
                parts.Add(h >= 1 ? (h >= 10 ? Math.Round(h).ToString() : h.ToString("0.#")) + L.T(" h jugadas") : (i.Seconds / 60) + L.T(" min jugados"));
            }
            if (i.Last != DateTime.MinValue)
            {
                int days = (DateTime.Today - i.Last.Date).Days;
                parts.Add(days <= 0 ? L.T("hoy") : days == 1 ? L.T("ayer") : days < 30 ? L.T("hace ") + days + L.T(" días") : i.Last.ToString(L.En ? "MMM d, yyyy" : "d MMM yyyy", L.Culture));
            }
            return string.Join("   ·   ", parts.ToArray());
        }

        public static Info For(string dir, string gamePath)
        {
            try
            {
                string appId = SteamAppId(gamePath);
                if (appId != null)
                {
                    Info si;
                    var steam = Steam();
                    return steam != null && steam.TryGetValue(appId, out si) ? si : null;
                }
                Info oi;
                Own(dir).TryGetValue(Path.GetFileName(gamePath), out oi);
                // Epic (launcher nuevo) también cuenta las horas: se usa su total, y la última partida de GameBar
                string epicApp = EpicApp(gamePath);
                if (epicApp != null)
                {
                    var ep = Importer.EpicPlaytime();
                    long secs;
                    if (ep != null && ep.TryGetValue(epicApp, out secs) && secs > (oi != null ? oi.Seconds : 0))
                        return new Info { Seconds = secs, Last = oi != null ? oi.Last : DateTime.MinValue };
                }
                return oi;
            }
            catch { return null; }
        }

        static string SteamAppId(string gamePath)
        {
            if (!gamePath.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                foreach (var l in File.ReadAllLines(gamePath))
                {
                    var m = Regex.Match(l, @"^URL=steam://(?:rungameid|run)/(\d+)", RegexOptions.IgnoreCase);
                    if (m.Success) return m.Groups[1].Value;
                }
            }
            catch { }
            return null;
        }

        static string EpicApp(string gamePath)
        {
            if (!gamePath.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                foreach (var l in File.ReadAllLines(gamePath))
                {
                    var m = Regex.Match(l, @"^URL=com\.epicgames\.launcher://apps/(?:[^?]*%3A)?([^?%/]+)", RegexOptions.IgnoreCase);
                    if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value);
                }
            }
            catch { }
            return null;
        }

        // ---------------- Steam: su propio contador ----------------

        static Dictionary<string, Info> steamCache;
        static string steamCacheKey;

        public static Dictionary<string, Info> Steam()
        {
            string root = Importer.SteamRoot();
            if (root == null) return null;
            // el usuario de Steam con la configuración más reciente
            string file = null;
            try
            {
                string ud = Path.Combine(root, "userdata");
                if (Directory.Exists(ud))
                    file = Directory.GetDirectories(ud)
                        .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                        .Where(File.Exists)
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .FirstOrDefault();
            }
            catch { }
            if (file == null) return null;
            string key = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;
            if (key == steamCacheKey && steamCache != null) return steamCache;

            var res = new Dictionary<string, Info>();
            try
            {
                var root2 = Vdf.Parse(File.ReadAllText(file, Encoding.UTF8));
                var apps = Vdf.Path(root2, "UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
                if (apps != null)
                    foreach (var kv in apps)
                    {
                        var app = kv.Value as Dictionary<string, object>;
                        if (app == null) continue;
                        long min = 0, last = 0;
                        object v;
                        if (app.TryGetValue("Playtime", out v)) long.TryParse(v as string, out min);
                        if (app.TryGetValue("LastPlayed", out v)) long.TryParse(v as string, out last);
                        if (min == 0 && last == 0) continue;
                        res[kv.Key] = new Info
                        {
                            Seconds = min * 60,
                            Last = last > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(last).ToLocalTime() : DateTime.MinValue
                        };
                    }
            }
            catch { }
            steamCache = res;
            steamCacheKey = key;
            return res;
        }

        // ---------------- el resto: partidas apuntadas por GameBar ----------------

        public static Dictionary<string, Info> Own(string dir)
        {
            var d = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string p = Path.Combine(dir, FileName);
                if (!File.Exists(p)) return d;
                foreach (var l in File.ReadAllLines(p))
                {
                    var a = l.Split('|');
                    long s, t;
                    if (a.Length < 3 || !long.TryParse(a[1], out s) || !long.TryParse(a[2], out t)) continue;
                    d[a[0]] = new Info { Seconds = s, Last = t > 0 ? new DateTime(t, DateTimeKind.Local) : DateTime.MinValue };
                }
            }
            catch { }
            return d;
        }

        static void Add(string dir, string game, long seconds, DateTime end)
        {
            if (seconds < 20) return;   // abrir y cerrar no cuenta
            using (var mx = new Mutex(false, "GameBar_Tiempo"))
            {
                bool got = false;
                try { got = mx.WaitOne(5000); } catch (AbandonedMutexException) { got = true; }
                try
                {
                    var d = Own(dir);
                    Info i;
                    if (!d.TryGetValue(game, out i)) d[game] = i = new Info();
                    i.Seconds += seconds;
                    i.Last = end;
                    string p = Path.Combine(dir, FileName), tmp = p + ".tmp";
                    File.WriteAllLines(tmp, d.OrderBy(k => k.Key).Select(k => k.Key + "|" + k.Value.Seconds + "|" + (k.Value.Last == DateTime.MinValue ? 0 : k.Value.Last.Ticks)).ToArray());
                    if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
                }
                catch (Exception ex) { Log.Write("Tiempo de juego: " + ex.Message); }
                finally { if (got) try { mx.ReleaseMutex(); } catch { } }
            }
        }

        // Llamar justo después de abrir un juego. No sondea: busca el proceso unas pocas veces al principio
        // y luego espera a que Windows avise del cierre.
        public static void Track(string dir, string gamePath)
        {
            string game = Path.GetFileName(gamePath);
            string exe = TargetExe(gamePath);
            if (exe == null) return;                 // Steam (ya lo cuenta) o no se sabe qué programa es
            DateTime launched = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                // los juegos tardan un poco en arrancar: unas pocas miradas y ya
                foreach (int wait in new[] { 2000, 4000, 8000, 15000, 30000 })
                {
                    Thread.Sleep(wait);
                    var p = Find(exe, null);
                    if (p != null) { Watch(dir, game, exe, p, launched, true); return; }
                }
            });
        }

        static void Watch(string dir, string game, string exe, Process p, DateTime start, bool mayBeLauncher)
        {
            try
            {
                // permiso mínimo (solo "esperar a que termine"): funciona también con juegos abiertos como administrador
                IntPtr raw = OpenProcess(SYNCHRONIZE, false, p.Id);
                if (raw == IntPtr.Zero) { p.Dispose(); return; }
                var h = new ManualResetEvent(false) { SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(raw, true) };
                ThreadPool.RegisterWaitForSingleObject(h, delegate
                {
                    DateTime end = DateTime.Now;
                    try { h.Close(); p.Dispose(); } catch { }
                    // si era un launcher que se cerró enseguida, se busca el juego que abrió (en su misma carpeta)
                    if (mayBeLauncher && (end - start).TotalSeconds < 90)
                    {
                        Thread.Sleep(3000);
                        string folder = Path.GetDirectoryName(exe);
                        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        var child = folder.StartsWith(win, StringComparison.OrdinalIgnoreCase) ? null : Find(null, folder);
                        if (child != null) { Watch(dir, game, exe, child, start, false); return; }
                    }
                    Add(dir, game, (long)(end - start).TotalSeconds, end);
                }, null, Timeout.Infinite, true);
            }
            catch (Exception ex) { Log.Write("Tiempo de juego (" + game + "): " + ex.Message); }
        }

        // por nombre del .exe, o cualquier programa abierto desde esa carpeta (o sus subcarpetas)
        static Process Find(string exe, string folder)
        {
            try
            {
                if (exe != null)
                {
                    var ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe));
                    var p = ps.FirstOrDefault();
                    foreach (var o in ps) if (o != p) o.Dispose();
                    return p;
                }
                Process found = null;
                foreach (var o in Process.GetProcesses())
                {
                    if (found == null)
                    {
                        string f = ImagePath(o.Id);
                        if (f != null && f.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) { found = o; continue; }
                    }
                    o.Dispose();
                }
                return found;
            }
            catch { return null; }
        }

        const uint SYNCHRONIZE = 0x00100000, QUERY_LIMITED = 0x1000;
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        static string ImagePath(int pid)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(QUERY_LIMITED, false, pid);
                if (h == IntPtr.Zero) return null;
                var sb = new StringBuilder(1024);
                int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            catch { return null; }
            finally { if (h != IntPtr.Zero) CloseHandle(h); }
        }

        // qué programa abre el juego
        static string TargetExe(string gamePath)
        {
            string ext = Path.GetExtension(gamePath).ToLowerInvariant();
            try
            {
                if (ext == ".exe") return gamePath;
                if (ext == ".lnk")
                {
                    var link = (Startup.IShellLinkW)new Startup.ShellLink();
                    ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(gamePath, 0);
                    var sb = new StringBuilder(1024);
                    link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(link);
                    string t = sb.ToString();
                    return t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(t) ? t : null;
                }
                if (ext == ".url")
                {
                    if (SteamAppId(gamePath) != null) return null;     // Steam ya cuenta su tiempo
                    foreach (var l in File.ReadAllLines(gamePath))     // Epic: GameBar guardó ahí el .exe del juego
                        if (l.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                        {
                            string t = l.Substring(9).Trim();
                            if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(t)) return t;
                        }
                }
            }
            catch { }
            return null;
        }
    }

    // Lector mínimo de archivos VDF de Steam (texto con claves entre comillas y llaves)
    static class Vdf
    {
        public static Dictionary<string, object> Parse(string s)
        {
            int i = 0;
            return Block(s, ref i);
        }

        public static Dictionary<string, object> Path(Dictionary<string, object> d, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (d == null) return null;
                object v;
                d = d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
            }
            return d;
        }

        static Dictionary<string, object> Block(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                string key = Token(s, ref i);
                if (key == null || key == "}") return d;
                if (key == "{") continue;
                int save = i;
                string next = Token(s, ref i);
                if (next == null) return d;
                if (next == "{") d[key] = Block(s, ref i);
                else if (next == "}") { d[key] = ""; return d; }
                else d[key] = next;
                GC.KeepAlive(save);
            }
        }

        static string Token(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
                if (c == '{' || c == '}') { i++; return c.ToString(); }
                if (c == '"')
                {
                    var sb = new StringBuilder();
                    i++;
                    while (i < s.Length && s[i] != '"')
                    {
                        if (s[i] == '\\' && i + 1 < s.Length) { i++; sb.Append(s[i] == 'n' ? '\n' : s[i]); }
                        else sb.Append(s[i]);
                        i++;
                    }
                    i++;
                    return sb.ToString();
                }
                int st = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '{' && s[i] != '}') i++;
                return s.Substring(st, i - st);
            }
            return null;
        }
    }
}
