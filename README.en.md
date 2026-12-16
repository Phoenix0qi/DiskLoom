# DiskLoom

**Map Windows disk usage and preview file moves before applying them.** The desktop interface and offline handbook are currently in Simplified Chinese.

[Installer](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/DiskLoom-Setup.msi) · [Portable ZIP](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/DiskLoom-Portable.zip) · [SHA-256](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/SHA256SUMS.txt) · [简体中文](README.md)

![Paired treemaps show how moving 14 GiB and staging 12 GiB for the Recycle Bin changes a sample workspace](docs/media/preview.png)

[Watch the 28-second product tour](docs/media/tour.mp4) · Silent, with Simplified Chinese captions.

## Try the sample

On Windows 11 or 10 with .NET Framework 4.8+, install the per-user MSI or extract the portable archive. The packages are unsigned. Check the published hashes against `Get-FileHash` before running the files. Select **体验整理预演** on the start page to open an entirely fictional 128 GiB workspace.

- Drag in a folder to scan. Use **Ctrl+1** for the treemap or **Ctrl+6** for sunburst. Hover over the chart to locate the corresponding folder. Double-click to explore it.
- Use **Ctrl+K** to see the breakdown of file types. Filter by size, extension and path. Compare two saved snapshots with **Ctrl+D**.
- Mark files with **Ctrl+J**, review the queue with **Ctrl+R**, and open a side-by-side simulation with **Ctrl+M**. Unrelated items can be dimmed. Save the plan for later.
- Organize by type offline or request optional AI suggestions. Supported clients include configured Codex, Claude Code, DeepSeek Harness and Ollama installations. You can also copy the statistics and import a matching batch reply. Providers may transmit data and charge for usage.
- Models can suggest moves between numbered choices. Only you can propose recycling. Review the full confirmation sheet before applying a plan.

## Limits

Only a fresh scan of a supported local fixed drive can authorize operations within that scan. Imports and samples are read-only. No automatic overwrites or cross-drive moves. A stopped batch retains completed operations. A reverse preview is available in the current session for eligible moves. Restore recycled items in Windows. Keep independent backups.

Numbers are logical file sizes. Hard links, compressed files, inaccessible paths and the Recycle Bin can change how this compares with actual free space. Exports may contain private folder names even when the machine-specific root is omitted.

## Build

Use PowerShell on Windows with .NET Framework 4.8. No package restore is required.

```powershell
.\build.ps1
.\tools\Test.ps1
.\tools\Test-Msi.ps1
```

The optional website tools require Node.js. Run `node tests/SiteTests.cjs` to verify the demo math and local links, or `node tools/Preview.cjs` to serve the static site at the printed loopback address.

[License](LICENSE) · [Report an issue](https://github.com/Phoenix0qi/DiskLoom/issues) · [Security and privacy](SECURITY.md) · [Testing](TESTING.md)
