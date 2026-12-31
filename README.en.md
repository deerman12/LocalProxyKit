# LocalProxyKit

**A local proxy for Codex on Windows** · [简体中文](README.md) · [Changes](CHANGELOG.md) · [MIT](LICENSE)

Point the Microsoft Store version of Codex at an existing local HTTP or mixed proxy. Keep launching Codex from its original icon. The utility can exit after setup. Windows system proxy and TUN are optional.

Independent community project, unaffiliated with OpenAI or any proxy vendor. No proxy engine, subscription or network service is bundled.

![English interface with sample settings](assets/ready-en.png)

Version 3.2.0 shows the selected port and four status rows in one column. Check the connection, desktop app, client proxy and backend proxy (.env) at a glance.

## Quick start

Designed for Windows 10 / 11 x64, .NET Framework 4.8 and the default Store app profile. Use a standard Windows account. This build is unsigned. Check a trusted copy of the release checksums and follow your organization's software policy.

1. Extract `LocalProxyKit-v3.2.0-win-x64.zip`. Share that archive only. Each person runs setup on their own account.
2. Use Codex at least once. Save your work, exit ChatGPT and Codex from the system tray and close running Codex CLI sessions.
3. Start a trusted local proxy. Open `LocalProxyKit.exe`. Verify the suggested port or select one if multiple proxies are running. Manual accepts just the numeric HTTP or mixed port.
4. Choose **Apply**. The utility tests the connection, then backs up and updates the files that need changes if the test passes. Once saved, close the utility, keep the proxy running and launch Codex as usual.

## How the main button works

| Button | When it appears | What it does |
| --- | --- | --- |
| Apply | One or both files need changes | Tests the proxy and updates only the files that need changes. Quit the app and CLI before applying |
| Test connection | Both files match | Tests without saving, even while Codex is running |
| Retry | A connection test failed | Repeats the original action. An Apply retry continues setup if the test passes. A Test connection retry never writes files |

Click the app icon at the top left to open the menu. Press `F1` for help or `Ctrl+D` for dark or light mode. Use the language button at the top right to switch between English and Chinese. Language and theme choices last for the current session only.

Opening or refreshing the utility does not run a proxy test. Each write requires a fresh HTTP CONNECT tunnel through the selected port and a verified TLS handshake with `chatgpt.com:443`. The test sends no prompts, credentials or application data. A pass does not guarantee authentication, connectivity to every service or a particular exit IP.

## Compatibility

| Proxy | Detection | Validation in 3.0 |
| --- | --- | --- |
| Clash Verge Rev | Mixed port | Live Windows detection and TLS test on one machine, plus fixtures |
| FlClash | Mixed port when available | Upstream code review and fixtures |
| v2rayN | First local inbound when available | Upstream code review and fixtures |
| Other clients | Manual port on `127.0.0.1` | Simulated HTTP proxy responses |

Use an unauthenticated IPv4 loopback HTTP proxy that accepts CONNECT. SOCKS-only, remote, IPv6-only and authenticated endpoints are unsupported. Avoid control and DNS ports. A process name cannot identify a trusted proxy on its own. See [detection details](docs/Compatibility.md).

## Files and privacy

- The root `proxy` member in `%LOCALAPPDATA%\Packages\OpenAI.Codex_2p2nqsd0c76g0\LocalCache\Roaming\Codex\web\Codex\Default\Preferences`. A validated cross-volume Store cache is supported.
- Proxy entries in `%USERPROFILE%\.codex\.env`. A new file uses three values. The example below assumes port 7890.

```dotenv
HTTP_PROXY="http://127.0.0.1:7890"
HTTPS_PROXY="http://127.0.0.1:7890"
NO_PROXY="localhost,127.0.0.1,::1"
```

Existing custom bypass entries are retained. The tool also checks and synchronizes existing `ALL_PROXY`, `WS_PROXY` and `WSS_PROXY` values. Changing an existing nonempty local HTTP proxy requires confirmation. Conflicting client proxy rules, remote proxies or ambiguous formats stop the operation. Only changed files get adjacent backups and temporary files. **Backups may contain secrets. Never share them.**

The utility leaves system proxy settings, Windows environment variables, DNS, routing, firewall, TUN, browsers and proxy apps untouched. CLI sessions sharing this Codex home and processes launched by Codex may use its proxy variables. System proxy or TUN settings you enable separately may affect other software. Verify network policy independently when IP consistency matters.

## Updates and undo

No action is needed after an update if Codex still works. If it fails, refresh to check the port and file status. When both files match, use **Test connection**. A matching profile does not guarantee that a future client still reads these internal preferences.

Quit the apps before changing ports. Use **Undo** and apply again. Offline undo covers only settings with compatible adjacent `.codex-native-v2-*.bak` or `.codex-native-v3-*.bak` backups. Paired `-both` markers must stay together. Other edits are retained. Successful undo removes the used backups. Keep all files if a conflict or interrupted operation occurs. Deleting the utility leaves the configuration intact.

## Build

From the source root on Windows x64, use PowerShell and the .NET Framework 4.8 compiler. There is no external package restore.

```powershell
.\build.ps1 -Tests
.\build.ps1 -Package
```

The first command creates `out\LocalProxyKit.exe` and runs offline tests. The second builds, tests and produces the Windows and source ZIPs, `SHA256SUMS-v3.2.0.txt` and `SHA256SUMS.txt` in `dist`. Compare hashes from the same build with `Get-FileHash .\dist\LocalProxyKit-v3.2.0-*.zip -Algorithm SHA256`.

[Contributing and releases](CONTRIBUTING.md) · [Security and recovery](SECURITY.md) · [Quick start](docs/QuickStart.txt)
