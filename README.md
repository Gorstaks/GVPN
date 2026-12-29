# GVPN

GVPN is a Windows tray app that connects to volunteer VPN Gate servers using a bundled OpenVPN client. A volunteer operator can observe connection information and unencrypted traffic. A tunnel cannot establish that the operator is trustworthy or make you anonymous.

## What version 0.0.4 changes

- Running `GVPN.exe` requests administrator rights. It extracts OpenVPN and the TAP driver under `C:\Program Files\GVPN\openvpn`, creates a virtual network adapter and registers an elevated sign-in task.
- Server availability and speed vary. The client rebuilds server configurations from an allowed set of options. Review [ConfigSanitizer.cs](ConfigSanitizer.cs) for the implementation.
- The [kill switch](KillSwitch.cs) uses a persistent Windows Firewall rule on physical adapters with an exception for the selected VPN server. It can leave you offline after a crash. It cannot guarantee that every route or adapter is covered.
- Use the tray's **View Logs** command to inspect `%APPDATA%\Sentinel\GVPN\vpn.log`. Logs can contain network information.

## Disconnect or remove

Use **Exit** from the tray to remove the active block. To uninstall, run `GVPN.exe --uninstall` as administrator. Check the firewall rule, sign-in task and TAP adapter afterward, then remove the downloaded executable. Earlier L2TP setup instructions apply to older versions.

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

## License

Public Domain - Use freely

## Release and build dependencies

- **Dependencies:** Windows, PowerShell, and the .NET Framework 4.8 compiler/build tools (`csc.exe`). The OpenVPN client and TAP driver are embedded inputs used by the build; the release executable packages them. No NuGet restore is required.
- **Version:** update `AssemblyInformationalVersion` in `AssemblyInfo.cs`.
- **Build:** run `./build.ps1 -Release` from the repository root; it creates `releases\<version>\GVPN.exe` and `SHA256SUMS.txt`. Run `./test-browser.ps1` for offline regression tests. Use `GVPN.exe --servers` to open the server list without automatically connecting or adding a sign-in task.
- **Publish manually:** authenticate `gh` with `gh auth login`, then run `gh release create v<VERSION> releases\<VERSION>\GVPN.exe releases\<VERSION>\SHA256SUMS.txt --latest --title "GVPN <VERSION>" --generate-notes`; alternatively create the tag/release in GitHub and upload the executable. Check workflow triggers before publishing manually.

### VPN Gate connectivity

GVPN fetches the directory over HTTPS. If Windows cannot negotiate TLS, GVPN can use the machine-wide Git for Windows installation at `Program Files\Git\usr\bin\openssl.exe` with certificate and hostname verification. If both attempts fail, GVPN uses its last HTTPS directory cache. The older HTTP cache is ignored.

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
