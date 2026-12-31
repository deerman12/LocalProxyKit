# Contributing

欢迎提交小范围补丁和脱敏测试。新代理软件请说明进程归属、本机端口来源、冲突处理及上游代码链接。切勿提交真实用户资料、备份、订阅、密钥或完整日志。

## Development

Build with 64-bit Windows, .NET Framework 4.8 and PowerShell. Keep C# compatible with the Framework compiler. Use UTF-8 for C# and XAML. Keep PowerShell scripts ASCII for Windows PowerShell 5.1.

```powershell
.\build.ps1 -Tests
```

Tests exercise fixture-only detection, isolated settings, mock proxy rejection paths on loopback and WPF state with injected services. No live Codex configuration or external service is required. Rendered UI examples are written to `out`. Review both languages before copying updated examples to `assets`.

A separate optional integration check is available in the **test binary only**. For a known, detected local proxy, `.\out\Tests.exe --probe 7897` makes a real TLS connection to `chatgpt.com:443` through that port. Substitute the confirmed local port. It never writes a profile. Do not run it in automated tests.

Changes must keep configuration scoped to the current user's Codex files. Add failure cases, guard existing proxy rules, and leave changes to system networking outside this project. Use synthetic data in tests and screenshots. Check [security guidance](SECURITY.md) before submitting a report.

## Maintainer release checklist

1. Confirm the right to distribute the code and icon. Review copyright attribution, README, compatibility notes, changelog, security contacts and version metadata.
2. Run `.\build.ps1 -Package` twice. Inspect the archive lists. Verify the two ZIP hashes against both `SHA256SUMS.txt` and the versioned checksum file from the same build. Extract the source ZIP into a clean location and run the tests again. Archives are not byte-for-byte reproducible across compiler runs. Checksums identify a specific build.
3. Use the source archive contents as the repository root, including `.github` and `.gitignore`. Keep local binaries, work folders, other projects and previous versions out of the repository. Enable private vulnerability reports. Protect release tags and restrict who can change workflows.
4. Review the [Windows workflow](.github/workflows/windows.yml). Pull requests, pushes to main and manual runs build and test with read access. Pushing a trusted `vX.Y.Z` tag matching the compiled version also creates a **draft** using the [GitHub CLI](https://cli.github.com/manual/gh_release_create). The write job downloads the same run's artifact without checking out or running project code. It verifies the expected archive names and checksums. Only the release step receives the token in its environment.
5. Check both archives, hashes, testing limits and release notes in the draft before publishing manually. If signing the binary separately, package and hash the signed build again. Do not represent an unsigned build as a verified publisher release.

Actions are pinned to the reviewed revisions of [checkout](https://github.com/actions/checkout/releases/tag/v7.0.1), [upload-artifact](https://github.com/actions/upload-artifact/releases/tag/v7.0.2) and [download-artifact](https://github.com/actions/download-artifact/releases/tag/v8.0.2). Review full commit IDs when updating them.
