# 代理识别与兼容性 / Proxy compatibility

工具先查看 IPv4 监听表和进程信息，再按已知客户端读取指定文件。不连接控制接口，不修改代理软件。以下链接供维护者核对不同版本的配置格式，程序不会访问这些链接。

Detection uses a local IPv4 listener snapshot and process metadata. Known client settings are read only when a matching engine is present. These upstream links are for maintainers. The utility never fetches them or contacts a controller.

| Product | Signal and file lookup | Unconfirmed fallback |
| --- | --- | --- |
| Clash Verge Rev | Verge engine or matching parent, `%APPDATA%\io.github.clash-verge-rev.clash-verge-rev`. Look for `mixed-port` in `clash-verge.yaml`, `verge_mixed_port` in `verge.yaml`, then `mixed-port` in `config.yaml`. | 7897 or 7890 |
| FlClash | FlClashCore or a matching engine under FlClash. Read `com.follow\clash\shared_preferences.json` under Roaming or Local AppData. Look for `patchClashConfig.mixed-port` or the legacy clash config. | 7890 |
| v2rayN | A recognized core with a v2rayN ancestor. Check `guiConfigs\guiNConfig.json` under the app directory or `%LOCALAPPDATA%\v2rayN` for `Inbound[0].LocalPort`. No assumption that the next port is HTTP. | 10808 |

A fallback must be the only common candidate on that engine and requires a manual selection. A conflicting explicit port is never replaced by a guess. A lone process named xray or sing-box is insufficient. Multiple choices require user input. For portable installs, custom engines and alternate versions, enter the HTTP or mixed port manually.

只接受从 `127.0.0.1` 可用的 IPv4 回环或通配监听。端口有多个进程、所选进程已变化或端口不存在时不写入。候选端口不代表 HTTP 代理已经可用。手动模式也必须通过相同的连接测试。无法阻止其他程序在配置后接管该端口，请只在可信设备上使用。

## Verification

The utility connects a TCP socket to `127.0.0.1` and requests an [HTTP CONNECT tunnel](https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.6) to `chatgpt.com:443`. It requires a 2xx reply, then performs a [TLS client handshake](https://learn.microsoft.com/en-us/dotnet/api/system.net.security.sslstream.authenticateasclient?view=netframework-4.8.1) with Windows trust and hostname validation. Revocation checking is not requested. No HTTP application request follows. The proxy may still route the destination directly or via a different node.

A new check runs before each apply. A port or PID change invalidates the result. No successful check is required for offline undo. The test is independent of the running Codex app and cannot establish which route every client component actually uses.

## Reference implementations

- Clash Verge Rev [application directories](https://github.com/clash-verge-rev/clash-verge-rev/blob/dev/src-tauri/src/utils/dirs.rs) and [mixed port settings](https://github.com/clash-verge-rev/clash-verge-rev/blob/dev/src-tauri/src/config/verge.rs).
- FlClash [Windows application identity](https://github.com/concord-net/FlClash/blob/main/windows/runner/Runner.rc), [preference key](https://github.com/concord-net/FlClash/blob/main/lib/common/constant.dart) and [Clash configuration](https://github.com/concord-net/FlClash/blob/main/lib/models/clash_config.dart).
- v2rayN [core names](https://github.com/2dust/v2rayN/blob/master/v2rayN/ServiceLib/Manager/CoreInfoManager.cs), [configuration paths](https://github.com/2dust/v2rayN/blob/master/v2rayN/ServiceLib/Common/Utils.cs), [V2Ray inbound](https://github.com/2dust/v2rayN/blob/master/v2rayN/ServiceLib/Services/CoreConfig/V2ray/V2rayInboundService.cs) and [sing-box inbound](https://github.com/2dust/v2rayN/blob/master/v2rayN/ServiceLib/Services/CoreConfig/Singbox/SingboxInboundService.cs).
- Windows [junction metadata](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_reparse_data_buffer) and [read-only reparse point query](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_get_reparse_point).

The settings format used by Codex is an implementation detail. This project makes no compatibility promise for future releases.
