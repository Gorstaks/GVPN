<img src="GVPN.png" alt="GVPN globe and padlock" width="96">

# GVPN for Windows

GVPN connects to volunteer VPN Gate relays using a bundled OpenVPN client. It ranks nearby servers, watches tunnel traffic and tries another relay when connectivity fails. Volunteer operators can observe connection information and unencrypted traffic. A tunnel cannot establish that the operator is trustworthy or guarantee anonymity.

[Download the latest release](https://github.com/Gorstaks/GVPN/releases/latest) | [Quick start](QUICKSTART.md) | [VPN Gate troubleshooting](SETUP_VPNGATE.md) | [Kill switch](KILLSWITCH.md)

## Version 0.0.7

Server downloads now use Windows TLS defaults and include a fallback for systems where Windows cannot negotiate TLS with VPN Gate. No separate Git installation is needed.

The executable, server browser and notification area share the GVPN globe and padlock icon. The tray icon stays the same when the connection changes. Hover over it, double-click it or open its menu to check the current status.

## Getting started

Install through GCenter or download the executable and checksum together. See [Quick start](QUICKSTART.md) for verification. The standalone app requires administrator access to extract OpenVPN under `%ProgramFiles%\GVPN\openvpn`, create the **GVPN TAP** adapter and manage networking.

- Run `GVPN.exe` to connect automatically. Normal standalone startup registers an elevated sign-in task.
- Run `GVPN.exe --servers` to browse first without adding a sign-in task. The first download can take a minute. Cached servers appear while the directory refreshes on later visits.
- Right-click the tray icon and choose **Connect...** to filter by country or IP. **Connect best** uses the filtered list. **Connect selected** tries a single relay. The **Animations** checkbox controls the moving header.
- **View Logs** opens `%APPDATA%\Sentinel\GVPN\vpn.log`. Logs may contain network identifiers. Avoid sharing raw profiles or keys.

## Disconnect or remove

**Disconnect** pauses automatic reconnection. An enabled kill switch can leave you offline. **Exit** requests removal of the firewall block. See the [recovery guide](KILLSWITCH.md) if access remains blocked.

For standalone removal, exit GVPN and run `GVPN.exe --uninstall` as administrator. Check the firewall rule, GVPN sign-in task and TAP adapter afterward. The TAP driver package remains available to other applications. Review unpacked files and cached data separately. Use the original installer for Sentinel-managed installations.

## VPN Gate connectivity

GVPN fetches the directory over HTTPS. If Windows cannot negotiate TLS, GVPN retries with a bundled Go TLS client that verifies the certificate and hostname. Git is no longer required. If both attempts fail, GVPN uses its last HTTPS directory cache. The older HTTP cache is ignored.

In View Logs, `AUTH_FAILED` means the remote server refused the session. A server poll timeout means the relay did not respond in time. Connect best tries up to five distinct addresses and gives recently failed addresses lower priority for five minutes.

### Finding nearby servers

Before connecting, GVPN asks [Amazon Check IP](https://checkip.amazonaws.com/) for the public IPv4 address of the current connection. It looks up that address and VPN Gate endpoint addresses locally using the embedded DB-IP index. GVPN reuses the direct location in memory while connected or while the kill switch is active. If no direct location is available, distance stays blank. Other VPNs or proxies already in use can affect the detected location.

Distance is an estimate between the two IP locations. Directory country labels and exit IPs can differ from the physical location of the endpoint. Connect best tries up to five distinct endpoints, nearest first. It checks HTTPS through the TAP interface using Amazon Check IP with Cloudflare as a fallback. If both services are unreachable, GVPN also looks for bidirectional TAP traffic for three seconds before rejecting the connection. Selecting a specific server limits the attempt to that endpoint.

With GVPN disconnected and its kill switch off, GVPN times up to twelve nearby relays using TCP setup or ICMP for UDP relays. A dash means timing is unavailable. Direct timings can be reused in memory for 30 minutes while connected. **Prefer lowest latency** uses measured times first for the current session.

Each running client calculates its own distances and timings. No home location or server preference is embedded in the application. Users behind the same internet gateway may share a public IP and receive similar distance estimates.

### Automatic recovery

The monitor checks OpenVPN status every second. While connected, GVPN also requests HTTPS through the TAP interface about every ten seconds. It tries Amazon Check IP first and Cloudflare if that fails. If both checks fail, GVPN keeps the server when it sees at least 2,048 received bytes, 128 sent bytes and three inbound unicast packets on the same adapter between checks. Only counters are read. Probe traffic is excluded by sampling outside the checks. Without that activity, it retries after two seconds. Two failed rounds trigger failover. A quiet connection may still switch if both sites are blocked. Checks pause during manual server selection.

After a drop GVPN tries the most recent ranked directory before refreshing, deprioritizes failed IPs for five minutes and backs off ten seconds after an unsuccessful batch. View Logs records failed checks, recovery and server changes.

### Location data

IP geolocation by [DB-IP](https://db-ip.com/). The [December 2026 DB-IP City Lite CSV](https://download.db-ip.com/free/dbip-city-lite-2026-12.csv.gz) is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). GVPN packages a modified IPv4-only index with coordinates rounded to 0.01 degree, without city names. The database is a snapshot and does not update automatically. To refresh it, download the latest [City Lite CSV](https://db-ip.com/db/download/ip-to-city-lite), verify the source checksum, and follow the build instructions in tools/PackGeo.cs before running build.ps1.

## Building and releasing

Use Windows PowerShell with Go 1.27.5 and the .NET Framework 4.8 build tools. From the repository root, run the following commands.

```powershell
.\build.ps1 -Release
.\test-browser.ps1
```

The build verifies signatures on bundled vendor binaries and embeds OpenVPN, the TAP driver, the IPv4 index and the icon. It writes `bin\Release\GVPN.exe` and places the release executable and `SHA256SUMS.txt` under `releases\<version>\`. The offline tests cover server parsing, the browser, HTTPS response handling, per-user ranking and TAP activity. They do not establish a VPN session.

[GVPN.png](GVPN.png) is the original artwork. [GVPN.ico](GVPN.ico) contains 16, 20, 24, 32, 40, 48, 64 and 256 pixel images. Both build paths embed the Windows icon. Use the PowerShell build for a standalone release with bundled OpenVPN.

To release a new version, update all three version attributes in [AssemblyInfo.cs](AssemblyInfo.cs). The [GitHub Actions workflow](.github/workflows/release.yml) builds and tests pushes and pull requests to main or master. An eligible default-branch run creates a missing version tag and release, uploads both files and marks the release latest. Existing releases are left intact. Verify the public checksum against the executable from the same run. GCenter looks for the exact asset name `GVPN.exe`.

## License and dependencies

The project's public domain declaration applies to GVPN's own code. Bundled components retain their licenses. See the [OpenVPN bundle notes](thirdparty/openvpn/README.txt), [vendor license](thirdparty/openvpn/license.txt) and the DB-IP attribution above.

## Legal Disclaimer

**IMPORTANT - READ BEFORE USE**

GVPN is provided as-is for educational and personal use only. By using this software, you agree to the following:

### Usage Restrictions
- Use GVPN **only on systems you own or have explicit permission to use**
- Do **NOT** use GVPN to circumvent security measures, firewalls, or access controls that you are not authorized to bypass
- Do **NOT** use GVPN for any illegal activities, including but not limited to:
  - Unauthorized access to computer systems
  - Copyright infringement or piracy
  - Fraud, hacking, or cybercrime
  - Evading law enforcement
  - Harassment or attacks on others
  - Any activity that violates local, state, or international laws

### No Warranty
- This software is provided **without any warranty, express or implied**
- The author is **not responsible** for:
  - Data loss or corruption
  - Network issues or connection problems
  - VPN disconnections or reconnection failures
  - Any damage caused by use or misuse of this software
  - Any liability arising from your use of this software

### Liability
- **You are solely responsible** for your use of GVPN
- The author **assumes no liability** for:
  - Any loss of privacy or exposure of data
  - Regulatory violations or legal consequences
  - System damage or downtime
  - Third-party claims

### VPN & Privacy
- Using a VPN does **not guarantee anonymity or privacy**
- VPN providers may log your activity (check their privacy policy)
- Your ISP may still see that you're using a VPN
- Kill switch can fail; never rely on it as your only protection
- **No tool can provide 100% privacy** - use responsibly and legally

### Age Restriction
- You must be **at least 18 years old** (or the legal age of majority in your jurisdiction) to use this software

### Compliance
- **You are responsible for complying** with:
  - All local, state, and national laws
  - Your ISP's terms of service
  - Your employer's or organization's policies
  - The laws of countries whose services you access
  - VPN provider's terms of service

### No Support for Illegal Activity
- The author **does not condone, endorse, or support** any illegal use
- Misuse of this software may result in:
  - Criminal prosecution
  - Civil liability
  - Permanent bans from services
  - Legal consequences

**By downloading and using GVPN, you acknowledge that you have read, understood, and agree to these terms.**

If you do not agree with any of these terms, **do not use this software**.
