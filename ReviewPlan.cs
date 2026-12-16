using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    // 只恢复标记和待核对的预演。清单内路径仅用于当前快照的字典查询，不作为系统路径使用。
    internal sealed class ReviewPlan
    {
        public const string Filter = "盘序 DiskLoom 整理计划 (*.atlas-plan)|*.atlas-plan";
        public static readonly string[] Labels = { "待核对", "保留", "归档", "备份", "迁移" };
        internal sealed class Row
        {
            public string path, plan, action, destination;
            public bool fromAI;
            public long? bytes;
            public bool? folder, exact;
        }
        internal sealed class Document
        {
            public int version;
            public string source;
            public Row[] items;
        }
        public readonly Dictionary<Entry,string> Valid = new Dictionary<Entry,string>();
        public int Skipped, DroppedActions;
        public readonly List<PlanStep> Steps=new List<PlanStep>();
        const int MaxBytes = 16777216;
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 8 }; }

        public static void Save(string target, Snapshot data, IEnumerable<Entry> entries, Func<Entry,string> intent, CancellationToken token, IEnumerable<PlanStep> steps=null)
        {
            var actions=(steps??Enumerable.Empty<PlanStep>()).ToDictionary(x=>x.Source);
            PlanBook.Validate(data,actions.Values.ToList());
            var rows = entries.Select(e => {
                token.ThrowIfCancellationRequested();
                PlanStep s; actions.TryGetValue(e,out s);
                return new Row { path = e.Path, bytes = e.Size, exact = e.Exact, folder = e.Folder, plan = intent(e),
                    action=s==null?null:s.Action==PlanAction.Move?"move":"recycle", destination=s==null?null:s.Folder, fromAI=s!=null && s.FromAI };
            }).ToArray();
            var json = Serializer().Serialize(new Document { version = actions.Count==0 ? 1 : 2, source = data.Name, items = rows });
            var bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > MaxBytes) throw new IOException("计划超过 16 MiB，请改为导出表格。");
            string tmp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(target)), ".atlas-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(tmp,FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    stream.Write(bytes,0,bytes.Length);
                }
                token.ThrowIfCancellationRequested();
                if (File.Exists(target)) File.Replace(tmp,target,null); else File.Move(tmp,target);
                created = false;
            }
            finally { if (created) File.Delete(tmp); }
        }

        public static ReviewPlan Load(string file, Snapshot data, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Document doc;
            using (var input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (input.Length > MaxBytes) throw new IOException("文件太大，整理计划上限 16 MiB。");
                using (var reader = new StreamReader(input, new UTF8Encoding(false,true)))
                    doc = Serializer().Deserialize<Document>(reader.ReadToEnd());
            }
            if (doc == null || (doc.version != 1 && doc.version != 2) || doc.items == null) throw new InvalidDataException("无法识别这份整理计划。");
            if (doc.source != data.Name) throw new InvalidDataException("来源名称不同。请先打开保存计划时使用的数据源。");
            var result = new ReviewPlan();
            foreach (var row in doc.items)
            {
                token.ThrowIfCancellationRequested();
                Entry e;
                if (row == null || row.path == null || !Labels.Contains(row.plan) ||
                    !data.Index.TryGetValue(row.path,out e) || e.Parent == null || row.folder != e.Folder ||
                    row.bytes != e.Size || row.exact != e.Exact || result.Valid.ContainsKey(e)) { result.Skipped++; continue; }
                result.Valid.Add(e,row.plan);
                if (doc.version==2 && row.action!=null) {
                    if (row.plan=="保留") result.DroppedActions++;
                    else if(row.action=="move") result.Steps.Add(new PlanStep(e,PlanAction.Move,row.destination,"来自保存的计划，执行前请重新核对",row.fromAI));
                    else if(row.action=="recycle" && !row.fromAI && row.destination==null) result.Steps.Add(new PlanStep(e,PlanAction.Recycle));
                    else result.DroppedActions++;
                }
            }
            try {PlanBook.Validate(data,result.Steps);}
            catch(InvalidDataException) {result.DroppedActions+=result.Steps.Count;result.Steps.Clear();}
            return result;
        }
    }

    internal sealed partial class MainWindow
    {
        async void SavePlan()
        {
            if (operation != null || review.Count == 0) return;
            var picker = PlanPicker();
            if (picker.ShowDialog(this) != true) return;
            var target = picker.FileName;
            await RunOperation("正在保存整理计划",Path.GetFileName(target),true,async token => {
                await Task.Run(() => ReviewPlan.Save(target,data,review,Intent,token,ActiveSteps().ToList()));
                drafts.GetOrCreateValue(data).Dirty=false;
                Toast("已保存 " + Format.N(review.Count) + " 项计划 · 不含文件正文");
            });
        }

        async void OpenPlan()
        {
            if (operation != null || data == null) return;
            var picker = new OpenFileDialog { Title="载入整理计划，保留已有标记", Filter=ReviewPlan.Filter, CheckFileExists=true };
            if (picker.ShowDialog(this) != true) return;
            var file = picker.FileName;
            await RunOperation("正在核对整理计划",Path.GetFileName(file), true, async token => {
                var plan = await Task.Run(() => ReviewPlan.Load(file,data,token));
                token.ThrowIfCancellationRequested();
                int count = 0;
                Remember(plan.Valid.Keys.Where(e=>!review.Contains(e)));
                foreach (var p in plan.Valid)
                {
                    if (!review.Add(p.Key)) continue;
                    intentions.Remove(p.Key); intentions.Add(p.Key,p.Value); count++;
                }
                MergeDraft(plan);MarkDraftChanged();
                if (place.View != ViewKind.Review) OpenReview(); else Refresh();
                ShowInfo("整理计划已核对", "新加入 " + Format.N(count) + " 项，保留已有标记 " + Format.N(plan.Valid.Count-count) +
                    " 项，跳过 " + Format.N(plan.Skipped) + " 项。已恢复 "+Format.N(ActiveSteps().Count())+" 个预演步骤，忽略 "+plan.DroppedActions+" 个无效步骤。\n\n仅按来源名称、相对路径、种类和大小状态核对当前快照。缺失、变化或无效的项目已跳过。同名同大小仍需核对内容。没有改动原文件。");
            });
        }
    }
}
