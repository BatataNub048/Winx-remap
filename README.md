# Winx Control Overhaul

[Leia em português brasileiro](README.pt-BR.md)

An unofficial community mod for **Winx Club – Moonlight Quest**. It is independent of the game's developers and publishers.

**0.1.3** supports the Windows x64 Steam edition, App ID **5189950**, build **27062186** (Unity 6000.3.18f1, IL2CPP). New Steam builds require verification before installation.

| Profile | Controls |
|---|---|
| Split (recommended) | Space jumps, F interacts, G takes off or lands, and left click casts the fireball. Interaction prompts and the spell HUD follow the active bindings. |
| Original | Uses the game's native bindings. |

## Install, update, or remove

1. Download the installer ZIP and its SHA-256 from [GitHub Releases](https://github.com/BatataNub048/Winx-remap/releases). Verify the ZIP with `certutil -hashfile "Winx Control Overhaul - 0.1.3.zip" SHA256` and compare the result with the published checksum.
2. Close the game, extract the entire ZIP and open **Install.bat**. Confirm the detected game folder or select the folder containing `WCMQ.exe` under a Steam library's `steamapps/common`.
3. Choose **1** to install or update. The installer downloads the official pinned loader if needed. An internet connection is necessary for the first download. You can provide the matching official ZIP with `-LoaderZip` when invoking the script directly.
4. Start the game through Steam. Use **2** or **3** to switch profiles, **4** to check the build and installed DLL, **5** to collect diagnostics, or **6** to uninstall with the game closed.

The BAT uses Windows PowerShell 5.1. It respects Windows execution policy, so Windows can block the unsigned script under Restricted or a signing policy. Use an environment authorized to run it. The installer uses normal write permissions for the Steam library.

## Configure

With the game closed, edit `BepInEx/config/WinxControlOverhaul.json`. Supported settings are `profile` (`split` or `original`), `jump` and `interact` (lists of Unity Input System binding paths such as `<Keyboard>/space`), and `flightKeyWhenFReserved` (replacement keyboard key when F is reserved by split controls). Jump and Interact must use different paths. A custom controller requires bindings for both actions. Option **8** backs up the JSON and restores defaults. `interactionDiagnostics` defaults to false. Leave `probe` at its default.

## Compatibility and support

A preexisting loader is reused only if its required files match the pinned BepInEx build. Matching shared files and other mods are preserved. Unknown proxies, modified loader files and unverified game builds cause a refusal with details. An interrupted managed install or update is recovered when the installer next runs with the game closed. Game binaries and saves are outside the installer's ownership.

The project owner confirmed the 0.1.3 corrections in campaign. Targeted laboratory tests covered the mission gate, key isolation and glyph fallback. See [test scope](docs/VALIDATION.md) for what the distribution tests exercised and what remains unverified.

Report problems or suggestions in [GitHub Issues](https://github.com/BatataNub048/Winx-remap/issues). Include the build, profile, device, scene, steps, expected result and actual result. Review logs for personal information before sharing them. For build steps and dependency notices, see [BUILD](docs/BUILD.md) and [THIRD PARTY](docs/THIRD-PARTY.md).
