using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal sealed partial class InsightWindow
    {
        AgentChoice[] choices;
        AgentChoice selectedAgent;
        string localModel, lastQuestion, answer, warning;
        string question = "从哪里开始整理？给我三条可操作的建议。";
        bool includeNames, follow, aiBusy, previewOpen, checking;
        Button detect, submit, namesButton, previewButton;
        TextBox queryBox, previewBox;
        StackPanel resultPanel;
        Grid agentGrid;

        string SelectedName { get { return selectedAgent==null?"":selectedAgent.Id=="ollama"?"Ollama · "+localModel:selectedAgent.Name; } }

        AgentPrompt Payload()
        {
            if(Planning!=null) return Planning.Prompt(includeNames,question,follow?answer:null);
            return new AgentPrompt(facts,data.Parent!=null,includeNames,question,follow?lastQuestion:null,follow?answer:null);
        }

        static TextBlock Paragraph(string text,double size,Brush ink)
        {
            var t=Theme.Text(text,size,ink);
            t.TextWrapping=TextWrapping.Wrap;
            t.LineHeight=size+7;
            return t;
        }

        static Button Small(string text,Action action)
        {
            var b=Theme.Button(text,null,true,Theme.Accent);
            b.Margin=new Thickness(0,0,6,4);
            b.Padding=new Thickness(10,3,10,3);b.MinHeight=28;
            b.Click+=delegate { action(); };
            return b;
        }

        static TextBox Reading(string text, string label)
        {
            var b=Input(text,label);b.FontSize=13.5;
            b.TextWrapping=TextWrapping.Wrap; b.IsReadOnly=true;b.AcceptsReturn=true;
            b.Background=Brushes.Transparent; b.BorderThickness=new Thickness(0);
            b.Padding=new Thickness(0); b.MaxLength=0; b.IsReadOnlyCaretVisible=true;
            TextBlock.SetLineHeight(b,22);
            return b;
        }

        void RedrawAi()
        {
            body.Children.Clear();
            ModelPage();
        }

        void ClearConversation()
        {
            lastQuestion=null;answer=null;follow=false;warning=null;
        }

        void DetectAgents()
        {
            if(aiBusy)return;
            aiBusy=true;checking=true;warning=null;
            status.Text="正在检测命令行和本地服务，不发送问题…";
            RedrawAi();
            var old=selectedAgent;
            Run(AgentBridge.Detect,items=>{
                aiBusy=false;checking=false;choices=items;
                selectedAgent=old==null?null:items.FirstOrDefault(a=>a.Id==old.Id && a.Ready && (a.Id!="ollama"||a.Models.Contains(localModel)));
                if(selectedAgent==null) {
                    if(old!=null)question="";
                    ClearConversation(); includeNames=false;previewOpen=false;localModel=null;
                }
                RedrawAi();
            },message=>{aiBusy=false;checking=false;warning=message;RedrawAi();});
        }

        void PickAgent(AgentChoice choice,string model)
        {
            if(aiBusy||!choice.Ready)return;
            if(selectedAgent!=choice || localModel!=model) {
                if(selectedAgent!=null) {
                    // Don't carry a draft, history or name sharing across providers.
                    question=Planning==null ? "从哪里开始整理？给我三条可操作的建议。" : "按用途分类整理，有疑问的项目请跳过。";
                }
                includeNames=false;previewOpen=false;ClearConversation();
                selectedAgent=choice;localModel=model;
            }
            RedrawAi();
            queryBox.Focus();queryBox.SelectAll();
        }

        void LocalMenu(Button owner,AgentChoice choice)
        {
            var menu=Theme.Menu();
            foreach(var model in choice.Models){
                var m=Theme.Item(menu,model,null,()=>PickAgent(choice,model));
                m.IsChecked=selectedAgent==choice && model==localModel;
            }
            menu.PlacementTarget=owner;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
        }

        Button AgentTile(int index)
        {
            var item=choices==null?null:choices[index];
            string name=AgentBridge.Names[index];
            bool ready=item!=null && item.Ready, active=ready && selectedAgent==item;
            var b=Theme.Button("",null,true);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Background=active?Theme.Active:Theme.Panel;
            b.BorderBrush=active?Theme.Accent:Theme.Line;
            b.Padding=new Thickness(11,9,10,9);
            b.Margin=new Thickness(0,0,index==3?0:8,0);
            string info=item==null?(aiBusy?"正在检测…":"尚未检测"):item.State;
            if(active && item.Id=="ollama") info=localModel;
            var box=new StackPanel();
            var title=Theme.GridCols(-1,0);
            Theme.Put(title,Line(name+(ready && index==3 && item.Models.Length>1?" ▾":""),13.5,active?Theme.Accent:Theme.TextColor,true));
            var mark=new Border {Width=15,Height=15,CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),
                BorderBrush=active?Theme.Accent:ready?Theme.Dim:Theme.Line,Background=active?Theme.Accent:Brushes.Transparent};
            if(active)mark.Child=Theme.Icon("\uE73E",9,Appearance.Get("OnAccent"));
            if (item!=null && !ready) mark.Visibility=Visibility.Collapsed;
            Theme.Put(title,mark,1);box.Children.Add(title);
            var state=Line(info,12,ready?Theme.Accent:Theme.Muted);
            state.Margin=new Thickness(0,5,0,0);box.Children.Add(state);
            b.Content=box;
            var hint=item==null?"检测本机已安装的程序和服务。":item.Hint;
            b.ToolTip=Theme.Tip(name+(item==null||String.IsNullOrEmpty(item.Version)?"":"  "+item.Version),hint);
            AutomationProperties.SetName(b,name+"，"+info+(active?"，已选中":""));
            ToolTipService.SetShowOnDisabled(b,true);
            // Unavailable tiles also provide a diagnostic when clicked.
            b.Focusable=item!=null;
            b.Click+=delegate {
                if(aiBusy) return;
                if(item==null){DetectAgents();return;}
                if(!ready){warning=name+"  ·  "+hint; RenderAnswer();return;}
                if(item.Id=="ollama" && item.Models.Length>1)LocalMenu(b,item);
                else PickAgent(item,item.Id=="ollama"?item.Models[0]:null);
            };
            return b;
        }

        void UpdateInput()
        {
            submit.IsEnabled=!aiBusy && selectedAgent!=null && !String.IsNullOrWhiteSpace(question);
            if(previewOpen)previewBox.Text=Payload().Preview;
        }

        void SubmitQuestion()
        {
            if(aiBusy||selectedAgent==null||!selectedAgent.Ready||String.IsNullOrWhiteSpace(question))return;
            var target=selectedAgent;
            var model=localModel;
            var payload=Payload();
            string name=SelectedName;
            warning=null;aiBusy=true;
            RedrawAi();
            status.Text="等待 "+name+" 回答…";
            Run(token=>AgentBridge.Ask(target,model,payload.Question,payload.Context,payload.Instruction,token),text=>{
                aiBusy=false;lastQuestion=payload.Question;answer=text;question="";follow=false;previewOpen=false;
                RedrawAi();status.Text=name+" 已回答  ·  可复制或继续追问";
                scroll.UpdateLayout();
                scroll.ScrollToVerticalOffset(resultPanel.TranslatePoint(new Point(0,0),body).Y);
            },message=>{
                aiBusy=false;warning=message;RedrawAi();
                status.Text="未得到回答，问题已保留";
            });
        }

        void StopAi()
        {
            if(!aiBusy)return;
            Cancel();aiBusy=false;
            warning=checking?"已停止检测。":"已停止等待。已经发出的请求仍可能计入服务用量。";checking=false;
            RedrawAi();
        }

        void RenderAnswer()
        {
            resultPanel.Children.Clear();
            if(!String.IsNullOrEmpty(warning)){
                var msg=Paragraph(warning,13,Theme.TextColor);
                resultPanel.Children.Add(new Border {Child=msg,Background=Theme.Background,CornerRadius=new CornerRadius(7),
                    Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,8,0,8)});
            }
            if(answer==null)return;
            var head=Theme.GridCols(-1,0);
            head.Margin=new Thickness(0,8,0,0);
            Theme.Put(head,Line(selectedAgent==null?"从其他 AI 导入的建议":SelectedName+" 的回答",14,Theme.TextColor,true));
            var actions=new WrapPanel();
            actions.Children.Add(Small("复制回答",()=>{status.Text=Shell.Copy(answer)?"已复制回答":"无法写入剪贴板";}));
            if(selectedAgent!=null)actions.Children.Add(Small("继续追问",()=>{
                follow=true;previewOpen=false;warning=null;RedrawAi();queryBox.Focus();scroll.ScrollToTop();
            }));
            actions.Children.Add(Small("清空",()=>{ClearConversation();question="";previewOpen=false;RedrawAi();scroll.ScrollToTop();}));
            actions.IsEnabled=!aiBusy;
            Theme.Put(head,actions,1);resultPanel.Children.Add(head);
            var q=Paragraph(lastQuestion,12.5,Theme.Muted);q.Margin=new Thickness(0,3,0,8);
            resultPanel.Children.Add(q);
            if(Planning!=null && RenderPlanSuggestions()) return;
            var text=Reading(answer,"智能体回答");
            resultPanel.Children.Add(new Border { Child=text, Background=Theme.Background, CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10,14,12) });
            if(Planning!=null)return;
            if(OpenPlanEditor!=null) resultPanel.Children.Add(Small("用这些项目预演整理",()=>{Close();OpenPlanEditor(scope.Folder ? facts.Largest : new List<Entry>{scope});}));
            if(facts.Largest.Count==0)return;
            var label=Paragraph("按统计编号回图定位",12,Theme.Muted);label.Margin=new Thickness(0,12,0,6);
            resultPanel.Children.Add(label);
            var files=new WrapPanel();
            int i=0;
            foreach(var entry in facts.Largest) {
                var b=Small("文件 "+(++i),()=>{Close();locate(entry);});
                b.ToolTip=entry.Name+"  ·  "+entry.SizeLabel;files.Children.Add(b);
            }
            files.IsEnabled=!aiBusy;
            resultPanel.Children.Add(files);
        }

        void ModelPage()
        {
            var header=Theme.GridCols(-1,0);
            Theme.Put(header,Line("选择智能体或本地模型",17,Theme.TextColor,true));
            detect=Theme.Button(checking?"正在检测…":choices==null?"检测本机 AI 模型":"重新检测","\uE72C",true,Theme.Accent);
            detect.Padding=new Thickness(11,4,11,4);
            detect.Click+=delegate {DetectAgents();};detect.IsEnabled=!aiBusy;
            var clients=new StackPanel{Orientation=Orientation.Horizontal};
            if(Planning!=null) {
                var other=Theme.Button("其他 AI","\uE8C8",true,Theme.Accent);
                other.ToolTip="使用已有的 AI 客户端，复制匿名统计并粘贴建议";
                other.Click+=delegate{OtherModel();};other.IsEnabled=!aiBusy;
                other.Margin=new Thickness(0,0,8,0);clients.Children.Add(other);
            }
            clients.Children.Add(detect);Theme.Put(header,clients,1);body.Children.Add(header);

            agentGrid=Theme.GridCols(-1,-1,-1,-1);
            agentGrid.Margin=new Thickness(0,10,0,8);
            for(int i=0;i<4;i++)Theme.Put(agentGrid,AgentTile(i),i);
            agentGrid.IsEnabled=!aiBusy;body.Children.Add(agentGrid);
            var info=selectedAgent==null?
                (choices==null?"检测只检查本机安装和登录状态。选中后再发送，智能体可能联网并使用账号额度。":
                choices.Any(x=>x.Ready)?"点上方选项选择服务。智能体使用各自的默认模型，可能联网并使用账号额度。":"没有可选服务。点任一项查看原因，也可以复制下方的去标识摘要。"):
                selectedAgent.Id=="ollama"?"通过本机 Ollama 提问。请仅使用你信任的本机服务。":
                selectedAgent.Id=="dsh"?"DSH 可能联网、计费或留存记录。headless 模式可能需要独立授权。":
                "使用 "+selectedAgent.Name+" 的默认模型，问题与统计可能发送到云端并消耗额度。";
            var privacy=Paragraph(info,12.5,Theme.Muted);
            privacy.Margin=new Thickness(0,0,0,11);body.Children.Add(privacy);

            var options=Theme.GridCols(0,-1,0);
            options.Margin=new Thickness(0,0,0,7);
            var kind=new StackPanel {Orientation=Orientation.Horizontal};
            Action<bool> change=names=>{
                if(includeNames==names||aiBusy)return;
                if(follow)question="";
                includeNames=names;previewOpen=names;ClearConversation();RedrawAi();
            };
            var anon=Small("仅统计",()=>change(false));
            namesButton=Small("附带名称样本",()=>change(true));
            foreach(var b in new[]{anon,namesButton}) {
                if((b==namesButton)==includeNames){b.Background=Theme.Active;b.BorderBrush=Theme.ActiveLine;}
                kind.Children.Add(b);
            }
            kind.IsEnabled=!aiBusy && selectedAgent!=null;Theme.Put(options,kind);
            previewButton=Small(previewOpen?"收起预览  ▴":"查看发送内容  ▾",()=>{
                previewOpen=!previewOpen;RedrawAi();
            });
            previewButton.IsEnabled=!aiBusy;previewButton.Margin=new Thickness(0,0,0,4);
            Theme.Put(options,previewButton,2);body.Children.Add(options);
            var caption=Paragraph(includeNames?"会附带部分文件名和相对层级，请先核对预览。不会附加文件正文。":"仅附带类别、大小、数量等统计。请勿在问题中填写敏感信息。",12,includeNames?Appearance.Get("Danger"):Theme.Muted);
            caption.Margin=new Thickness(0,0,0,7);body.Children.Add(caption);
            previewBox=Reading("","本次发送内容");
            previewBox.Padding=new Thickness(10,7,10,7);
            previewBox.Background=Theme.Background;previewBox.FontSize=12;
            previewBox.MaxHeight=182;previewBox.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            previewBox.Visibility=previewOpen?Visibility.Visible:Visibility.Collapsed;
            body.Children.Add(previewBox);

            if(follow){
                var prev=Theme.GridCols(-1,0);
                Theme.Put(prev,Line("继续追问 · 将附上上轮问题和回答前 3,000 个字符",12.5,Theme.Accent,true));
                var end=Small("改为新问题",()=>{follow=false;RedrawAi();queryBox.Focus();});
                end.IsEnabled=!aiBusy;
                Theme.Put(prev,end,1);body.Children.Add(prev);
            }
            queryBox=Input(question,"向所选智能体提问");
            queryBox.MaxLength=2000;queryBox.TextWrapping=TextWrapping.Wrap;
            queryBox.AcceptsReturn=true;queryBox.MinHeight=62;queryBox.MaxHeight=142;
            queryBox.FontSize=14;queryBox.IsReadOnly=aiBusy;queryBox.VerticalContentAlignment=VerticalAlignment.Top;
            queryBox.Padding=new Thickness(10,9,10,9);queryBox.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            queryBox.Margin=new Thickness(0,5,0,10);
            queryBox.TextChanged+=delegate {question=queryBox.Text;UpdateInput();};
            queryBox.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control){SubmitQuestion();e.Handled=true;}};
            var editor=new Grid();
            var placeholder=Line(follow?"输入追问，将附上上一轮对话":"输入新问题，或点「继续追问」带上上轮对话",13,Theme.Dim);
            placeholder.Margin=new Thickness(12,14,8,8);placeholder.IsHitTestVisible=false;placeholder.VerticalAlignment=VerticalAlignment.Top;
            placeholder.Visibility=queryBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            queryBox.TextChanged+=delegate {placeholder.Visibility=queryBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
            editor.Children.Add(queryBox);editor.Children.Add(placeholder);body.Children.Add(editor);

            var actionBar=Theme.GridCols(-1,0);
            var presets=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};
            Action<string,string> preset=(name,content)=>presets.Children.Add(Small(name,()=>{
                queryBox.Text=content;queryBox.Focus();queryBox.CaretIndex=queryBox.Text.Length;
            }));
            if(Planning!=null) {
                preset("分类归档","按类型归档，混合目录先跳过。");
                preset("优先大文件","只建议大文件，列出依据，最多 5 项。");
                preset("保守整理","只移动类别最清晰的单个文件，目录先保留。");
            } else {
                preset("空间分析","哪些类别或文件占用最多？请注明计算依据和未统计的部分。");
                preset("整理顺序","请列出最值得先核对的三项，并说明每一步的判断依据。");
                preset("备份建议","如果备份空间有限，我应先核对什么？哪些信息还不足以作判断？");
            }
            presets.IsEnabled=!aiBusy;Theme.Put(actionBar,presets);
            submit=Primary(follow?"发送追问":"发送问题");
            submit.Padding=new Thickness(17,7,17,7);submit.ToolTip="发送到所选服务（Ctrl+Enter）";
            submit.Click+=delegate {SubmitQuestion();};
            var stop=Theme.Button("停止","\uE711",true);stop.Click+=delegate {StopAi();};
            Theme.Put(actionBar,aiBusy?stop:submit,1);body.Children.Add(actionBar);
            resultPanel=new StackPanel { Margin=new Thickness(0,5,0,0) };
            body.Children.Add(resultPanel);
            UpdateInput();RenderAnswer();
            if(!aiBusy) status.Text=selectedAgent!=null ? SelectedName+(selectedAgent.Version==null?"":"  "+selectedAgent.Version)+"  ·  Ctrl+Enter 发送" :
                choices==null?"尚未发送任何内容":"已检测  ·  "+choices.Count(a=>a.Ready)+" 个可选服务";
        }
    }
}
