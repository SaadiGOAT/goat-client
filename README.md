# GOAT Client — Windows launcher preview

Independent Minecraft: Java Edition launcher project. This source preview covers the
Windows launcher, its profile tooling, and pinned file checks for Minecraft 1.21.11
and Fabric. It is not affiliated with Mojang or Microsoft.

The preview does **not** implement account sign-in or direct game launch yet. It
does not contain Minecraft game files, mods, the private studio, or player data.

## Build locally

Windows x64 with the .NET Framework 4.x compiler and PowerShell:

```powershell
.\build.ps1
```

The build emits an unsigned executable in `out\`. Follow your normal device
security policy. Do not disable Windows protections to test the preview.
The included JSON manifests describe dependencies; build does not download them.
Profile repair can obtain verified files from their respective upstream hosts,
only after the launcher asks for confirmation.

## Ownership

The proposed open-source license applies only to original GOAT launcher source
in this release. Minecraft, Fabric, and identified mods retain their respective
owners and terms; no binaries or textures from those projects are distributed here.

