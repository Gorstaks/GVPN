# GVPN kill switch

**Enabling the kill switch can interrupt internet and local network access immediately.** It uses a persistent outbound Windows Firewall rule. Avoid enabling it over a remote session that depends on the affected network.

## Turn it on or off

1. Let GVPN load the VPN Gate list first. A cached directory helps it reconnect when outbound traffic is restricted.
2. Right-click the GVPN tray icon and select **Kill Switch: OFF** to enable it. Check the result dialog and **View Logs** for errors.
3. Select **Kill Switch: ON** to disable it. This permits ordinary network traffic again if no other policy blocks it.

| Event | Expected behavior when enabled |
| --- | --- |
| Connected | The tunnel remains available. The rule limits direct outbound traffic on covered adapters. |
| Connection loss | GVPN attempts another relay and updates the exception for the address being dialed. |
| Manual disconnect | Reconnection pauses. GVPN requests a block with no relay exception. |
| Normal tray exit | GVPN disconnects and requests removal of its rule. |
| Crash or Windows shutdown | The rule may persist. Restarting Windows alone may leave traffic blocked. |

## Check the rule

In PowerShell, inspect the rule and its address filters.

```powershell
$rule = Get-NetFirewallRule -DisplayName 'GVPN Kill Switch'
$rule | Format-Table DisplayName, Enabled, Direction, Action, Profile
$rule | Get-NetFirewallAddressFilter | Format-List RemoteAddress
```

GVPN applies the rule across firewall profiles. It excludes loopback, tunnel interfaces and the named GVPN TAP adapter from its adapter list. The block covers IPv6 and IPv4 except the selected relay address and limited broadcast. There is no general DNS exception. The relay exception applies to the IP address across ports and programs.

GVPN periodically reapplies the rule while connected. Firewall policy, other adapters, timing during rule replacement and failed updates can affect coverage. The tray label alone cannot verify leak protection.

## Recover access

First try turning the switch off in GVPN or using **Exit**. If the app cannot start and the rule remains, close GVPN and use an administrator PowerShell window to inspect the rule above. If you intend to restore direct access, remove only that rule.

```powershell
Get-NetFirewallRule -DisplayName 'GVPN Kill Switch' | Remove-NetFirewallRule -Confirm
```

Keep Windows Firewall enabled. Check `%APPDATA%\Sentinel\GVPN\vpn.log` for rule errors. See [Quick start](QUICKSTART.md) for normal operation.
