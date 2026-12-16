using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DirectoryAtlas
{
    internal sealed partial class InsightWindow
    {
        bool RenderPlanSuggestions()
        {
            List<PlanStep> list;
            try { list=Planning.Parse(answer); }
            catch(InvalidDataException ex) {
                resultPanel.Children.Add(Paragraph(ex.Message+" 可以阅读原文或调整问题后重试。",13,Appearance.Get("Danger")));
                return false;
            }
            if (list.Count==0) {
                resultPanel.Children.Add(Paragraph("AI 没有建议移动任何项目。可调整要求，或返回手动预演。",13,Theme.Muted));
                return true;
            }
            var checks=new Dictionary<CheckBox,PlanStep>();
            var accept=Primary("加入预演");
            Action update=()=>accept.IsEnabled=!aiBusy && checks.Keys.Any(c=>c.IsChecked==true);
            resultPanel.Children.Add(Paragraph("逐项核对建议。取消勾选可保留原位置。",12.5,Theme.Muted));
            foreach(var item in list) {
                var row=new StackPanel { Margin=new Thickness(4,0,0,2) };
                row.Children.Add(Paragraph(item.Source.Path+"  →  "+item.Folder,13.5,Theme.TextColor));
                row.Children.Add(Paragraph(item.Source.SizeLabel+"  ·  "+item.Reason,12.5,Theme.Muted));
                var box=new CheckBox { Content=row, IsChecked=true, IsEnabled=!aiBusy,
                    VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Stretch };
                checks.Add(box,item);box.Checked+=delegate{update();};box.Unchecked+=delegate{update();};
                resultPanel.Children.Add(new Border { Background=Theme.Background, CornerRadius=new CornerRadius(8),
                    Margin=new Thickness(0,6,0,0),Padding=new Thickness(12,9,12,9),Child=box });
            }
            accept.Click+=delegate {
                Suggestions=checks.Where(c=>c.Key.IsChecked==true).Select(c=>c.Value).ToList();
                if(Suggestions.Count>0) Close();
            };
            accept.HorizontalAlignment=HorizontalAlignment.Right;accept.Margin=new Thickness(0,12,0,0);
            resultPanel.Children.Add(accept);update();
            return true;
        }
    }
}
