<div align="center">

<img src="docs/mark.svg" alt="盘序的 D 形图标" width="76">

# 盘序 DiskLoom

**看清磁盘占用，整理前先预演。**

免费开源的 Windows 磁盘可视化与文件整理工具。支持离线扫描、快照对比和可选的 AI 建议。

[下载安装版 MSI](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/DiskLoom-Setup.msi)　·　[便携版 ZIP](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/DiskLoom-Portable.zip)　·　[发布记录](https://github.com/Phoenix0qi/DiskLoom/releases)　·　[English](README.en.md)

<img src="docs/media/preview.png" alt="整理前后两张矩形图并排显示，下载目录中的 14 GiB 素材重新归档，12 GiB 进入回收预演">

[观看 28 秒演示](docs/media/tour.mp4)　·　*内置示例「创作空间」· 只改计划，确认前不会移动原件。*

</div>

## 先体验，再扫描

1. 在 [GitHub Releases](https://github.com/Phoenix0qi/DiskLoom/releases/latest) 选择 **MSI** 安装到当前用户，或解压 **ZIP** 打开 `DiskLoom.exe`。推荐 64 位 Windows 11，兼容目标还包括 Windows 10。需要 .NET Framework 4.8 或更高版本。
2. 点首页的 **体验整理预演**。试着把航拍视频放回「旅行影像」，在矩形图和环形图之间切换。示例中所有文件名和容量均为虚构。
3. 拖入一个文件夹。把指针移到一块色块上，左侧目录会跟着高亮。双击进入目录，按中键返回。按 `Ctrl+K` 查看所选项目的本地分析。
4. 选中文件，按 `Ctrl+J` 加入待整理。按 `Ctrl+M` 规划移动和回收。可以自己拖动、按类型归档，或逐条选择 AI 建议。
5. 查看整理前后对比，按需保存计划。需要真正执行时，核对每条源路径、目标与数量。**原件请先备份。**

当前发行包未作代码签名，Windows 可能显示未知发布者。请从本仓库下载，并使用 [SHA256SUMS.txt](https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/SHA256SUMS.txt) 核对文件。哈希用于检查下载内容是否一致。

```powershell
Get-FileHash -Algorithm SHA256 .\DiskLoom-Setup.msi
Get-FileHash -Algorithm SHA256 .\DiskLoom-Portable.zip
```

## 不同问题，用不同的图

| 找到最大项 | 看懂目录层级 |
| --- | --- |
| [![浅色矩形图](docs/media/map-0.png)](docs/media/map-0.png) | [![深色环形图](docs/media/rings.png)](docs/media/rings.png) |
| 矩形面积表示逻辑大小。按分支或文件类型着色，可下钻到单个项目。 | 圆环由内向外展开。当前层和子层可以一起查看。 |
| **按目录看类别构成** | **比较两次扫描** |
| [![离线分类](docs/media/types.png)](docs/media/types.png) | [![快照比较](docs/media/changes.png)](docs/media/changes.png) |
| 汇总整个子树的 12 类文件。混合内容、空目录和明细不全分别说明。 | 支持文件名加大小、相对路径两种比较方式，可导出差异 CSV。 |

### 能预演的操作

- **手动整理**　从表格、图表或预演清单拖动文件，选择已有文件夹或输入新目录。待整理以外的内容可以变灰。标记为「保留」的项目受保护。
- **离线建议**　不需要模型。按扩展名、文件名和同目录线索分类，再按类别生成归档预演。
- **AI 建议**　可接入已配置的 Codex、Claude Code、DSH 或 Ollama，也可复制请求到其他 AI，再粘贴本批次的 JSON。默认只附统计，发送前可检查具体内容。一次至多 32 项。
- **核对并执行**　AI 只能从预设去向中建议移动。你决定采用哪些，回收由你手动选择。导入快照和示例只能预演。执行限于本次扫描的本机固定磁盘范围，检查内容变化、目标冲突、链接和受保护目录，逐项确认后再改动。

[查看双环预演](docs/media/preview-rings.png)　·　[待整理清单](docs/media/queue.png)　·　[AI 界面与示例回复](docs/media/advice.png)　·　[更多截图](docs/media)

### 先理解大小和恢复范围

- 同盘移动不会减少总占用。回收会减少当前图谱中的文件量，回收站仍会占用磁盘。示例里从 128 GiB 到 116 GiB 的是整理范围内的逻辑大小。
- 执行遇到错误或中途停止时，已完成的步骤会保留。查看操作记录，重新扫描后可在当前会话预演移回最近成功移动的项目。回收请在 Windows 回收站还原。
- 普通扫描只读取元数据。核对重复内容、查找原文会读取对应文件。快照不包含正文，无法作为文件备份。默认省略物理根路径，仍含名称及相对路径。
- `Ctrl+Z` 撤销标记或预演编辑，`Ctrl+Y` 重做预演。更换程序版本不会撤销已经执行的文件操作。更多细节见 [安全与隐私](SECURITY.md)。

## 常用入口

| 任务 | 快捷键 |
| --- | --- |
| 扫描、导入、保存快照、比较 | `Ctrl+Shift+O`、`Ctrl+O`、`Ctrl+S`、`Ctrl+D` |
| 矩形图、清单、类型、文件夹、重复、环形图 | `Ctrl+1` … `Ctrl+6` |
| 搜索、组合条件、命令面板 | `Ctrl+F`、`Ctrl+Shift+F`、`Ctrl+P` |
| 本地分析、AI 解读 | `Ctrl+K`、`Ctrl+Shift+K` |
| 标记、待整理清单、预演 | `Ctrl+J`、`Ctrl+R`、`Ctrl+M` |
| 界面缩放、还原、离线手册 | `Ctrl` 加减号、`Ctrl+0`、`F1` |

右上角可选择三套浅色和三套深色主题。「更多」里可以切换平滑滚动、关闭收至托盘、查看扫描报告和管理本机记录。Windows 11 的系统背景按系统版本和设置启用。

## 构建和验证

在 Windows 上使用 PowerShell。编译使用 .NET Framework 随附的 C# 编译器与 WPF 程序集，无需 NuGet、Visual Studio 或独立 .NET SDK。打包 MSI 使用系统的 Windows Installer 和 MakeCab。

```powershell
git clone https://github.com/Phoenix0qi/DiskLoom.git
Set-Location DiskLoom
.\build.ps1
.\tools\Test.ps1
.\tools\Test-Msi.ps1
```

打包包含源码的发行版需要干净的 Git 工作目录。测试、基准、独立安装验证、网页预览与打包步骤见 [测试报告与复现说明](TESTING.md)。要了解检测不到模型的原因，可运行文档中的可选本机检查。

| 使用与维护 | 说明 |
| --- | --- |
| [交互手册](Guide.html) | 安装后按 F1。本地可直接打开 HTML，仓库链接显示源文件。 |
| [项目官网源码](docs/index.html) · [部署说明](DEPLOY.md) | 静态网站、可点选的整理演示和软件实拍图库。 |
| [数据格式](FORMATS.md) · [版本记录](CHANGELOG.md) | 快照、差异、整理计划和升级注意事项。 |
| [产品评审](PRODUCT-REVIEW.md) · [参与贡献](CONTRIBUTING.md) | 设计取舍、已知边界、测试和反馈方式。 |

欢迎提交[脱敏后的使用反馈](https://github.com/Phoenix0qi/DiskLoom/issues)。请勿公开个人快照、路径、访问凭据或含真实数据的日志。

[MIT 许可证](LICENSE) · 盘序沿用「目录图谱」的快照格式与部分偏好。
