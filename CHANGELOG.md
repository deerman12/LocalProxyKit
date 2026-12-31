# Changelog

## 3.2.0

- The compact black, white and green window keeps proxy selection and all four status rows in a single column. Client and backend (.env) settings are shown separately.
- **Apply** tests the selected proxy before saving. Once both files match, the same button becomes **Test connection** for a read-only check. **Retry** repeats the failed action and preserves its write or test-only behavior.
- Click the app icon for the menu. Press `F1` to open help or `Ctrl+D` to switch themes. The language control stays at the top right.
- Existing working settings need no changes. Run setup separately for each Windows user.

## 3.1.0

- The redesigned window shows the local port and the number of matching Codex files (`Preferences` and `.env`) side by side. **Test proxy** checks connectivity separately.
- Added in-app help and a dark theme. Language and theme choices last for the current session only.
- Proxy detection, network tests, configuration writes and undo work as in 3.0.0. Existing configurations need no changes for this update.

## 3.0.0

- Automatic candidates for Clash Verge Rev, FlClash and v2rayN. Manual HTTP or mixed port entry stays in place on refresh.
- Required CONNECT and TLS verification before applying. No proxy test on launch. Selection is explicit when multiple candidates exist.
- Bilingual UI with separate listener, client, profile and `.env` status. Local-only writes, paired backups and offline undo with v2 backup recognition.
- Support for a validated cross-volume Windows Store cache. Refuse ambiguous paths, conflicting proxy rules and concurrent edits.
- Independent LocalProxyKit branding, MIT license, offline tests, source archives and Windows CI with draft releases.

### 从 v2 升级

配置仍然有效时可以继续使用，无需为了升级工具重新写入。撤销仅覆盖工具能识别且有备份的设置。旧启动器的独立用户目录、快捷方式和手工备份不会自动迁移或删除。

### Validation limits

Live proxy detection and TLS were checked with Clash Verge Rev. FlClash and v2rayN use synthetic fixtures. The new setup and rollback paths were exercised with temporary profiles. Real account login, every client update, and simultaneous browser traffic are outside that test scope.
