# Third-Party Components & Licenses

This repository contains the open-source installer source code (`Setup.cs`, `SelfTests.cs`, `Pack.cs`, `UnpackDistro.ps1`, `BUILD.cmd`) licensed under the **MIT License**.

Release builds fetch or bundle verified upstream components from third-party projects:

| Component | Version / Pin | License | Upstream |
| :--- | :--- | :--- | :--- |
| **Sunbird** (`sunbird.exe`, `phoenix.dll`, 13 official `.wasm` plugins) | `v0.8.5` (`2026.12.17.1810-f215d3acb`) | EUPL-1.2 | https://github.com/sunbird-tools/sunbird |
| **Sunbird Plugins** (`fakenitro.wasm`, `message-logger.wasm`) | `v0.5.1` | EUPL-1.2 | https://github.com/sunbird-tools/plugins |
| **ServerInfo** & **ShowHiddenThings** (`.js` community plugins) | Commit `44cea245` | GPL-3.0-or-later | https://github.com/mikhailfur/phoenix-plugins |
| **Discord Phoenix** (Windows x64 client) | `2.0.101321` | Proprietary (Discord Inc.) | https://stable.dl2.discordapp.net/distro/phoenix/stable/win/x64/2.0.101321/full.distro |

This is an unofficial community installer and is not affiliated with or endorsed by Discord Inc.
