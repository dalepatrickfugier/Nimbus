# Nimbus installer (WiX / MSI)

Builds `Nimbus-1.0.0.msi`, a standard Windows Installer package for Nimbus.

## What it installs

- App files into **`C:\Program Files\Nimbus`** (per-machine; the installer requests
  elevation / UAC).
- A **Start menu shortcut** ("Nimbus").
- An **Add/Remove Programs** entry with the Nimbus icon and a working uninstaller.
- Clean **in-place upgrades** (installing a newer version replaces the old one;
  downgrades are blocked with a message).

The wizard (WixUI_InstallDir) shows a welcome page, the license ([license.rtf](license.rtf) —
replace with your real terms), an install-folder chooser, and a finish page.

## Prerequisites (one-time, no admin needed)

The build uses **WiX v5** (deliberately — it predates the WiX v7 "Open Source
Maintenance Fee" EULA and stays fully free/open-source):

```pwsh
dotnet tool install --global wix --version 5.0.2
wix extension add -g WixToolset.UI.wixext/5.0.2
```

## Build

```pwsh
pwsh ./installer/build.ps1
```

This publishes the app framework-dependent (win-x64, no symbols) into `installer/app`,
then compiles `Nimbus.wxs` into `Nimbus-1.0.0.msi`.

## .NET runtime requirement

This installer is **framework-dependent**, so the target machine needs the
**.NET 10 Desktop Runtime (x64)**. If it's missing, Windows automatically shows a
prompt with a download link when the app is first launched. Download:
<https://dotnet.microsoft.com/download/dotnet/10.0> (choose ".NET Desktop Runtime").

To ship without that dependency, publish self-contained instead
(`--self-contained true`) — the MSI grows to ~150 MB but needs no runtime.

## Install / uninstall from the command line

```pwsh
msiexec /i Nimbus-1.0.0.msi              # interactive
msiexec /i Nimbus-1.0.0.msi /qn          # silent
msiexec /x Nimbus-1.0.0.msi /qn          # silent uninstall
```

## Bumping the version

Update `<Version>` in [`../src/Nimbus/Nimbus.csproj`](../src/Nimbus/Nimbus.csproj) — that's the
single source of truth. `build.ps1` reads it and passes it into the MSI (`Nimbus.wxs` uses
`$(var.Version)`), so the installer version always matches the built assembly. To build a
one-off version without editing the csproj, pass `-Version 1.2.3` to `build.ps1`.

Keep the `UpgradeCode` GUID in `Nimbus.wxs` **unchanged** so upgrades are detected.
