using System;
using System.Collections.Generic;
using System.Device.Location;
using System.Diagnostics;
using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;


namespace GVPN
{
    internal static class ServerRanking
    {
        // DB-IP City Lite, IPv4 only. Each sorted record is a 32-bit range start
        // followed by latitude and longitude in hundredths of a degree.
        private static readonly Lazy<byte[]> index = new Lazy<byte[]>(LoadIndex);

        private static byte[] LoadIndex()
        {
            using (var stream = typeof(ServerRanking).Assembly.GetManifestResourceStream("GVPN.dbip-v4.gz"))
            using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
            using (var data = new MemoryStream())
            {
                gzip.CopyTo(data);
                if (data.Length == 0 || data.Length % 8 != 0) throw new InvalidDataException("Invalid IP index");
                return data.ToArray();
            }
        }

        internal static GeoCoordinate Locate(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return null;
            var bytes = ip.GetAddressBytes();
            uint address = 0;
            foreach (byte b in bytes) address = (address << 8) | b;
            byte[] data = index.Value;
            int lo = 0, hi = data.Length / 8;
            while (lo + 1 < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (BitConverter.ToUInt32(data, mid * 8) <= address) lo = mid;
                else hi = mid;
            }
            int offset = lo * 8 + 4;
            if (BitConverter.ToInt32(data, offset) == int.MinValue) return null;
            return new GeoCoordinate(BitConverter.ToInt16(data, offset) / 100.0,
                BitConverter.ToInt16(data, offset + 2) / 100.0);
        }

        internal static GeoCoordinate DirectLocation()
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("https://checkip.amazonaws.com/");
                request.AllowAutoRedirect = false;
                request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                request.Timeout = request.ReadWriteTimeout = 4000;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    IPAddress address;
                    if (response.StatusCode == HttpStatusCode.OK && IPAddress.TryParse(reader.ReadLine(), out address))
                        return Locate(address);
                }
            }
            catch (WebException) { }
            catch (IOException) { }
            return null;
        }

        internal static List<VpnServer> Rank(List<VpnServer> servers, bool measure, GeoCoordinate origin)
        {
            foreach (var server in servers)
            {
                GeoCoordinate destination = Locate(IPAddress.Parse(server.IP));
                server.DistanceKm = origin == null || destination == null ? (int?)null :
                    (int)Math.Round(origin.GetDistanceTo(destination) / 1000);
            }
            var ordered = servers.OrderBy(s => s.DistanceKm ?? int.MaxValue).ThenByDescending(s => s.Score);
            if (measure)
            {
                // Only contact a short list of published VPN endpoints on the direct connection.
                Parallel.ForEach(ordered.Take(12), new ParallelOptions { MaxDegreeOfParallelism = 6 }, Measure);
            }
            return Order(servers, false);
        }

        internal static List<VpnServer> Order(List<VpnServer> servers, bool latency)
        {
            if (latency)
                return servers.OrderBy(s => s.LocalMs ?? int.MaxValue).ThenBy(s => s.DistanceKm ?? int.MaxValue)
                    .ThenByDescending(s => s.Score).ToList();
            return servers.OrderBy(s => s.DistanceKm ?? int.MaxValue)
                .ThenBy(s => s.LocalMs ?? int.MaxValue).ThenByDescending(s => s.Score).ToList();
        }

        private static void Measure(VpnServer server)
        {
            var ip = IPAddress.Parse(server.IP);
            var b = ip.GetAddressBytes();
            if (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 ||
                (b[0] == 169 && b[1] == 254) || (b[0] == 192 && b[1] == 168) ||
                (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                (b[0] == 100 && b[1] >= 64 && b[1] <= 127)) return;
            try
            {
                if (server.Protocol == "tcp")
                {
                    using (var socket = new TcpClient())
                    {
                        var timer = Stopwatch.StartNew();
                        var attempt = socket.BeginConnect(ip, server.Port, null, null);
                        using (var wait = attempt.AsyncWaitHandle)
                        {
                            if (!wait.WaitOne(900)) return;
                            socket.EndConnect(attempt);
                            server.LocalMs = Math.Max(1, (int)timer.ElapsedMilliseconds);
                        }
                    }
                }
                else
                {
                    using (var ping = new Ping())
                    {
                        var reply = ping.Send(ip, 900);
                        if (reply.Status == IPStatus.Success) server.LocalMs = (int)reply.RoundtripTime;
                    }
                }
            }
            catch (SocketException) { }
            catch (PingException) { }
        }
    }
}
