using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    // 路径栏右侧的当前范围容量：大号数字 + 占数据源已用空间的细条，点击查看明细。
    internal sealed class SpaceStrip : Grid
    {
        readonly Button button;
        readonly TextBlock amount, fraction, detailText;
        readonly Border track, fill, card;
        readonly Grid scopeLine;
        readonly Popup details;
        double share;

        public SpaceStrip()
        {
            VerticalAlignment = VerticalAlignment.Center;
            button = new Button { Style = Theme.ButtonStyle, Padding = new Thickness(8, 2, 8, 2), HorizontalContentAlignment = HorizontalAlignment.Right };
            AutomationProperties.SetName(button, "查看容量明细");
            button.ToolTip = "查看容量明细";
            var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            amount = Theme.Number("", 17, Theme.TextColor, FontWeights.SemiBold);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            body.Children.Add(amount);
            scopeLine = Theme.GridCols(0, 0);
            scopeLine.HorizontalAlignment = HorizontalAlignment.Right;
            fill = new Border { Height = 4, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = Theme.Accent };
            track = new Border { Width = 64, Height = 4, Child = new Grid(), CornerRadius = new CornerRadius(2), Background = Appearance.Get("Track"), VerticalAlignment = VerticalAlignment.Center };
            ((Grid)track.Child).Children.Add(fill);
            Theme.Put(scopeLine, track);
            fraction = Theme.Number("", 11, Theme.Muted, FontWeights.Normal);
            fraction.Margin = new Thickness(6, 0, 0, 0); Theme.Put(scopeLine, fraction, 1);
            body.Children.Add(scopeLine); button.Content = body; Children.Add(button);

            detailText = Theme.Text("", 12, Theme.TextColor);
            detailText.TextWrapping = TextWrapping.Wrap; detailText.LineHeight = 21;
            card = Theme.Edge(detailText, Theme.Panel, new Thickness(1), new Thickness(14, 10, 14, 10));
            card.CornerRadius = new CornerRadius(8); card.MaxWidth = 345; card.Focusable = true; card.Margin = new Thickness(0, 0, 10, 10);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .18 };
            details = new Popup { PlacementTarget = button, Placement = PlacementMode.Bottom, VerticalOffset = 3, HorizontalOffset = -120,
                StaysOpen = false, AllowsTransparency = true, Child = card };
            button.Click += delegate { details.IsOpen = !details.IsOpen; };
            details.Opened += delegate { card.Focus(); };
            card.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape || e.Key == Key.Enter || e.Key == Key.Space) { Dismiss(); button.Focus(); e.Handled = true; }
            };
            Unloaded += delegate { Dismiss(); };
        }

        public void Dismiss() { details.IsOpen = false; }

        public void SetFolder(Snapshot data, long bytes, bool exact)
        {
            Dismiss();
            string used = data.Used.HasValue ? Format.Bytes(data.Used.Value) : "未提供";
            string total = data.Capacity.HasValue ? Format.Bytes(data.Capacity.Value) : "未提供";
            bool measured = exact || bytes > 0;
            bool comparable = measured && data.Used > 0 && bytes <= data.Used.Value;
            string text = !measured ? "未统计" : (exact ? "" : "至少 ") + Format.Bytes(bytes);
            share = comparable ? (double)bytes / data.Used.Value : 0;
            string percent = comparable ? (exact ? "" : "至少 ") + Format.Percent(bytes, data.Used.Value) : "—";
            amount.Text = text;
            scopeLine.Visibility = comparable ? Visibility.Visible : Visibility.Collapsed;
            fill.Width = track.Width * share; fraction.Text = "占已用 " + percent;
            detailText.Text = "当前范围    " + text + (comparable ? "\n占数据源已用空间    " + percent : "");
            if (data.Used.HasValue || data.Capacity.HasValue)
                detailText.Text += "\n数据源已用    " + used + "\n数据源总量    " + total;
            detailText.Text += "\n整份快照已统计    " + data.Root.SizeLabel + "\n文件    " + Format.N(data.Root.FileCount) + " 个\n目录    " + Format.N(data.Root.DirCount) + " 个";
            if (data.Used.HasValue && data.Capacity >= data.Used)
                detailText.Text += "\n可用空间    " + Format.Bytes(data.Capacity.Value - data.Used.Value);
            if (data.Used > 0 && data.Root.Size <= data.Used.Value)
                detailText.Text += "\n已统计大小 / 已用    " + Format.Percent(data.Root.Size, data.Used.Value);
            if (data.Skipped > 0) detailText.Text += "\n扫描时跳过    " + Format.N(data.Skipped) + " 项";
            detailText.Text += "\n\n按逻辑大小统计，硬链接、压缩和云占位文件可能使它与实际磁盘占用不同。“至少”表示当前数值是下限。";
            AutomationProperties.SetHelpText(button, detailText.Text);
        }
    }
}
