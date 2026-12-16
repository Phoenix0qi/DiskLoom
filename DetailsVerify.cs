using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DirectoryAtlas
{
    // 手动核验一组候选。只读取本地数据，不向清单或原文件写入任何信息。
    internal sealed partial class DetailsPanel
    {
        CancellationTokenSource verification;

        void CancelVerification()
        {
            var running = verification;
            verification = null;
            if (running != null) running.Cancel();
        }

        internal sealed class Digest
        {
            public string Hash, Error, FileName;
            public DateTime Modified;
        }

        internal static Digest ReadDigest(string root, Entry file, CancellationToken token)
        {
            var result = new Digest();
            try
            {
                token.ThrowIfCancellationRequested();
                if (String.IsNullOrWhiteSpace(root) || file == null || file.Folder)
                    return new Digest { Error = "未关联本地文件" };
                string path = Path.GetFullPath(root);
                if (path.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(path).DriveType == DriveType.Network)
                    return new Digest { Error = "跳过网络位置" };
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    return new Digest { Error = "关联根目录为链接或云目录" };
                var sections = file.Path.Split('/');
                foreach (var section in sections.Skip(1))
                {
                    if (section.Length == 0 || section.EndsWith(".", StringComparison.Ordinal) ||
                        section.EndsWith(" ", StringComparison.Ordinal) || section.IndexOfAny(Path.GetInvalidFileNameChars()) != -1)
                        return new Digest { Error = "无效路径" };
                    path = Path.Combine(path, section);
                    var attrs = File.GetAttributes(path);
                    // 还包括 RECALL_ON_OPEN、RECALL_ON_DATA_ACCESS，避免触发云端文件下载。
                    if ((attrs & (FileAttributes.Offline | (FileAttributes)0x440000)) != 0)
                        return new Digest { Error = "云端文件" };
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        return new Digest { Error = "链接或云端占位" };
                }
                var info = new FileInfo(path);
                if (info.Length != file.Size) return new Digest { Error = "大小已变化" };
                result.FileName = info.FullName;
                result.Modified = info.LastWriteTimeUtc;
                using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
                using (var sha = SHA256.Create())
                {
                    var block = new byte[131072];
                    int read;
                    while ((read = input.Read(block, 0, block.Length)) != 0)
                    {
                        token.ThrowIfCancellationRequested();
                        sha.TransformBlock(block, 0, read, null, 0);
                    }
                    sha.TransformFinalBlock(block, 0, 0);
                    if (input.Position != file.Size) return new Digest { Error = "读取时发生变化" };
                    result.Hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch (UnauthorizedAccessException) { result.Error = "无读取权限"; }
            catch (FileNotFoundException) { result.Error = "文件已移走"; }
            catch (DirectoryNotFoundException) { result.Error = "目录不存在"; }
            catch (IOException) { result.Error = "无法读取"; }
            catch (ArgumentException) { result.Error = "无效路径"; }
            catch (NotSupportedException) { result.Error = "不支持此路径"; }
            return result;
        }

        internal static Digest[] CheckCopies(string root, DuplicateGroup group, CancellationToken token, IProgress<int> progress)
        {
            var results = new Digest[group.Copies.Count];
            for (int i = 0; i < results.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (i < 20 || i % 16 == 0) progress.Report(i + 1);
                results[i] = ReadDigest(root, group.Copies[i], token);
            }
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var result in results)
            {
                token.ThrowIfCancellationRequested();
                if (result.Hash == null) continue;
                try
                {
                    if (!paths.Add(result.FileName)) result.Error = "重复路径";
                    else
                    {
                        var info = new FileInfo(result.FileName);
                        if (info.Length != group.Size || info.LastWriteTimeUtc != result.Modified)
                            result.Error = "核验时发生变化";
                    }
                }
                catch (IOException) { result.Error = "文件状态已变化"; }
                catch (UnauthorizedAccessException) { result.Error = "无法核实状态"; }
                if (result.Error != null) result.Hash = null;
            }
            return results;
        }

        void VerificationSection(DuplicateGroup group)
        {
            var data = Data == null ? null : Data();
            string root = data == null ? null : data.RootPath;
            var status = Theme.Text("", 12, Theme.Muted);
            status.TextWrapping = TextWrapping.Wrap; status.LineHeight = 19; status.Margin = new Thickness(0, 6, 0, 0);
            var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var verify = AddAction(actions, "核对本地内容", "\uE73E", () => { });
            var stop = AddAction(actions, "取消", "\uE711", CancelVerification); stop.Visibility = Visibility.Collapsed;
            var rows = new StackPanel();
            int page = 0;
            Digest[] results = null;
            Action render = null;
            render = delegate
            {
                rows.Children.Clear();
                const int count = 20;
                for (int i = page * count; i < Math.Min((page + 1) * count, group.Copies.Count); i++)
                {
                    var copy = group.Copies[i];
                    var digest = results == null ? null : results[i];
                    var line = new StackPanel();
                    var name = Theme.Text(copy.Parent == null ? "/" : copy.Parent.Path, 12, Theme.TextColor);
                    name.TextWrapping = TextWrapping.Wrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxHeight = 55;
                    line.Children.Add(name);
                    if (digest != null)
                    {
                        var note = Theme.Text(digest.Hash == null ? "待核验 · " + digest.Error : "SHA-256   " + digest.Hash.Substring(0, 16) + "…",
                            11.5, digest.Hash == null ? Theme.Muted : Theme.Accent);
                        note.Margin = new Thickness(0, 3, 0, 0);
                        line.Children.Add(note);
                    }
                    var row = Theme.Button("");
                    row.Content = line; row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    row.Padding = new Thickness(8, 7, 8, 7); row.Margin = new Thickness(0, 1, 0, 2); row.Background = Appearance.Get("Quiet");
                    System.Windows.Automation.AutomationProperties.SetName(row, "定位 " + copy.Path);
                    row.ToolTip = Theme.Tip(copy.Path, digest != null && digest.Hash != null ? digest.Hash : "单击定位，右键复制路径");
                    row.Click += delegate { if (Locate != null) Locate(copy); };
                    var menu = Theme.Menu();
                    Theme.Item(menu, "定位", "\uE8A7", () => Locate(copy));
                    Theme.Item(menu, "在资源管理器中显示", "\uE838", () => Reveal(copy), root != null);
                    Theme.Item(menu, "复制路径", "\uE8C8", () => CopyPath(copy));
                    if (root != null)
                    {
                        Theme.Separator(menu);
                        Theme.Item(menu, "删除这一份到回收站", "\uE74D", () => Delete(copy));
                    }
                    row.ContextMenu = menu;
                    rows.Children.Add(row);
                }
                if (group.Copies.Count <= count) return;
                var nav = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                AddAction(nav, "上页", "\uE76B", () => { page--; render(); scroll.ScrollToTop(); }, page > 0);
                AddAction(nav, "下页", "\uE76C", () => { page++; render(); scroll.ScrollToTop(); }, (page + 1) * count < group.Copies.Count);
                rows.Children.Insert(0, nav);
            };
            if (root == null)
                status.Text = "待核验。请从数据源菜单关联本地文件夹。";
            else
            {
                stack.Children.Add(actions);
                status.Text = "将逐份读取本地文件并比较 SHA-256，跳过链接和云端占位文件。";
                verify.ToolTip = "读取位置 " + root;
                verify.Click += async delegate
                {
                    if (verification != null) return;
                    var source = verification = new CancellationTokenSource();
                    verify.IsEnabled = false; stop.Visibility = Visibility.Visible;
                    results = null; render(); status.Foreground = Theme.Muted;
                    status.Text = "正在核验…";
                    var progress = new Progress<int>(i =>
                    {
                        if (source == verification) status.Text = "正在核验第 " + Format.N(i) + " / " + Format.N(group.Copies.Count) + " 份…";
                    });
                    try
                    {
                        var computed = await Task.Run(() => CheckCopies(root, group, source.Token, progress));
                        if (source != verification) return;
                        results = computed;
                        int valid = results.Count(r => r.Hash != null);
                        int distinct = results.Where(r => r.Hash != null).Select(r => r.Hash).Distinct().Count();
                        string label = valid < 2 ? "可核验的副本不足两份" : distinct == 1 ? "已核验的内容一致" : "内容不同，共 " + distinct + " 种摘要";
                        status.Foreground = distinct > 1 ? Appearance.Get("Danger") : valid >= 2 ? Theme.Accent : Theme.Muted;
                        status.Text = label + "。已核验 " + valid + " 份" + (valid == results.Length ? "。" : "，待核验 " + (results.Length - valid) + " 份。");
                        render();
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { status.Text = "核验中断。" + ex.Message; }
                    finally
                    {
                        if (source == verification) verification = null;
                        if (source.IsCancellationRequested) status.Text = "核验已取消，所有副本仍待核验。";
                        source.Dispose(); verify.IsEnabled = true; stop.Visibility = Visibility.Collapsed;
                    }
                };
            }
            stack.Children.Add(status); Section("各副本位置"); stack.Children.Add(rows); render();
        }
    }
}
