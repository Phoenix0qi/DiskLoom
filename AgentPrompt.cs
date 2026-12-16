using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    // The model receives a bounded selection of names only on explicit opt-in.
    // Never include the physical root, snapshot origin, or a file's contents.
    internal sealed class AgentPrompt
    {
        internal readonly string Instruction, Context, Question;
        internal string Preview { get { return Instruction+"\n\n"+Context+"\n\n问题："+Question; } }

        static string Limit(string text,int max)
        {
            if(text.Length<=max)return text;
            return text.Substring(0,Char.IsHighSurrogate(text[max-1])?max-1:max)+"…";
        }

        internal static string Quoted(string value)
        {
            // Quote even control and direction characters so the preview is unambiguous.
            var clean=new string(value.Select(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format?' ':c).ToArray());
            return new JavaScriptSerializer().Serialize(Limit(clean,110));
        }

        static string Named(InsightFacts f)
        {
            var b=new StringBuilder();
            b.AppendLine("名称样本（仅选中范围内，最多 10 个直属项目和 8 个大文件，名称可能截短）");
            if(f.Scope.Parent!=null)b.AppendLine("所选项目 "+Quoted(f.Scope.Name));
            if(f.Scope.Folder) {
                foreach(var x in f.Scope.Top(10))
                    b.AppendLine((x.Folder?"直属目录 ":"直属文件 ")+Quoted(x.Name)+"  "+x.SizeLabel);
                int index=0;
                foreach(var x in f.Largest) {
                    var parts=new Stack<string>();
                    var p=x;
                    while(p!=null && p!=f.Scope && parts.Count<4) {parts.Push(Quoted(p.Name));p=p.Parent;}
                    b.AppendLine("文件 "+(++index)+"  "+(p==f.Scope?"":"… / ")+String.Join(" / ",parts));
                }
            }
            return b.ToString().Trim();
        }

        internal AgentPrompt(string instruction,string context,string question)
        { Instruction=instruction;Context=context;Question=(question??"").Trim(); }

        internal AgentPrompt(InsightFacts facts,bool subset,bool names,string question,string priorQuestion,string priorAnswer)
        {
            string rules=names ?
                "请用中文简短回答，按文件编号或类别解释依据。名称只是样本，不能证明文件内容、是否重复或已备份。区分总量、下限和明细。不要生成脚本或直接建议删除。"
                : InsightModel.Instruction;
            Instruction=AgentBridge.Guard+"\n"+rules;
            var b=new StringBuilder(facts.Brief(subset));
            if(names)b.Append("\n\n").Append(Named(facts));
            if(!String.IsNullOrEmpty(priorAnswer))
                b.Append("\n\n上轮问题：").Append(priorQuestion).Append("\n上轮回答（最多 3000 字符）：").Append(Limit(priorAnswer,3000));
            Context=b.ToString();
            Question=(question??"").Trim();
        }
    }
}
