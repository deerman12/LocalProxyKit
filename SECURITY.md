# 安全与隐私 / Security and privacy

**不要公开粘贴真实配置、订阅、节点、访问令牌、日志或备份。** 普通问题请提供版本号、错误提示和脱敏复现步骤。安全问题优先使用仓库的私密漏洞报告功能。若未启用，请仅在公开讨论中询问安全联系方式，勿公开漏洞细节。

For security issues, use private vulnerability reporting if the repository has it enabled. Otherwise, request a private contact without disclosing details publicly. Provide a minimal reproducer with invented values. Never attach real profiles, subscriptions, personal data, keys or backups.

## Access and trust

- Run as the current user. There is no service, scheduled task, launcher, background proxy, telemetry or update check. The UI reads current-session client state, IPv4 listeners, process names and ancestry, selected proxy app settings and Windows proxy/PAC indicators. It does not determine TUN status.
- Detection reads bounded local data in memory. It looks at the first 16 KiB of a relevant YAML file at most, or a JSON settings file up to 1 MiB. A settings file may contain unrelated private data. It is never copied to a report or sent to the test endpoint.
- A test contacts `chatgpt.com:443` via the chosen local proxy. The proxy sees that destination and can log activity. Windows trust decisions and proxy routing are outside this utility's control. A successful handshake does not identify the operator or guarantee the exit IP.
- Configuration targets default user folders on fixed drives. Custom `CODEX_HOME`, network shares, unknown reparse points and ambiguous file formats are unsupported. The sole supported junction is the Store package's `LocalCache` pointing to the same account and package under `WpSystem` on a fixed volume. The target is independently checked.
- Use a trusted account and local proxy. Listener checks and repeated file comparisons help with accidental changes. They cannot defend against a hostile process with the user's privileges. The program does not monitor what happens after it exits.

## Files and recovery

Only changed files get adjacent backups named `.codex-native-v3-<port>[-both][-new].bak` after the original file name. A `-new` marker is empty and means the corresponding `.env` did not exist. Other backups contain the full prior file. Treat backups and any leftover `.tmp` files like credentials. Keep them private.

Each file is written through a temporary file in its own directory. The tool attempts to roll back on ordinary failures. A power loss or process termination can interrupt a multi-file update. No cross-file atomicity is guaranteed.

1. If something goes wrong, stop editing, quit the apps and preserve the current files and all backups privately.
2. Use **Undo** only after checking which files it lists. A paired update requires both matching backups. Manually changed proxy values can prevent automatic undo.
3. If a backup is missing or conflicting, recover the original matching copy from your private backup first. Never rename an unrelated backup to force a match. If recovery is impossible, review only the root `proxy` member and the relevant proxy keys in `.env` with a trusted administrator. Avoid restoring an entire old profile over newer settings.

异常中断后先退出客户端，在安全位置保留原文件、当前文件和备份。核对撤销对话框列出的文件。`-both` 备份缺失时请先找回对应文件。不要用其他人的备份、改名强行匹配或直接覆盖整份个人配置。若没有可用备份，请让可信管理员逐项核对代理字段。
