# 参与盘序

欢迎通过 [Issues](https://github.com/Phoenix0qi/DiskLoom/issues) 讨论问题或提交小范围的 Pull Request。提交安全相关问题前请阅读[安全与隐私](SECURITY.md)。

## 本地开发

在有 .NET Framework 4.8 或更高版本的 Windows 10 / 11 上打开 PowerShell。系统 C# 编译器构建 AnyCPU WPF 程序。源文件使用 UTF-8，PowerShell 脚本保留 BOM 以兼容 Windows PowerShell。网站测试使用现代 Node.js，无第三方依赖。

```powershell
.\build.ps1
.\tools\Test.ps1 -Suite Scan,Organization,Scenario
.\tools\Test.ps1
node .\tests\SiteTests.cjs
```

主程序由根目录的 C# 源文件编译，独立工具和测试放在 `tools/`、`tests/`。测试入口为 `DirectoryAtlas.Verification`。测试构建与正式构建分开。请勿把调试入口、账号、真实路径、快照或可执行二进制提交到仓库。

## 修改前先看

| 范围 | 主要代码 | 应检查的情形 |
| --- | --- | --- |
| 扫描和快照 | LocalScan、SnapshotLines、SnapshotGzip、SnapshotExport、Model | 空目录、无权限、取消、长路径、截断、不同区域设置 |
| 分类与分析 | FileTypes、InsightFacts、Analysis | 扩展名歧义、混合目录、缺少明细和零字节样本 |
| 图表和主界面 | Treemap、RingView、MainWindow、Appearance、UiPolish | 双向悬停、键盘、目标尺寸、浅深色和高缩放 |
| 整理 | PlanStudio、Organization、PlanIdentity、PlanExecutor、RecycleBin | 祖先与子项、替换、同名冲突、执行中断、还原预演 |
| AI | AgentBridge、AgentProcess、AgentPrompt、PlanAdvice | 预览、授权状态、取消、过期批次和无效编号。使用固定回复测试 |
| 发布 | tools/Release.ps1、tools/WindowsInstaller.cs、docs/ | 干净源码可重建、静默检测、安装与卸载、官网路径与校验值 |

处理真实文件的代码必须保留独立确认、执行前复查和不覆盖原则。用临时目录和虚构文件复现。不要要求参与者分享真实扫描数据或付费调用模型。修改手册时运行 `.\tools\RefreshSite.ps1`。更新产品截图时加 `-Screenshots`，只用内置示例。

## 提交与发布

说明用户遇到的问题、采用的方案、验证过的环境和仍有限制的场景。视觉变更请附脱敏前后截图，性能变更请给出相同样本、机器和测量方法。提交前运行 `git diff --check`，检查暂存文件。贡献将按项目 [MIT 许可证](LICENSE) 分发。

发行前同步修改程序集、文档和网页版本。MSI 大版本升级方案在新发布版本要更新 ProductCode，保持 UpgradeCode 和同一路径下的组件标识稳定，并同步修改安装测试中的预期值。不要覆盖已发布的同版本安装包。如更新安装逻辑，应在独立环境测试升级及降级阻止。完整流程见[测试说明](TESTING.md)与[官网部署](DEPLOY.md)。
