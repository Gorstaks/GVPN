# VPN Gate setup and troubleshooting

GVPN downloads the [VPN Gate directory](https://www.vpngate.net/api/iphone/) and prepares OpenVPN profiles automatically. Start with the [quick start](QUICKSTART.md). There is no manual L2TP, RAS or certificate setup.

## Reading the list

| Column | Meaning |
| --- | --- |
| Country | Location reported by VPN Gate. The actual exit IP may be elsewhere. |
| Server and Transport | Endpoint IPv4 address, protocol and port. |
| Est. km | Estimated distance from your direct IP to the endpoint, using the embedded DB-IP index. |
| Local ms | TCP setup time or ICMP response time for nearby candidates. A dash means no measurement. |
| Mbps and Users | Directory-reported speed and session count. Your throughput may differ. |

GVPN looks up your public IP using Amazon Check IP before connecting when the kill switch permits it. The location lookup runs locally. GVPN reuses the direct location in memory while connected. If location is unavailable, the distance column stays blank. Up to twelve nearby relays are timed. ICMP can be blocked even when a UDP VPN works.

**Connect best** prioritizes distance by default. **Prefer lowest latency** puts measured times first. A failed address moves down the list for five minutes. Sorting a column changes the view. Choose **Connect selected** to use a specific row.

## Diagnosing problems

Open **View Logs** from the tray. The main log is `%APPDATA%\Sentinel\GVPN\vpn.log`. OpenVPN logs, profiles and the last usable HTTPS directory are under `openvpn_configs` in the same folder. Avoid posting raw profiles, keys or network identifiers.

| Symptom | What to check |
| --- | --- |
| Empty list | Clear the search field and wait for the first refresh. If a timeout appears, select **Refresh**. The kill switch can prevent a first download. |
| TLS negotiation fails | Check the system clock and network. GVPN can retry using the machine-wide Git for Windows OpenSSL installation. Existing HTTPS cache entries remain available if the download fails. |
| No adapter or OpenVPN executable | Confirm the administrator prompt was accepted. Check the setup entries in the log and look for **GVPN TAP** in Windows network adapters. |
| AUTH_FAILED | The relay refused the session. Try another endpoint. The message alone does not identify the reason. |
| TCP failure or server poll timeout | The endpoint may be unavailable or the network may restrict that transport. Try another server or protocol. |
| Connected but pages stall | Look for HTTPS check failures and TAP activity in the log. Close the server picker to resume automatic health checks. |
| Offline after disconnect | Review the [kill switch guide](KILLSWITCH.md) before changing any firewall settings. |

Volunteer relays can change or disappear. A successful connection check does not guarantee sustained speed or privacy. See the [README](README.md) for recovery timing and limitations.
