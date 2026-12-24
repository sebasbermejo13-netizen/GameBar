// Añade solos los juegos instalados de Steam y Epic Games a la carpeta Juegos.
// - Steam: libraryfolders.vdf (todas las bibliotecas, en cualquier disco) + appmanifest_*.acf de cada juego.
//   Se abre con steam://rungameid/<id>; carátula vertical oficial (600x900) de la caché de Steam o de su CDN.
// - Epic: launcher nuevo (installations.jsonl + catálogo) y el antiguo (*.item de ProgramData);
//   se abre con com.epicgames.launcher://...; portada vertical de la biblioteca de Epic.
// - Las portadas oficiales se cambian solas cuando el launcher trae una nueva (temporadas).
// - importados.txt recuerda lo añadido: si quitas un juego, no vuelve; si lo desinstalas, se quita solo.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace BarraJuegos
{
    static class Importer
    {
        public const string ImportedFile = "importados.txt";

        public class Result
        {
            public int Added, Removed;
            public bool SteamFound, EpicFound;
        }

        class Found
        {
            public string Key;      // steam:123 / epic:Fortnite
            public string Name, Url, Icon, AppId, SteamRoot;
            public string CoverId, CoverLocal, CoverUrl;   // Epic: huella (md5), copia del launcher y web
        }

        // herramientas de Steam que no son juegos
        static readonly HashSet<string> SteamTools = new HashSet<string>
        {
            "228980", "250820", "1070560", "1391110", "1628350", "1493710", "2180100", "961940", "1113280",
            "1245040", "1420170", "1580130", "1887720", "2348590", "2805730", "3658110", "1826330", "1161040", "858280", "930400", "1054830",
            // programas de Steam que no son juegos
            "431960" /* Wallpaper Engine */, "993090" /* Lossless Scaling */, "1905180" /* OBS */, "365670" /* Blender */,
            "629520" /* Soundpad */, "431730" /* Aseprite */, "1840" /* Source Filmmaker */, 
        };
        static readonly Regex ToolName = new Regex(@"(Redistributable|Steamworks|Proton|Steam Linux Runtime|SteamVR|Dedicated Server|Soundtrack|\bSDK\b)", RegexOptions.IgnoreCase);

        public static Result Run(string gamesDir)
        {
            var res = new Result();
            bool got = false;
            using (var mx = new System.Threading.Mutex(false, "GameBar_Importar"))
            {
                try { got = mx.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { got = true; }
                if (!got) return res;
                try { RunLocked(gamesDir, res); }
                catch { }
                finally { try { mx.ReleaseMutex(); } catch { } }
            }
            return res;
        }

        static void RunLocked(string dir, Result res)
        {
            var found = new List<Found>();
            steamLibsOk = true;
            string steam = SteamRoot();
            if (steam != null) { res.SteamFound = true; found.AddRange(SteamGames(steam)); }
            var epic = EpicGames();
            if (epic != null) { res.EpicFound = true; found.AddRange(epic); }
            if (!res.SteamFound && !res.EpicFound) return;

            Dictionary<string, string> covers;
            var imported = ReadImported(dir, out covers);   // clave -> archivo ; clave -> "huella|bytes" de la portada
            var installed = new HashSet<string>(found.Select(f => f.Key));
            var existing = Library.Files(dir);
            var existingNames = new HashSet<string>(existing.Select(f => Path.GetFileNameWithoutExtension(f.Name)), StringComparer.OrdinalIgnoreCase);
            var existingUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in existing.Where(f => f.Extension.Equals(".url", StringComparison.OrdinalIgnoreCase)))
            {
                string u = ReadUrl(f.FullName);
                if (u != null) existingUrls.Add(NormalizeUrl(u));
            }
            bool changed = false;

            // desinstalados: se quita lo que añadimos nosotros
            foreach (var kv in imported.ToList())
            {
                // si falta algún disco con juegos de Steam (externo desconectado), no se quita nada de Steam
                bool fromSource = kv.Key.StartsWith("steam:") ? res.SteamFound && steamLibsOk : kv.Key.StartsWith("epic:") ? res.EpicFound : false;
                if (!fromSource || installed.Contains(kv.Key)) continue;
                string p = Path.Combine(dir, kv.Value);
                if (File.Exists(p))
                {
                    // seguro extra: si el .exe del juego sigue en el disco, no está desinstalado
                    // (p. ej. el launcher cambió de sitio sus listas, como hizo Epic con su launcher nuevo)
                    string exe = ReadKey(p, "IconFile=");
                    if (!string.IsNullOrEmpty(exe) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe)) continue;
                    try { File.Delete(p); res.Removed++; } catch { continue; }
                    Library.RemoveCovers(dir, Path.GetFileNameWithoutExtension(kv.Value));
                }
                imported.Remove(kv.Key);
                covers.Remove(kv.Key);
                changed = true;
            }

            foreach (var g in found)
            {
                string done;
                if (imported.TryGetValue(g.Key, out done))                     // ya añadido (o quitado por ti)
                {
                    if (!string.IsNullOrEmpty(done) && File.Exists(Path.Combine(dir, done)))
                    {
                        string name0 = Path.GetFileNameWithoutExtension(done);
                        if (KeepCoverFresh(dir, name0, g, covers)) changed = true;
                        if (g.AppId != null)
                        {
                            string cov = Path.Combine(dir, name0 + ".jpg");
                            if (File.Exists(cov) && UpgradeCover(g.SteamRoot, g.AppId, cov, Path.Combine(dir, done)))
                            {
                                string sig = CoverSig(g);
                                if (sig != null) { covers[g.Key] = sig + "|" + new FileInfo(cov).Length; changed = true; }
                            }
                        }
                    }
                    continue;
                }
                if (existingUrls.Contains(NormalizeUrl(g.Url))) { imported[g.Key] = ""; changed = true; continue; }   // ya lo tenías
                string name = SafeName(g.Name);
                if (name.Length == 0) continue;
                if (existingNames.Contains(name)) { imported[g.Key] = ""; changed = true; continue; }
                string file = name + ".url";
                try
                {
                    var sb = new StringBuilder();
                    sb.Append("[InternetShortcut]\r\nURL=").Append(g.Url).Append("\r\n");
                    if (!string.IsNullOrEmpty(g.Icon)) sb.Append("IconIndex=0\r\nIconFile=").Append(g.Icon).Append("\r\n");
                    string path = Path.Combine(dir, file);
                    // la carátula antes que el enlace, para que la barra lo pinte ya con ella
                    if (Library.FindCover(dir, name) == null) PutCover(dir, name, g, covers);
                    File.WriteAllText(path, sb.ToString(), Encoding.Default);
                    File.SetCreationTimeUtc(path, DateTime.UtcNow);
                    existingNames.Add(name);
                    imported[g.Key] = file;
                    res.Added++;
                    changed = true;
                }
                catch { }
            }
            if (changed) SaveImported(dir, imported, covers);
        }

        // ---------------- portadas que se actualizan solas ----------------
        // Cada launcher marca su portada con una huella (Epic: el md5 de la imagen; Steam: la carpeta con hash
        // de su caché). Si la huella cambia (nueva temporada de Fortnite, Apex...), se pone la nueva.
        // Solo se cambia la portada que puso GameBar: si pusiste la tuya ("Cambiar imagen"), no se toca.

        static bool KeepCoverFresh(string dir, string name, Found g, Dictionary<string, string> covers)
        {
            string sig = CoverSig(g);
            if (sig == null) return false;                 // este launcher no dice nada de su portada
            string cover = Library.FindCover(dir, name);
            string rec;
            covers.TryGetValue(g.Key, out rec);
            string oldSig = null; long ownLen = -1;
            if (rec != null)
            {
                int i = rec.LastIndexOf('|');
                oldSig = i >= 0 ? rec.Substring(0, i) : rec;
                if (i >= 0) long.TryParse(rec.Substring(i + 1), out ownLen);
            }
            if (cover == null) return PutCover(dir, name, g, covers);          // sin portada (o la quitaste): la oficial
            if (rec == null)
            {
                // juego añadido por una versión anterior: se apunta la portada actual como nuestra
                covers[g.Key] = sig + "|" + new FileInfo(cover).Length;
                return true;
            }
            if (oldSig == sig) return false;
            bool ours = ownLen > 0 && cover.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && new FileInfo(cover).Length == ownLen;
            if (!ours) { covers[g.Key] = sig + "|-1"; return true; }            // es tuya: se respeta
            if (PutCover(dir, name, g, covers)) { Log.Write("Portada nueva: " + name); return true; }
            return false;
        }

        static string CoverSig(Found g)
        {
            if (g.CoverId != null) return g.CoverId;
            if (g.AppId != null) return SteamCoverSig(g.SteamRoot, g.AppId);
            return null;
        }

        // escribe la portada oficial (a un temporal y luego se cambia, así la barra nunca lee media imagen)
        static bool PutCover(string dir, string name, Found g, Dictionary<string, string> covers)
        {
            string dest = Path.Combine(dir, name + ".jpg");
            string tmp = dest + ".nueva";
            bool ok = false;
            try
            {
                if (g.CoverId != null)
                {
                    // Epic: la que el launcher ya tiene guardada (600x800); si aún no la bajó, de su web
                    if (g.CoverLocal != null && IsImage(g.CoverLocal)) { File.Copy(g.CoverLocal, tmp, true); ok = true; }
                    if (!ok && g.CoverUrl != null)
                        foreach (var u in new[] { g.CoverUrl + (g.CoverUrl.Contains("?") ? "&" : "?") + "w=600&h=800&resize=1&quality=high", g.CoverUrl })
                            if (Download(u, tmp)) { ok = true; break; }
                }
                else if (g.AppId != null) ok = SteamCover(g.SteamRoot, g.AppId, tmp);
                if (!ok) return false;
                if (File.Exists(dest)) File.Replace(tmp, dest, null); else File.Move(tmp, dest);
                string sig = CoverSig(g);
                if (sig != null) covers[g.Key] = sig + "|" + new FileInfo(dest).Length;
                return true;
            }
            catch (Exception ex) { Log.Write("Portada " + name + ": " + ex.Message); return false; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        static bool IsImage(string p)
        {
            try
            {
                if (!File.Exists(p) || new FileInfo(p).Length < 4000) return false;
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int a = fs.ReadByte(), b = fs.ReadByte();
                    return (a == 0xFF && b == 0xD8) || (a == 0x89 && b == 0x50);   // JPG o PNG
                }
            }
            catch { return false; }
        }

        // ---------------- Steam ----------------

        public static string SteamRoot()
        {
            string test = Environment.GetEnvironmentVariable("GAMEBAR_TEST_STEAM");
            if (test != null) return Directory.Exists(test) ? test : null;
            foreach (var k in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam|InstallPath" })
            {
                try
                {
                    var parts = k.Split('|');
                    var v = Microsoft.Win32.Registry.GetValue(parts[0], parts[1], null) as string;
                    if (!string.IsNullOrEmpty(v))
                    {
                        v = v.Replace('/', '\\');
                        if (Directory.Exists(Path.Combine(v, "steamapps"))) return v;
                    }
                }
                catch { }
            }
            return null;
        }

        static bool steamLibsOk;

        static List<Found> SteamGames(string root)
        {
            var list = new List<Found>();
            var libs = SteamLibraries(root);

            var seen = new HashSet<string>();
            foreach (var lib in libs)
            {
                if (!Directory.Exists(lib)) { steamLibsOk = false; continue; }
                string apps = Path.Combine(lib, "steamapps");
                string[] acfs;
                try { acfs = Directory.Exists(apps) ? Directory.GetFiles(apps, "appmanifest_*.acf") : new string[0]; }
                catch { continue; }
                foreach (var acf in acfs)
                {
                    string text;
                    try { text = File.ReadAllText(acf); } catch { continue; }
                    string id = Vdf(text, "appid"), name = Vdf(text, "name"), flags = Vdf(text, "StateFlags"), instDir = Vdf(text, "installdir");
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name) || !seen.Add(id)) continue;
                    int fl;
                    if (int.TryParse(flags, out fl) && (fl & 4) == 0) continue;     // no instalado del todo
                    if (SteamTools.Contains(id) || ToolName.IsMatch(name)) continue;
                    string icon = string.IsNullOrEmpty(instDir) ? null : MainExe(Path.Combine(apps, "common", instDir));
                    list.Add(new Found { Key = "steam:" + id, Name = name, Url = "steam://rungameid/" + id, Icon = icon, AppId = id, SteamRoot = root });
                }
            }
            return list;
        }

        // todas las bibliotecas de Steam (en cualquier disco)
        public static List<string> SteamLibraries(string root)
        {
            var libs = new List<string> { root };
            try
            {
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (!libs.Any(l => string.Equals(l.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) libs.Add(p);
                    }
            }
            catch { }
            return libs;
        }

        // Vigilancia sin coste: Windows avisa cuando cambian las carpetas de Steam o Epic (instalar o desinstalar).
        // No hay temporizadores: mientras no instalas nada, esto no hace nada.
        public sealed class Watch : IDisposable
        {
            readonly string gamesDir;
            readonly Action<Result> done;
            readonly List<FileSystemWatcher> ws = new List<FileSystemWatcher>();
            readonly System.Threading.Timer later;
            volatile bool rebuild, disposed;

            public Watch(string gamesDir, Action<Result> done)
            {
                this.gamesDir = gamesDir;
                this.done = done;
                later = new System.Threading.Timer(delegate { Fire(); }, null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
                Rebuild();
            }

            public int Folders { get { lock (ws) return ws.Count; } }

            public void Kick(int ms) { try { if (!disposed) later.Change(ms, System.Threading.Timeout.Infinite); } catch { } }

            void Fire()
            {
                if (disposed) return;
                if (rebuild) { rebuild = false; Rebuild(); }
                var r = Run(gamesDir);
                if (done != null) try { done(r); } catch { }
            }

            void Rebuild()
            {
                lock (ws)
                {
                    foreach (var w in ws) try { w.Dispose(); } catch { }
                    ws.Clear();
                    string steam = SteamRoot();
                    if (steam != null)
                        foreach (var lib in SteamLibraries(steam))
                            Add(Path.Combine(lib, "steamapps"), "*.*", true);
                    string epic = EpicManifests();
                    if (epic != null) Add(epic, "*.item", false);
                    string egl = EglRoot();
                    if (egl != null)
                    {
                        Add(egl, "installations.jsonl", false);                                         // instalar, actualizar, desinstalar
                        Add(Path.Combine(Path.Combine(egl, "cache"), "prod"), "catalog-cache.json", false);  // portadas nuevas
                    }
                }
            }

            void Add(string dir, string filter, bool steam)
            {
                try
                {
                    if (!Directory.Exists(dir)) return;
                    var w = new FileSystemWatcher(dir, filter) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, IncludeSubdirectories = false };
                    FileSystemEventHandler h = (o, e) => OnEvent(e.Name, e.ChangeType, steam);
                    w.Created += h; w.Deleted += h; w.Changed += h;
                    w.Renamed += (o, e) => OnEvent(e.Name, WatcherChangeTypes.Renamed, steam);
                    w.Error += delegate { rebuild = true; Kick(10000); };
                    w.EnableRaisingEvents = true;
                    ws.Add(w);
                }
                catch { }
            }

            void OnEvent(string name, WatcherChangeTypes t, bool steam)
            {
                name = name ?? "";
                if (steam)
                {
                    if (name.Equals("libraryfolders.vdf", StringComparison.OrdinalIgnoreCase)) { rebuild = true; Kick(5000); return; }   // biblioteca nueva o quitada
                    if (!name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase)) return;
                }
                // instalar/desinstalar: a los pocos segundos. Mientras descarga, Steam reescribe el archivo a menudo:
                // se espera a que pare (cada aviso vuelve a esperar), así se lee una sola vez al terminar.
                Kick(t == WatcherChangeTypes.Changed ? 15000 : 5000);
            }

            public void Dispose()
            {
                disposed = true;
                try { later.Dispose(); } catch { }
                lock (ws) { foreach (var w in ws) try { w.Dispose(); } catch { } ws.Clear(); }
            }
        }

        static string Vdf(string text, string key)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : null;
        }

        // carátula de Steam: primero la de su web (600x900, nítida); si no hay internet, la que Steam guarda en el PC
        static bool SteamCover(string root, string id, string dest)
        {
            string cdn = Environment.GetEnvironmentVariable("GAMEBAR_TEST_CDN");
            var urls = new List<string>();
            string local = SteamLocalCover(root, id);
            // la caché nueva de Steam guarda cada imagen en una carpeta con el mismo hash que su web: así se pide justo esa
            string hash = local != null ? Path.GetFileName(Path.GetDirectoryName(local)) : null;
            if (hash != null && hash.Length == 40 && cdn == null)
                foreach (var f in new[] { "library_600x900_2x.jpg", "library_capsule_2x.jpg" })
                    urls.Add("https://shared.steamstatic.com/store_item_assets/steam/apps/" + id + "/" + hash + "/" + f);
            if (cdn != null) urls.AddRange(new[] { cdn + "/" + id + "/library_600x900_2x.jpg", cdn + "/" + id + "/library_600x900.jpg" });
            else urls.AddRange(CoverUrls(id));
            foreach (var u in urls)
                if (Download(u, dest)) return true;
            try
            {
                if (local != null && new FileInfo(local).Length > 4000) { File.Copy(local, dest, true); return true; }
            }
            catch { }
            return false;
        }

        // la portada vertical que Steam tiene guardada (la más reciente si hay varias)
        static string SteamLocalCover(string root, string id)
        {
            try
            {
                if (root == null) return null;
                string cache = Path.Combine(root, "appcache", "librarycache");
                var candidates = new List<string>();
                string flat = Path.Combine(cache, id + "_library_600x900.jpg");
                if (File.Exists(flat)) candidates.Add(flat);
                string sub = Path.Combine(cache, id);
                if (Directory.Exists(sub))
                {
                    // Steam antiguo: library_600x900.jpg ; Steam actual: <hash>\library_capsule.jpg
                    candidates.AddRange(Directory.GetFiles(sub, "library_600x900*.jpg", SearchOption.AllDirectories));
                    candidates.AddRange(Directory.GetFiles(sub, "library_capsule*.jpg", SearchOption.AllDirectories));
                }
                return candidates.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            }
            catch { return null; }
        }

        // huella de la portada de Steam: cambia cuando Steam baja arte nuevo
        static string SteamCoverSig(string root, string id)
        {
            string p = SteamLocalCover(root, id);
            if (p == null) return null;
            try { return "s:" + Path.GetFileName(Path.GetDirectoryName(p)) + ":" + new FileInfo(p).Length; }
            catch { return null; }
        }

        // carátulas pequeñas que pusimos antes desde la caché de Steam: se cambian por la buena cuando se pueda.
        // Solo si el archivo es idéntico al de la caché (si pusiste tu propia imagen, no se toca).
        static bool UpgradeCover(string root, string id, string cover, string link)
        {
            try
            {
                long len = new FileInfo(cover).Length;
                // la poníamos justo antes de crear el enlace; una imagen tuya siempre es posterior
                double gap = File.Exists(link) ? (File.GetCreationTimeUtc(link) - File.GetCreationTimeUtc(cover)).TotalSeconds : -1;
                bool ours = gap >= 0 && gap < 60;
                string cache = Path.Combine(root, "appcache", "librarycache");
                var candidates = new List<string> { Path.Combine(cache, id + "_library_600x900.jpg") };
                string sub = Path.Combine(cache, id);
                if (Directory.Exists(sub)) candidates.AddRange(Directory.GetFiles(sub, "library_600x900*.jpg", SearchOption.AllDirectories));
                if (!ours && !candidates.Any(c => File.Exists(c) && new FileInfo(c).Length == len && File.ReadAllBytes(c).SequenceEqual(File.ReadAllBytes(cover)))) return false;
                int w;
                using (var fs = File.OpenRead(cover))
                using (var img = System.Drawing.Image.FromStream(fs, false, false)) w = img.Width;
                if (w >= 500) return false;
                string tmp = cover + ".nueva";
                string cdn = Environment.GetEnvironmentVariable("GAMEBAR_TEST_CDN");
                if (!upgradeTried.Add(id)) return false;   // una vez por sesión
                var urls = cdn != null ? new[] { cdn + "/" + id + "/library_600x900_2x.jpg", cdn + "/" + id + "/library_600x900.jpg" } : CoverUrls(id);
                foreach (var u in urls)
                {
                    if (!Download(u, tmp)) continue;
                    int nw;
                    using (var fs2 = File.OpenRead(tmp))
                    using (var im2 = System.Drawing.Image.FromStream(fs2, false, false)) nw = im2.Width;
                    if (nw <= w) { File.Delete(tmp); continue; }
                    File.Copy(tmp, cover, true); File.Delete(tmp);
                    Log.Write("Carátula mejorada: " + Path.GetFileName(cover) + " (" + nw + " px)");
                    return true;
                }
            }
            catch (Exception ex) { Log.Write("Carátula " + id + ": " + ex.Message); }
            return false;
        }

        static readonly HashSet<string> upgradeTried = new HashSet<string>();

        // la grande (600x900, "_2x") primero; la normal suele ser de 300x450
        static string[] CoverUrls(string id)
        {
            var l = new List<string>();
            foreach (var f in new[] { "library_600x900_2x.jpg", "library_600x900.jpg" })
            {
                l.Add("https://shared.steamstatic.com/store_item_assets/steam/apps/" + id + "/" + f);
                l.Add("https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/" + f);
            }
            return l.ToArray();
        }

        static bool Download(string url, string dest)
        {
            string part = dest + ".part";
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "GameBar/" + Updater.CurrentText;
                req.Timeout = 15000;
                req.ReadWriteTimeout = 30000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK) return false;
                    using (var src = resp.GetResponseStream())
                    using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write))
                        src.CopyTo(dst);
                }
                var fi = new FileInfo(part);
                bool ok = fi.Length > 4000;
                if (ok)
                    using (var fs = File.OpenRead(part))
                    {
                        int a = fs.ReadByte(), b = fs.ReadByte();
                        ok = (a == 0xFF && b == 0xD8) || (a == 0x89 && b == 0x50);   // es un JPG o PNG
                    }
                if (!ok) { File.Delete(part); return false; }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(part, dest);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Descarga " + url + ": " + ex.Message);
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                return false;
            }
        }

        // el .exe principal: el más grande de la carpeta del juego (sin instaladores ni reportes de fallos)
        static readonly Regex NotMain = new Regex(@"(unins|setup|install|redist|crash|report|helper|vc_?redist|dxsetup|ue4prereq|easyanticheat|battleye|be_service|launcherpatcher)", RegexOptions.IgnoreCase);

        static string MainExe(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return null;
                var exes = Directory.GetFiles(folder, "*.exe", SearchOption.TopDirectoryOnly).Where(f => !NotMain.IsMatch(Path.GetFileName(f))).ToList();
                if (exes.Count == 0)
                    foreach (var d in Directory.GetDirectories(folder).Take(12))
                        exes.AddRange(Directory.GetFiles(d, "*.exe", SearchOption.TopDirectoryOnly).Where(f => !NotMain.IsMatch(Path.GetFileName(f))));
                return exes.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
            }
            catch { return null; }
        }

        // ---------------- Epic Games ----------------
        // Launcher nuevo (2026, "eglv2"): %LOCALAPPDATA%\com.epicgames.eglv2
        //   installations.jsonl  -> una línea por cambio de cada instalación (la última manda)
        //   cache\prod\catalog-cache.json -> nombre y portadas (keyImages) de cada juego
        //   images\<md5>.jpg     -> las portadas que el launcher ya bajó (600x800)
        // Launcher antiguo: manifiestos *.item en ProgramData. Se leen los dos.

        public static string EglRoot()
        {
            string test = Environment.GetEnvironmentVariable("GAMEBAR_TEST_EGL");
            string p = test ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2");
            return File.Exists(Path.Combine(p, "installations.jsonl")) ? p : null;
        }

        static string EpicManifests()
        {
            string test = Environment.GetEnvironmentVariable("GAMEBAR_TEST_EPIC");
            string p = test ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            return Directory.Exists(p) ? p : null;
        }

        // null si no hay ningún launcher de Epic
        static List<Found> EpicGames()
        {
            string egl = EglRoot(), v1 = EpicManifests();
            if (egl == null && v1 == null) return null;
            var list = new List<Found>();
            if (egl != null) list.AddRange(EpicV2(egl));
            if (v1 != null)
                foreach (var f in EpicV1(v1))
                    if (!list.Any(x => x.Key.Equals(f.Key, StringComparison.OrdinalIgnoreCase))) list.Add(f);
            return list;
        }

        static string ReadShared(string p)
        {
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8))
                return r.ReadToEnd();
        }

        static List<Found> EpicV2(string root)
        {
            var list = new List<Found>();
            string text;
            try { text = ReadShared(Path.Combine(root, "installations.jsonl")); } catch { return list; }
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var last = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            var everComplete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in text.Split('\n'))
            {
                if (line.Trim().Length == 0) continue;
                Dictionary<string, object> d = null;
                try { d = js.DeserializeObject(line) as Dictionary<string, object>; } catch { }
                if (d == null) continue;
                string id = Str(d, "installationId");
                if (id.Length == 0) continue;                                      // cabecera
                if (!last.ContainsKey(id)) order.Add(id);
                last[id] = d;
                if (Str(d, "complete").Equals("True", StringComparison.OrdinalIgnoreCase)) everComplete.Add(id);
            }
            string catalog = null;
            foreach (var id in order)
            {
                var d = last[id];
                // desinstalado o a medio instalar por primera vez (mientras se actualiza sigue contando como instalado)
                if (Flag(d, "removed") || Flag(d, "deleted") || Flag(d, "uninstalled") || !everComplete.Contains(id)) continue;
                string plat = Str(d, "platform");
                if (plat.Length > 0 && !plat.Equals("Windows", StringComparison.OrdinalIgnoreCase)) continue;
                string dirG = Str(d, "dir"), le = Str(d, "launchExecutable"), ns = Str(d, "namespace"), item = Str(d, "itemId"), app = Str(d, "artifactId");
                if (app.Length == 0 || dirG.Length == 0 || !Directory.Exists(dirG)) continue;
                string exe = null;
                if (le.Length > 0)
                {
                    string p = Path.Combine(dirG, le.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                    if (!File.Exists(p)) continue;                                   // sin el juego en el disco no se añade
                    exe = p;
                }
                if (exe == null) exe = MainExe(dirG);

                var g = new Found { Key = "epic:" + app, Icon = exe };
                g.Url = ns.Length > 0 && item.Length > 0
                    ? "com.epicgames.launcher://apps/" + ns + "%3A" + item + "%3A" + app + "?action=launch&silent=true"
                    : "com.epicgames.launcher://apps/" + app + "?action=launch&silent=true";

                // nombre y portada del catálogo que guarda el launcher
                if (catalog == null) { try { catalog = ReadShared(Path.Combine(root, @"cache\prod\catalog-cache.json".Replace('\\', Path.DirectorySeparatorChar))); } catch { catalog = ""; } }
                var it = item.Length > 0 ? CatalogItem(catalog, item, js) : null;
                if (it != null)
                {
                    if (!IsGame(it)) continue;                                       // Unreal Engine y demás
                    g.Name = Str(it, "title");
                    PickCover(it, root, g);
                }
                if (string.IsNullOrEmpty(g.Name)) g.Name = Path.GetFileName(dirG.TrimEnd('\\', '/'));
                list.Add(g);
            }
            return list;
        }

        // saca solo el juego que interesa del catálogo (sin convertir los 600 KB enteros: menos memoria)
        static Dictionary<string, object> CatalogItem(string catalog, string itemId, JavaScriptSerializer js)
        {
            if (string.IsNullOrEmpty(catalog)) return null;
            var m = Regex.Match(catalog, "\"" + Regex.Escape(itemId) + "\"\\s*:\\s*\\{");
            if (!m.Success) return null;
            int start = m.Index + m.Length - 1, depth = 0;
            bool str = false;
            for (int i = start; i < catalog.Length; i++)
            {
                char c = catalog[i];
                if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0)
                {
                    try
                    {
                        var o = js.DeserializeObject(catalog.Substring(start, i - start + 1)) as Dictionary<string, object>;
                        object inner;
                        if (o != null && o.TryGetValue("item", out inner) && inner is Dictionary<string, object>) return (Dictionary<string, object>)inner;
                        return o;
                    }
                    catch { return null; }
                }
            }
            return null;
        }

        static bool IsGame(Dictionary<string, object> it)
        {
            object cats;
            if (!it.TryGetValue("categories", out cats) || !(cats is IEnumerable) || cats is string) return true;
            bool any = false;
            foreach (var c in (IEnumerable)cats)
            {
                var cd = c as Dictionary<string, object>;
                string path = cd != null ? Str(cd, "path") : c as string;
                if (string.IsNullOrEmpty(path)) continue;
                any = true;
                if (path.Equals("games", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return !any;
        }

        // la portada vertical: la misma que enseña la biblioteca de Epic
        static readonly string[] TallTypes = { "DieselGameBoxTall", "OfferImageTall", "CodeRedemption_340x440", "Thumbnail", "DieselStoreFrontTall" };

        static void PickCover(Dictionary<string, object> it, string root, Found g)
        {
            object ki;
            if (!it.TryGetValue("keyImages", out ki) || !(ki is IEnumerable)) return;
            var imgs = ((IEnumerable)ki).OfType<Dictionary<string, object>>().ToList();
            foreach (var t in TallTypes)
            {
                var im = imgs.FirstOrDefault(x => Str(x, "type").Equals(t, StringComparison.OrdinalIgnoreCase));
                if (im == null) continue;
                long w, h;
                long.TryParse(Str(im, "width"), out w); long.TryParse(Str(im, "height"), out h);
                if (w > 0 && h > 0 && h <= w) continue;                              // no es vertical
                string url = Str(im, "url"), md5 = Str(im, "md5");
                if (url.Length == 0) continue;
                g.CoverUrl = url;
                g.CoverId = "e:" + (md5.Length > 0 ? md5 : url);
                if (md5.Length > 0)
                {
                    string local = Path.Combine(Path.Combine(root, "images"), md5 + ".jpg");
                    if (File.Exists(local)) g.CoverLocal = local;
                }
                return;
            }
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
        }

        static bool Flag(Dictionary<string, object> d, string k) { return Str(d, k).Equals("True", StringComparison.OrdinalIgnoreCase); }

        static IEnumerable<Found> EpicV1(string dir)
        {
            string[] items;
            try { items = Directory.GetFiles(dir, "*.item"); } catch { yield break; }
            var js = new JavaScriptSerializer();
            foreach (var it in items)
            {
                Dictionary<string, object> d = null;
                try { d = js.DeserializeObject(File.ReadAllText(it)) as Dictionary<string, object>; } catch { }
                if (d == null) continue;
                Func<string, string> S = k => Str(d, k);
                if (S("bIsIncompleteInstall").Equals("True", StringComparison.OrdinalIgnoreCase)) continue;
                object cats;
                if (d.TryGetValue("AppCategories", out cats) && cats is IEnumerable && !(cats is string))
                {
                    bool game = false;
                    foreach (var c in (IEnumerable)cats) if (string.Equals(c as string, "games", StringComparison.OrdinalIgnoreCase)) game = true;
                    if (!game) continue;    // Unreal Engine, etc.
                }
                string app = S("AppName"), name = S("DisplayName"), ns = S("CatalogNamespace"), cid = S("CatalogItemId");
                if (app.Length == 0 || name.Length == 0) continue;
                string url = ns.Length > 0 && cid.Length > 0
                    ? "com.epicgames.launcher://apps/" + ns + "%3A" + cid + "%3A" + app + "?action=launch&silent=true"
                    : "com.epicgames.launcher://apps/" + app + "?action=launch&silent=true";
                string exe = null;
                string loc = S("InstallLocation"), le = S("LaunchExecutable");
                if (loc.Length > 0 && le.Length > 0)
                {
                    string p = Path.Combine(loc, le.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                    if (File.Exists(p)) exe = p;
                }
                if (exe == null && loc.Length > 0) exe = MainExe(loc);
                yield return new Found { Key = "epic:" + app, Name = name, Url = url, Icon = exe };
            }
        }

        // ---------------- Epic: horas jugadas (las cuenta el launcher nuevo) ----------------

        static Dictionary<string, long> epicTime;
        static string epicTimeKey;

        // segundos jugados por juego (clave: el nombre de app, p. ej. "Fortnite"); null si no hay datos
        public static Dictionary<string, long> EpicPlaytime()
        {
            string root = EglRoot();
            if (root == null) return null;
            string file = null;
            try
            {
                string acc = Path.Combine(Path.Combine(Path.Combine(root, "cache"), "prod"), "account");
                if (Directory.Exists(acc))
                    file = Directory.GetDirectories(acc).Select(d => Path.Combine(d, "playtime-cache.json"))
                        .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            }
            catch { }
            if (file == null) return null;
            string key = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;
            if (key == epicTimeKey && epicTime != null) return epicTime;
            var res = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Match m in Regex.Matches(ReadShared(file), "\"artifactId\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"totalTime\"\\s*:\\s*(\\d+)"))
                    res[m.Groups[1].Value] = long.Parse(m.Groups[2].Value);
            }
            catch { }
            epicTime = res; epicTimeKey = key;
            return res;
        }

        // ---------------- utilidades ----------------

        static string SafeName(string n)
        {
            n = (n ?? "").Replace("™", "").Replace("®", "").Replace("©", "");
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            n = Regex.Replace(n, @"\s+", " ").Trim().TrimEnd('.');
            return n.Length > 80 ? n.Substring(0, 80).Trim() : n;
        }

        static string ReadUrl(string file)
        {
            try
            {
                foreach (var l in File.ReadAllLines(file))
                    if (l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) return l.Substring(4).Trim();
            }
            catch { }
            return null;
        }

        static string NormalizeUrl(string u)
        {
            u = (u ?? "").Trim().ToLowerInvariant();
            var m = Regex.Match(u, @"steam://(?:rungameid|run)/(\d+)");
            if (m.Success) return "steam:" + m.Groups[1].Value;
            m = Regex.Match(u, @"com\.epicgames\.launcher://apps/(?:[^?]*%3a)?([^?%]+)");
            if (m.Success) return "epic:" + m.Groups[1].Value;
            return u;
        }

        // importados.txt: "clave|archivo" o "clave|archivo|huella de la portada|bytes de nuestra portada"
        static Dictionary<string, string> ReadImported(string dir, out Dictionary<string, string> covers)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            covers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string p = Path.Combine(dir, ImportedFile);
                if (File.Exists(p))
                    foreach (var l in File.ReadAllLines(p))
                    {
                        var parts = l.Split('|');
                        if (parts.Length < 2 || parts[0].Length == 0) continue;
                        d[parts[0]] = parts[1];
                        if (parts.Length >= 4) covers[parts[0]] = parts[2] + "|" + parts[3];
                    }
            }
            catch { }
            return d;
        }

        static void SaveImported(string dir, Dictionary<string, string> d, Dictionary<string, string> covers)
        {
            try
            {
                string p = Path.Combine(dir, ImportedFile), tmp = p + ".tmp";
                File.WriteAllLines(tmp, d.OrderBy(kv => kv.Key).Select(kv =>
                {
                    string c;
                    return kv.Key + "|" + kv.Value + (covers.TryGetValue(kv.Key, out c) && !string.IsNullOrEmpty(kv.Value) ? "|" + c : "");
                }).ToArray());
                if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
            }
            catch { }
        }

        static string ReadKey(string file, string prefix)
        {
            try
            {
                foreach (var l in File.ReadAllLines(file, Encoding.Default))
                    if (l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return l.Substring(prefix.Length).Trim();
            }
            catch { }
            return null;
        }
    }
}
