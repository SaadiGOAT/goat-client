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

## Copyright and licensing

Copyright © 2026 GOAT Client contributors. This project is maintained at [SaadiGOAT/goat-client](https://github.com/SaadiGOAT/goat-client).

The original launcher source is available under the [MIT License](LICENSE). If you redistribute the code or a substantial portion of it, keep the copyright and license notices.

## Branding and third-party materials

Please label forks and unofficial builds clearly and do not present them as releases from the GOAT Client maintainers. The source-code license is not permission to claim endorsement or rights in the names and logos of other projects.

Minecraft, Microsoft, Fabric, and the listed mods belong to their respective owners and have their own terms. The repository contains dependency metadata, not Minecraft or mod binaries, logos, or textures from those projects.

## Official downloads

This repository currently publishes source code only. There is no signed desktop download here yet. Do not assume a file distributed elsewhere is an official GOAT build.
