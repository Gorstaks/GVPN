using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GVPN
{
    public class VpnServer
    {
        public string HostName { get; set; }
        public string IP { get; set; }
        public int Port { get; set; }
        public string Protocol { get; set; }
        public long Score { get; set; }
        public int? LocalMs { get; set; }
        public int? DistanceKm { get; set; }
        public long Speed { get; set; }
        public string Country { get; set; }
        public string CountryLong { get; set; }
        public int Sessions { get; set; }
        /// <summary>Sanitized OpenVPN config (see ConfigSanitizer).</summary>
        public string Config { get; set; }
    }

    /// <summary>
    /// Manages VPN connections to VPNGate servers through the OpenVPN 2.x client.
    /// openvpn.exe needs admin rights to configure the TAP adapter and routes, so GVPN runs
    /// elevated (requireAdministrator manifest; started at sign-in by an elevated scheduled task).
    /// </summary>
    public class VpnManager
    {
        /// <summary>Name of the TAP adapter Sentinel setup creates for GVPN.</summary>
        public const string AdapterName = "GVPN TAP";

        private const string ServerListUrl = "https://www.vpngate.net/api/iphone/";
        private const int ConnectTimeoutSeconds = 30;

        private readonly Logger logger;
        private readonly object connectionLock = new object();
        private readonly Dictionary<string, DateTime> failures = new Dictionary<string, DateTime>();
        private readonly string dataDir;

        private sealed class DirectoryClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri uri)
            {
                var request = (HttpWebRequest)base.GetWebRequest(uri);
                request.AllowAutoRedirect = false;
                request.Timeout = request.ReadWriteTimeout = 30000;
                return request;
            }
        }
        private readonly string serverCachePath;
        private string openVpnExePath;
        private Process currentVpnProcess;
        private string currentLogPath;
        private volatile VpnServer currentServer;

        public KillSwitch KillSwitch { get; private set; }

        private readonly Dictionary<string, int?> directTimes = new Dictionary<string, int?>();
        private DateTime measuredAt;
        private System.Device.Location.GeoCoordinate directLocation;
        private volatile List<VpnServer> recentServers;
        private long checkedLogLength = -1;
        private bool previousTunnelStatus;
        private readonly object logLock = new object();
        public volatile bool PreferLatency;
        public string DirectoryError { get; private set; }
        public string LocationSource { get; private set; }
        public VpnServer CurrentServer { get { return currentServer; } }

        public VpnManager(Logger logger)
        {
            this.logger = logger;
            dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sentinel", "GVPN", "openvpn_configs");
            serverCachePath = Path.Combine(dataDir, "servers-https.csv");
            try { Directory.CreateDirectory(dataDir); }
            catch (Exception ex) { logger.Log("Warning: could not create " + dataDir + ": " + ex.Message); }

            openVpnExePath = OpenVpnSearchPaths().FirstOrDefault(File.Exists);
            if (openVpnExePath != null)
                logger.Log("Found OpenVPN at: " + openVpnExePath);

            KillSwitch = new KillSwitch(logger, AdapterName);
        }

        /// <summary>
        /// Where openvpn.exe may live, in priority order. Only admin-writable locations are
        /// searched: a user-writable path (e.g. %TEMP%) would let anyone plant an openvpn.exe
        /// that GVPN then runs elevated.
        /// </summary>
        private static string[] OpenVpnSearchPaths()
        {
            string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            return new[]
            {
                // Bundled by Sentinel setup: {app}\GVPN\openvpn\bin\openvpn.exe
                Path.Combine(exeDir, "openvpn", "bin", "openvpn.exe"),
                // Unpacked by the standalone single-exe build: %ProgramFiles%\GVPN\openvpn
                Path.Combine(BundledOpenVpn.ExtractDir, "bin", "openvpn.exe"),
                // Standard OpenVPN community installs
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenVPN", "bin", "openvpn.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OpenVPN", "bin", "openvpn.exe")
            };
        }

        public bool EnsureOpenVpnAvailable()
        {
            if (openVpnExePath == null)
                openVpnExePath = OpenVpnSearchPaths().FirstOrDefault(File.Exists);
            if (openVpnExePath != null)
                return true;

            logger.Log("ERROR: OpenVPN not found. Checked:");
            foreach (string p in OpenVpnSearchPaths())
                logger.Log("  - " + p);
            logger.Log("Reinstall Sentinel to restore the bundled OpenVPN client.");
            return false;
        }

        internal static string DownloadDirectory()
        {
            try
            {
                using (var client = new DirectoryClient())
                {
                    client.Headers.Add("User-Agent", "GVPN/1.0");
                    client.Encoding = Encoding.UTF8;
                    return client.DownloadString(ServerListUrl);
                }
            }
            catch (WebException ex)
            {
                // Some Schannel installations cannot negotiate with VPN Gate.
                // Only use the machine-wide Git installation, never a PATH lookup.
                if (ex.Status != WebExceptionStatus.SecureChannelFailure) throw;
                string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    @"Git\usr\bin\openssl.exe");
                if (!File.Exists(exe)) throw;
                try { return DownloadWithOpenSsl(exe); }
                catch (TimeoutException) { return DownloadWithOpenSsl(exe); }
                catch (IOException) { return DownloadWithOpenSsl(exe); }
            }
        }

        private static string DownloadWithOpenSsl(string exe)
        {
            const string host = "www.vpngate.net";
            var start = new ProcessStartInfo(exe, "s_client -quiet -connect " + host +
                ":443 -servername " + host + " -verify_hostname " + host +
                " -verify_return_error -ignore_unexpected_eof -min_protocol TLSv1.2")
            {
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(start))
            {
                var response = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                process.StandardInput.Write("GET /api/iphone/ HTTP/1.0\r\nHost: " + host + "\r\nConnection: close\r\n\r\n");
                process.StandardInput.Close();
                if (!process.WaitForExit(35000))
                {
                    process.Kill();
                    throw new TimeoutException("VPN Gate HTTPS timed out");
                }
                if (process.ExitCode != 0) throw new IOException("VPN Gate TLS failed: " + errors.Result.Trim());
                return DirectoryBody(response.Result);
            }
        }

        internal static string DirectoryBody(string response)
        {
            // The endpoint closes TLS without close_notify. Require a complete,
            // length-delimited HTTP response before accepting any profiles.
            int end = response.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0 || !response.StartsWith("HTTP/1.1 200 ", StringComparison.Ordinal))
                throw new InvalidDataException("Unexpected directory response");
            string body = response.Substring(end + 4);
            var length = System.Text.RegularExpressions.Regex.Match(response.Substring(0, end),
                @"(?im)^Content-Length: *(\d+)\r?$");
            int bytes;
            if (!int.TryParse(length.Groups[1].Value, out bytes) || Encoding.UTF8.GetByteCount(body) != bytes)
                throw new InvalidDataException("Incomplete VPN Gate response");
            return body;
        }

        internal List<VpnServer> CachedServers()
        {
            var known = recentServers;
            if (known != null) return ServerRanking.Order(known, PreferLatency);
            if (!File.Exists(serverCachePath)) return new List<VpnServer>();
            try { return ServerRanking.Rank(ParseServers(File.ReadAllText(serverCachePath)), false, directLocation); }
            catch (IOException) { return new List<VpnServer>(); }
            catch (UnauthorizedAccessException) { return new List<VpnServer>(); }
        }

        internal List<VpnServer> RankCachedServers()
        {
            // Work on separate objects so a refresh never mutates the displayed rows.
            if (recentServers != null) return ServerRanking.Order(recentServers, PreferLatency);
            var cached = CachedServers();
            if (cached.Count == 0) return cached;
            return RankDirectory(cached);
        }

        /// <summary>
        /// Fetches the VPNGate server list. Falls back to the last good list when the fetch fails
        /// (for example while the kill switch blocks everything except the VPN server).
        /// CSV columns: HostName,IP,Score,Ping,Speed,CountryLong,CountryShort,NumVpnSessions,
        /// Uptime,TotalUsers,TotalTraffic,LogType,Operator,Message,OpenVPN_ConfigData_Base64
        /// </summary>
        public List<VpnServer> GetAllVpnServers()
        {
            DirectoryError = null;
            string csv = null;
            List<VpnServer> result;
            try
            {
                csv = DownloadDirectory();
                if (!csv.StartsWith("*vpn_servers", StringComparison.Ordinal) || !csv.TrimEnd().EndsWith("*", StringComparison.Ordinal))
                    throw new InvalidDataException("Incomplete VPN Gate directory");
                result = ParseServers(csv);
                if (result.Count == 0) throw new FormatException("No usable profiles");
                try { File.WriteAllText(serverCachePath, csv); } catch { /* cache is optional */ }
            }
            catch (Exception ex)
            {
                DirectoryError = ex is TimeoutException ? "VPN Gate timed out. Try Refresh." :
                    "VPN Gate download failed. See View Logs, then try Refresh.";
                logger.Log("Server list fetch failed (" + ex.Message + "); using cached list");
                csv = null;
                try { if (File.Exists(serverCachePath)) csv = File.ReadAllText(serverCachePath); }
                catch { /* fall through */ }
                result = ParseServers(csv);
            }

            logger.Log("Loaded " + result.Count + " VPN servers");
            return RankDirectory(result);
        }

        private List<VpnServer> RankDirectory(List<VpnServer> result)
        {
            string source;
            bool direct = !KillSwitch.IsEnabled && !CheckVpnStatus() &&
                !System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n =>
                    n.Name == AdapterName && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up);
            var detected = direct ? ServerRanking.DirectLocation() : null;
            if (detected != null) directLocation = detected;
            var origin = directLocation;
            source = origin == null ? "IP location unavailable" :
                (detected == null ? "Cached direct IP location" : "Direct IP location") + " / DB-IP";
            var ranked = ServerRanking.Rank(result, direct, origin);
            lock (directTimes)
            {
                if (direct)
                {
                    directTimes.Clear();
                    measuredAt = DateTime.UtcNow;
                    foreach (var s in ranked)
                        directTimes[s.IP + ":" + s.Port + "/" + s.Protocol] = s.LocalMs;
                }
                else if (DateTime.UtcNow - measuredAt < TimeSpan.FromMinutes(30))
                {
                    foreach (var s in ranked)
                    {
                        int? ms;
                        if (directTimes.TryGetValue(s.IP + ":" + s.Port + "/" + s.Protocol, out ms))
                            s.LocalMs = ms;
                    }
                    source += " (cached timing)";
                }
            }
            LocationSource = source;
            var sorted = ServerRanking.Order(ranked, PreferLatency);
            if (sorted.Count > 0) recentServers = sorted;
            return sorted;
        }

        internal List<VpnServer> ReconnectCandidates()
        {
            var snapshot = recentServers;
            return snapshot == null ? GetAllVpnServers() : ServerRanking.Order(snapshot, PreferLatency);
        }

        internal static List<VpnServer> ParseServers(string csv)
        {
            var servers = new List<VpnServer>();
            if (string.IsNullOrEmpty(csv)) return servers;

            foreach (string raw in csv.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '*' || line[0] == '#')
                    continue;

                string[] f = line.Split(',');
                if (f.Length < 15)
                    continue;

                try
                {
                    IPAddress ip;
                    if (!IPAddress.TryParse(f[1].Trim(), out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                        continue;

                    string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(f[14].Trim()));
                    int port;
                    string proto;
                    string config = ConfigSanitizer.Sanitize(decoded, ip.ToString(), out port, out proto);
                    if (config == null)
                        continue;

                    long score, speed;
                    int sessions;
                    long.TryParse(f[2].Trim(), out score);
                    long.TryParse(f[4].Trim(), out speed);
                    int.TryParse(f[7].Trim(), out sessions);

                    servers.Add(new VpnServer
                    {
                        HostName = f[0].Trim(),
                        IP = ip.ToString(),
                        Port = port,
                        Protocol = proto,
                        Score = score,
                        Speed = speed,
                        CountryLong = f[5].Trim(),
                        Country = f[6].Trim(),
                        Sessions = sessions,
                        Config = config
                    });
                }
                catch { /* skip malformed row */ }
            }

            return servers;
        }

        /// <summary>
        /// Connects to one server and waits until OpenVPN reports the tunnel is up.
        /// </summary>
        public bool ConnectVpn(VpnServer server, Func<bool> cancelled = null)
        {
            if (server == null || string.IsNullOrEmpty(server.Config))
            {
                logger.Log("No server/config provided");
                return false;
            }

            lock (connectionLock)
            {
                if (!EnsureOpenVpnAvailable())
                    return false;

                StopProcess();

                currentServer = null;
                string baseName = server.IP.Replace('.', '_');
                string configFile = Path.Combine(dataDir, baseName + ".ovpn");
                string logFile = Path.Combine(dataDir, baseName + ".log");

                try
                {
                    File.WriteAllText(configFile, server.Config);
                    if (File.Exists(logFile)) File.Delete(logFile);
                }
                catch (Exception ex)
                {
                    logger.Log("Could not write OpenVPN config: " + ex.Message);
                    return false;
                }

                // With the kill switch on, only the server being dialled may be reached.
                if (KillSwitch.IsEnabled)
                    KillSwitch.Apply(server.IP);

                logger.Log("Connecting to " + server.IP + ":" + server.Port + "/" + server.Protocol + " (" + server.Country + ", distance km: " + server.DistanceKm + ", local ms: " + server.LocalMs + ")");

                var psi = new ProcessStartInfo
                {
                    FileName = openVpnExePath,
                    Arguments = BuildArguments(configFile, logFile),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = dataDir
                };

                try
                {
                    currentVpnProcess = Process.Start(psi);
                }
                catch (Exception ex)
                {
                    logger.Log("Could not start OpenVPN: " + ex.Message);
                    return false;
                }

                lock (logLock)
                {
                    currentLogPath = logFile;
                    checkedLogLength = -1;
                }
                logger.Log("OpenVPN started (PID " + currentVpnProcess.Id + ")");

                DateTime deadline = DateTime.UtcNow.AddSeconds(ConnectTimeoutSeconds);
                while (DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(500);
                    if (cancelled != null && cancelled())
                    {
                        StopProcess();
                        return false;
                    }
                    if (currentVpnProcess.HasExited)
                    {
                        logger.Log("OpenVPN exited with code " + currentVpnProcess.ExitCode + ": " + FailureSummary(logFile));
                        currentVpnProcess = null;
                        return false;
                    }
                    if (TunnelUp(logFile))
                    {
                        if (!VerifyInternetAccess() && !InitialTrafficFlowing())
                        {
                            logger.Log("Tunnel initialized but internet check failed for " + server.IP);
                            StopProcess();
                            return false;
                        }
                        if (currentVpnProcess.HasExited || (cancelled != null && cancelled()))
                        {
                            StopProcess();
                            return false;
                        }
                        currentServer = server;
                        logger.Log("Connected to " + server.IP + " (" + server.CountryLong + ")");
                        FlushDnsCache();
                        return true;
                    }
                }

                logger.Log("Connection to " + server.IP + " timed out after " + ConnectTimeoutSeconds + "s: " + FailureSummary(logFile));
                StopProcess();
                return false;
            }
        }

        private readonly object probeLock = new object();
        private readonly Stopwatch probeClock = Stopwatch.StartNew();
        private Process monitoredProcess;
        private Task<bool> pendingProbe;
        private long nextProbeMs;
        private int failedProbes;
        private sealed class TapSample
        {
            internal string AdapterId;
            internal long Received, Sent, Unicast;
        }

        private TapSample baseline;
        private bool trafficBeforeProbe;

        private static TapSample ReadTap()
        {
            try
            {
                var adapter = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => n.Name == AdapterName &&
                        n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up);
                if (adapter == null) return null;
                var stats = adapter.GetIPv4Statistics();
                return new TapSample { AdapterId = adapter.Id, Received = stats.BytesReceived,
                    Sent = stats.BytesSent, Unicast = stats.UnicastPacketsReceived };
            }
            catch (System.Net.NetworkInformation.NetworkInformationException) { return null; }
        }

        private bool InitialTrafficFlowing()
        {
            var start = ReadTap();
            if (start == null) return false;
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(500);
                if (!TrafficFlowing(start, ReadTap())) continue;
                logger.Log("Initial HTTPS checks failed, but TAP traffic is flowing.");
                return true;
            }
            return false;
        }

        private static bool TrafficFlowing(TapSample start, TapSample end)
        {
            // Require bidirectional activity with several inbound packets. Outgoing
            // retries, counter resets and a single broadcast cannot prove connectivity.
            return start != null && end != null && start.AdapterId == end.AdapterId &&
                end.Received - start.Received >= 2048 && end.Sent - start.Sent >= 128 &&
                end.Unicast - start.Unicast >= 3;
        }

        // Only the monitor thread advances this state. Never wait for HTTPS on the
        // one-second process monitor, or act on a result from a previous tunnel.
        internal bool StopIfTrafficStalled(Func<bool> cancelled)
        {
            const int intervalMs = 10000;
            const int retryMs = 2000;
            Process process = currentVpnProcess;
            long now = probeClock.ElapsedMilliseconds;
            if (process != monitoredProcess)
            {
                monitoredProcess = process;
                baseline = ReadTap();
                trafficBeforeProbe = false;
                pendingProbe = null;
                failedProbes = 0;
                nextProbeMs = now + intervalMs;
            }
            if (process == null || cancelled()) return false;
            if (pendingProbe == null)
            {
                if (now >= nextProbeMs)
                {
                    // Sample outside the requests so the probes cannot validate themselves.
                    trafficBeforeProbe = TrafficFlowing(baseline, ReadTap());
                    pendingProbe = Task.Run(() => VerifyInternetAccess());
                }
                return false;
            }
            if (!pendingProbe.IsCompleted) return false;
            baseline = ReadTap();
            var completed = pendingProbe;
            pendingProbe = null;
            nextProbeMs = now + intervalMs;
            if (completed.IsFaulted)
            {
                logger.Log("Traffic check error: " + completed.Exception.GetBaseException().Message);
                failedProbes = 0;
                return false;
            }
            if (completed.Result)
            {
                if (failedProbes > 0) logger.Log("VPN traffic recovered before failover");
                failedProbes = 0;
                return false;
            }
            if (trafficBeforeProbe)
            {
                logger.Log("HTTPS checks failed but TAP traffic is flowing. Keeping the current server.");
                failedProbes = 0;
                return false;
            }
            if (++failedProbes < 2)
            {
                logger.Log("Both VPN HTTPS checks failed, retrying in 2 seconds");
                nextProbeMs = now + retryMs;
                return false;
            }
            lock (connectionLock)
            {
                if (cancelled() || currentVpnProcess != process || !CheckVpnStatus()) return false;
                logger.Log("VPN traffic stalled on " + currentServer.IP +
                    " despite active tunnel. Switching after two failed HTTPS rounds.");
                StopProcess();
                return true;
            }
        }

        // Bind to the TAP address so the normal Ethernet route cannot pass this check.
        private bool VerifyInternetAccess()
        {
            lock (probeLock)
                return CheckTapInternet();
        }

        private bool CheckTapInternet()
        {
            try
            {
                var ip = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.Name == AdapterName && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                if (ip == null) return false;
                return VerifyHttps(ip, "https://checkip.amazonaws.com/") ||
                       VerifyHttps(ip, "https://1.1.1.1/cdn-cgi/trace");
            }
            catch (System.Net.NetworkInformation.NetworkInformationException) { return false; }
        }

        private static bool VerifyHttps(IPAddress ip, string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.KeepAlive = false;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            request.ConnectionGroupName = Guid.NewGuid().ToString();
            request.Timeout = request.ReadWriteTimeout = 3500;
            var point = request.ServicePoint;
            var previous = point.BindIPEndPointDelegate;
            try
            {
                point.BindIPEndPointDelegate = (service, remote, retry) =>
                {
                    if (retry > 0) throw new SocketException((int)SocketError.AddressNotAvailable);
                    return new IPEndPoint(ip, 0);
                };
                using (var response = (HttpWebResponse)request.GetResponse())
                    return response.StatusCode == HttpStatusCode.OK;
            }
            catch (WebException) { return false; }
            catch (SocketException) { return false; }
            finally
            {
                point.BindIPEndPointDelegate = previous;
                point.CloseConnectionGroup(request.ConnectionGroupName);
            }
        }

        private static string BuildArguments(string configFile, string logFile)
        {
            var a = new StringBuilder();
            a.Append("--config ").Append(Quote(configFile));
            // VPNGate servers only offer AES-128-CBC, which DCO cannot carry: use TAP-Windows6
            // on the adapter Sentinel setup created.
            a.Append(" --disable-dco --windows-driver tap-windows6 --dev-node ").Append(Quote(AdapterName));
            a.Append(" --log ").Append(Quote(logFile)).Append(" --verb 3");
            // Fail fast so failover can move on; OpenVPN restarts the tunnel itself on drops.
            a.Append(" --connect-retry-max 1 --connect-timeout 10 --resolv-retry 0");
            // Keep DNS inside the tunnel.
            a.Append(" --block-outside-dns --remote-cert-tls server");
            // Only the built-in route/netsh helpers may run, never config-supplied scripts.
            a.Append(" --script-security 1");
            return a.ToString();
        }

        private static string Quote(string s)
        {
            return "\"" + s.Replace("\"", "") + "\"";
        }

        internal void RecordDrop(VpnServer server)
        {
            if (server == null) return;
            lock (failures) failures[server.IP] = DateTime.UtcNow;
        }

        internal List<VpnServer> Candidates(List<VpnServer> servers, int limit)
        {
            lock (failures)
            {
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-5);
                foreach (var key in failures.Where(p => p.Value < cutoff).Select(p => p.Key).ToList())
                    failures.Remove(key);
                // Stable sort preserves directory ranking among healthy servers.
                return servers.GroupBy(s => s.IP).Select(g => g.First())
                    .OrderBy(s => failures.ContainsKey(s.IP) ? failures[s.IP] : DateTime.MinValue)
                    .Take(limit).ToList();
            }
        }

        public bool ConnectVpnWithFailover(List<VpnServer> servers, int maxAttempts,
            Func<bool> cancelled = null, Action<VpnServer, int, int> progress = null)
        {
            var choices = Candidates(servers, maxAttempts);
            for (int i = 0; i < choices.Count; i++)
            {
                lock (connectionLock)
                {
                    if (cancelled != null && cancelled()) return false;
                    var server = choices[i];
                    if (progress != null) progress(server, i + 1, choices.Count);
                    logger.Log("Failover attempt " + (i + 1) + "/" + choices.Count);
                    bool ok = ConnectVpn(server, cancelled);
                    if (!ok && cancelled != null && cancelled())
                    {
                        if (KillSwitch.IsEnabled) KillSwitch.Apply(null);
                        return false;
                    }
                    lock (failures)
                    {
                        if (ok) failures.Remove(server.IP);
                        else failures[server.IP] = DateTime.UtcNow;
                    }
                    if (ok) return true;
                    if (KillSwitch.IsEnabled) KillSwitch.Apply(null);
                }
            }
            return false;
        }

        public bool DisconnectVpn()
        {
            lock (connectionLock)
            {
                bool wasRunning = currentVpnProcess != null && !currentVpnProcess.HasExited;
                StopProcess();
                currentServer = null;
                if (wasRunning) logger.Log("VPN disconnected");
                return wasRunning;
            }
        }

        /// <summary>
        /// True while OpenVPN runs and its most recent state is "tunnel up". OpenVPN restarts a
        /// dropped tunnel by itself (ping-restart); during that window this returns false.
        /// </summary>
        public bool CheckVpnStatus()
        {
            Process p = currentVpnProcess;
            string log = currentLogPath;
            try
            {
                if (currentServer == null || p == null || p.HasExited || log == null)
                    return false;
                lock (logLock)
                {
                    long length = new FileInfo(log).Length;
                    if (length != checkedLogLength)
                    {
                        previousTunnelStatus = TunnelUp(log);
                        checkedLogLength = length;
                    }
                    return previousTunnelStatus;
                }
            }
            catch
            {
                return false;
            }
        }

        private void StopProcess()
        {
            try
            {
                if (currentVpnProcess != null && !currentVpnProcess.HasExited)
                {
                    currentVpnProcess.Kill();
                    currentVpnProcess.WaitForExit(5000);
                }
            }
            catch (Exception ex)
            {
                logger.Log("Error stopping OpenVPN: " + ex.Message);
            }
            currentVpnProcess = null;
        }

        /// <summary>Last "tunnel up" marker in the log is newer than the last restart marker.</summary>
        private static bool TunnelUp(string logFile)
        {
            string text = ReadShared(logFile);
            if (text == null) return false;
            int up = text.LastIndexOf("Initialization Sequence Completed", StringComparison.Ordinal);
            if (up < 0) return false;
            int restart = Math.Max(text.LastIndexOf("Restart pause", StringComparison.Ordinal),
                                   text.LastIndexOf("SIGUSR1", StringComparison.Ordinal));
            return up > restart;
        }

        internal static string FailureSummary(string logFile)
        {
            string log = ReadShared(logFile) ?? "";
            if (log.Contains("AUTH_FAILED")) return "Server rejected authentication (AUTH_FAILED)";
            if (log.Contains("VERIFY ERROR")) return "Certificate verification failed";
            if (log.Contains("Server poll timeout")) return "Server did not respond before timeout";
            if (log.Contains("TCP: connect to") && log.Contains("failed:")) return "TCP connection failed";
            return LastLogLines(logFile, 4);
        }

        private static string LastLogLines(string logFile, int count)
        {
            string text = ReadShared(logFile);
            if (string.IsNullOrEmpty(text)) return "(no OpenVPN log)";
            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" | ", lines.Skip(Math.Max(0, lines.Length - count)));
        }

        private static string ReadShared(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                    return sr.ReadToEnd();
            }
            catch
            {
                return null;
            }
        }

        private void FlushDnsCache()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "ipconfig.exe"),
                    Arguments = "/flushdns",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                    p.WaitForExit(5000);
            }
            catch (Exception ex)
            {
                logger.Log("Error flushing DNS: " + ex.Message);
            }
        }

        public void LogDiagnostics()
        {
            logger.Log("=== VPN DIAGNOSTICS ===");
            logger.Log("OpenVPN executable: " + (openVpnExePath ?? "not found"));
            logger.Log("Config dir: " + dataDir);
            logger.Log("Connected: " + CheckVpnStatus());
            logger.Log("Kill switch: " + (KillSwitch.IsEnabled ? "ON" : "OFF"));
            logger.Log("=== END DIAGNOSTICS ===");
        }
    }
}
