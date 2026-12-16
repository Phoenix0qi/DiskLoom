using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed class FindWindow : Window
    {
        readonly Snapshot data;
        readonly Entry scope;
        readonly TextBox keywords = new TextBox(), omit = new TextBox(), path = new TextBox(), extensions = new TextBox();
        readonly TextBox lower = new TextBox(), upper = new TextBox();
        readonly Choice category, lowUnit, highUnit, lowOp, highOp;
        readonly Button[] modes = new Button[3];
        readonly Button submit;
        readonly CheckBox phrase = new CheckBox();
        readonly TextBlock preview = Theme.Text("",13,Theme.TextColor);
        readonly TextBlock count = Theme.Text("",13,Theme.Accent,FontWeights.SemiBold);
        readonly StackPanel files = new StackPanel();
        readonly TextBlock hint = Theme.Text("",12,Theme.Muted);
        CancellationTokenSource pending;
        int mode;
        bool loading;
        public string Query { get; private set; }

        public FindWindow(string query, Snapshot data = null, Entry scope = null)
        {
            this.data = data;
            this.scope = scope ?? (data == null ? null : data.Root);
            Title = "组合搜索 · 盘序 DiskLoom";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = Theme.Font;
            UseLayoutRounding = true;
            Background = Theme.Panel;
            Width = Math.Min(660,SystemParameters.WorkArea.Width);
            Height = Math.Min(620,SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(442,Width);
            MinHeight = Math.Min(390,Height);
            SourceInitialized += delegate { Theme.TitleBar(this); };
            Closed += delegate { CancelPreview(); };

            var layout = Theme.GridCols(-1);
            layout.Background = Theme.Panel;
            Theme.Rows(layout,0,-1,0);
            Content = layout;
            var head = Theme.GridCols(0,-1,0);
            var mark = Theme.Edge(Theme.Icon("\uE721",18,Theme.Accent),Theme.Active,new Thickness(0),new Thickness(11));
            mark.CornerRadius = new CornerRadius(11);
            mark.VerticalAlignment = VerticalAlignment.Center;
            Theme.Put(head,mark);
            var title = new StackPanel { Margin = new Thickness(12,0,8,0) };
            title.Children.Add(Theme.Text("组合搜索",19,Theme.TextColor,FontWeights.SemiBold));
            string place = data == null ? "当前快照" : data.Name + (this.scope == data.Root ? " · 全部目录" : " · " + this.scope.Path);
            var location = Theme.Text(place,12,Theme.Muted);
            location.TextTrimming = TextTrimming.CharacterEllipsis;
            location.ToolTip = place;
            title.Children.Add(location);
            Theme.Put(head,title,1);
            var options = new StackPanel { Orientation = Orientation.Horizontal };
            var labels = new[] { "全部","文件","文件夹" };
            for (int i=0;i<3;i++)
            {
                int index = i;
                var b = modes[i] = Theme.Button(labels[i]);
                b.Click += delegate { mode = index; Changed(); };
                options.Children.Add(b);
            }
            var group = Theme.Edge(options,Theme.Background,new Thickness(1),new Thickness(3));
            group.CornerRadius = new CornerRadius(10);
            group.VerticalAlignment = VerticalAlignment.Center;
            Theme.Put(head,group,2);
            Theme.Put(layout,Theme.Edge(head,Theme.Panel,new Thickness(0,0,0,1),new Thickness(22,17,22,17)));

            category = new Choice("文件类型",Changed,new[] { "所有类型" }.Concat(FileTypes.Names).ToArray());
            lowOp = new Choice("下限比较",Changed,"至少","大于");
            highOp = new Choice("上限比较",Changed,"至多","小于");
            lowUnit = new Choice("下限单位",Changed,SearchIndex.Units);
            highUnit = new Choice("上限单位",Changed,SearchIndex.Units);

            var form = new StackPanel { Margin = new Thickness(23,15,23,12) };
            var keywordField = Field("名称关键词",Input(keywords,"空格分词。* 代表任意字符，? 代表单个字符","名称关键词"));
            phrase.Content = "按完整短语查找";
            phrase.FontSize = 12;
            phrase.Foreground = Theme.Muted;
            phrase.Margin = new Thickness(0,0,0,6);
            phrase.VerticalContentAlignment = VerticalAlignment.Center;
            phrase.ToolTip = "按原顺序保留空格，关闭通配符匹配";
            phrase.Checked += delegate { Changed(); };
            phrase.Unchecked += delegate { Changed(); };
            Theme.Put((Grid)keywordField.Children[0],phrase,1);
            form.Children.Add(keywordField);
            form.Children.Add(Pair("路径包含",Input(path,"例如  项目/客户资料","路径包含"),"排除关键词",Input(omit,"例如  备份 草稿","排除关键词")));
            files.Children.Add(Pair("文件类型",category,"扩展名（任选）",Input(extensions,"例如  jpg, png, heic","扩展名")));
            files.Children.Add(Pair("大小下限",Limit(lower,lowOp,lowUnit,"大小下限"),"大小上限",Limit(upper,highOp,highUnit,"大小上限")));
            form.Children.Add(files);
            hint.TextWrapping = TextWrapping.Wrap;
            form.Children.Add(hint);
            Theme.Put(layout,new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },0,1);

            var footer = Theme.GridCols(-1);
            Theme.Rows(footer,0,0,0);
            var status = Theme.GridCols(-1,0);
            Theme.Put(status,Theme.Text("搜索条件",12,Theme.Muted,FontWeights.SemiBold));
            Theme.Put(status,count,1);
            Theme.Put(footer,status);
            preview.TextTrimming = TextTrimming.CharacterEllipsis;
            preview.TextWrapping = TextWrapping.Wrap;
            preview.LineHeight = 19;
            preview.MaxHeight = 38;
            preview.Margin = new Thickness(0,6,0,16);
            Theme.Put(footer,preview,0,1);
            var actions = Theme.GridCols(0,-1,0,10,0);
            var clear = Theme.Button("清空条件","\uE777",false,Theme.Muted);
            clear.Click += delegate { Fill(""); keywords.Focus(); };
            var cancel = Theme.Button("取消",null,true);
            cancel.IsCancel = true;
            cancel.MinWidth = 80;
            submit = Theme.Button("搜索","\uE721",false,Appearance.Get("OnAccent"));
            submit.IsDefault = true;
            submit.MinWidth = 102;
            submit.Height = cancel.Height = 36;
            submit.Background = Theme.Accent;
            submit.Click += delegate { DialogResult = true; };
            Theme.Put(actions,clear);
            Theme.Put(actions,cancel,2);
            Theme.Put(actions,submit,4);
            Theme.Put(footer,actions,0,2);
            Theme.Put(layout,Theme.Edge(footer,Theme.Background,new Thickness(0,1,0,0),new Thickness(22,14,22,18)),0,2);
            Fill(query ?? "");
            Loaded += delegate { keywords.Focus(); keywords.SelectAll(); Changed(); };
        }

        static StackPanel Field(string title, FrameworkElement editor)
        {
            var stack = new StackPanel { Margin = new Thickness(0,0,0,15) };
            var label = Theme.Text(title,13,Theme.TextColor,FontWeights.SemiBold);
            label.Margin = new Thickness(1,0,0,6);
            var head = Theme.GridCols(-1,0);
            Theme.Put(head,label);
            stack.Children.Add(head);
            stack.Children.Add(editor);
            return stack;
        }

        static Grid Pair(string left, FrameworkElement first, string right, FrameworkElement second)
        {
            var row = Theme.GridCols(-1,16,-1);
            Theme.Put(row,Field(left,first));
            Theme.Put(row,Field(right,second),2);
            return row;
        }

        FrameworkElement Input(TextBox input,string placeholder,string label)
        {
            var grid = new Grid();
            var edge = Theme.Edge(grid,Theme.Panel,new Thickness(1),new Thickness(9,0,9,0));
            edge.CornerRadius = new CornerRadius(8);
            edge.Height = 37;
            var ghost = Theme.Text(placeholder,12.5,Theme.Dim);
            ghost.IsHitTestVisible = false;
            ghost.TextTrimming = TextTrimming.CharacterEllipsis;
            ghost.Margin = new Thickness(2,0,0,0);
            input.BorderThickness = new Thickness(0);
            input.FontSize = 13.5;
            input.Foreground = Theme.TextColor;
            input.CaretBrush = Theme.Accent;
            input.Background = Brushes.Transparent;
            input.VerticalContentAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(input,label);
            AutomationProperties.SetHelpText(input,placeholder);
            input.ToolTip = placeholder;
            input.GotKeyboardFocus += delegate { edge.BorderBrush = Theme.Accent; };
            input.LostKeyboardFocus += delegate { edge.BorderBrush = Theme.Line; };
            input.TextChanged += delegate { ghost.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; Changed(); };
            grid.Children.Add(input);
            grid.Children.Add(ghost);
            return edge;
        }

        Grid Limit(TextBox input,Choice op,Choice unit,string label)
        {
            var row = Theme.GridCols(59,4,-1,4,68);
            Theme.Put(row,op);
            Theme.Put(row,Input(input,"不限",label),2);
            Theme.Put(row,unit,4);
            return row;
        }

        sealed class Choice : Button
        {
            readonly TextBlock label = Theme.Text("",13,Theme.TextColor);
            int index;
            public int Index { get { return index; } set { index = value; label.Text = Items[index]; } }
            readonly string[] Items;

            public Choice(string name, Action changed, params string[] items)
            {
                Items = items;
                Index = 0;
                Style = Theme.ButtonStyle;
                Background = Theme.Panel;
                BorderBrush = Theme.Line;
                Height = 37;
                Padding = new Thickness(8,0,8,0);
                HorizontalContentAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetName(this,name);
                var grid = Theme.GridCols(-1,0);
                Theme.Put(grid,label);
                Theme.Put(grid,Theme.Icon("\uE70D",10,Theme.Muted),1);
                Content = grid;
                Click += delegate {
                    var menu = Theme.Menu();
                    menu.PlacementTarget = this;
                    menu.Placement = PlacementMode.Bottom;
                    menu.MinWidth = ActualWidth;
                    for (int i=0;i<Items.Length;i++)
                    {
                        int n = i;
                        Theme.Item(menu,items[n],n==Index ? "\uE73E" : null,delegate { Index = n; changed(); });
                    }
                    menu.IsOpen = true;
                };
            }
        }

        // 仅提取能无损回填的字段，重复条件留在关键词中，原查询仍然生效。
        void Fill(string text)
        {
            loading = true;
            mode = category.Index = lowOp.Index = highOp.Index = 0;
            lowUnit.Index = 2;
            highUnit.Index = 3;
            lower.Text = upper.Text = path.Text = extensions.Text = "";
            var words = new List<string>();
            var excluded = new List<string>();
            var tokens = SearchIndex.Tokens(text).ToList();
            bool containsFolder = tokens.Any(t=>SearchIndex.Mode(SearchIndex.Normalize(t))==2);
            foreach (var raw in tokens)
            {
                if (SearchIndex.Excluded(raw)) { excluded.Add(raw.Substring(1)); continue; }
                string term = SearchIndex.Normalize(raw);
                string key = term.ToLowerInvariant();
                int kind = SearchIndex.Mode(term);
                if (mode==0 && kind>0) { mode=kind; continue; }
                if (path.Text.Length==0 && (key.StartsWith("path:") || key.StartsWith("路径:")) && key.Last()!=':')
                {
                    path.Text = term.Substring(term.IndexOf(':')+1).Replace("\"","");
                    continue;
                }
                if (containsFolder) { words.Add(raw); continue; }
                if (extensions.Text.Length==0 && (key.StartsWith("ext:") || key.StartsWith("后缀:") ||
                    key.StartsWith("*.") && term.Length>2 && term.IndexOfAny(new[]{'*','?','/','\\',',',';','；','，','、',' '},1)<0))
                {
                    string tails = term.Substring(key.StartsWith("*.") ? 2 : term.IndexOf(':')+1).Replace("\"","");
                    extensions.Text = String.Join(", ",SearchIndex.Suffixes(tails));
                    if (extensions.Text.Length>0) continue;
                }
                if (category.Index==0 && key.StartsWith("类型:"))
                {
                    category.Index = SearchIndex.Category(term.Substring(3))+1;
                    if (category.Index>0) continue;
                }
                var m = SearchIndex.Size.Match(term);
                decimal bytes; int power;
                if (SearchIndex.TrySize(m,out bytes,out power))
                {
                    var op = m.Groups[1].Value;
                    bool min = op[0]!='<', max = op[0]!='>';
                    if ((!min || lower.Text=="") && (!max || upper.Text==""))
                    {
                        if (min) { lower.Text = m.Groups[2].Value; lowUnit.Index=power; lowOp.Index=op==">"?1:0; }
                        if (max) { upper.Text = m.Groups[2].Value; highUnit.Index=power; highOp.Index=op=="<"?1:0; }
                        continue;
                    }
                }
                words.Add(raw);
            }
            string name = String.Join(" ",words);
            phrase.IsChecked = words.Count==1 && name.Length>2 && name[0]=='"' && name.Last()=='"' && name.Count(c=>c=='"')==2;
            keywords.Text = phrase.IsChecked==true ? name.Substring(1,name.Length-2) : name;
            omit.Text = String.Join(" ",excluded);
            loading = false;
            Changed();
        }

        string MakeQuery(out string error)
        {
            error = null;
            var terms = new List<string>();
            if (mode>0) terms.Add(mode==1 ? "文件:" : "目录:");
            bool literal = phrase.IsChecked==true;
            if ((!literal && keywords.Text.Count(c=>c=='"')%2 != 0) || omit.Text.Count(c=>c=='"')%2 != 0)
                error = "请补全成对的英文双引号";
            string name = literal ? keywords.Text.Replace("\"","") : keywords.Text.Trim();
            if (name!="") terms.Add(literal ? "\"" + name + "\"" : name);
            string folder = path.Text.Trim().Replace("\"","");
            if (folder!="") terms.Add("路径:" + (folder.Any(Char.IsWhiteSpace) ? "\"" + folder + "\"" : folder));
            if (mode!=2)
            {
                if (category.Index>0) terms.Add("类型:" + FileTypes.Names[category.Index-1]);
                var tails = SearchIndex.Suffixes(extensions.Text);
                if (extensions.Text.Trim()!="" && (tails.Length==0 || tails.Any(t=>t.IndexOfAny(new[]{'*','?','"','/', '\\'})>=0)))
                    error = "请用逗号分隔扩展名，例如 jpg, png";
                if (tails.Length>0) terms.Add("ext:" + String.Join(";",tails));
                decimal min=0, max=Int64.MaxValue;
                string a=lower.Text.Trim(), b=upper.Text.Trim();
                string lo = a+SearchIndex.Units[lowUnit.Index], hi = b+SearchIndex.Units[highUnit.Index];
                int power;
                if ((a!="" && !SearchIndex.TrySize(SearchIndex.Size.Match("="+lo),out min,out power)) ||
                    (b!="" && !SearchIndex.TrySize(SearchIndex.Size.Match("="+hi),out max,out power)))
                    error = "大小请填非负数字，例如 1.5";
                else if (min>max || (min==max && ((a!="" && lowOp.Index>0) || (b!="" && highOp.Index>0))))
                    error = "大小范围无效，请检查上下限";
                if (a!="" && b!="" && min==max) terms.Add("="+lo);
                else
                {
                    if (a!="") terms.Add((lowOp.Index==0 ? ">=" : ">")+lo);
                    if (b!="") terms.Add((highOp.Index==0 ? "<=" : "<")+hi);
                }
            }
            terms.AddRange(SearchIndex.Tokens(omit.Text).Select(s=>"-"+s));
            return String.Join(" ",terms);
        }

        void Changed()
        {
            if (loading) return;
            CancelPreview();
            for (int i=0;i<modes.Length;i++)
            {
                bool active = mode==i;
                modes[i].Background = active ? Theme.Active : Brushes.Transparent;
                modes[i].BorderBrush = active ? Theme.ActiveLine : Brushes.Transparent;
                var text = (TextBlock)((StackPanel)modes[i].Content).Children[0];
                text.Foreground = active ? Theme.Accent : Theme.Muted;
                text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
            files.IsEnabled = mode!=2;
            files.Opacity = mode==2 ? .4 : 1;
            hint.Text = mode==2 ? "只查文件夹时，暂不使用类型、扩展名和大小条件。" : "各项条件同时满足。指定类型、扩展名或大小后，只匹配文件。";
            string error;
            Query = MakeQuery(out error);
            submit.IsEnabled = error==null && Query.Length>0;
            count.Text = "";
            preview.Text = error ?? (Query.Length==0 ? "填写任意条件，即可预览匹配数量" : Query);
            preview.ToolTip = preview.Text;
            preview.Foreground = error!=null ? Appearance.Get("Danger") : Query.Length==0 ? Theme.Muted : Theme.TextColor;
            if (submit.IsEnabled && data!=null && IsLoaded) RefreshCount(Query);
        }

        void CancelPreview()
        {
            if (pending!=null) { pending.Cancel(); pending.Dispose(); pending=null; }
        }

        async void RefreshCount(string text)
        {
            pending = new CancellationTokenSource();
            var token = pending.Token;
            count.Text = "正在匹配…";
            string result;
            try
            {
                await Task.Delay(350,token).ConfigureAwait(false);
                var n = await Task.Run(()=>SearchIndex.Count(data,scope,text,token),token).ConfigureAwait(false);
                result = "匹配 " + Format.N(n) + " 项";
            }
            catch (OperationCanceledException) { return; }
            catch (InvalidOperationException) { result = "暂时无法预览"; }
            if (token.IsCancellationRequested) return;
            try { await Dispatcher.InvokeAsync(delegate { if (!token.IsCancellationRequested) count.Text = result; }); }
            catch (OperationCanceledException) { }
        }
    }
}
