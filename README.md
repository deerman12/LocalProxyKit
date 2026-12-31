# LocalProxyKit

**Windows 版 Codex 独立代理配置工具**　·　[English](README.en.md)　·　[更新记录](CHANGELOG.md)　·　[MIT](LICENSE)

让 Codex 使用已运行的本机 HTTP 或混合代理端口。配置后仍然从原版图标启动，工具可以关闭。无需启用 Windows 系统代理或 TUN。

独立社区项目，与 OpenAI 和各代理软件厂商无隶属关系。工具不提供代理服务，也不包含代理内核、节点或订阅。

![LocalProxyKit 首次配置界面，模拟数据](assets/ready-zh.png)

[部分匹配](assets/partial-zh.png) · [深色模式](assets/done-dark.png)

3.2.0 采用单列布局。选好本机端口后，可直接查看代理连接、Codex 桌面端、客户端代理和后端代理（.env）四项状态。

## 第一次使用

适用于 Windows 10 / 11 x64、.NET Framework 4.8 及使用默认用户目录的商店版 Codex。请用普通用户运行。当前版本未做代码签名，请核对可信来源的校验值并遵守单位软件政策。

1. 下载 `LocalProxyKit-v3.2.0-win-x64.zip` 并解压。给同事时直接分享该 ZIP，每个人在自己的账户完成配置。
2. 至少打开过一次商店版 Codex。保存工作，从系统托盘退出 ChatGPT 和 Codex，关闭运行中的 Codex 命令行会话。
3. 启动可信的本机代理软件。打开 `LocalProxyKit.exe`，核对软件名称和端口。有多个候选时请自行选择。识别不到时切换到「手动输入」，只填 HTTP 或混合端口的数字。
4. 点击「一键配置」。工具先测试连接，通过后备份并保存需要修改的文件。保存成功后关闭工具，保持代理软件运行，从原版图标启动 Codex。

## 右下角的按钮

| 按钮 | 何时出现 | 点击后的操作 |
| --- | --- | --- |
| 一键配置 | 一份或两份配置尚未匹配 | 测试通过后仅更新未匹配的文件。客户端或命令行仍在运行时无法写入 |
| 测试连接 | 两份配置都已匹配 | 仅测试连接，不写文件。Codex 运行时也能使用 |
| 重新测试 | 上一次连接测试失败 | 重试原操作。若由「一键配置」发起，通过后会继续配置。若由「测试连接」发起，重试也只做测试 |

点击左上角应用图标打开菜单。按 `F1` 查看帮助，按 `Ctrl+D` 切换深浅色主题。右上角可切换中英文。语言和主题选择仅在本次运行期间生效。

仅打开或刷新工具不会发起代理测试。每次保存前都会重新通过所选端口向 `chatgpt.com:443` 建立 HTTP CONNECT 隧道并验证 TLS。不会提交聊天内容、令牌或代理密码。测试成功只说明当时能建立此连接，无法证明登录、所有服务域名或最终出口 IP 符合预期。

## 支持范围

| 代理软件 | 操作 | 3.0 验证范围 |
| --- | --- | --- |
| Clash Verge Rev | 自动查找混合端口 | 一台 Windows 主机实际识别和 TLS 测试，另有模拟用例 |
| FlClash | 尝试读取混合端口，必要时手填 | 上游代码核对和模拟配置 |
| v2rayN | 尝试读取第一个本地入站端口，必要时手填 | 上游代码核对和模拟配置 |
| 其他代理 | 手填 `127.0.0.1` 的 HTTP 或混合端口 | 模拟 HTTP 代理测试 |

限支持 HTTP CONNECT 的本机 IPv4 端口，无认证。纯 SOCKS、远程代理、仅 IPv6 和需要账号密码的代理不支持。不要填写控制接口、DNS 或订阅地址。进程名和端口仅用于辅助识别，请核对自己信任的软件。详见[识别逻辑与限制](docs/Compatibility.md)。

## 写入范围

- 当前用户商店版配置 `%LOCALAPPDATA%\Packages\OpenAI.Codex_2p2nqsd0c76g0\LocalCache\Roaming\Codex\web\Codex\Default\Preferences` 的根级 `proxy` 字段。保留其他偏好项。支持经过核对的 Windows 跨盘 `LocalCache` 目录。
- `%USERPROFILE%\.codex\.env` 的代理变量。新文件默认仅写以下三项，示例端口为 `7890`。

```dotenv
HTTP_PROXY="http://127.0.0.1:7890"
HTTPS_PROXY="http://127.0.0.1:7890"
NO_PROXY="localhost,127.0.0.1,::1"
```

- 已有 `NO_PROXY` 的自定义条目会保留并补齐本机地址。若已有 `ALL_PROXY`、`WS_PROXY` 或 `WSS_PROXY`，工具也会检查并同步这些变量。替换已有非空本机 HTTP 地址前需要确认。检测到其他代理、自定义客户端规则或无法安全处理的格式会停止。
- 只有需要修改的文件才会在同目录生成备份和写入用的临时文件。**备份可能含密钥等敏感信息，请勿分享。**

工具不修改 Windows 系统代理、系统或用户环境变量、DNS、路由、防火墙、TUN、浏览器或代理软件设置。使用同一 `.codex` 的命令行工具及 Codex 启动的子进程可能读取或继承代理变量。其他应用仍会受到用户自行开启的系统代理或 TUN 影响。对出口 IP 有要求的环境请单独核验网络策略。

## 更新与撤销

- 更新 Codex 后使用正常就不必重跑。若连接异常，可点「重新检测」核对端口和文件状态。两项都匹配时，点「测试连接」检查网络。`Preferences` 是内部格式，未来版本可能重置、忽略或更改它。界面显示匹配仅代表两份文件内容匹配。
- 换端口前，先退出客户端和命令行，点「撤销配置」，再选择新端口。撤销可离线进行，只恢复有兼容备份的代理项，保留后来新增的无关设置。成功后清理用过的备份。
- 能识别 v2 的 `.codex-native-v2-*.bak` 和 v3 的 `.codex-native-v3-*.bak`。没有相应备份的手动设置无法自动撤销。两份标有 `-both` 的备份须成对保留。遇到冲突或中断，请先保留配置和所有备份并按[安全说明](SECURITY.md)排查。
- 工具无常驻进程。删除程序不会撤销已写入的设置。

## 从源码构建

在 Windows x64 上用 PowerShell 进入源码根目录，不需要下载第三方依赖。编译使用 .NET Framework 4.8 自带的 64 位 C# 编译器及 WPF。

```powershell
.\build.ps1 -Tests
.\build.ps1 -Package
```

第一条构建 `out\LocalProxyKit.exe` 并运行离线测试。第二条重新构建并测试，在 `dist` 生成 Windows 分发包、源码包及校验文件 `SHA256SUMS-v3.2.0.txt` 和 `SHA256SUMS.txt`。可用 `Get-FileHash .\dist\LocalProxyKit-v3.2.0-*.zip -Algorithm SHA256` 核对同一批次的校验值。

[参与开发和发布](CONTRIBUTING.md) · [安全与隐私](SECURITY.md) · [快速使用说明](docs/QuickStart.txt)
