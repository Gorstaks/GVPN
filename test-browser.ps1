# Run after build.ps1. No VPN process, firewall changes or network access.
param([string]$DirectoryFile)
$ErrorActionPreference = 'Stop'
[Reflection.Assembly]::LoadFrom("$PSScriptRoot\bin\Release\GVPN.exe") | Out-Null
$assembly = [GVPN.VpnManager].Assembly
if ($assembly.GetName().Version.ToString() -ne [Diagnostics.FileVersionInfo]::GetVersionInfo($assembly.Location).FileVersion) { throw 'Version mismatch' }
if ($assembly.GetManifestResourceNames() -notcontains 'openvpn/bin/directory.exe') { throw 'Missing TLS helper' }
if ($assembly.GetCustomAttributes([Runtime.Versioning.TargetFrameworkAttribute], $false)[0].FrameworkName -ne '.NETFramework,Version=v4.8') { throw 'Missing .NET TLS defaults' }
$profileText = "client`ndev tun`nproto tcp`nremote example.test 443`nup forbidden`n<ca>`ntest`n</ca>"
$encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($profileText))
$csv = (1..4 | ForEach-Object {
    "sample,192.0.2.$_,12,$_,${_}000000,Example,EX,1,0,0,0,0,0,0,$encoded"
}) -join "`n"
$static = [Reflection.BindingFlags]'Static,NonPublic'
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$parse = [GVPN.VpnManager].GetMethod('ParseServers',$static)
$items = $parse.Invoke($null,@($csv))
if ($items.Count -ne 4 -or $items[0].Config.Contains('forbidden') -or
    !$items[0].Config.Contains('remote 192.0.2.1 443')) { throw 'Profile parsing failed' }
if (!$items[0].Config.Contains('ping-restart 60')) { throw 'Missing heartbeat timeout' }
$custom = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("keepalive 15 90`n$profileText"))
$customItems = $parse.Invoke($null,@($csv.Replace($encoded,$custom)))
if ($customItems[0].Config.Contains('ping-restart')) { throw 'Conflicting heartbeat' }
if ($DirectoryFile) { $items = $parse.Invoke($null,@([IO.File]::ReadAllText($DirectoryFile))) }
if ($items.Count -lt 2) { throw 'Insufficient profiles' }
$form = [GVPN.VpnListForm]::new($null,$null)
try {
    $t = $form.GetType()
    $t.GetField('servers',$instance).SetValue($form,$items)
    $t.GetMethod('Populate',$instance).Invoke($form,$null)
    $grid = $t.GetField('grid',$instance).GetValue($form)
    $grid.Sort($grid.Columns[4],[ComponentModel.ListSortDirection]::Descending)
    if ($grid.Rows.Count -ne $items.Count) { throw 'Rows missing' }
    foreach ($row in $grid.Rows) {
        if ($row.Tag.IP -ne $row.Cells[1].Value) { throw 'Sorting mismatch' }
    }
    $t.GetField('search',$instance).GetValue($form).Text = 'no such country'
    if ($grid.Rows.Count -ne 0) { throw 'Filter failed' }
    Write-Output "Passed with $($items.Count) profiles"
} finally { $form.Dispose() }
$body = [GVPN.VpnManager].GetMethod('DirectoryBody',$static)
$response = "HTTP/1.1 200 OK`r`nContent-Length: 4`r`n`r`ntest"
if ($body.Invoke($null,@($response)) -ne 'test') { throw 'Valid response rejected' }
foreach ($bad in @($response.TrimEnd('t'), $response.Replace('200','302'))) {
    try {
        $body.Invoke($null,@($bad))
        throw 'Invalid directory response accepted'
    } catch {
        if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }
    }
}
Write-Output 'HTTPS response tests passed'

$ranking = [GVPN.VpnManager].Assembly.GetType('GVPN.ServerRanking')
$order = $ranking.GetMethod('Order',$static)
$pair = [Collections.Generic.List[GVPN.VpnServer]]::new()
$pair.Add([GVPN.VpnServer]@{Country='DE';DistanceKm=761;LocalMs=80})
$pair.Add([GVPN.VpnServer]@{Country='FI';DistanceKm=1992;LocalMs=54})
$pair.Add([GVPN.VpnServer]@{Country='JP';DistanceKm=9000})
if ($order.Invoke($null,@($pair,$false))[0].Country -ne 'DE') { throw 'Distance ordering failed' }
if ($order.Invoke($null,@($pair,$true))[0].Country -ne 'FI') { throw 'Latency ordering failed' }
Write-Output 'Ranking tests passed'
$locate = $ranking.GetMethod('Locate',$static)
if ($null -ne $locate.Invoke($null,@([ipaddress]'127.0.0.1'))) { throw 'Loopback unexpectedly geolocated' }
$au = $locate.Invoke($null,@([ipaddress]'1.0.0.0'))
if (!$au -or $au.Latitude -ne -27.48 -or $au.Longitude -ne 153.02) { throw 'IP index boundary lookup failed' }
$one = $locate.Invoke($null,@([ipaddress]'92.208.176.190'))
$two = $locate.Invoke($null,@([ipaddress]'5.175.252.2'))
if (!$one -or !$two -or $one.GetDistanceTo($two) -lt 1000) { throw 'Same-country endpoints should be distinct' }
$pair[0].IP = '92.208.176.190'
$pair[1].IP = '5.175.252.2'
$pair[2].IP = '127.0.0.1'
$rank = $ranking.GetMethod('Rank',$static)
$ordered = $rank.Invoke($null,@($pair,$false,$two))
if ($ordered[0].IP -ne $pair[1].IP -or $ordered[0].DistanceKm -ne 0 -or $null -ne $ordered[2].DistanceKm) { throw 'Distance ranking failed' }
$unknown = $rank.Invoke($null,@($pair,$false,$null))
if ($null -ne $unknown[0].DistanceKm) { throw 'Missing origin should clear distances' }
Write-Output 'IP geolocation tests passed'

# Two independent sessions use the same directory with different public IP locations.
$sample = "sample,92.208.176.190,12,1,1000000,Germany,DE,1,0,0,0,0,0,0,$encoded`n" +
          "sample,1.0.0.1,12,1,1000000,Australia,AU,1,0,0,0,0,0,0,$encoded"
$firstUser = $parse.Invoke($null,@($sample))
$secondUser = $parse.Invoke($null,@($sample))
$firstRank = $rank.Invoke($null,@($firstUser,$false,$two))
$secondRank = $rank.Invoke($null,@($secondUser,$false,$au))
if ($firstRank[0].Country -ne 'DE' -or $secondRank[0].Country -ne 'AU' -or
    $firstRank[0].DistanceKm -ge $firstRank[1].DistanceKm -or
    $secondRank[0].DistanceKm -ge $secondRank[1].DistanceKm) { throw 'Per-user ranking failed' }
Write-Output 'Independent German and Australian rankings passed'

$sampleType = [GVPN.VpnManager].GetNestedType('TapSample',[Reflection.BindingFlags]'NonPublic')
$flow = [GVPN.VpnManager].GetMethod('TrafficFlowing',$static)
function New-TapSample([string]$id,[long]$rx,[long]$tx,[long]$packets) {
    $value = [Activator]::CreateInstance($sampleType,$true)
    $sampleType.GetField('AdapterId',$instance).SetValue($value,$id)
    $sampleType.GetField('Received',$instance).SetValue($value,$rx)
    $sampleType.GetField('Sent',$instance).SetValue($value,$tx)
    $sampleType.GetField('Unicast',$instance).SetValue($value,$packets)
    return $value
}
$start = New-TapSample 'tap' 10000 10000 100
$active = New-TapSample 'tap' 13000 10300 105
if (!$flow.Invoke($null,@($start,$active))) { throw 'Active TAP traffic missed' }
foreach ($end in @(
    (New-TapSample 'tap' 10000 15000 100),
    (New-TapSample 'tap' 15000 10000 105),
    (New-TapSample 'tap' 100 200 3),
    (New-TapSample 'other' 16000 17000 125),
    (New-TapSample 'tap' 12000 10400 101))) {
    if ($flow.Invoke($null,@($start,$end))) { throw 'False TAP activity detected' }
}
Write-Output 'TAP traffic tests passed'
