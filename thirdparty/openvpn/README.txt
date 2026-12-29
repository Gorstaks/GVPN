Bundled OpenVPN for GVPN
========================

Client:  OpenVPN 2.7.9, from OpenVPN-2.7.9-I001-amd64.msi (community release, signed by OpenVPN Inc.)
Driver:  TAP-Windows6 9.27.0, from dist.win10.zip of https://github.com/OpenVPN/tap-windows6/releases
         (zip SHA-256 36E2609B7CEEFEDCB978CE5C48CAF9E0E5AF83423717C4E2E3C1D7EBCA8F62A5;
         tap0901.sys/.cat signed by Microsoft Windows Hardware Compatibility Publisher)
License: GPLv2, see license.txt. Sources: https://github.com/OpenVPN/openvpn,
         https://github.com/OpenVPN/tap-windows6

The standalone release embeds this bundle and extracts it to
%ProgramFiles%\GVPN\openvpn. Sentinel-managed installations can supply the
same directory layout beside GVPN.exe. See ../../QUICKSTART.md for setup.

GVPN selects TAP-Windows6 and disables DCO for compatibility with VPN Gate
profiles that use AES-128-CBC. The adapter is named "GVPN TAP".

Contents
  bin\openvpn.exe, libcrypto-3-x64.dll, libssl-3-x64.dll, libpkcs11-helper-1.dll,
      vcruntime140.dll        - OpenVPN client runtime
  bin\tapctl.exe              - creates/removes the "GVPN TAP" adapter
  drivers\tap-windows6\       - OemVista.inf, tap0901.sys, tap0901.cat (amd64)

Updating: replace the files from newer releases. The repository root build.ps1 refuses to package any
.exe/.dll/.sys/.cat here that lacks a valid Authenticode signature.
