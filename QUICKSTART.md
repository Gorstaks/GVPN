# GVPN quick start

GVPN runs on x64 Windows with .NET Framework 4.8. The standalone executable contains OpenVPN, a TAP driver and an offline IPv4 location index. You do not need a Windows VPN profile, separate credentials or a certificate file.

## Install or update

1. In GCenter, refresh the catalog and select **GVPN**. Choose **Install** or **Update**, then **Launch installed**. For a standalone copy, download `GVPN.exe` and `SHA256SUMS.txt` from the [latest release](https://github.com/Gorstaks/GVPN/releases/latest) into the same folder.
2. For a manual download, run the following in PowerShell from that folder. Stop if the check fails.

```powershell
$hash = (Get-FileHash .\GVPN.exe -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content .\SHA256SUMS.txt -Raw).Trim() -cne "$hash  GVPN.exe") {
    throw "GVPN checksum mismatch"
}
```

3. Exit any older GVPN instance from its tray menu before starting the new one. Check the publisher and source before approving the Windows administrator prompt. The checksum verifies file integrity against the downloaded list.

## Choose a startup mode

| Launch | What happens |
| --- | --- |
| Double-click `GVPN.exe` | GVPN runs in the tray and attempts to connect automatically. Standalone mode registers an elevated sign-in task. |
| Run `.\GVPN.exe --servers` | The browser opens without auto-connecting or registering a sign-in task. Existing sign-in tasks remain unchanged. |

Both modes can unpack files under `%ProgramFiles%\GVPN\openvpn` and create the **GVPN TAP** adapter. Sentinel-managed installations use their own startup setup.

## Choose a server

Right-click the cyan G and padlock in the notification area and choose **Connect...**. Look under hidden icons if necessary. The first directory download may take a minute. Subsequent visits can show cached rows while refreshing. Buttons dim while the list is being prepared.

- Filter by country or IP. **Connect best** tries up to five distinct addresses from the filtered list.
- **Connect selected** or a double-click tries just that row. **Prefer lowest latency** changes the automatic ranking for this session.
- **Animations** controls the header motion. Hover over the tray icon or double-click it for connection status.

**Disconnect** stops automatic reconnection until you connect again. If the [kill switch](KILLSWITCH.md) is on, disconnecting can leave the computer offline. **Exit** requests removal of the firewall block and closes GVPN.

See [VPN Gate setup and troubleshooting](SETUP_VPNGATE.md) for directory, adapter and connection problems.
