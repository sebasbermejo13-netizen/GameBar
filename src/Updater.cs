// Actualizaciones automáticas desde las "Releases" de GitHub.
// Mira la última release (etiqueta tipo v1.3.0); si es más nueva, descarga GameBar.exe al lado como
// GameBar.update.exe y la barra lo instala sola (cierra, reemplaza y se vuelve a abrir).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BarraJuegos
{
    static class Updater
    {
        // repositorio por defecto (se puede cambiar con "github=usuario/repositorio" en config.ini)
        public const string DefaultRepo = "sebasbermejo13-netizen/GameBar";

        public enum Result { NoRepo, UpToDate, Downloaded, Error }
        public static string LastError = "";

        static readonly object gate = new object();

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string CurrentText { get { var v = Current; return v.Major + "." + v.Minor + "." + v.Build; } }

        public static string Repo(Settings cfg)
        {
            return NormalizeRepo(cfg != null && !string.IsNullOrEmpty(cfg.Repo) ? cfg.Repo : DefaultRepo);
        }

        public static string NormalizeRepo(string r)
        {
            r = (r ?? "").Trim();
            // admite "usuario/repo" o el enlace completo
            int i = r.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) r = r.Substring(i + 11);
            r = r.Trim('/');
            if (r.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) r = r.Substring(0, r.Length - 4);
            var parts = r.Split('/');
            return parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0 ? parts[0] + "/" + parts[1] : "";
        }

        static Version ParseVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string s = tag.Trim().TrimStart('v', 'V');
            int end = 0;
            while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.')) end++;
            s = s.Substring(0, end).Trim('.');
            if (s.Length == 0) return null;
            if (s.IndexOf('.') < 0) s += ".0";
            Version v;
            return Version.TryParse(s, out v) ? Normalize(v) : null;
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
        }

        static HttpWebRequest Request(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "GameBar/" + CurrentText;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 60000;
            req.AllowAutoRedirect = true;
            return req;
        }

        // Comprueba y, si hay versión nueva, la deja descargada. Se llama en segundo plano.
        public static Result Check(string repo, out string newVersion)
        {
            newVersion = null;
            repo = NormalizeRepo(repo);
            if (string.IsNullOrEmpty(repo)) { LastError = L.T("Sin repositorio"); return Result.NoRepo; }
            lock (gate)
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                    string api = Environment.GetEnvironmentVariable("GAMEBAR_TEST_API") ?? "https://api.github.com";   // solo para pruebas
                    var req = Request(api + "/repos/" + repo + "/releases/latest");
                    req.Accept = "application/vnd.github+json";
                    string json;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream()))
                        json = sr.ReadToEnd();

                    var doc = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                    if (doc == null) { LastError = L.T("Respuesta no válida"); return Result.Error; }
                    object tagObj;
                    doc.TryGetValue("tag_name", out tagObj);
                    var latest = ParseVersion(tagObj as string);
                    if (latest == null) { LastError = L.T("La release no tiene versión (ej. v1.3.0)"); return Result.Error; }
                    newVersion = latest.Major + "." + latest.Minor + "." + latest.Build;
                    if (latest <= Normalize(Current)) return Result.UpToDate;

                    // el .exe adjunto a la release (preferimos GameBar.exe)
                    string url = null;
                    object assetsObj;
                    if (doc.TryGetValue("assets", out assetsObj) && assetsObj is IEnumerable)
                        foreach (var a in (IEnumerable)assetsObj)
                        {
                            var ad = a as Dictionary<string, object>;
                            if (ad == null) continue;
                            string name = ad.ContainsKey("name") ? ad["name"] as string : null;
                            string u = ad.ContainsKey("browser_download_url") ? ad["browser_download_url"] as string : null;
                            if (name == null || u == null || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                            if (url == null || name.Equals(Program.AppName + ".exe", StringComparison.OrdinalIgnoreCase)) url = u;
                        }
                    if (url == null) { LastError = L.T("La release no tiene ") + Program.AppName + L.T(".exe adjunto"); return Result.Error; }

                    string exe = Application.ExecutablePath;
                    string dir = Path.GetDirectoryName(exe);
                    string upd = Path.Combine(dir, Path.GetFileNameWithoutExtension(exe) + ".update.exe");
                    string part = upd + ".part";
                    if (File.Exists(upd)) return Result.Downloaded;   // ya está esperando a instalarse

                    using (var resp = (HttpWebResponse)Request(url).GetResponse())
                    using (var src = resp.GetResponseStream())
                    using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                        src.CopyTo(dst);

                    // comprobación básica: es un programa de Windows y tiene un tamaño razonable
                    var fi = new FileInfo(part);
                    bool ok = fi.Length > 100 * 1024;
                    if (ok)
                        using (var fs = File.OpenRead(part))
                            ok = fs.ReadByte() == 'M' && fs.ReadByte() == 'Z';
                    if (!ok) { try { File.Delete(part); } catch { } LastError = L.T("El archivo descargado no es válido"); return Result.Error; }

                    File.Move(part, upd);   // la barra lo ve y se actualiza sola
                    return Result.Downloaded;
                }
                catch (WebException ex)
                {
                    Log.Write("Actualización (" + repo + "): " + ex.Message);
                    var r = ex.Response as HttpWebResponse;
                    LastError = r != null && r.StatusCode == HttpStatusCode.NotFound
                        ? L.T("No hay releases en ") + repo + L.T(" (o el repositorio es privado)")
                        : L.T("Sin conexión con GitHub");
                    return Result.Error;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    return Result.Error;
                }
            }
        }
    }
}
