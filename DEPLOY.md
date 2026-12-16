# 发布盘序官网

官网是 `docs/` 下的一组静态文件。可以从本地直接打开，托管时不需要服务器程序、数据库、账号系统、API 密钥或额外构建。安装包由 GitHub Releases 提供。

**网站文件和网站发布是两步。** 只有完成下面的 Pages 设置、部署成功后，默认网址才会正式可用。

## 第一次部署

1. 用有此仓库管理权限的账号打开 [DiskLoom → Settings → Pages](https://github.com/Phoenix0qi/DiskLoom/settings/pages)。也可以从 [仓库](https://github.com/Phoenix0qi/DiskLoom) 的 Settings 进入。在窄窗口里，Settings 可能折叠在顶部的更多菜单。
2. 找到 **Build and deployment**。把 **Source** 设为 **Deploy from a branch**。
3. 在 **Branch** 一栏，左边选 **main**，右边选 **/docs**。点击 **Save**。不要选择仓库根目录，首页位于 `docs/index.html`。
4. 打开 [Actions](https://github.com/Phoenix0qi/DiskLoom/actions)，查看 **pages build and deployment**。等这次部署完成。如果仓库要求批准部署，先检查来源是否为预期的 main 提交，再按页面提示审批。
5. 回到 Pages，点击 **Visit site**。未绑定自定义域名时，预期地址是 [https://phoenix0qi.github.io/DiskLoom/](https://phoenix0qi.github.io/DiskLoom/)。路径中的大小写和末尾斜杠请保留。以 Pages 显示的实际地址为准。
6. 在 [仓库首页](https://github.com/Phoenix0qi/DiskLoom) 点右侧 About 的齿轮，把 **Website** 设为已验证的网站地址，然后保存。这样访客不用在源码里找网页。

GitHub 官方说明见 [选择 GitHub Pages 的发布来源](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site)。分支发布会使用 Pages 的内置部署流程。

## 上线后的五项验收

- 用未登录 GitHub 的浏览器打开主页和 `guide.html`。确认图标、中文字体、图片与深色预览都显示正常。
- 在首屏播放 28 秒演示，尝试跳转、关闭和再次播放。切换矩形图、环形图、整理预演，打开截图后左右翻页。手机上展开导航并检查页面宽度。
- 点击「在线试一试」，先还原再点「预演全部 4 项」。下载目录应从 26 GiB 到 0 GiB，范围总量从 128 GiB 到 116 GiB。下方表格能展开。
- 测试安装包、便携包、源码包与校验清单的下载。用 PowerShell 运行 `Get-FileHash -Algorithm SHA256 .\DiskLoom-Setup.msi`，核对同一版本的 `SHA256SUMS.txt`。
- 检查「使用手册」「隐私说明」「反馈问题」和 GitHub 跳转。确认公开页面没有个人文件名、账号、真实目录或测试日志。

## 日常更新

只改页面时，提交 `docs/` 下更新过的文件，推送到 main 后查看部署状态。站内链接全部使用相对路径，适用于 `/DiskLoom/` 项目子路径。保留 `docs/.nojekyll`。

要更新手册，先改仓库根目录的 `Guide.html`，再运行以下命令。加入 `-Screenshots` 还会用内置数据重新渲染截图。预览和页面测试使用 Node.js，不需要安装 npm 依赖。

```powershell
.\tools\RefreshSite.ps1 -Screenshots
node .\tests\SiteTests.cjs
node .\tools\Preview.cjs
```

打开终端打印的本机地址。默认是 [http://127.0.0.1:8173/DiskLoom/](http://127.0.0.1:8173/DiskLoom/)。按 Ctrl+C 停止。只浏览网页时，可直接打开本地 `docs/index.html`。

### 更新演示视频

只更新网页时无需重做视频。需要重录演示时，在已安装含 libx264 编码器的 FFmpeg 的 Windows 电脑上运行 `.\tools\Make-Tour.ps1`。脚本使用内置示例逐步生成 WPF 界面，合成解说和鼠标指示，不捕获桌面。生成后检查片头、选中项、三次拖动、回收预演、AI 示例和环形图。确认字体、窗口尺寸和指示位置一致，再用输出的 MP4 更新 `docs/media/tour.mp4` 并复测。片长改变时同步更新网页和文档。

### 更新发布附件

新版软件要先完成构建和核验，再将以下同名附件上传到正式 Release。页面链接按 [GitHub 最新版本附件规则](https://docs.github.com/en/repositories/releasing-projects-on-github/linking-to-releases) 指向最新正式版本。

| 发布附件 | 用途 |
| --- | --- |
| `DiskLoom-Setup.msi` | 当前用户安装 |
| `DiskLoom-Portable.zip` | 解压运行 |
| `DiskLoom-Source.zip` | 当前标签源码 |
| `SHA256SUMS.txt` | 三个文件的 SHA-256 |

发布后同步更新网页、手册和 README 的版本说明。不要把本机的测试包、调试文件、快照或个人目录放到 `docs/`。

## 常见情况与回退

- **首页显示 404**　先检查上次部署状态，再确认选中了 main 与 /docs。打开 Pages 给出的完整地址。目录内文件名使用小写 `index.html`。
- **页面有文字，没有图片或交互**　检查提交是否包含 `docs/media`、`style.css`、`demo.js`、`site.js` 和 `mark.svg`。确认链接没有写成站点根路径。强制刷新缓存后复查。
- **下载链接显示 404**　检查 [最新正式版本](https://github.com/Phoenix0qi/DiskLoom/releases/latest) 是否已发布且附件名称完全一致。草稿与预发布版本不能代替 latest。
- **只回退网页**　先记录上次正常的提交。仅含网页的提交可用 `git revert <提交号>` 生成新提交。若混合了软件改动，则用 `git restore --source=<正常提交号> -- docs` 恢复网页目录，检查差异后提交推送。执行前保存未提交内容。
- **暂停公开网站**　回到仓库 Pages 设置，使用页面提供的取消发布选项。仓库源码和 Releases 仍然公开。网站不存放敏感内容。

首次上线直接用默认地址即可。以后有自己的域名，再参考 [GitHub 自定义域名设置](https://docs.github.com/en/pages/configuring-a-custom-domain-for-your-github-pages-site/managing-a-custom-domain-for-your-github-pages-site) 配置域名验证、DNS 和 HTTPS，同时更换 `index.html` 中的分享预览图地址。
