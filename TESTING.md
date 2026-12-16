# 3.0.0 验证记录与复现

本次在 Windows 11 x64、.NET Framework 4.8 或更高版本、Ryzen 9 9950X 和本地 SSD 上验证。应用按普通用户权限设计。下列数字是本机样本结果，未推算到所有电脑或所有文件系统。

## 回归结果

| 范围 | 已验证的内容 |
| --- | --- |
| 桌面程序 | **17 / 17** 个独立 C# 测试程序通过。涵盖扫描、对比、读写、分类、搜索、WPF、预演、操作保护与 AI 协议。 |
| 存储统计 | 单线程与并发结果一致。31 个分类样本，空目录、缺少明细、64 位大小、非 ASCII 名称、截断 Gzip 和取消。 |
| 预演 | 示例全部 16 种勾选组合。3 万项宽目录排序与图形覆盖，220 层新建目标。父子去重、保留标记、撤销重做、换图不丢选择。 |
| 文件操作 | 在隔离的临时目录实际移动文件和目录、反向移回、阻止同名覆盖、识别同大小替换和确认期间的目标变化。模拟中断验证部分完成记录。另用自动生成的单个临时文本文件检查 Windows 回收站。 |
| AI | 使用固定回复、模拟命令行工具和本机检测。检查过期批次、重复编号、非法去向、命令拒绝、用户勾选、取消与超时。将带 AI 来源标记的建议走完临时文件移动和反向移回。未发送真实付费推理请求。 |
| 视觉和交互 | 矩形图与环形图联动、三浅三深、整窗缩放、托盘退出和低动效。WPF 图标的 10 种尺寸、托盘图标与编译后程序图标的色彩和透明度。六套主题正文与抽样图块最低计算对比度 4.86∶1，不能替代全部可访问性验收。 |
| 安装包 | 独立测试标识，静默验证 .NET 检测、当前用户目标、安装文件哈希、开始菜单、修复、卸载以及保留用户添加的计划文件。正式包另做解包核对。 |
| 官网 | 16 张内置数据生成的 WPF 界面截图。28 秒、840 帧、1920 × 1080 的 H.264 无声演示，含步骤解说。5,488 种开关与目标组合的总量、矩形面积、非重叠和扇区角度检查。浏览器走查覆盖 320 到 1440 像素的多个视口。 |

测试按独立进程退出状态判定通过。控制台显示的 `OK lines` 是部分套件的输出行数。循环断言和旧版套件不会全部计入该行数。

## 性能测量

旧版与新版使用相同的合成样本。每轮先预热一次。下表为本次配对测量的中位数，时间不含构建、生成样本、界面渲染和人工操作。

| 工作负载 | 次数 | 目录图谱 2.3.0 | 盘序 3.0.0 |
| --- | ---: | ---: | ---: |
| 2,080 个子目录，共 32,768 个空文件 | 7 | 89 ms | 22 ms |
| 单目录 8,192 个空文件 | 7 | 10 ms | 3 ms |
| 导入 12 万条文件记录的 JSONL | 3 | 298 ms | 109 ms |
| 导出上面的压缩快照 | 3 | 165 ms | 86 ms |
| 读取上面的压缩快照 | 3 | 370 ms | 129 ms |

两版记录数及逻辑字节总量一致。计时受缓存、存储介质、索引服务和后台负载影响。毫秒级测试尤其容易波动。其他机器请使用同一夹具复测。这里的 2.3.0 是历史本机构建，未作为 DiskLoom 的公开标签发布。

另记录最后一轮 `GC.GetTotalMemory(false)` 的前后差值。宽目录扫描约从 3,522 降到 2,542 KiB。Gzip 保存约从 3,618 增至 5,968 KiB，读取约从 40,581 增至 41,668 KiB。该指标会受垃圾回收时机影响，不等同于峰值工作集。对于数百万条目，仍应提供充足内存。

### 为什么会变快

- 使用 [FindFirstFileExW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfileexw) 批量枚举和基础元数据。设备报告无寻道惩罚时按处理器数量设置并发，自动模式最多 6 路。机械盘、未知设备或无法确认时保守使用 1 路。参考 [Windows 存储设备属性](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ns-winioctl-device_seek_penalty_descriptor)。
- 宽目录只在需要完整列表时进行完整排序。有限数量的最大项和图块采用受限选择。整理预演延迟展开变化分支，避免为每个动作复制完整索引。
- 逐行快照走专用解析和缓冲读写，控制单条记录大小，导入时校验结构与压缩结尾。具体限制见[数据格式](FORMATS.md)。

## 在仓库根目录复现

使用 Windows PowerShell 或 PowerShell 7。测试程序写入独立临时目录。默认测试不安装软件、不调用在线模型，也不会将文件送到回收站。需要桌面会话才能验证 WPF。

```powershell
.\build.ps1
.\tools\Test.ps1
.\tools\Test.ps1 -Suite Scenario,Scan,Studio,Organization
.\tools\Test-Msi.ps1
node .\tests\SiteTests.cjs
```

网页和截图更新见[网站说明](DEPLOY.md)。直接运行 `node .\tools\Preview.cjs` 只监听本机回环地址。

### 可选基准与检测

```powershell
$work = Join-Path $env:TEMP ('DiskLoom-check-' + [guid]::NewGuid().ToString('N'))
New-Item -Path $work -ItemType Directory | Out-Null
$bench = Join-Path $work benchmark.exe
.\build.ps1 -TestSource (Resolve-Path .\tools\Benchmark.cs) -Destination $bench
$fixture = & $bench prepare
& $bench $fixture

$detect = Join-Path $work check-agents.exe
.\build.ps1 -TestSource (Resolve-Path .\tools\CheckAgents.cs) -Destination $detect
& $detect
```

`prepare` 在临时目录新建一份含 40,960 个空文件的夹具，并输出其路径。保留 `$fixture` 用同一份输入复测。只测枚举可以运行 `& $bench $fixture scan`。确认无需再用后，可自行清理该次生成的目录。模型检测会执行已安装工具的版本或状态查询、检查本机服务，不发送扫描结果和问题。第三方工具自身可能联网。

### 会改变本机测试状态的可选检查

- `.\tools\Test-Msi.ps1 -ExerciseInstall` 创建单独的随机产品、目录与快捷方式，执行静默安装、修复和卸载。请在允许安装本机测试包的 Windows 环境运行。保留测试日志便于排查。
- 在前文创建的 `$work` 下编译 `tools\RecycleProbe.cs`，明确传入 `--test-file` 才会生成一个新的临时文件并请求 Windows 回收。程序不接受用户文件路径。此检查可能会在系统回收站留下一份测试文本。

### 构建正式发行文件

在已检查且干净的 Git 工作树中使用全新输出目录。只对自己刚构建的可信文件运行验证器。它会调用 Windows Installer 的管理解包功能并编译源码包。

```powershell
$out = Join-Path $env:TEMP ('DiskLoom-publish-' + [guid]::NewGuid().ToString('N'))
.\tools\Release.ps1 -OutputDirectory $out
.\tools\Test-Release.ps1 -Directory $out
Get-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt')
```

核验 MSI、便携包与源码包的摘要，检查压缩包成员、离线手册、产品版本、当前用户安装路径、.NET 检测和快捷方式。将 MSI 中的主程序与便携包逐字节比对，并从解开的源码另行构建。编译器可能写入不同的时间戳和模块标识，源码重编译仅比较版本与可编译性。发布时只上传三个包与校验清单，保留每个版本的固定附件。

历史安装测试曾出现 Windows Installer 2228 及紧随其后的 .NET 提示。根因为安装数据库缺少 `Signature` 表。已补上并用引擎实际运行 `AppSearch` 和 `LaunchConditions`，防止仅靠解包测试漏掉此路径。参见 [AppSearch](https://learn.microsoft.com/en-us/windows/win32/msi/appsearch-action)、[Signature 表](https://learn.microsoft.com/en-us/windows/win32/msi/signature-table) 和 [Framework 版本检测](https://learn.microsoft.com/en-us/dotnet/framework/install/how-to-determine-which-versions-are-installed)。

## 证据边界

本次未覆盖真实 Windows 10、全部读屏器和多显示器组合、所有设备驱动、网络中断、云服务差异、超大卷、代码签名信誉或企业策略。未进行大规模用户现场测试。建议先使用内置示例，再在备份好的小范围目录核对。遇到差异请提交[脱敏问题](https://github.com/Phoenix0qi/DiskLoom/issues)。
