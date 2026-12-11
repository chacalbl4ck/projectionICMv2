// =====================================================================
// Projeção ICM v2.3 - Executável Desktop Autônomo (Servidor HTTP/SSE + UI Tray)
// =====================================================================
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Projeção ICM")]
[assembly: AssemblyDescription("Sistema de Projeção e Transmissão Litúrgica - Igreja Cristã Maranata")]
[assembly: AssemblyProduct("Projeção ICM HTML5")]
[assembly: AssemblyCompany("ICM - Leopoldina / MG")]
[assembly: AssemblyVersion("2.3.0.0")]
[assembly: AssemblyFileVersion("2.3.0.0")]

namespace ProjecaoICMDesktop
{
    public class ServerSettings
    {
        public int Port = 3000;
        public bool PinEnabled = true;
    }

    public static class ServerSettingsManager
    {
        private const string FileName = "server_settings.json";

        private static string GetAppDataPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProjecaoICM",
                FileName);
        }

        private static ServerSettings TryReadFile(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
                string raw = File.ReadAllText(filePath, Encoding.UTF8);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> dict = js.Deserialize<Dictionary<string, object>>(raw);
                if (dict == null) return null;
                ServerSettings s = new ServerSettings();
                if (dict.ContainsKey("port"))
                {
                    int p = Convert.ToInt32(dict["port"]);
                    if (p >= 1024 && p <= 65535) s.Port = p;
                }
                if (dict.ContainsKey("pinEnabled") && dict["pinEnabled"] is bool)
                {
                    s.PinEnabled = (bool)dict["pinEnabled"];
                }
                return s;
            }
            catch
            {
                return null;
            }
        }

        public static ServerSettings LoadSettings(string webRoot, bool includeAppData)
        {
            string localPath = !string.IsNullOrEmpty(webRoot) ? Path.Combine(webRoot, FileName) : null;
            string appDataPath = includeAppData ? GetAppDataPath() : null;

            bool hasLocal = !string.IsNullOrEmpty(localPath) && File.Exists(localPath);
            bool hasAppData = !string.IsNullOrEmpty(appDataPath) && File.Exists(appDataPath);

            string chosen = null;
            if (hasLocal && hasAppData)
            {
                chosen = (File.GetLastWriteTimeUtc(localPath) >= File.GetLastWriteTimeUtc(appDataPath)) ? localPath : appDataPath;
            }
            else if (hasLocal) chosen = localPath;
            else if (hasAppData) chosen = appDataPath;

            ServerSettings loaded = TryReadFile(chosen);
            return loaded ?? new ServerSettings();
        }

        public static void SaveSettings(string webRoot, int port, bool pinEnabled, bool saveToAppData)
        {
            int safePort = (port >= 1024 && port <= 65535) ? port : 3000;
            Dictionary<string, object> payload = new Dictionary<string, object>
            {
                { "port", safePort },
                { "pinEnabled", pinEnabled },
                { "updatedAt", DateTime.UtcNow.ToString("o") }
            };
            string json = new JavaScriptSerializer().Serialize(payload);

            if (!string.IsNullOrEmpty(webRoot))
            {
                try
                {
                    if (!Directory.Exists(webRoot)) Directory.CreateDirectory(webRoot);
                    File.WriteAllText(Path.Combine(webRoot, FileName), json, Encoding.UTF8);
                }
                catch { }
            }

            if (saveToAppData)
            {
                try
                {
                    string appPath = GetAppDataPath();
                    string dir = Path.GetDirectoryName(appPath);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(appPath, json, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    public class SystemFileLogger
    {
        private const int RetentionDays = 5;
        private readonly string _logPath;
        private readonly object _sync = new object();

        public SystemFileLogger(string baseDir)
        {
            string dir = string.IsNullOrEmpty(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : Path.GetFullPath(baseDir);
            _logPath = Path.Combine(dir, "projecao_icm_log.txt");
        }

        public string LogPath { get { return _logPath; } }

        private static string BuildHeader(DateTime utcNow)
        {
            return "# ===== PROJECAO ICM v2.3 - LOG DO SISTEMA =====\r\n" +
                   "# LOG_CREATED_AT=" + utcNow.ToString("o") + "\r\n" +
                   "# RECYCLE_DAYS=5\r\n";
        }

        public bool RecycleIfExpired()
        {
            lock (_sync)
            {
                try
                {
                    DateTime now = DateTime.UtcNow;
                    string dir = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    if (!File.Exists(_logPath))
                    {
                        File.WriteAllText(_logPath, BuildHeader(now), Encoding.UTF8);
                        return false;
                    }

                    DateTime createdAt = File.GetCreationTimeUtc(_logPath);
                    try
                    {
                        using (StreamReader sr = new StreamReader(_logPath, Encoding.UTF8))
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                string line = sr.ReadLine();
                                if (line == null) break;
                                if (line.StartsWith("# LOG_CREATED_AT=", StringComparison.Ordinal))
                                {
                                    DateTime parsed;
                                    if (DateTime.TryParse(line.Substring("# LOG_CREATED_AT=".Length).Trim(), null, System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
                                        createdAt = parsed.ToUniversalTime();
                                    break;
                                }
                            }
                        }
                    }
                    catch { }

                    if ((now - createdAt).TotalDays >= RetentionDays)
                    {
                        File.WriteAllText(_logPath, BuildHeader(now) + "[" + now.ToString("o") + "] [INFO] [LOGGER] Log reciclado automaticamente apos 5 dias.\r\n", Encoding.UTF8);
                        return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }
        }

        public void Write(string level, string category, string message, string details)
        {
            lock (_sync)
            {
                try
                {
                    RecycleIfExpired();
                    string lvl = string.IsNullOrEmpty(level) ? "INFO" : level.ToUpperInvariant();
                    string cat = string.IsNullOrEmpty(category) ? "SYSTEM" : category.ToUpperInvariant();
                    string msg = (message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    string det = string.IsNullOrEmpty(details) ? "" : (" | " + details.Replace("\r", " ").Replace("\n", " ").Trim());
                    string line = string.Format("[{0}] [{1}] [{2}] {3}{4}\r\n", DateTime.UtcNow.ToString("o"), lvl, cat, msg, det);
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
                catch { }
            }
        }

        public void Info(string category, string message, string details) { Write("INFO", category, message, details); }
        public void Warn(string category, string message, string details) { Write("WARN", category, message, details); }
        public void Error(string category, string message, string details) { Write("ERROR", category, message, details); }
    }

    public class UpdateCheckResult
    {
        public bool Ok;
        public bool UpdateAvailable;
        public string LocalSha;
        public string RemoteSha;
        public string CommitMessage;
        public string CommitDate;
        public string Error;
    }

    public class UpdateApplyResult
    {
        public bool Ok;
        public int UpdatedFiles;
        public string RemoteSha;
        public bool RequiresExeSwap;
        public string Error;
    }

    public static class SystemUpdater
    {
        public const string GithubOwner = "chacalbl4ck";
        public const string GithubRepo = "projectionICMv2";
        public const string GithubBranch = "main";

        // Token fino armazenado criptografado com AES-256-CBC (nunca em texto plano)
        private const string EmbeddedKeyB64 = "koWk4lwjWvDWOWPIMjFOQkqunPUoL6dW33jX855osQA=";
        private const string EmbeddedIvB64 = "uI8x2JtIh9sUYWDpsxJDwQ==";
        private const string EmbeddedTokenCipherB64 = "eX8zEOjP8rM1gaMKmgjhvc4k8OYPvMxNPeHTKk+GGWpvGIeNNWiB0xtR27LgBXPisKcO9S0pxqSw8lPVSzTyYXn6ashgAmz+F9gJQiKE9Iq/s+yUhiGT67cY3JFNiJL6";

        static SystemUpdater()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch { }
        }

        public static string DecryptEmbeddedToken()
        {
            byte[] key = Convert.FromBase64String(EmbeddedKeyB64);
            byte[] iv = Convert.FromBase64String(EmbeddedIvB64);
            byte[] cipher = Convert.FromBase64String(EmbeddedTokenCipherB64);
            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = key;
                aes.IV = iv;
                using (MemoryStream ms = new MemoryStream(cipher))
                using (CryptoStream cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Read))
                using (StreamReader sr = new StreamReader(cs, Encoding.UTF8))
                {
                    return sr.ReadToEnd().Trim();
                }
            }
        }

        public static bool IsPreservedRelativePath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return true;
            string norm = relPath.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrEmpty(norm) || norm.Contains("..")) return true;
            string lower = norm.ToLowerInvariant();
            if (lower == "data/data.json") return true;
            if (lower == "projecao_icm_log.txt") return true;
            if (lower == ".update_version.json") return true;
            if (lower == "server_settings.json") return true;
            if (lower == "updater_config.json") return true;
            if (lower == ".active_port" || lower == ".bundle_version") return true;
            if (lower.StartsWith(".git/", StringComparison.Ordinal) || lower == ".git") return true;
            return false;
        }

        private static byte[] HttpGetBytes(string url, string bearerToken, string acceptHeader)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "ProjecaoICM-Updater/2.3";
            req.Accept = string.IsNullOrEmpty(acceptHeader) ? "application/vnd.github+json" : acceptHeader;
            req.Timeout = 20000;
            req.AllowAutoRedirect = true;
            if (!string.IsNullOrEmpty(bearerToken))
            {
                req.Headers["Authorization"] = "Bearer " + bearerToken;
                req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream rs = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[32768];
                int n;
                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    ms.Write(buf, 0, n);
                return ms.ToArray();
            }
        }

        public static UpdateCheckResult CheckForUpdates(string webRoot)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            try
            {
                string token = DecryptEmbeddedToken();
                string url = string.Format("https://api.github.com/repos/{0}/{1}/commits/{2}", GithubOwner, GithubRepo, GithubBranch);
                byte[] raw = HttpGetBytes(url, token, "application/vnd.github+json");
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> commit = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(raw));

                string remoteSha = (commit != null && commit.ContainsKey("sha")) ? Convert.ToString(commit["sha"]) : "";
                string commitMsg = "";
                string commitDate = "";
                if (commit != null && commit.ContainsKey("commit") && commit["commit"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> cInfo = (Dictionary<string, object>)commit["commit"];
                    if (cInfo.ContainsKey("message")) commitMsg = Convert.ToString(cInfo["message"]) ?? "";
                    if (cInfo.ContainsKey("committer") && cInfo["committer"] is Dictionary<string, object>)
                    {
                        Dictionary<string, object> comm = (Dictionary<string, object>)cInfo["committer"];
                        if (comm.ContainsKey("date")) commitDate = Convert.ToString(comm["date"]) ?? "";
                    }
                }

                string localSha = "";
                try
                {
                    string metaFile = Path.Combine(webRoot, ".update_version.json");
                    if (File.Exists(metaFile))
                    {
                        Dictionary<string, object> meta = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(metaFile, Encoding.UTF8));
                        if (meta != null && meta.ContainsKey("sha")) localSha = Convert.ToString(meta["sha"]) ?? "";
                    }
                }
                catch { }

                res.Ok = true;
                res.LocalSha = localSha;
                res.RemoteSha = remoteSha;
                res.CommitMessage = commitMsg.Split('\n')[0].Trim();
                res.CommitDate = commitDate;
                res.UpdateAvailable = string.IsNullOrEmpty(localSha) || !string.Equals(localSha, remoteSha, StringComparison.OrdinalIgnoreCase);
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Error = ex.Message;
                return res;
            }
        }

        public static UpdateApplyResult DownloadAndApply(string webRoot, SystemFileLogger logger)
        {
            UpdateApplyResult res = new UpdateApplyResult();
            try
            {
                UpdateCheckResult check = CheckForUpdates(webRoot);
                if (!check.Ok)
                {
                    res.Error = check.Error;
                    return res;
                }

                string token = DecryptEmbeddedToken();
                string zipUrl = string.Format("https://api.github.com/repos/{0}/{1}/zipball/{2}", GithubOwner, GithubRepo, GithubBranch);
                byte[] zipBytes = HttpGetBytes(zipUrl, token, "application/vnd.github+json");

                string rootPrefix = Path.GetFullPath(webRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string selfExeName = Path.GetFileName(Application.ExecutablePath);
                int updatedCount = 0;
                bool swappedExe = false;

                using (MemoryStream ms = new MemoryStream(zipBytes))
                using (ZipArchive zip = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string full = entry.FullName.Replace('\\', '/');
                        int slash = full.IndexOf('/');
                        if (slash <= 0 || slash + 1 >= full.Length) continue;
                        string rel = full.Substring(slash + 1);
                        if (IsPreservedRelativePath(rel)) continue;

                        string destPath = Path.GetFullPath(Path.Combine(webRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                        if (!destPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) continue;

                        string parent = Path.GetDirectoryName(destPath);
                        if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);

                        bool isRunningExe = string.Equals(rel, selfExeName, StringComparison.OrdinalIgnoreCase);
                        string writeTarget = isRunningExe ? (destPath + ".new") : destPath;
                        try
                        {
                            entry.ExtractToFile(writeTarget, true);
                            updatedCount++;
                            if (isRunningExe) swappedExe = true;
                        }
                        catch (Exception ioEx)
                        {
                            if (logger != null) logger.Warn("UPDATER", "Falha ao gravar arquivo atualizado", rel + " -> " + ioEx.Message);
                        }
                    }
                }

                string metaJson = new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
                    { "sha", check.RemoteSha },
                    { "updatedAt", DateTime.UtcNow.ToString("o") }
                });
                File.WriteAllText(Path.Combine(webRoot, ".update_version.json"), metaJson, Encoding.UTF8);

                if (logger != null)
                {
                    logger.Info("UPDATER", "Atualizacao concluida a partir do GitHub", string.Format("arquivos={0}, sha={1}", updatedCount, check.RemoteSha));
                }

                res.Ok = true;
                res.UpdatedFiles = updatedCount;
                res.RemoteSha = check.RemoteSha;
                res.RequiresExeSwap = swappedExe;
                return res;
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Error("UPDATER", "Erro ao aplicar atualizacao do GitHub", ex.Message);
                res.Ok = false;
                res.Error = ex.Message;
                return res;
            }
        }

        public static void ScheduleRestart(string exePath, SystemFileLogger logger)
        {
            try
            {
                string dir = Path.GetDirectoryName(exePath);
                string newExe = exePath + ".new";
                string cmdArgs;
                if (File.Exists(newExe))
                {
                    cmdArgs = string.Format("/c ping 127.0.0.1 -n 3 > nul & move /y \"{0}\" \"{1}\" > nul & start \"\" \"{1}\"", newExe, exePath);
                }
                else
                {
                    cmdArgs = string.Format("/c ping 127.0.0.1 -n 3 > nul & start \"\" \"{0}\"", exePath);
                }
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                psi.WorkingDirectory = dir;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                if (logger != null) logger.Info("UPDATER", "Reinicio agendado apos atualizacao", exePath);
            }
            catch { }
        }
    }
    public class ParsedHttpRequest
    {
        public string Method;
        public string RawUrl;
        public string PathName;
        public Dictionary<string, string> Query;
        public Dictionary<string, string> Headers;
        public byte[] BodyBytes;
    }

    public class ProjectionHttpServer : IDisposable
    {
        private static readonly Dictionary<string, string> MimeTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".html", "text/html; charset=utf-8" },
            { ".js", "application/javascript; charset=utf-8" },
            { ".css", "text/css; charset=utf-8" },
            { ".json", "application/json; charset=utf-8" },
            { ".svg", "image/svg+xml" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".gif", "image/gif" },
            { ".webp", "image/webp" },
            { ".ico", "image/x-icon" },
            { ".woff", "font/woff" },
            { ".woff2", "font/woff2" },
            { ".ttf", "font/ttf" },
            { ".eot", "application/vnd.ms-fontobject" },
            { ".otf", "font/otf" },
            { ".mp4", "video/mp4" },
            { ".avi", "video/x-msvideo" }
        };

        private readonly string _rootDir;
        private readonly string _rootPrefix;
        private readonly SystemFileLogger _logger;
        private readonly object _sync = new object();
        private readonly List<Stream> _hostClients = new List<Stream>();
        private readonly List<Stream> _remoteClients = new List<Stream>();

        private Dictionary<string, object> _latestState;
        private Dictionary<string, object> _latestLibrary;
        private string _accessPin;
        private bool _pinEnabled;
        private bool _persistAppDataSettings = true;

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _port;

        public Action OnStatusChanged;

        public bool PersistAppDataSettings
        {
            get { return _persistAppDataSettings; }
            set { _persistAppDataSettings = value; }
        }

        public SystemFileLogger Logger { get { return _logger; } }

        public ProjectionHttpServer(string rootDir, string fixedPin, bool pinEnabled)
            : this(rootDir, fixedPin, pinEnabled, null)
        {
        }

        public ProjectionHttpServer(string rootDir, string fixedPin, bool pinEnabled, SystemFileLogger logger)
        {
            _rootDir = Path.GetFullPath(rootDir);
            _rootPrefix = _rootDir.EndsWith(Path.DirectorySeparatorChar.ToString())
                ? _rootDir
                : _rootDir + Path.DirectorySeparatorChar;
            _logger = logger ?? new SystemFileLogger(_rootDir);
            _pinEnabled = pinEnabled;
            _accessPin = string.IsNullOrEmpty(fixedPin) ? GeneratePin() : fixedPin;

            _latestState = new Dictionary<string, object>
            {
                { "activeSlide", 0 },
                { "totalSlides", 0 },
                { "isBlackout", false },
                { "isFrozen", false },
                { "telaoConnected", false },
                { "slides", new object[0] },
                { "queue", new object[0] },
                { "updatedAt", UnixNowMs() }
            };

            _latestLibrary = new Dictionary<string, object>
            {
                { "songs", new object[0] },
                { "warnings", new object[0] },
                { "media", new object[0] },
                { "updatedAt", UnixNowMs() }
            };
        }

        public int Port { get { return _port; } }

        public string Pin
        {
            get { lock (_sync) { return _accessPin; } }
        }

        public bool PinEnabled
        {
            get { lock (_sync) { return _pinEnabled; } }
        }

        public int RemotesCount
        {
            get { lock (_sync) { return _remoteClients.Count; } }
        }

        public bool HostConnected
        {
            get { lock (_sync) { return _hostClients.Count > 0; } }
        }

        public void RegeneratePin()
        {
            lock (_sync)
            {
                _accessPin = GeneratePin();
            }
            NotifyHostStatus();
            RaiseStatusChanged();
        }

        public void SetPinEnabled(bool enabled)
        {
            int curPort;
            lock (_sync)
            {
                _pinEnabled = enabled;
                curPort = _port > 0 ? _port : 3000;
            }
            ServerSettingsManager.SaveSettings(_rootDir, curPort, enabled, _persistAppDataSettings);
            if (_logger != null) _logger.Info("AUTH", "Estado do PIN Wi-Fi alterado pelo servidor", "pinEnabled=" + enabled);
            NotifyHostStatus();
            RaiseStatusChanged();
        }

        public bool RestartPort(int newPort, out string errorMsg)
        {
            errorMsg = null;
            if (newPort < 1024 || newPort > 65535)
            {
                errorMsg = "Porta inválida. Escolha um valor entre 1024 e 65535.";
                return false;
            }

            if (_running && _port == newPort)
            {
                ServerSettingsManager.SaveSettings(_rootDir, newPort, _pinEnabled, _persistAppDataSettings);
                return true;
            }

            int oldPort = _port > 0 ? _port : 3000;
            TcpListener testListener = null;
            try
            {
                // Testa disponibilidade da nova porta antes de interromper o servidor atual
                testListener = new TcpListener(IPAddress.Any, newPort);
                testListener.Start();
            }
            catch (Exception ex)
            {
                if (testListener != null) try { testListener.Stop(); } catch { }
                errorMsg = "Porta " + newPort + " indisponível: " + ex.Message;
                if (_logger != null) _logger.Warn("SERVER", "Falha ao alterar porta do servidor", errorMsg);
                return false;
            }

            try
            {
                Stop();
                Thread.Sleep(80);
                _listener = testListener;
                _port = newPort;
                _running = true;
                _acceptThread = new Thread(AcceptLoop);
                _acceptThread.IsBackground = true;
                _acceptThread.Start();

                ServerSettingsManager.SaveSettings(_rootDir, _port, _pinEnabled, _persistAppDataSettings);
                if (_logger != null) _logger.Info("SERVER", "Porta do servidor alterada com sucesso", string.Format("de {0} para {1}", oldPort, _port));
                NotifyHostStatus();
                RaiseStatusChanged();
                return true;
            }
            catch (Exception ex)
            {
                try { testListener.Stop(); } catch { }
                try { Start(oldPort); } catch { }
                errorMsg = "Erro ao reiniciar servidor na porta " + newPort + ": " + ex.Message;
                return false;
            }
        }

        private static string GeneratePin()
        {
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                byte[] b = new byte[4];
                rng.GetBytes(b);
                uint val = BitConverter.ToUInt32(b, 0) % 9000u + 1000u;
                return val.ToString();
            }
        }

        private static long UnixNowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 16 * 1024 * 1024;
            return js;
        }

        public static bool IsLoopbackAddress(string addr)
        {
            if (string.IsNullOrEmpty(addr)) return false;
            return addr == "127.0.0.1" || addr == "::1" || addr == "::ffff:127.0.0.1";
        }

        public static List<string> ObterIpsLocais()
        {
            List<string> valid = new List<string>();
            List<string> apipa = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        {
                            string ip = ua.Address.ToString();
                            if (ip.StartsWith("169.254.")) apipa.Add(ip);
                            else if (!valid.Contains(ip)) valid.Add(ip);
                        }
                    }
                }
            }
            catch { }
            return valid.Count > 0 ? valid : apipa;
        }

        public void Start(int preferredPort)
        {
            int maxPort = preferredPort + 10;
            for (int p = preferredPort; p <= maxPort; p++)
            {
                TcpListener candidate = null;
                try
                {
                    candidate = new TcpListener(IPAddress.Any, p);
                    candidate.Start();
                    _listener = candidate;
                    _port = p;
                    _running = true;
                    _acceptThread = new Thread(AcceptLoop);
                    _acceptThread.IsBackground = true;
                    _acceptThread.Start();
                    return;
                }
                catch (SocketException)
                {
                    if (candidate != null) try { candidate.Stop(); } catch { }
                    if (p == maxPort) throw;
                }
            }
        }

        public void Stop()
        {
            _running = false;
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
            }
            lock (_sync)
            {
                foreach (Stream s in _hostClients) try { s.Dispose(); } catch { }
                foreach (Stream s in _remoteClients) try { s.Dispose(); } catch { }
                _hostClients.Clear();
                _remoteClients.Clear();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void RaiseStatusChanged()
        {
            Action cb = OnStatusChanged;
            if (cb != null)
            {
                try { cb(); } catch { }
            }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { HandleTcpClient(client); });
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleTcpClient(TcpClient client)
        {
            string remoteAddr = "127.0.0.1";
            try
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 15000;
                IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
                if (ep != null) remoteAddr = ep.Address.ToString();
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    ProcessConnection(stream, remoteAddr, false);
                }
            }
            catch { }
        }

        public void ProcessConnection(Stream stream, string remoteAddr, bool skipSseBlockingLoop)
        {
            ParsedHttpRequest req = ReadHttpRequest(stream);
            if (req == null) return;

            bool isLocalHost = IsLoopbackAddress(remoteAddr);
            string pathName = req.PathName;

            if (pathName == "/api/info" && req.Method == "GET")
            {
                if (!isLocalHost)
                {
                    SendJson(stream, 403, new Dictionary<string, object> {
                        { "ok", false }, { "error", "Acesso permitido apenas no painel local." }
                    });
                    return;
                }
                lock (_sync)
                {
                    SendJson(stream, 200, new Dictionary<string, object> {
                        { "ok", true },
                        { "port", _port },
                        { "ips", ObterIpsLocais().ToArray() },
                        { "pin", _accessPin },
                        { "pinEnabled", _pinEnabled },
                        { "remotesCount", _remoteClients.Count },
                        { "hostConnected", _hostClients.Count > 0 }
                    });
                }
                return;
            }

            if (pathName == "/api/pin" && req.Method == "POST")
            {
                if (!isLocalHost)
                {
                    SendJson(stream, 403, new Dictionary<string, object> {
                        { "ok", false }, { "error", "Apenas o operador local pode alterar o PIN." }
                    });
                    return;
                }
                try
                {
                    JavaScriptSerializer js = CreateSerializer();
                    string rawJson = req.BodyBytes != null && req.BodyBytes.Length > 0 ? Encoding.UTF8.GetString(req.BodyBytes) : "{}";
                    Dictionary<string, object> body = js.Deserialize<Dictionary<string, object>>(rawJson) ?? new Dictionary<string, object>();
                    bool pinToggled = false;
                    bool newPinEnabled = _pinEnabled;
                    lock (_sync)
                    {
                        if (body.ContainsKey("pinEnabled") && body["pinEnabled"] is bool)
                        {
                            _pinEnabled = (bool)body["pinEnabled"];
                            newPinEnabled = _pinEnabled;
                            pinToggled = true;
                        }
                        object regObj;
                        bool regen = body.TryGetValue("regenerate", out regObj) && regObj is bool && (bool)regObj;
                        if (regen)
                        {
                            _accessPin = GeneratePin();
                        }
                        else if (body.ContainsKey("pin") && body["pin"] is string)
                        {
                            string candidatePin = ((string)body["pin"]).Trim();
                            if (Regex.IsMatch(candidatePin, @"^\d{4,6}$"))
                                _accessPin = candidatePin;
                        }
                    }
                    if (pinToggled)
                    {
                        ServerSettingsManager.SaveSettings(_rootDir, _port > 0 ? _port : 3000, newPinEnabled, _persistAppDataSettings);
                        if (_logger != null) _logger.Info("AUTH", "Estado do PIN Wi-Fi alterado via painel web", "pinEnabled=" + newPinEnabled);
                    }
                    NotifyHostStatus();
                    RaiseStatusChanged();
                    lock (_sync)
                    {
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", true }, { "pin", _accessPin }, { "pinEnabled", _pinEnabled }
                        });
                    }
                }
                catch
                {
                    SendJson(stream, 400, new Dictionary<string, object> {
                        { "ok", false }, { "error", "Dados inválidos." }
                    });
                }
                return;
            }

            if (pathName == "/api/log" && req.Method == "POST")
            {
                if (!isLocalHost && !IsRemoteAuthorized(req))
                {
                    SendJson(stream, 401, new Dictionary<string, object> {
                        { "ok", false }, { "pinRequired", true }
                    });
                    return;
                }
                try
                {
                    JavaScriptSerializer js = CreateSerializer();
                    string rawJson = req.BodyBytes != null && req.BodyBytes.Length > 0 ? Encoding.UTF8.GetString(req.BodyBytes) : "{}";
                    Dictionary<string, object> body = js.Deserialize<Dictionary<string, object>>(rawJson) ?? new Dictionary<string, object>();
                    string level = body.ContainsKey("level") ? Convert.ToString(body["level"]) : "INFO";
                    string category = body.ContainsKey("category") ? Convert.ToString(body["category"]) : "CLIENT";
                    string message = body.ContainsKey("message") ? Convert.ToString(body["message"]) : "";
                    string details = body.ContainsKey("details") ? Convert.ToString(body["details"]) : "";
                    if (_logger != null) _logger.Write(level, category, message, details);
                    SendJson(stream, 200, new Dictionary<string, object> { { "ok", true } });
                }
                catch
                {
                    SendJson(stream, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Log inválido." } });
                }
                return;
            }

            if (pathName == "/api/update/check" && req.Method == "GET")
            {
                if (!isLocalHost)
                {
                    SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "Acesso local obrigatório." } });
                    return;
                }
                UpdateCheckResult chk = SystemUpdater.CheckForUpdates(_rootDir);
                if (chk.Ok)
                {
                    SendJson(stream, 200, new Dictionary<string, object> {
                        { "ok", true },
                        { "updateAvailable", chk.UpdateAvailable },
                        { "localSha", chk.LocalSha ?? "" },
                        { "remoteSha", chk.RemoteSha ?? "" },
                        { "message", chk.CommitMessage ?? "" },
                        { "date", chk.CommitDate ?? "" }
                    });
                }
                else
                {
                    SendJson(stream, 500, new Dictionary<string, object> { { "ok", false }, { "error", chk.Error ?? "Falha ao checar atualizações." } });
                }
                return;
            }

            if (pathName == "/api/update/apply" && req.Method == "POST")
            {
                if (!isLocalHost)
                {
                    SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "Acesso local obrigatório." } });
                    return;
                }
                UpdateApplyResult appRes = SystemUpdater.DownloadAndApply(_rootDir, _logger);
                if (appRes.Ok)
                {
                    SendJson(stream, 200, new Dictionary<string, object> {
                        { "ok", true },
                        { "updatedFiles", appRes.UpdatedFiles },
                        { "sha", appRes.RemoteSha ?? "" },
                        { "requiresExeSwap", appRes.RequiresExeSwap }
                    });
                }
                else
                {
                    SendJson(stream, 500, new Dictionary<string, object> { { "ok", false }, { "error", appRes.Error ?? "Falha ao atualizar." } });
                }
                return;
            }

            if (pathName == "/api/remote-check" && req.Method == "GET")
            {
                if (!IsRemoteAuthorized(req))
                {
                    SendJson(stream, 401, new Dictionary<string, object> {
                        { "ok", false }, { "pinRequired", true }, { "error", "PIN incorreto." }
                    });
                    return;
                }
                lock (_sync)
                {
                    SendJson(stream, 200, new Dictionary<string, object> {
                        { "ok", true },
                        { "pinEnabled", _pinEnabled },
                        { "hostConnected", _hostClients.Count > 0 },
                        { "state", _latestState }
                    });
                }
                return;
            }

            if (pathName == "/api/events" && req.Method == "GET")
            {
                string role;
                if (!req.Query.TryGetValue("role", out role) || string.IsNullOrEmpty(role))
                    role = "remote";

                if (role == "host")
                {
                    if (!isLocalHost)
                    {
                        SendJson(stream, 403, new Dictionary<string, object> {
                            { "ok", false }, { "error", "Registro de host permitido apenas localmente." }
                        });
                        return;
                    }
                    WriteSseHeaders(stream);
                    lock (_sync) { _hostClients.Add(stream); }
                    NotifyHostStatus();
                    BroadcastRemotes("host_status", new Dictionary<string, object> { { "hostConnected", true } });
                    RaiseStatusChanged();

                    if (skipSseBlockingLoop) return;
                    try
                    {
                        RunSseKeepAliveLoop(stream);
                    }
                    finally
                    {
                        lock (_sync) { _hostClients.Remove(stream); }
                        bool anyHost;
                        lock (_sync) { anyHost = _hostClients.Count > 0; }
                        BroadcastRemotes("host_status", new Dictionary<string, object> { { "hostConnected", anyHost } });
                        RaiseStatusChanged();
                    }
                    return;
                }

                if (!IsRemoteAuthorized(req))
                {
                    SendJson(stream, 401, new Dictionary<string, object> {
                        { "ok", false }, { "pinRequired", true }, { "error", "PIN inválido ou ausente." }
                    });
                    return;
                }

                WriteSseHeaders(stream);
                Dictionary<string, object> snapCopy;
                bool hostUp;
                lock (_sync)
                {
                    _remoteClients.Add(stream);
                    snapCopy = _latestState;
                    hostUp = _hostClients.Count > 0;
                }
                SendSseEvent(stream, "state", snapCopy);
                SendSseEvent(stream, "host_status", new Dictionary<string, object> { { "hostConnected", hostUp } });
                NotifyHostStatus();
                RaiseStatusChanged();

                if (skipSseBlockingLoop) return;
                try
                {
                    RunSseKeepAliveLoop(stream);
                }
                finally
                {
                    lock (_sync) { _remoteClients.Remove(stream); }
                    NotifyHostStatus();
                    RaiseStatusChanged();
                }
                return;
            }

            if (pathName == "/api/state")
            {
                if (req.Method == "POST")
                {
                    if (!isLocalHost)
                    {
                        SendJson(stream, 403, new Dictionary<string, object> {
                            { "ok", false }, { "error", "Apenas o painel local publica estado." }
                        });
                        return;
                    }
                    try
                    {
                        JavaScriptSerializer js = CreateSerializer();
                        string rawJson = req.BodyBytes != null && req.BodyBytes.Length > 0 ? Encoding.UTF8.GetString(req.BodyBytes) : "{}";
                        Dictionary<string, object> body = js.Deserialize<Dictionary<string, object>>(rawJson) ?? new Dictionary<string, object>();
                        Dictionary<string, object> snapshot;
                        int remotes;
                        lock (_sync)
                        {
                            Dictionary<string, object> nextState = new Dictionary<string, object>(_latestState);
                            foreach (KeyValuePair<string, object> kv in body)
                            {
                                nextState[kv.Key] = kv.Value;
                            }
                            nextState["updatedAt"] = UnixNowMs();
                            _latestState = nextState;
                            snapshot = _latestState;
                            remotes = _remoteClients.Count;
                        }
                        BroadcastRemotes("state", snapshot);
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", true }, { "remotesCount", remotes } });
                    }
                    catch
                    {
                        SendJson(stream, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Estado inválido." } });
                    }
                    return;
                }
                if (req.Method == "GET")
                {
                    if (!isLocalHost && !IsRemoteAuthorized(req))
                    {
                        SendJson(stream, 401, new Dictionary<string, object> { { "ok", false }, { "pinRequired", true } });
                        return;
                    }
                    lock (_sync)
                    {
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", true }, { "hostConnected", _hostClients.Count > 0 }, { "state", _latestState }
                        });
                    }
                    return;
                }
            }

            if (pathName == "/api/library")
            {
                if (req.Method == "POST")
                {
                    if (!isLocalHost)
                    {
                        SendJson(stream, 403, new Dictionary<string, object> {
                            { "ok", false }, { "error", "Apenas o painel local atualiza acervo." }
                        });
                        return;
                    }
                    try
                    {
                        JavaScriptSerializer js = CreateSerializer();
                        string rawJson = req.BodyBytes != null && req.BodyBytes.Length > 0 ? Encoding.UTF8.GetString(req.BodyBytes) : "{}";
                        Dictionary<string, object> body = js.Deserialize<Dictionary<string, object>>(rawJson) ?? new Dictionary<string, object>();
                        long ts = UnixNowMs();
                        lock (_sync)
                        {
                            _latestLibrary = new Dictionary<string, object> {
                                { "songs", body.ContainsKey("songs") ? body["songs"] : new object[0] },
                                { "warnings", body.ContainsKey("warnings") ? body["warnings"] : new object[0] },
                                { "media", body.ContainsKey("media") ? body["media"] : new object[0] },
                                { "updatedAt", ts }
                            };
                        }
                        BroadcastRemotes("library_updated", new Dictionary<string, object> { { "updatedAt", ts } });
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", true } });
                    }
                    catch
                    {
                        SendJson(stream, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Acervo inválido." } });
                    }
                    return;
                }
                if (req.Method == "GET")
                {
                    if (!isLocalHost && !IsRemoteAuthorized(req))
                    {
                        SendJson(stream, 401, new Dictionary<string, object> { { "ok", false }, { "pinRequired", true } });
                        return;
                    }
                    lock (_sync)
                    {
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", true }, { "library", _latestLibrary } });
                    }
                    return;
                }
            }

            if (pathName == "/api/data" && req.Method == "POST")
            {
                if (!isLocalHost)
                {
                    SendJson(stream, 403, new Dictionary<string, object> {
                        { "ok", false }, { "error", "Apenas o painel local pode gravar data.json." }
                    });
                    return;
                }
                try
                {
                    if (req.BodyBytes == null || req.BodyBytes.Length == 0)
                    {
                        SendJson(stream, 400, new Dictionary<string, object> {
                            { "ok", false }, { "error", "Corpo da requisição vazio." }
                        });
                        return;
                    }
                    string rawJson = Encoding.UTF8.GetString(req.BodyBytes);
                    string dataFilePath = Path.Combine(_rootDir, "data", "data.json");
                    string dataDir = Path.GetDirectoryName(dataFilePath);
                    if (!Directory.Exists(dataDir))
                    {
                        Directory.CreateDirectory(dataDir);
                    }
                    File.WriteAllText(dataFilePath, rawJson, Encoding.UTF8);
                    SendJson(stream, 200, new Dictionary<string, object> {
                        { "ok", true }, { "message", "Arquivo data.json atualizado no disco com sucesso." }
                    });
                }
                catch (Exception ex)
                {
                    SendJson(stream, 500, new Dictionary<string, object> {
                        { "ok", false }, { "error", ex.Message }
                    });
                }
                return;
            }

            if (pathName == "/api/command" && req.Method == "POST")
            {
                if (!isLocalHost && !IsRemoteAuthorized(req))
                {
                    SendJson(stream, 401, new Dictionary<string, object> {
                        { "ok", false }, { "pinRequired", true }, { "error", "PIN inválido." }
                    });
                    return;
                }
                bool hasHost;
                lock (_sync) { hasHost = _hostClients.Count > 0; }
                if (!hasHost)
                {
                    SendJson(stream, 503, new Dictionary<string, object> {
                        { "ok", false }, { "error", "O painel principal (index.html) não está aberto no computador." }
                    });
                    return;
                }
                try
                {
                    JavaScriptSerializer js = CreateSerializer();
                    string rawJson = req.BodyBytes != null && req.BodyBytes.Length > 0 ? Encoding.UTF8.GetString(req.BodyBytes) : "{}";
                    Dictionary<string, object> body = js.Deserialize<Dictionary<string, object>>(rawJson);
                    if (body == null || !body.ContainsKey("type") || body["type"] == null || string.IsNullOrEmpty(body["type"].ToString()))
                    {
                        SendJson(stream, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Comando inválido." } });
                        return;
                    }
                    body["receivedAt"] = UnixNowMs();
                    BroadcastHosts("command", body);
                    SendJson(stream, 200, new Dictionary<string, object> { { "ok", true } });
                }
                catch
                {
                    SendJson(stream, 400, new Dictionary<string, object> { { "ok", false }, { "error", "JSON de comando inválido." } });
                }
                return;
            }

            if (req.Method == "GET" || req.Method == "HEAD")
            {
                ServeStaticFile(req, stream);
                return;
            }

            SendJson(stream, 405, new Dictionary<string, object> { { "ok", false }, { "error", "Method Not Allowed" } });
        }

        private bool IsRemoteAuthorized(ParsedHttpRequest req)
        {
            lock (_sync)
            {
                if (!_pinEnabled) return true;
                string provided = "";
                string hdr;
                if (req.Headers.TryGetValue("x-remote-pin", out hdr) && !string.IsNullOrEmpty(hdr))
                    provided = hdr.Trim();
                else if (req.Query.TryGetValue("pin", out hdr) && !string.IsNullOrEmpty(hdr))
                    provided = hdr.Trim();
                return provided.Length > 0 && provided == _accessPin;
            }
        }

        private void NotifyHostStatus()
        {
            Dictionary<string, object> payload;
            lock (_sync)
            {
                payload = new Dictionary<string, object> {
                    { "count", _remoteClients.Count },
                    { "pinEnabled", _pinEnabled },
                    { "pin", _accessPin }
                };
            }
            BroadcastHosts("remotes", payload);
        }

        private void BroadcastHosts(string eventName, object dataObj)
        {
            BroadcastToList(_hostClients, eventName, dataObj);
        }

        private void BroadcastRemotes(string eventName, object dataObj)
        {
            BroadcastToList(_remoteClients, eventName, dataObj);
        }

        private void BroadcastToList(List<Stream> targets, string eventName, object dataObj)
        {
            List<Stream> snapshot;
            lock (_sync) { snapshot = new List<Stream>(targets); }
            if (snapshot.Count == 0) return;

            byte[] frame = BuildSseFrame(eventName, dataObj);
            foreach (Stream s in snapshot)
            {
                try
                {
                    lock (s)
                    {
                        s.Write(frame, 0, frame.Length);
                        s.Flush();
                    }
                }
                catch
                {
                    lock (_sync) { targets.Remove(s); }
                }
            }
        }

        private void SendSseEvent(Stream s, string eventName, object dataObj)
        {
            byte[] frame = BuildSseFrame(eventName, dataObj);
            lock (s)
            {
                s.Write(frame, 0, frame.Length);
                s.Flush();
            }
        }

        private static byte[] BuildSseFrame(string eventName, object dataObj)
        {
            JavaScriptSerializer js = CreateSerializer();
            string frame = "event: " + eventName + "\ndata: " + js.Serialize(dataObj) + "\n\n";
            return Encoding.UTF8.GetBytes(frame);
        }

        private void RunSseKeepAliveLoop(Stream stream)
        {
            byte[] ping = Encoding.UTF8.GetBytes(": ping\n\n");
            while (_running)
            {
                Thread.Sleep(15000);
                if (!_running) break;
                try
                {
                    lock (stream)
                    {
                        stream.Write(ping, 0, ping.Length);
                        stream.Flush();
                    }
                }
                catch
                {
                    break;
                }
            }
        }

        private void ServeStaticFile(ParsedHttpRequest req, Stream stream)
        {
            string reqPath = req.PathName;
            if (string.IsNullOrEmpty(reqPath) || reqPath == "/") reqPath = "/index.html";
            if (string.Equals(reqPath, "/favicon.ico", StringComparison.OrdinalIgnoreCase)) reqPath = "/imagens/ProjecaoICM.ico";
            string relPath = reqPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);

            string resolved;
            try
            {
                resolved = Path.GetFullPath(Path.Combine(_rootDir, relPath));
            }
            catch
            {
                SendText(stream, 403, "Acesso negado");
                return;
            }

            if (!resolved.StartsWith(_rootPrefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(resolved, _rootDir, StringComparison.OrdinalIgnoreCase))
            {
                SendText(stream, 403, "Acesso negado");
                return;
            }

            string baseName = Path.GetFileName(resolved).ToLowerInvariant();
            string ext = Path.GetExtension(resolved).ToLowerInvariant();
            string relLower = resolved.Substring(_rootPrefix.Length).ToLowerInvariant();
            if (baseName.StartsWith(".") || relLower.StartsWith("desktop" + Path.DirectorySeparatorChar) || relLower.StartsWith(".git") ||
                baseName == "server.js" || baseName == "iniciar_com_wifi.bat" || baseName == "server_settings.json" ||
                baseName == "updater_config.json" || baseName == "projecao_icm_log.txt" || ext == ".exe" || ext == ".cs" || ext == ".ps1")
            {
                SendText(stream, 403, "Acesso restrito");
                return;
            }

            if (!File.Exists(resolved))
            {
                if (_logger != null) _logger.Warn("HTTP", "Arquivo estático não encontrado (404)", reqPath);
                SendText(stream, 404, "Arquivo não encontrado");
                return;
            }

            FileInfo fi = new FileInfo(resolved);
            string contentType;
            if (!MimeTypes.TryGetValue(ext, out contentType)) contentType = "application/octet-stream";

            string rangeHeader;
            if (req.Headers.TryGetValue("range", out rangeHeader) && !string.IsNullOrEmpty(rangeHeader))
            {
                Match m = Regex.Match(rangeHeader, @"bytes=(\d*)-(\d*)");
                if (m.Success && fi.Length > 0)
                {
                    long start = string.IsNullOrEmpty(m.Groups[1].Value) ? 0 : long.Parse(m.Groups[1].Value);
                    long end = string.IsNullOrEmpty(m.Groups[2].Value) ? fi.Length - 1 : Math.Min(fi.Length - 1, long.Parse(m.Groups[2].Value));
                    if (start <= end && start < fi.Length)
                    {
                        long len = (end - start) + 1;
                        string head = "HTTP/1.1 206 Partial Content\r\n" +
                            "Content-Range: bytes " + start + "-" + end + "/" + fi.Length + "\r\n" +
                            "Accept-Ranges: bytes\r\n" +
                            "Content-Length: " + len + "\r\n" +
                            "Content-Type: " + contentType + "\r\n" +
                            "Connection: close\r\n\r\n";
                        byte[] hb = Encoding.ASCII.GetBytes(head);
                        stream.Write(hb, 0, hb.Length);
                        if (req.Method != "HEAD")
                            CopyFileSlice(resolved, stream, start, len);
                        stream.Flush();
                        return;
                    }
                }
            }

            string okHead = "HTTP/1.1 200 OK\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + fi.Length + "\r\n" +
                "Accept-Ranges: bytes\r\n" +
                "Connection: close\r\n\r\n";
            byte[] okBytes = Encoding.ASCII.GetBytes(okHead);
            stream.Write(okBytes, 0, okBytes.Length);
            if (req.Method != "HEAD")
                CopyFileSlice(resolved, stream, 0, fi.Length);
            stream.Flush();
        }

        private static void CopyFileSlice(string filePath, Stream dest, long start, long count)
        {
            byte[] buf = new byte[65536];
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                fs.Seek(start, SeekOrigin.Begin);
                long remaining = count;
                while (remaining > 0)
                {
                    int toRead = (int)Math.Min(buf.Length, remaining);
                    int n = fs.Read(buf, 0, toRead);
                    if (n <= 0) break;
                    try
                    {
                        dest.Write(buf, 0, n);
                    }
                    catch
                    {
                        // Conexão encerrada pelo cliente prematuramente (ex: seek ou aba fechada)
                        break;
                    }
                    remaining -= n;
                }
            }
        }

        private static void WriteSseHeaders(Stream stream)
        {
            string head = "HTTP/1.1 200 OK\r\n" +
                "Content-Type: text/event-stream; charset=utf-8\r\n" +
                "Cache-Control: no-cache, no-transform\r\n" +
                "Connection: keep-alive\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(head);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static void SendJson(Stream stream, int code, object payload)
        {
            JavaScriptSerializer js = CreateSerializer();
            byte[] body = Encoding.UTF8.GetBytes(js.Serialize(payload));
            string head = "HTTP/1.1 " + code + " " + StatusText(code) + "\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Cache-Control: no-store\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(head);
            stream.Write(hb, 0, hb.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static void SendText(Stream stream, int code, string text)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            string head = "HTTP/1.1 " + code + " " + StatusText(code) + "\r\n" +
                "Content-Type: text/plain; charset=utf-8\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(head);
            stream.Write(hb, 0, hb.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        private static string StatusText(int code)
        {
            switch (code)
            {
                case 200: return "OK";
                case 206: return "Partial Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 503: return "Service Unavailable";
                default: return "OK";
            }
        }

        private static ParsedHttpRequest ReadHttpRequest(Stream stream)
        {
            using (MemoryStream headerBuf = new MemoryStream())
            {
                byte[] tmp = new byte[4096];
                int headerEnd = -1;

                while (headerBuf.Length < 65536)
                {
                    int n = stream.Read(tmp, 0, tmp.Length);
                    if (n <= 0) break;
                    headerBuf.Write(tmp, 0, n);
                    byte[] cur = headerBuf.GetBuffer();
                    int len = (int)headerBuf.Length;
                    for (int i = 0; i <= len - 4; i++)
                    {
                        if (cur[i] == 13 && cur[i + 1] == 10 && cur[i + 2] == 13 && cur[i + 3] == 10)
                        {
                            headerEnd = i;
                            break;
                        }
                    }
                    if (headerEnd >= 0) break;
                }

                if (headerEnd < 0) return null;

                byte[] all = headerBuf.ToArray();
                string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
                string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) return null;

                string[] parts = lines[0].Split(' ');
                if (parts.Length < 2) return null;

                ParsedHttpRequest req = new ParsedHttpRequest();
                req.Method = parts[0].Trim().ToUpperInvariant();
                req.RawUrl = parts[1].Trim();
                req.Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                req.Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 1; i < lines.Length; i++)
                {
                    int idx = lines[i].IndexOf(':');
                    if (idx > 0)
                    {
                        string hk = lines[i].Substring(0, idx).Trim();
                        string hv = lines[i].Substring(idx + 1).Trim();
                        req.Headers[hk] = hv;
                    }
                }

                int qIdx = req.RawUrl.IndexOf('?');
                string rawPath = qIdx >= 0 ? req.RawUrl.Substring(0, qIdx) : req.RawUrl;
                string rawQuery = qIdx >= 0 ? req.RawUrl.Substring(qIdx + 1) : "";
                try { req.PathName = Uri.UnescapeDataString(rawPath); }
                catch { req.PathName = rawPath; }

                if (!string.IsNullOrEmpty(rawQuery))
                {
                    string[] pairs = rawQuery.Split('&');
                    foreach (string pair in pairs)
                    {
                        if (string.IsNullOrEmpty(pair)) continue;
                        int eq = pair.IndexOf('=');
                        string k = eq >= 0 ? pair.Substring(0, eq) : pair;
                        string v = eq >= 0 ? pair.Substring(eq + 1) : "";
                        try
                        {
                            k = Uri.UnescapeDataString(k.Replace('+', ' '));
                            v = Uri.UnescapeDataString(v.Replace('+', ' '));
                        }
                        catch { }
                        req.Query[k] = v;
                    }
                }

                int contentLength = 0;
                string clStr;
                if (req.Headers.TryGetValue("content-length", out clStr))
                {
                    int.TryParse(clStr, out contentLength);
                }
                if (contentLength > 4 * 1024 * 1024) contentLength = 4 * 1024 * 1024;

                if (contentLength > 0)
                {
                    byte[] body = new byte[contentLength];
                    int bodyOffsetInAll = headerEnd + 4;
                    int already = Math.Min(contentLength, all.Length - bodyOffsetInAll);
                    if (already > 0)
                        Buffer.BlockCopy(all, bodyOffsetInAll, body, 0, already);

                    int readTotal = already;
                    while (readTotal < contentLength)
                    {
                        int n = stream.Read(body, readTotal, contentLength - readTotal);
                        if (n <= 0) break;
                        readTotal += n;
                    }
                    req.BodyBytes = body;
                }
                else
                {
                    req.BodyBytes = new byte[0];
                }

                return req;
            }
        }
    }

    public static class OfflineQrGenerator
    {
        private static readonly int[] Exp = new int[512];
        private static readonly int[] Log = new int[256];

        private class QrSpec
        {
            public int Size;
            public int Cap;
            public int DataBytes;
            public int EcBytes;
            public int Blocks;
            public int[] Align;
            public QrSpec(int size, int cap, int dataBytes, int ecBytes, int blocks, int[] align)
            {
                Size = size; Cap = cap; DataBytes = dataBytes; EcBytes = ecBytes; Blocks = blocks; Align = align;
            }
        }

        private static readonly QrSpec[] Specs = new QrSpec[]
        {
            null,
            new QrSpec(21, 17, 19, 7, 1, new int[0]),
            new QrSpec(25, 32, 34, 10, 1, new int[] { 6, 18 }),
            new QrSpec(29, 53, 55, 15, 1, new int[] { 6, 22 }),
            new QrSpec(33, 78, 80, 20, 1, new int[] { 6, 26 }),
            new QrSpec(37, 106, 108, 26, 1, new int[] { 6, 30 }),
            new QrSpec(41, 134, 136, 18, 2, new int[] { 6, 34 })
        };

        static OfflineQrGenerator()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                Exp[i] = x;
                Exp[i + 255] = x;
                Log[x] = i;
                x = (x << 1) ^ ((x & 128) != 0 ? 0x11d : 0);
            }
        }

        private static int GfMul(int a, int b)
        {
            if (a == 0 || b == 0) return 0;
            return Exp[Log[a] + Log[b]];
        }

        private static int[] RsGenPoly(int ecLen)
        {
            int[] poly = new int[] { 1 };
            for (int i = 0; i < ecLen; i++)
            {
                int[] next = new int[poly.Length + 1];
                int root = Exp[i];
                for (int j = 0; j < poly.Length; j++)
                {
                    next[j] ^= poly[j];
                    next[j + 1] ^= GfMul(poly[j], root);
                }
                poly = next;
            }
            return poly;
        }

        private static int[] RsRemainder(int[] data, int ecLen)
        {
            int[] gen = RsGenPoly(ecLen);
            int[] rem = new int[data.Length + ecLen];
            Array.Copy(data, rem, data.Length);
            for (int i = 0; i < data.Length; i++)
            {
                int factor = rem[i];
                if (factor != 0)
                {
                    for (int j = 0; j < gen.Length; j++)
                    {
                        rem[i + j] ^= GfMul(gen[j], factor);
                    }
                }
            }
            int[] ec = new int[ecLen];
            Array.Copy(rem, data.Length, ec, 0, ecLen);
            return ec;
        }

        private static int[] EncodeDataBits(string text, out QrSpec outSpec)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
            int ver = 1;
            while (ver < Specs.Length && utf8.Length > Specs[ver].Cap) ver++;
            if (ver >= Specs.Length) ver = Specs.Length - 1;
            QrSpec spec = Specs[ver];
            outSpec = spec;

            int payLen = Math.Min(utf8.Length, spec.capCompat());
            List<int> bits = new List<int>();
            PushBits(bits, 4, 4); // Modo Byte (0100)
            PushBits(bits, payLen, 8);
            for (int i = 0; i < payLen; i++) PushBits(bits, utf8[i], 8);

            int maxBits = spec.DataBytes * 8;
            int term = Math.Min(4, maxBits - bits.Count);
            PushBits(bits, 0, term);
            while (bits.Count % 8 != 0) bits.Add(0);

            List<int> codewords = new List<int>();
            for (int p = 0; p < bits.Count; p += 8)
            {
                int bv = 0;
                for (int q = 0; q < 8; q++) bv = (bv << 1) | bits[p + q];
                codewords.Add(bv);
            }
            int padIdx = 0;
            while (codewords.Count < spec.DataBytes)
            {
                codewords.Add((padIdx % 2 == 0) ? 0xec : 0x11);
                padIdx++;
            }

            int dataPerBlock = spec.DataBytes / spec.Blocks;
            List<int[]> dataBlocks = new List<int[]>();
            List<int[]> ecBlocks = new List<int[]>();
            int offset = 0;
            for (int b = 0; b < spec.Blocks; b++)
            {
                int[] blk = new int[dataPerBlock];
                codewords.CopyTo(offset, blk, 0, dataPerBlock);
                offset += dataPerBlock;
                dataBlocks.Add(blk);
                ecBlocks.Add(RsRemainder(blk, spec.EcBytes));
            }

            List<int> finalBytes = new List<int>();
            for (int cIdx = 0; cIdx < dataPerBlock; cIdx++)
                for (int bIdx = 0; bIdx < spec.Blocks; bIdx++) finalBytes.Add(dataBlocks[bIdx][cIdx]);
            for (int eIdx = 0; eIdx < spec.EcBytes; eIdx++)
                for (int bIdx = 0; bIdx < spec.Blocks; bIdx++) finalBytes.Add(ecBlocks[bIdx][eIdx]);

            List<int> finalBits = new List<int>(finalBytes.Count * 8);
            for (int f = 0; f < finalBytes.Count; f++)
                for (int bit = 7; bit >= 0; bit--) finalBits.Add((finalBytes[f] >> bit) & 1);
            return finalBits.ToArray();
        }

        private static void SetFunc(int[,] mat, bool[,] isFunc, int n, int r, int c, bool val)
        {
            if (r < 0 || r >= n || c < 0 || c >= n) return;
            mat[r, c] = val ? 1 : 0;
            isFunc[r, c] = true;
        }

        private static void DrawFinder(int[,] mat, bool[,] isFunc, int n, int top, int left)
        {
            for (int dr = -1; dr <= 7; dr++)
            {
                for (int dc = -1; dc <= 7; dc++)
                {
                    int rr = top + dr, cc = left + dc;
                    if (rr < 0 || rr >= n || cc < 0 || cc >= n) continue;
                    bool inBox = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
                    bool dark = inBox && (dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
                    SetFunc(mat, isFunc, n, rr, cc, dark);
                }
            }
        }

        private static void CreateBaseGrid(QrSpec spec, out int[,] mat, out bool[,] isFunc)
        {
            int n = spec.Size;
            mat = new int[n, n];
            isFunc = new bool[n, n];

            DrawFinder(mat, isFunc, n, 0, 0);
            DrawFinder(mat, isFunc, n, 0, n - 7);
            DrawFinder(mat, isFunc, n, n - 7, 0);

            if (spec.Align.Length >= 2)
            {
                int aPos = spec.Align[spec.Align.Length - 1];
                for (int dr = -2; dr <= 2; dr++)
                    for (int dc = -2; dc <= 2; dc++)
                        SetFunc(mat, isFunc, n, aPos + dr, aPos + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
            }

            for (int i = 8; i < n - 8; i++)
            {
                SetFunc(mat, isFunc, n, 6, i, i % 2 == 0);
                SetFunc(mat, isFunc, n, i, 6, i % 2 == 0);
            }

            SetFunc(mat, isFunc, n, n - 8, 8, true);
            for (int k = 0; k < 9; k++)
            {
                if (k != 6) { isFunc[8, k] = true; isFunc[k, 8] = true; }
            }
            for (int m = 0; m < 8; m++)
            {
                isFunc[8, n - 1 - m] = true;
                isFunc[n - 1 - m, 8] = true;
            }
        }

        private static int ComputeFormatBits(int maskIdx)
        {
            int data = (1 << 3) | maskIdx;
            int rem = data << 10;
            for (int i = 4; i >= 0; i--)
                if (((rem >> (i + 10)) & 1) != 0) rem ^= (0x537 << i);
            return ((data << 10) | rem) ^ 0x5412;
        }

        private static int[,] ApplyFormatAndMask(int n, int[,] baseMat, bool[,] isFunc, int[] bits, int maskIdx)
        {
            int[,] mat = (int[,])baseMat.Clone();
            int bitIdx = 0;
            for (int right = n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int step = 0; step < n; step++)
                {
                    bool upward = (((right + 1) & 2) == 0);
                    int r = upward ? (n - 1 - step) : step;
                    for (int cOff = 0; cOff < 2; cOff++)
                    {
                        int c = right - cOff;
                        if (!isFunc[r, c])
                        {
                            int rawBit = (bitIdx < bits.Length) ? bits[bitIdx++] : 0;
                            bool flip;
                            if (maskIdx == 0) flip = ((r + c) % 2 == 0);
                            else if (maskIdx == 1) flip = (r % 2 == 0);
                            else if (maskIdx == 2) flip = (c % 3 == 0);
                            else if (maskIdx == 3) flip = ((r + c) % 3 == 0);
                            else if (maskIdx == 4) flip = (((r / 2) + (c / 3)) % 2 == 0);
                            else if (maskIdx == 5) flip = (((r * c) % 2) + ((r * c) % 3) == 0);
                            else if (maskIdx == 6) flip = ((((r * c) % 2) + ((r * c) % 3)) % 2 == 0);
                            else flip = ((((r + c) % 2) + ((r * c) % 3)) % 2 == 0);
                            mat[r, c] = rawBit ^ (flip ? 1 : 0);
                        }
                    }
                }
            }

            int fmt = ComputeFormatBits(maskIdx);
            for (int i = 0; i <= 5; i++) mat[8, i] = (fmt >> (14 - i)) & 1;
            mat[8, 7] = (fmt >> 8) & 1;
            mat[8, 8] = (fmt >> 7) & 1;
            mat[7, 8] = (fmt >> 6) & 1;
            for (int j = 9; j <= 14; j++) mat[14 - j, 8] = (fmt >> (14 - j)) & 1;
            for (int b = 0; b < 8; b++) mat[8, n - 1 - b] = (fmt >> b) & 1;
            for (int b2 = 0; b2 < 7; b2++) mat[n - 1 - b2, 8] = (fmt >> (14 - b2)) & 1;
            mat[n - 8, 8] = 1;
            return mat;
        }

        private static int ScorePenalty(int n, int[,] mat)
        {
            int penalty = 0;
            for (int r = 0; r < n; r++)
            {
                int run = 1;
                for (int c = 1; c < n; c++)
                {
                    if (mat[r, c] == mat[r, c - 1]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                    else run = 1;
                }
            }
            for (int c = 0; c < n; c++)
            {
                int run = 1;
                for (int r = 1; r < n; r++)
                {
                    if (mat[r, c] == mat[r - 1, c]) { run++; if (run == 5) penalty += 3; else if (run > 5) penalty++; }
                    else run = 1;
                }
            }
            for (int r = 0; r < n - 1; r++)
                for (int c = 0; c < n - 1; c++)
                {
                    int sum = mat[r, c] + mat[r, c + 1] + mat[r + 1, c] + mat[r + 1, c + 1];
                    if (sum == 0 || sum == 4) penalty += 3;
                }
            return penalty;
        }

        public static int[,] GenerateMatrix(string text)
        {
            QrSpec spec;
            int[] bits = EncodeDataBits(text, out spec);
            int[,] baseMat;
            bool[,] isFunc;
            CreateBaseGrid(spec, out baseMat, out isFunc);
            int[,] bestMat = null;
            int bestScore = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                int[,] cand = ApplyFormatAndMask(spec.Size, baseMat, isFunc, bits, m);
                int s = ScorePenalty(spec.Size, cand);
                if (s < bestScore) { bestScore = s; bestMat = cand; }
            }
            return bestMat;
        }

        public static Bitmap RenderBitmap(string text, int targetSize)
        {
            int[,] mat = GenerateMatrix(text);
            int n = mat.GetLength(0);
            int quiet = 4;
            int totalMods = n + quiet * 2;
            int modSize = Math.Max(3, targetSize / totalMods);
            int realPx = totalMods * modSize;

            Bitmap bmp = new Bitmap(realPx, realPx, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                for (int r = 0; r < n; r++)
                {
                    for (int c = 0; c < n; c++)
                    {
                        if (mat[r, c] != 0)
                            g.FillRectangle(Brushes.Black, (c + quiet) * modSize, (r + quiet) * modSize, modSize, modSize);
                    }
                }
            }
            return bmp;
        }

        private static void PushBits(List<int> bits, int val, int len)
        {
            for (int b = len - 1; b >= 0; b--) bits.Add((val >> b) & 1);
        }

        private static int capCompat(this QrSpec spec) { return spec.Cap; }
    }

    public class MainForm : Form
    {
        private readonly ProjectionHttpServer _server;
        private readonly string _webRoot;
        private readonly IContainer _components = new Container();
        private readonly NotifyIcon _trayIcon;
        private readonly Label _lblStatus;
        private readonly Label _lblWifiCount;
        private readonly Label _lblPin;
        private readonly TextBox _txtPanelUrl;
        private readonly TextBox _txtWifiUrl;
        private readonly TextBox _txtObsUrl;
        private readonly Button _btnTogglePin;
        private readonly NumericUpDown _numPort;
        private readonly Button _btnApplyPort;
        private readonly PictureBox _picQr;
        private PictureBox _picLogo;
        private readonly ComboBox _cmbIps;
        private readonly Label _lblUpdateStatus;
        private readonly Button _btnCheckUpdate;
        private readonly Button _btnApplyUpdate;
        private string _currentWifiUrl;
        private string _lastQrUrl;
        private bool _updatingIps;
        private System.Windows.Forms.Timer _trayPromoteTimer;
        private int _trayPromoteAttempts;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern uint RegisterWindowMessage(string lpString);
        private static readonly uint WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

        public MainForm(ProjectionHttpServer server, string webRoot, Icon appIcon, Icon trayIconImg)
        {
            _server = server;
            _webRoot = webRoot;

            this.Text = "Projeção ICM v2.3";
            this.Icon = appIcon;
            this.ShowInTaskbar = true;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ClientSize = new Size(740, 492);
            this.BackColor = Color.FromArgb(14, 24, 48);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9.5f);

            // Cabeçalho com Logo Oficial da ICM + Controle de Porta HTTP
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 76;
            header.BackColor = Color.FromArgb(9, 18, 38);

            PictureBox picLogo = new PictureBox();
            _picLogo = picLogo;
            picLogo.Size = new Size(52, 52);
            picLogo.Location = new Point(16, 12);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            if (appIcon != null) picLogo.Image = appIcon.ToBitmap();

            Label lblTitle = new Label();
            lblTitle.Text = "Projeção ICM HTML5  v2.3";
            lblTitle.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(251, 191, 36);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(80, 14);

            _lblStatus = new Label();
            _lblStatus.Text = string.Format("● Servidor local ativo na porta {0}", _server.Port);
            _lblStatus.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _lblStatus.ForeColor = Color.FromArgb(52, 211, 153);
            _lblStatus.AutoSize = true;
            _lblStatus.Location = new Point(82, 42);

            Label lblPortCaption = new Label();
            lblPortCaption.Text = "Porta:";
            lblPortCaption.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblPortCaption.ForeColor = Color.FromArgb(203, 213, 225);
            lblPortCaption.AutoSize = true;
            lblPortCaption.Location = new Point(512, 27);

            _numPort = new NumericUpDown();
            _numPort.Minimum = 1024;
            _numPort.Maximum = 65535;
            _numPort.Value = (_server.Port >= 1024 && _server.Port <= 65535) ? _server.Port : 3000;
            _numPort.Location = new Point(558, 24);
            _numPort.Size = new Size(72, 26);
            _numPort.BackColor = Color.FromArgb(30, 41, 59);
            _numPort.ForeColor = Color.White;

            _btnApplyPort = MakeButton("Aplicar", 636, 23, 84, 28, Color.FromArgb(37, 99, 235));
            _btnApplyPort.Click += delegate { ApplyPortChange(); };

            header.Controls.AddRange(new Control[] { picLogo, lblTitle, _lblStatus, lblPortCaption, _numPort, _btnApplyPort });
            this.Controls.Add(header);

            // Área Principal
            int y = 92;
            Label l1 = MakeSectionLabel("Painel do Operador:", 18, y);
            _txtPanelUrl = MakeUrlBox(string.Format("http://localhost:{0}/index.html", _server.Port), 18, y + 22, 354);
            Button btnOpenPanel = MakeButton("Abrir Painel", 380, y + 20, 112, 28, Color.FromArgb(37, 99, 235));
            btnOpenPanel.Click += delegate { LaunchBrowser(_txtPanelUrl.Text); };
            this.Controls.AddRange(new Control[] { l1, _txtPanelUrl, btnOpenPanel });

            y += 64;
            Label l2 = MakeSectionLabel("Saída OBS Studio (Navegador 1920x1080):", 18, y);
            _txtObsUrl = MakeUrlBox(string.Format("http://localhost:{0}/obs.html", _server.Port), 18, y + 22, 354);
            Button btnCopyObs = MakeButton("Copiar OBS", 380, y + 20, 112, 28, Color.FromArgb(8, 145, 178));
            btnCopyObs.Click += delegate {
                Clipboard.SetText(_txtObsUrl.Text);
                btnCopyObs.Text = "Copiado!";
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 1500;
                t.Tick += delegate { btnCopyObs.Text = "Copiar OBS"; t.Stop(); t.Dispose(); };
                t.Start();
            };
            this.Controls.AddRange(new Control[] { l2, _txtObsUrl, btnCopyObs });

            y += 64;
            Label l3 = MakeSectionLabel("Controle Remoto pelo Celular (Wi-Fi):", 18, y);
            _txtWifiUrl = MakeUrlBox("", 18, y + 22, 354);
            Button btnCopyWifi = MakeButton("Copiar Link", 380, y + 20, 112, 28, Color.FromArgb(16, 185, 129));
            btnCopyWifi.Click += delegate {
                Clipboard.SetText(_txtWifiUrl.Text);
                btnCopyWifi.Text = "Copiado!";
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 1500;
                t.Tick += delegate { btnCopyWifi.Text = "Copiar Link"; t.Stop(); t.Dispose(); };
                t.Start();
            };
            this.Controls.AddRange(new Control[] { l3, _txtWifiUrl, btnCopyWifi });

            y += 64;
            Panel pinPanel = new Panel();
            pinPanel.Location = new Point(18, y);
            pinPanel.Size = new Size(474, 54);
            pinPanel.BackColor = Color.FromArgb(24, 38, 72);

            _lblPin = new Label();
            _lblPin.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            _lblPin.ForeColor = Color.FromArgb(251, 191, 36);
            _lblPin.AutoSize = true;
            _lblPin.Location = new Point(12, 7);

            _lblWifiCount = new Label();
            _lblWifiCount.Font = new Font("Segoe UI", 8.8f);
            _lblWifiCount.ForeColor = Color.FromArgb(203, 213, 225);
            _lblWifiCount.AutoSize = true;
            _lblWifiCount.Location = new Point(14, 31);

            Button btnNewPin = MakeButton("Novo PIN", 268, 12, 94, 30, Color.FromArgb(71, 85, 105));
            btnNewPin.Click += delegate { _server.RegeneratePin(); };

            _btnTogglePin = MakeButton("Desativar PIN", 368, 12, 96, 30, Color.FromArgb(71, 85, 105));
            _btnTogglePin.Click += delegate { _server.SetPinEnabled(!_server.PinEnabled); };

            pinPanel.Controls.AddRange(new Control[] { _lblPin, _lblWifiCount, btnNewPin, _btnTogglePin });
            this.Controls.Add(pinPanel);

            // Rodapé de ações
            y += 72;
            Button btnTelao = MakeButton("Abrir Telão", 18, y, 110, 36, Color.FromArgb(59, 130, 246));
            btnTelao.Click += delegate { LaunchBrowser(string.Format("http://localhost:{0}/view.html", _server.Port)); };

            Button btnFolder = MakeButton("Pasta Sistema", 136, y, 116, 36, Color.FromArgb(51, 65, 85));
            btnFolder.Click += delegate {
                try { Process.Start("explorer.exe", _webRoot); } catch { }
            };

            Button btnHideTray = MakeButton("Bandeja", 260, y, 112, 36, Color.FromArgb(71, 85, 105));
            btnHideTray.Click += delegate { HideToTray(); };

            Button btnClose = MakeButton("Encerrar", 380, y, 112, 36, Color.FromArgb(185, 28, 28));
            btnClose.Click += delegate { Application.Exit(); };

            this.Controls.AddRange(new Control[] { btnTelao, btnFolder, btnHideTray, btnClose });

            // Painel direito dedicado ao QR Code Wi-Fi (dimensões ajustadas para texto sem truncamento)
            Panel qrCard = new Panel();
            qrCard.Location = new Point(508, 86);
            qrCard.Size = new Size(214, 322);
            qrCard.BackColor = Color.FromArgb(24, 38, 72);

            Label lblQrTitle = new Label();
            lblQrTitle.Text = "QR Code Wi-Fi (Celular)";
            lblQrTitle.Location = new Point(0, 6);
            lblQrTitle.Size = new Size(214, 22);
            lblQrTitle.TextAlign = ContentAlignment.MiddleCenter;
            lblQrTitle.ForeColor = Color.FromArgb(251, 191, 36);
            lblQrTitle.Font = new Font("Segoe UI", 9.8f, FontStyle.Bold);

            Panel qrWrap = new Panel();
            qrWrap.Location = new Point(12, 30);
            qrWrap.Size = new Size(190, 190);
            qrWrap.BackColor = Color.White;

            _picQr = new PictureBox();
            _picQr.Dock = DockStyle.Fill;
            _picQr.SizeMode = PictureBoxSizeMode.CenterImage;
            _picQr.BackColor = Color.White;
            qrWrap.Controls.Add(_picQr);

            _cmbIps = new ComboBox();
            _cmbIps.Location = new Point(12, 226);
            _cmbIps.Size = new Size(190, 26);
            _cmbIps.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbIps.BackColor = Color.FromArgb(30, 41, 59);
            _cmbIps.ForeColor = Color.White;
            _cmbIps.FlatStyle = FlatStyle.Flat;
            _cmbIps.SelectedIndexChanged += delegate {
                if (!_updatingIps) RefreshStatusUi();
            };

            Label lblQrHint = new Label();
            lblQrHint.Text = "Conecte o celular na mesma rede Wi-Fi e aponte a câmera para controlar.";
            lblQrHint.Location = new Point(8, 256);
            lblQrHint.Size = new Size(198, 56);
            lblQrHint.TextAlign = ContentAlignment.TopCenter;
            lblQrHint.ForeColor = Color.FromArgb(203, 213, 225);
            lblQrHint.Font = new Font("Segoe UI", 8.0f);

            qrCard.Controls.AddRange(new Control[] { lblQrTitle, qrWrap, _cmbIps, lblQrHint });
            this.Controls.Add(qrCard);

            // Painel inferior exclusivo de Atualização do Servidor (GitHub)
            Panel updatePanel = new Panel();
            updatePanel.Location = new Point(18, 418);
            updatePanel.Size = new Size(704, 58);
            updatePanel.BackColor = Color.FromArgb(24, 38, 72);

            _lblUpdateStatus = new Label();
            _lblUpdateStatus.Text = "Atualização GitHub (chacalbl4ck/projectionICMv2) — data.json preservado";
            _lblUpdateStatus.Location = new Point(12, 8);
            _lblUpdateStatus.Size = new Size(424, 42);
            _lblUpdateStatus.ForeColor = Color.FromArgb(203, 213, 225);
            _lblUpdateStatus.Font = new Font("Segoe UI", 8.5f);
            _lblUpdateStatus.TextAlign = ContentAlignment.MiddleLeft;

            _btnCheckUpdate = MakeButton("Checar Atualização", 442, 13, 134, 32, Color.FromArgb(14, 116, 144));
            _btnCheckUpdate.Click += delegate { RunCheckUpdateAsync(); };

            _btnApplyUpdate = MakeButton("Atualizar & Reiniciar", 582, 13, 112, 32, Color.FromArgb(21, 128, 61));
            _btnApplyUpdate.Click += delegate { RunApplyUpdateAsync(); };

            updatePanel.Controls.AddRange(new Control[] { _lblUpdateStatus, _btnCheckUpdate, _btnApplyUpdate });
            this.Controls.Add(updatePanel);

            // Ícone na bandeja do sistema (System Tray) vinculado a Container + TaskbarCreated
            Icon safeTrayIcon = trayIconImg ?? appIcon ?? SystemIcons.Application;
            _trayIcon = new NotifyIcon(_components);
            _trayIcon.Icon = safeTrayIcon;
            _trayIcon.Text = string.Format("Projeção ICM v2.3 (Porta {0})", _server.Port);

            ContextMenuStrip menu = new ContextMenuStrip(_components);
            menu.Items.Add("Abrir Painel de Controle", null, delegate { LaunchBrowser(_txtPanelUrl.Text); });
            menu.Items.Add("Abrir Telão", null, delegate { LaunchBrowser(string.Format("http://localhost:{0}/view.html", _server.Port)); });
            menu.Items.Add("Checar Atualização (GitHub)", null, delegate { RestoreWindow(); RunCheckUpdateAsync(); });
            menu.Items.Add("Mostrar Janela do Servidor", null, delegate { RestoreWindow(); });
            menu.Items.Add("Ocultar na Bandeja", null, delegate { HideToTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Encerrar Projeção ICM", null, delegate { Application.Exit(); });
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate { RestoreWindow(); };
            _trayIcon.MouseClick += delegate(object sender, MouseEventArgs me) {
                if (me.Button == MouseButtons.Left) RestoreWindow();
            };

            _server.OnStatusChanged = delegate {
                if (!this.IsDisposed && this.IsHandleCreated)
                {
                    try { this.BeginInvoke((MethodInvoker)RefreshStatusUi); } catch { }
                }
            };

            this.Shown += delegate {
                try
                {
                    // Promove previamente no Windows 11 caso já exista registro sem preferência IsPromoted
                    bool newlyPromoted = false;
                    bool foundEntry = TryPromoteTrayIconOnWin11(out newlyPromoted);
                    _trayIcon.Visible = true;
                    if (!foundEntry) StartTrayPromotionCheck();
                }
                catch { }
            };

            this.FormClosing += delegate {
                if (_trayPromoteTimer != null)
                {
                    _trayPromoteTimer.Stop();
                    _trayPromoteTimer.Dispose();
                    _trayPromoteTimer = null;
                }
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                if (_picQr != null && _picQr.Image != null)
                {
                    _picQr.Image.Dispose();
                    _picQr.Image = null;
                }
                if (_picLogo != null && _picLogo.Image != null)
                {
                    _picLogo.Image.Dispose();
                    _picLogo.Image = null;
                }
                _components.Dispose();
                _server.Stop();
            };

            RefreshStatusUi();
        }

        private void StartTrayPromotionCheck()
        {
            if (_trayPromoteTimer != null) return;
            _trayPromoteAttempts = 0;
            _trayPromoteTimer = new System.Windows.Forms.Timer(_components);
            _trayPromoteTimer.Interval = 500;
            _trayPromoteTimer.Tick += delegate {
                _trayPromoteAttempts++;
                bool newlyPromoted = false;
                bool resolved = TryPromoteTrayIconOnWin11(out newlyPromoted);
                if (newlyPromoted && _trayIcon != null)
                {
                    try
                    {
                        _trayIcon.Visible = false;
                        _trayIcon.Visible = true;
                    }
                    catch { }
                }
                if ((resolved || _trayPromoteAttempts >= 8) && _trayPromoteTimer != null)
                {
                    _trayPromoteTimer.Stop();
                    _trayPromoteTimer.Dispose();
                    _trayPromoteTimer = null;
                }
            };
            _trayPromoteTimer.Start();
        }

        public static bool IsOwnNotifyIconEntry(string entryExePath, string entryTooltip, string selfExePath)
        {
            if (string.IsNullOrEmpty(entryExePath) || string.IsNullOrEmpty(selfExePath)) return false;
            string cleanEntry = entryExePath.Trim();
            string cleanSelf = Path.GetFullPath(selfExePath);

            try
            {
                if (Path.IsPathRooted(cleanEntry) && !cleanEntry.StartsWith("{", StringComparison.Ordinal))
                {
                    if (string.Equals(Path.GetFullPath(cleanEntry), cleanSelf, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }

            string exeFileName = Path.GetFileName(cleanSelf);
            if (!string.IsNullOrEmpty(exeFileName) &&
                cleanEntry.EndsWith("\\" + exeFileName, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(entryTooltip) &&
                entryTooltip.StartsWith("Projeção ICM", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        public static bool TryPromoteTrayIconOnWin11(out bool newlyPromoted)
        {
            newlyPromoted = false;
            bool foundAny = false;
            try
            {
                string selfExe = Application.ExecutablePath;
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", false))
                {
                    if (root == null) return true; // Windows 10 ou anterior
                    string[] names = root.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        using (RegistryKey subRead = root.OpenSubKey(names[i], false))
                        {
                            if (subRead == null) continue;
                            string exePath = subRead.GetValue("ExecutablePath") as string;
                            string tip = subRead.GetValue("InitialTooltip") as string;
                            if (!IsOwnNotifyIconEntry(exePath, tip, selfExe)) continue;

                            foundAny = true;
                            if (subRead.GetValue("IsPromoted") == null)
                            {
                                using (RegistryKey subWrite = root.OpenSubKey(names[i], true))
                                {
                                    if (subWrite != null && subWrite.GetValue("IsPromoted") == null)
                                    {
                                        subWrite.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                                        newlyPromoted = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return foundAny;
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_TASKBARCREATED != 0 && m.Msg == (int)WM_TASKBARCREATED && _trayIcon != null)
            {
                try
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Visible = true;
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        private void HideToTray()
        {
            bool newlyPromoted = false;
            TryPromoteTrayIconOnWin11(out newlyPromoted);
            if (!_trayIcon.Visible || newlyPromoted)
            {
                try
                {
                    if (newlyPromoted) _trayIcon.Visible = false;
                    _trayIcon.Visible = true;
                }
                catch { }
            }
            this.Hide();
            try
            {
                _trayIcon.ShowBalloonTip(3000, "Projeção ICM v2.3", "Servidor ativo na bandeja do sistema (próximo ao relógio ou em ^).", ToolTipIcon.Info);
            }
            catch { }
        }

        public void RestoreWindow()
        {
            this.Show();
            this.ShowInTaskbar = true;
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }

        public void RefreshStatusUi()
        {
            List<string> ips = ProjectionHttpServer.ObterIpsLocais();
            if (ips.Count == 0) ips.Add("127.0.0.1");

            string prevIp = (_cmbIps.SelectedItem != null) ? _cmbIps.SelectedItem.ToString() : "";
            bool listChanged = _cmbIps.Items.Count != ips.Count;
            if (!listChanged)
            {
                for (int i = 0; i < ips.Count; i++)
                {
                    if (!string.Equals(_cmbIps.Items[i].ToString(), ips[i], StringComparison.Ordinal))
                    {
                        listChanged = true;
                        break;
                    }
                }
            }
            if (listChanged)
            {
                _updatingIps = true;
                _cmbIps.Items.Clear();
                foreach (string ip in ips) _cmbIps.Items.Add(ip);
                int selIdx = !string.IsNullOrEmpty(prevIp) ? ips.IndexOf(prevIp) : 0;
                _cmbIps.SelectedIndex = selIdx >= 0 ? selIdx : 0;
                _updatingIps = false;
            }

            string ipHost = (_cmbIps.SelectedItem != null) ? _cmbIps.SelectedItem.ToString() : ips[0];
            bool pinOn = _server.PinEnabled;
            string pin = _server.Pin;
            _currentWifiUrl = pinOn
                ? string.Format("http://{0}:{1}/controle.html?pin={2}", ipHost, _server.Port, pin)
                : string.Format("http://{0}:{1}/controle.html", ipHost, _server.Port);
            _txtWifiUrl.Text = _currentWifiUrl;

            if (!string.Equals(_lastQrUrl, _currentWifiUrl, StringComparison.Ordinal))
            {
                _lastQrUrl = _currentWifiUrl;
                Image oldImg = _picQr.Image;
                _picQr.Image = OfflineQrGenerator.RenderBitmap(_currentWifiUrl, 186);
                if (oldImg != null) oldImg.Dispose();
            }

            _lblPin.Text = pinOn ? ("PIN Wi-Fi: " + pin) : "PIN Wi-Fi: Desativado";
            _btnTogglePin.Text = pinOn ? "Desativar PIN" : "Ativar PIN";
            _lblStatus.Text = string.Format("● Servidor local ativo na porta {0}", _server.Port);
            _txtPanelUrl.Text = string.Format("http://localhost:{0}/index.html", _server.Port);
            _txtObsUrl.Text = string.Format("http://localhost:{0}/obs.html", _server.Port);
            if (_trayIcon != null) _trayIcon.Text = string.Format("Projeção ICM v2.3 (Porta {0})", _server.Port);
            if (_numPort != null && _numPort.Value != _server.Port && _server.Port >= 1024 && _server.Port <= 65535)
                _numPort.Value = _server.Port;
            int count = _server.RemotesCount;
            string mobileTxt = count == 0 ? "Nenhum celular conectado" : (count == 1 ? "1 celular conectado" : count + " celulares conectados");
            string hostTxt = _server.HostConnected ? "Painel conectado" : "Aguardando painel";
            _lblWifiCount.Text = string.Format("{0} • {1}", mobileTxt, hostTxt);
        }

        private void ApplyPortChange()
        {
            int targetPort = (int)_numPort.Value;
            string errMsg;
            if (_server.RestartPort(targetPort, out errMsg))
            {
                try
                {
                    string portFile = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ProjecaoICM",
                        ".active_port");
                    Directory.CreateDirectory(Path.GetDirectoryName(portFile));
                    File.WriteAllText(portFile, _server.Port.ToString());
                }
                catch { }
                RefreshStatusUi();
                MessageBox.Show(
                    string.Format("Porta do servidor alterada e salva com sucesso para {0}.\nO endereço agora é http://localhost:{0}/index.html", _server.Port),
                    "Porta Alterada",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(errMsg ?? "Não foi possível alterar a porta.", "Projeção ICM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_server.Port >= 1024 && _server.Port <= 65535) _numPort.Value = _server.Port;
            }
        }

        private void RunCheckUpdateAsync()
        {
            _btnCheckUpdate.Enabled = false;
            _btnApplyUpdate.Enabled = false;
            _lblUpdateStatus.ForeColor = Color.FromArgb(251, 191, 36);
            _lblUpdateStatus.Text = "Verificando atualizações no GitHub...";

            ThreadPool.QueueUserWorkItem(delegate {
                UpdateCheckResult chk = SystemUpdater.CheckForUpdates(_webRoot);
                if (this.IsDisposed || !this.IsHandleCreated) return;
                try
                {
                    this.BeginInvoke((MethodInvoker)delegate {
                        _btnCheckUpdate.Enabled = true;
                        _btnApplyUpdate.Enabled = true;
                        if (!chk.Ok)
                        {
                            _lblUpdateStatus.ForeColor = Color.FromArgb(248, 113, 113);
                            _lblUpdateStatus.Text = "Erro ao checar GitHub: " + chk.Error;
                        }
                        else if (chk.UpdateAvailable)
                        {
                            _lblUpdateStatus.ForeColor = Color.FromArgb(52, 211, 153);
                            string shortSha = !string.IsNullOrEmpty(chk.RemoteSha) && chk.RemoteSha.Length >= 7 ? chk.RemoteSha.Substring(0, 7) : chk.RemoteSha;
                            _lblUpdateStatus.Text = string.Format("Nova versão disponível ({0}): {1}", shortSha, chk.CommitMessage);
                        }
                        else
                        {
                            _lblUpdateStatus.ForeColor = Color.FromArgb(148, 163, 184);
                            _lblUpdateStatus.Text = "Sistema já está atualizado na última versão do repositório.";
                        }
                    });
                }
                catch { }
            });
        }

        private void RunApplyUpdateAsync()
        {
            DialogResult confirm = MessageBox.Show(
                "Deseja baixar os arquivos mais recentes de chacalbl4ck/projectionICMv2 e reiniciar o sistema?\n\nSeu acervo (data/data.json), configurações e logs serão preservados.",
                "Atualizar Sistema",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            _btnCheckUpdate.Enabled = false;
            _btnApplyUpdate.Enabled = false;
            _lblUpdateStatus.ForeColor = Color.FromArgb(251, 191, 36);
            _lblUpdateStatus.Text = "Baixando atualização e substituindo arquivos (preservando data.json)...";

            ThreadPool.QueueUserWorkItem(delegate {
                UpdateApplyResult appRes = SystemUpdater.DownloadAndApply(_webRoot, _server.Logger);
                if (this.IsDisposed || !this.IsHandleCreated) return;
                try
                {
                    this.BeginInvoke((MethodInvoker)delegate {
                        if (appRes.Ok)
                        {
                            _lblUpdateStatus.ForeColor = Color.FromArgb(52, 211, 153);
                            _lblUpdateStatus.Text = string.Format("Atualizado ({0} arquivos). Reiniciando servidor...", appRes.UpdatedFiles);
                            SystemUpdater.ScheduleRestart(Application.ExecutablePath, _server.Logger);
                            Application.Exit();
                        }
                        else
                        {
                            _btnCheckUpdate.Enabled = true;
                            _btnApplyUpdate.Enabled = true;
                            _lblUpdateStatus.ForeColor = Color.FromArgb(248, 113, 113);
                            _lblUpdateStatus.Text = "Erro na atualização: " + appRes.Error;
                        }
                    });
                }
                catch { }
            });
        }

        private static Label MakeSectionLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(203, 213, 225);
            l.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            return l;
        }

        private static TextBox MakeUrlBox(string text, int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Text = text;
            tb.Location = new Point(x, y);
            tb.Width = w;
            tb.ReadOnly = true;
            tb.BackColor = Color.FromArgb(30, 41, 59);
            tb.ForeColor = Color.White;
            tb.BorderStyle = BorderStyle.FixedSingle;
            return tb;
        }

        private static Button MakeButton(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = bg;
            b.ForeColor = Color.White;
            b.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            return b;
        }

        public static void LaunchBrowser(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }
    }

    static class Program
    {
        private const string BundleVersion = "2.3";

        [STAThread]
        static int Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--self-test")
                {
                    return RunSelfTest();
                }
            }

            const string restoreEventName = "ProjecaoICM_v22_RestoreWindow_Event";
            bool createdNew;
            string portFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProjecaoICM",
                ".active_port");
            using (Mutex singleInstance = new Mutex(true, "ProjecaoICM_v22_DesktopApp_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(restoreEventName))
                            ev.Set();
                    }
                    catch { }

                    int activePort = 3000;
                    try
                    {
                        if (File.Exists(portFile))
                            int.TryParse(File.ReadAllText(portFile).Trim(), out activePort);
                    }
                    catch { }
                    if (activePort <= 0) activePort = 3000;
                    MainForm.LaunchBrowser(string.Format("http://localhost:{0}/index.html", activePort));
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string webRoot = ResolveWebRoot();
                SystemFileLogger sysLogger = new SystemFileLogger(webRoot);
                sysLogger.RecycleIfExpired();

                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs te) {
                    sysLogger.Error("UI_EXCEPTION", "Exceção não tratada na interface Windows Forms", te.Exception != null ? te.Exception.ToString() : "");
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs ue) {
                    sysLogger.Error("DOMAIN_EXCEPTION", "Exceção fatal no AppDomain", ue.ExceptionObject != null ? ue.ExceptionObject.ToString() : "");
                };

                ServerSettings settings = ServerSettingsManager.LoadSettings(webRoot, true);
                ProjectionHttpServer server = new ProjectionHttpServer(webRoot, null, settings.PinEnabled, sysLogger);
                try
                {
                    server.Start(settings.Port);
                    sysLogger.Info("SERVER", "Servidor desktop v2.3 iniciado", string.Format("porta={0}, pinEnabled={1}, webRoot={2}", server.Port, settings.PinEnabled, webRoot));
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
                        File.WriteAllText(portFile, server.Port.ToString());
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    sysLogger.Error("SERVER", "Falha crítica ao iniciar servidor HTTP", ex.Message);
                    MessageBox.Show(
                        "Não foi possível iniciar o servidor local na porta " + settings.Port + ".\n\nDetalhe: " + ex.Message,
                        "Projeção ICM",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 1;
                }

                Icon appIcon = LoadEmbeddedAppIcon(new Size(48, 48));
                Size traySize = (SystemInformation.SmallIconSize.Width >= 32) ? SystemInformation.SmallIconSize : new Size(32, 32);
                Icon trayIconImg = LoadEmbeddedAppIcon(traySize);

                MainForm form = new MainForm(server, webRoot, appIcon, trayIconImg);
                // Abre automaticamente o painel no navegador padrão (o qual abrirá o Telão automaticamente)
                form.Shown += delegate {
                    MainForm.LaunchBrowser(string.Format("http://localhost:{0}/index.html", server.Port));
                };

                using (EventWaitHandle restoreEv = new EventWaitHandle(false, EventResetMode.AutoReset, restoreEventName))
                {
                    RegisteredWaitHandle waitReg = ThreadPool.RegisterWaitForSingleObject(
                        restoreEv,
                        delegate {
                            if (!form.IsDisposed && form.IsHandleCreated)
                            {
                                try { form.BeginInvoke((MethodInvoker)form.RestoreWindow); } catch { }
                            }
                        },
                        null,
                        -1,
                        false);
                    try
                    {
                        Application.Run(form);
                    }
                    finally
                    {
                        try { waitReg.Unregister(null); } catch { }
                    }
                }
                try { if (File.Exists(portFile)) File.Delete(portFile); } catch { }
                GC.KeepAlive(appIcon);
                GC.KeepAlive(trayIconImg);
                GC.KeepAlive(singleInstance);
                return 0;
            }
        }

        public static Icon LoadEmbeddedAppIcon(Size desiredSize)
        {
            try
            {
                using (Stream icoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app_icon.ico"))
                {
                    if (icoStream != null)
                    {
                        return new Icon(icoStream, desiredSize);
                    }
                }
            }
            catch { }

            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null) return assoc;
            }
            catch { }

            return SystemIcons.Application;
        }

        public static string ResolveWebRoot()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(exeDir, "index.html")) &&
                File.Exists(Path.Combine(exeDir, "view.html")) &&
                File.Exists(Path.Combine(exeDir, "data", "data.json")))
            {
                return exeDir;
            }

            string appDataRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProjecaoICM",
                "app");
            ExtractEmbeddedBundle(appDataRoot);
            return appDataRoot;
        }

        public static void ExtractEmbeddedBundle(string targetDir)
        {
            string stampFile = Path.Combine(targetDir, ".bundle_version");
            if (File.Exists(stampFile) &&
                File.ReadAllText(stampFile).Trim() == BundleVersion &&
                File.Exists(Path.Combine(targetDir, "index.html")))
            {
                return;
            }

            if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

            using (Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app_bundle.zip"))
            {
                if (resStream == null)
                    throw new InvalidOperationException("Recurso embutido app_bundle.zip não encontrado no executável.");

                using (ZipArchive zip = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    string targetPrefix = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                        if (!destPath.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase)) continue;

                        string parent = Path.GetDirectoryName(destPath);
                        if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);

                        // Preserva alterações locais do usuário em data.json se já existirem no computador
                        if (entry.FullName.Replace('\\', '/').Equals("data/data.json", StringComparison.OrdinalIgnoreCase) && File.Exists(destPath))
                            continue;

                        entry.ExtractToFile(destPath, true);
                    }
                }
            }

            File.WriteAllText(stampFile, BundleVersion);
        }

        // =====================================================================
        // Suíte de auto-verificação em processo (EXE --self-test)
        // =====================================================================
        private static string DispatchMockHttp(ProjectionHttpServer srv, string method, string url, string remoteIp, Dictionary<string, string> headers, string body, bool isSse)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(method).Append(" ").Append(url).Append(" HTTP/1.1\r\n");
            sb.Append("Host: localhost:3000\r\n");
            if (headers != null)
            {
                foreach (KeyValuePair<string, string> kv in headers)
                    sb.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
            }
            byte[] bodyBytes = string.IsNullOrEmpty(body) ? new byte[0] : Encoding.UTF8.GetBytes(body);
            if (bodyBytes.Length > 0)
                sb.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            sb.Append("\r\n");

            byte[] headBytes = Encoding.ASCII.GetBytes(sb.ToString());
            MemoryStream reqStream = new MemoryStream();
            reqStream.Write(headBytes, 0, headBytes.Length);
            if (bodyBytes.Length > 0) reqStream.Write(bodyBytes, 0, bodyBytes.Length);
            reqStream.Position = 0;

            DualMockStream dual = new DualMockStream(reqStream);
            srv.ProcessConnection(dual, remoteIp, isSse);
            return Encoding.UTF8.GetString(dual.WrittenBytes);
        }

        private class DualMockStream : Stream
        {
            private readonly MemoryStream _read;
            private readonly MemoryStream _write = new MemoryStream();
            public DualMockStream(MemoryStream readStream) { _read = readStream; }
            public byte[] WrittenBytes { get { return _write.ToArray(); } }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { return _read.Length; } }
            public override long Position { get { return _read.Position; } set { _read.Position = value; } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) { return _read.Read(buffer, offset, count); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { _write.Write(buffer, offset, count); }
        }

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new Exception("SELF-TEST ASSERT FAILED: " + msg);
        }

        private static int RunSelfTest()
        {
            try
            {
                Console.WriteLine("1) Verificando ícone Win32 e recurso app_icon.ico embutido no EXE...");
                Icon ico = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                AssertTrue(ico != null && ico.Width > 0 && ico.Height > 0, "Icone Win32 não encontrado no EXE");
                Icon traySmall = LoadEmbeddedAppIcon(SystemInformation.SmallIconSize);
                AssertTrue(traySmall != null && traySmall.Width > 0 && traySmall.Height > 0, "app_icon.ico SmallIconSize inválido");
                Icon trayCrisp = LoadEmbeddedAppIcon(new Size(32, 32));
                AssertTrue(trayCrisp != null && trayCrisp.Width == 32 && trayCrisp.Height == 32, "app_icon.ico 32x32 inválido");
                Icon winLarge = LoadEmbeddedAppIcon(new Size(48, 48));
                AssertTrue(winLarge != null && winLarge.Width == 48 && winLarge.Height == 48, "app_icon.ico 48x48 inválido");
                AssertTrue(MainForm.IsOwnNotifyIconEntry(@"C:\Apps\ProjecaoICM.exe", "Outro", @"C:\Apps\ProjecaoICM.exe"), "IsOwnNotifyIconEntry exact failed");
                AssertTrue(MainForm.IsOwnNotifyIconEntry(@"{6D809377}\ProjecaoICM\ProjecaoICM.exe", "Projeção ICM v2.3", @"C:\Apps\ProjecaoICM.exe"), "IsOwnNotifyIconEntry knownfolder failed");
                AssertTrue(!MainForm.IsOwnNotifyIconEntry(@"C:\Apps\AnyDesk.exe", "Projeção ICM v2.3", @"C:\Apps\ProjecaoICM.exe"), "IsOwnNotifyIconEntry false positive");
                Console.WriteLine("   PASS: Icones embutidos OK (Tray=" + trayCrisp.Width + "x" + trayCrisp.Height + ", Win=" + winLarge.Width + "x" + winLarge.Height + ")");

                Console.WriteLine("2) Verificando recurso app_bundle.zip e extração portátil...");
                string tempRoot = Path.Combine(Path.GetTempPath(), "projecao_icm_selftest_" + Guid.NewGuid().ToString("N"));
                try
                {
                    ExtractEmbeddedBundle(tempRoot);
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "index.html")), "index.html ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "view.html")), "view.html ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "obs.html")), "obs.html ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "controle.html")), "controle.html ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "data", "data.json")), "data/data.json ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "bible", "acf.js")), "bible/acf.js ausente no bundle");
                    AssertTrue(File.Exists(Path.Combine(tempRoot, "imagens", "ProjecaoICM.ico")), "ProjecaoICM.ico ausente no bundle");

                    Console.WriteLine("   PASS: Bundle completo extraído e validado.");

                    Console.WriteLine("3) Testando servidor HTTP/SSE embutido em processo...");
                    using (ProjectionHttpServer srv = new ProjectionHttpServer(tempRoot, "4242", true))
                    {
                        string r1 = DispatchMockHttp(srv, "GET", "/api/info", "192.168.1.50", null, null, false);
                        AssertTrue(r1.StartsWith("HTTP/1.1 403"), "/api/info remoto deveria retornar 403");

                        string r2 = DispatchMockHttp(srv, "GET", "/api/info", "127.0.0.1", null, null, false);
                        AssertTrue(r2.StartsWith("HTTP/1.1 200") && r2.Contains("\"pin\":\"4242\""), "/api/info local invalido");

                        string r3 = DispatchMockHttp(srv, "GET", "/api/remote-check?pin=0000", "192.168.1.50", null, null, false);
                        AssertTrue(r3.StartsWith("HTTP/1.1 401"), "PIN errado deveria retornar 401");

                        string r4 = DispatchMockHttp(srv, "GET", "/api/remote-check?pin=4242", "192.168.1.50", null, null, false);
                        AssertTrue(r4.StartsWith("HTTP/1.1 200") && r4.Contains("\"ok\":true"), "PIN valido deveria retornar 200");

                        string rBlock1 = DispatchMockHttp(srv, "GET", "/server.js", "127.0.0.1", null, null, false);
                        AssertTrue(rBlock1.StartsWith("HTTP/1.1 403"), "server.js deveria estar bloqueado");

                        string rBlock2 = DispatchMockHttp(srv, "GET", "/../win.ini", "127.0.0.1", null, null, false);
                        AssertTrue(rBlock2.StartsWith("HTTP/1.1 403"), "Path traversal deveria estar bloqueado");

                        string rControle = DispatchMockHttp(srv, "GET", "/controle.html", "192.168.1.50", null, null, false);
                        AssertTrue(rControle.StartsWith("HTTP/1.1 200") && rControle.Contains("Controle ICM"), "controle.html falhou");

                        Dictionary<string, string> rangeHdr = new Dictionary<string, string> { { "Range", "bytes=0-31" } };
                        string rRange = DispatchMockHttp(srv, "GET", "/imagens/chaves-bis.png", "127.0.0.1", rangeHdr, null, false);
                        AssertTrue(rRange.StartsWith("HTTP/1.1 206") && rRange.Contains("Content-Range: bytes 0-31/"), "Range 206 falhou");

                        string rNoHost = DispatchMockHttp(srv, "POST", "/api/command", "192.168.1.50",
                            new Dictionary<string, string> { { "x-remote-pin", "4242" } }, "{\"type\":\"NEXT_SLIDE\"}", false);
                        AssertTrue(rNoHost.StartsWith("HTTP/1.1 503"), "Sem host deveria retornar 503");

                        // Conecta SSE Host + Remote e testa state/command/library/pin
                        string hostSseResp = DispatchMockHttp(srv, "GET", "/api/events?role=host", "127.0.0.1", null, null, true);
                        AssertTrue(hostSseResp.Contains("text/event-stream") && hostSseResp.Contains("event: remotes"), "SSE host falhou");

                        string remoteSseResp = DispatchMockHttp(srv, "GET", "/api/events?role=remote&pin=4242", "192.168.1.50", null, null, true);
                        AssertTrue(remoteSseResp.Contains("text/event-stream") && remoteSseResp.Contains("event: state"), "SSE remote falhou");

                        string rPostState = DispatchMockHttp(srv, "POST", "/api/state", "127.0.0.1", null, "{\"activeSlide\":4}", false);
                        AssertTrue(rPostState.StartsWith("HTTP/1.1 200"), "POST /api/state falhou");

                        string rCmd = DispatchMockHttp(srv, "POST", "/api/command", "192.168.1.50",
                            new Dictionary<string, string> { { "x-remote-pin", "4242" } }, "{\"type\":\"NEXT_SLIDE\"}", false);
                        AssertTrue(rCmd.StartsWith("HTTP/1.1 200"), "POST /api/command falhou");

                        string rLib = DispatchMockHttp(srv, "POST", "/api/library", "127.0.0.1", null, "{\"songs\":[{\"title\":\"Hino 1\"}]}", false);
                        AssertTrue(rLib.StartsWith("HTTP/1.1 200"), "POST /api/library falhou");
                        string rLibGet = DispatchMockHttp(srv, "GET", "/api/library?pin=4242", "192.168.1.50", null, null, false);
                        AssertTrue(rLibGet.StartsWith("HTTP/1.1 200") && rLibGet.Contains("Hino 1"), "GET /api/library falhou");

                        string rDataPost = DispatchMockHttp(srv, "POST", "/api/data", "127.0.0.1", null, "[{\"name\":\"Louvores Teste\",\"songs\":[]}]", false);
                        AssertTrue(rDataPost.StartsWith("HTTP/1.1 200"), "POST /api/data falhou");
                        AssertTrue(File.Exists(Path.Combine(tempRoot, "data", "data.json")), "Arquivo data.json deveria existir apos POST /api/data");

                        string rPin = DispatchMockHttp(srv, "POST", "/api/pin", "127.0.0.1", null, "{\"pin\":\"9191\",\"pinEnabled\":true}", false);
                        AssertTrue(rPin.StartsWith("HTTP/1.1 200") && rPin.Contains("9191"), "POST /api/pin falhou");
                        string rOld = DispatchMockHttp(srv, "GET", "/api/remote-check?pin=4242", "192.168.1.50", null, null, false);
                        AssertTrue(rOld.StartsWith("HTTP/1.1 401"), "PIN antigo deveria falhar");
                        string rNew = DispatchMockHttp(srv, "GET", "/api/remote-check?pin=9191", "192.168.1.50", null, null, false);
                        AssertTrue(rNew.StartsWith("HTTP/1.1 200"), "Novo PIN deveria funcionar");

                        // Testa logger de arquivo (5 dias) + rota /api/log + /favicon.ico + bloqueio server_settings.json
                        srv.PersistAppDataSettings = false;
                        string rFavicon = DispatchMockHttp(srv, "GET", "/favicon.ico", "127.0.0.1", null, null, false);
                        AssertTrue(rFavicon.StartsWith("HTTP/1.1 200"), "/favicon.ico deveria servir ProjecaoICM.ico");

                        string rPostLog = DispatchMockHttp(srv, "POST", "/api/log", "127.0.0.1", null, "{\"level\":\"ERROR\",\"category\":\"SELFTEST\",\"message\":\"Teste de gravacao\"}", false);
                        AssertTrue(rPostLog.StartsWith("HTTP/1.1 200"), "POST /api/log falhou");
                        AssertTrue(File.Exists(srv.Logger.LogPath) && File.ReadAllText(srv.Logger.LogPath).Contains("[SELFTEST] Teste de gravacao"), "Log não persistido em projecao_icm_log.txt");

                        // Simula PIN desativado persistido
                        string rPinDisable = DispatchMockHttp(srv, "POST", "/api/pin", "127.0.0.1", null, "{\"pinEnabled\":false}", false);
                        AssertTrue(rPinDisable.StartsWith("HTTP/1.1 200") && rPinDisable.Contains("\"pinEnabled\":false"), "Desativar PIN falhou");
                        ServerSettings loadedSettings = ServerSettingsManager.LoadSettings(tempRoot, false);
                        AssertTrue(!loadedSettings.PinEnabled, "PIN desativado deveria persistir em server_settings.json");

                        string rBlockSettings = DispatchMockHttp(srv, "GET", "/server_settings.json", "127.0.0.1", null, null, false);
                        AssertTrue(rBlockSettings.StartsWith("HTTP/1.1 403"), "server_settings.json deveria ficar bloqueado no HTTP");
                    }
                    Console.WriteLine("   PASS: Todas as rotas HTTP/SSE do executável validadas.");

                    Console.WriteLine("4) Testando gerador de QR Code offline nativo do EXE...");
                    int[,] qMat = OfflineQrGenerator.GenerateMatrix("http://192.168.1.10:3000/controle.html?pin=4242");
                    int qn = qMat.GetLength(0);
                    AssertTrue(qn >= 21 && qn == qMat.GetLength(1), "Matriz QR invalida");
                    AssertTrue(qMat[0, 0] == 1 && qMat[0, qn - 1] == 1 && qMat[qn - 1, 0] == 1 && qMat[3, 3] == 1, "Finder pattern QR invalido");
                    using (Bitmap qBmp = OfflineQrGenerator.RenderBitmap("http://192.168.1.10:3000/controle.html?pin=4242", 186))
                    {
                        AssertTrue(qBmp.Width >= 120 && qBmp.Width == qBmp.Height, "Bitmap QR invalido");
                        AssertTrue(qBmp.GetPixel(0, 0).R == 255 && qBmp.GetPixel(0, 0).G == 255, "Quiet zone QR deveria ser branca");
                    }
                    Console.WriteLine("   PASS: QR Code offline renderizado (" + qn + "x" + qn + " modulos).");

                    Console.WriteLine("5) Testando token criptografado, preservação de data.json e reciclagem de log (5 dias)...");
                    string decToken = SystemUpdater.DecryptEmbeddedToken();
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(decToken));
                        StringBuilder hex = new StringBuilder();
                        foreach (byte b in h) hex.Append(b.ToString("x2"));
                        AssertTrue(string.Equals(hex.ToString(), "aee7d9d1c996c96069e8f1920ee67fd462cc81e256779b0a840aaa591cc5d259", StringComparison.OrdinalIgnoreCase), "SHA-256 do token descriptografado inválido");
                    }
                    AssertTrue(SystemUpdater.IsPreservedRelativePath("data/data.json"), "data/data.json deveria ser preservado");
                    AssertTrue(SystemUpdater.IsPreservedRelativePath("server_settings.json"), "server_settings.json deveria ser preservado");
                    AssertTrue(SystemUpdater.IsPreservedRelativePath("projecao_icm_log.txt"), "projecao_icm_log.txt deveria ser preservado");
                    AssertTrue(!SystemUpdater.IsPreservedRelativePath("index.html"), "index.html deve ser atualizável");

                    string recycleLogDir = Path.Combine(tempRoot, "recycle_test");
                    SystemFileLogger expLogger = new SystemFileLogger(recycleLogDir);
                    Directory.CreateDirectory(recycleLogDir);
                    File.WriteAllText(expLogger.LogPath, "# ===== PROJECAO ICM v2.3 =====\r\n# LOG_CREATED_AT=" + DateTime.UtcNow.AddDays(-6).ToString("o") + "\r\n# RECYCLE_DAYS=5\r\nantigo\r\n", Encoding.UTF8);
                    bool recycled = expLogger.RecycleIfExpired();
                    AssertTrue(recycled && !File.ReadAllText(expLogger.LogPath).Contains("antigo"), "Log com > 5 dias deveria ser reciclado");

                    ServerSettingsManager.SaveSettings(tempRoot, 3155, false, false);
                    ServerSettings reRead = ServerSettingsManager.LoadSettings(tempRoot, false);
                    AssertTrue(reRead.Port == 3155 && !reRead.PinEnabled, "Persistência de porta e PIN falhou");
                    Console.WriteLine("   PASS: Updater seguro, log 5 dias e configurações persistentes validados.");
                }
                finally
                {
                    try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
                }
                Console.WriteLine("EXE SELF-TEST PASSED!");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("EXE SELF-TEST FAILED: " + ex);
                return 1;
            }
        }
    }
}
