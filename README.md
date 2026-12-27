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
- **Build:** run `./build.ps1 -Release` from the repository root; it creates `releases\<version>\GVPN.exe`.
- **Publish manually:** authenticate `gh` with `gh auth login`, then run `gh release create v<VERSION> releases\<VERSION>\GVPN.exe --title "GVPN <VERSION>" --generate-notes`; alternatively create the tag/release in GitHub and upload the executable. Check workflow triggers before publishing manually.
