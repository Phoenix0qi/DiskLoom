using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    // A user can opt to transfer a redacted prompt to an AI client of their choice.
    // This dialog has no network client and never reads the clipboard on open.
    internal sealed class ExchangePlan : Window
    {
        readonly PlanRequest request;
        readonly TextBlock status=Theme.Text("",12.5,Theme.Muted);
        internal readonly TextBox Response,Prompt;
        internal string Answer { get;private set; }
        internal readonly string Question;
        internal ExchangePlan(PlanRequest plan,string question)
        {
            request=plan;
            Question=String.IsNullOrWhiteSpace(question)?"按类别给出保守的整理建议，不确定的请跳过。":question.Trim();
            Title="使用其他 AI  ·  盘序";
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Width=Math.Min(710,SystemParameters.WorkArea.Width);Height=Math.Min(698,SystemParameters.WorkArea.Height);
            MinWidth=460;MinHeight=468;
            FontFamily=Theme.Font;Foreground=Theme.TextColor;Background=Theme.Panel;ShowInTaskbar=false;
            SourceInitialized+=delegate{Theme.TitleBar(this);};
            var g=new Grid{Margin=new Thickness(24)};Theme.Rows(g,0,0,-1,0,-1,0);Content=g;
            Theme.Put(g,Theme.Text("用你习惯的 AI 生成建议",20,Theme.TextColor,FontWeights.SemiBold));
            var help=Theme.Text("盘序不会在此联网。复制前请检查提问是否含敏感信息。下方统计省略名称、路径、正文与上轮对话。",13,Theme.Muted);
            help.TextWrapping=TextWrapping.Wrap;help.Margin=new Thickness(0,8,0,14);Theme.Put(g,help,0,1);
            Prompt=Box(true,"去掉名称的整理请求");Prompt.Text=plan.ExchangePrompt(Question);Theme.Put(g,Prompt,0,2);
            var bar=Theme.GridCols(-1,0);bar.Margin=new Thickness(0,12,0,8);
            var label=Theme.Text("把本批次的 JSON 回复粘贴到下框",13.5,Theme.TextColor,FontWeights.SemiBold);
            label.TextWrapping=TextWrapping.Wrap;Theme.Put(bar,label);
            var copy=Theme.Button("复制请求","\uE8C8",true,Theme.Accent);
            copy.Click+=delegate {
                status.Text=Shell.Copy(Prompt.Text)?"已复制。把请求交给可信的 AI，取回完整回复。":"复制失败。可在上框手动选择并复制。";
                status.Foreground=Theme.Muted;
            };
            Theme.Put(bar,copy,1);Theme.Put(g,bar,0,3);
            Response=Box(false,"在此粘贴 JSON 回复");Theme.Put(g,Response,0,4);
            var end=Theme.GridCols(-1,0,0);end.Margin=new Thickness(0,16,0,0);
            status.Text="只接受本批次列出的项目和目标编号。";
            status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,0,12,0);
            AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);
            Theme.Put(end,status);
            var cancel=Theme.Button("取消");cancel.IsCancel=true;Theme.Put(end,cancel,1);
            var check=Theme.Button("核对建议","\uE73E",true,Appearance.Get("OnAccent"));
            check.Background=check.BorderBrush=Theme.Accent;check.Margin=new Thickness(8,0,0,0);
            check.Click+=delegate{if(ValidateAnswer())DialogResult=true;};
            Theme.Put(end,check,2);Theme.Put(g,end,0,5);
        }

        internal bool ValidateAnswer()
        {
            Answer=null;
            try {Answer=request.ParseExchange(Response.Text);return true;}
            catch(InvalidDataException ex) {status.Text=ex.Message;status.Foreground=Appearance.Get("Danger");return false;}
        }
        static TextBox Box(bool readOnly,string name)
        {
            var box=new TextBox{TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,IsReadOnly=readOnly,FontSize=13.5,Padding=new Thickness(12),
                Background=Theme.Background,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,BorderBrush=Theme.Line,Foreground=Theme.TextColor,
                MaxLength=32768,CaretBrush=Theme.Accent};
            AutomationProperties.SetName(box,name);return box;
        }
    }

    internal sealed partial class InsightWindow
    {
        void OtherModel()
        {
            if(aiBusy || Planning==null)return;
            var dialog=new ExchangePlan(Planning,question){Owner=this};
            if(dialog.ShowDialog()!=true)return;
            ClearConversation();
            includeNames=previewOpen=false;selectedAgent=null;localModel=null;
            answer=dialog.Answer;lastQuestion=dialog.Question;question="";
            RedrawAi();status.Text="已导入其他 AI 的回复  ·  请逐项核对";
            scroll.UpdateLayout();scroll.ScrollToVerticalOffset(resultPanel.TranslatePoint(new Point(0,0),body).Y);
        }
    }
}
