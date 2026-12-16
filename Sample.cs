using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DirectoryAtlas
{
    // Entirely synthetic. This example is also the reproducible source for the product tour.
    internal sealed partial class Snapshot
    {
        internal static Snapshot Tour(bool earlier=false)
        {
            const long GiB=1073741824L;
            var result=new Snapshot();
            result.Header(new Dictionary<string,object>{
                {"version",1},{"name","创作空间"},{"complete",true},
                {"capacityBytes",256L*GiB},{"usedBytes",(earlier?142L:160L)*GiB},
                {"capturedAt",earlier?"2026-10-01T10:00:00+08:00":"2026-11-01T10:00:00+08:00"}
            });
            Action<string,double> file=(path,gib)=>result.AddItem("/"+path,"file",(long)(gib*GiB),null);
            Action<string,string,string,int,double> collection=(folder,title,extension,count,total)=>{
                long bytes=(long)(total*GiB);
                long sum=count*(count+1L)/2;
                for(int i=1;i<=count;i++){
                    long length=i==count?bytes:(long)(total*GiB)*i/sum;
                    bytes-=length;
                    result.AddItem("/"+folder+"/"+title+"_"+i.ToString("D3",CultureInfo.InvariantCulture)+"."+extension,"file",length,null);
                }
            };
            file("旅行影像/海岛日记.mov",16);
            if(!earlier)file("旅行影像/雪山延时.mp4",10);
            file("旅行影像/城市夜景.mov",8);
            collection("旅行影像/剪辑片段","花絮","mp4",22,6);
            file("下载/旧版安装包.zip",12);
            if(!earlier)file("下载/海岸航拍.mov",8);
            file("下载/配乐合集.zip",4);
            file("下载/字体样张.zip",2);
            collection("摄影图库/山野","远山","dng",167,10);
            collection("摄影图库/街头","街景","cr3",198,7);
            collection("摄影图库/精选","风光","tiff",42,5);
            file("设计项目/品牌手册.psb",8);
            collection("设计项目/展览海报","夏日","psd",9,5);
            file("设计项目/字体样张旧版.zip",3);
            file("项目备份/展览归档.7z",6);
            file("项目备份/配乐合集.zip",4);
            collection("声音素材/自然采样","浪声","wav",34,4);
            file("声音素材/乐队现场.wav",2.5);
            collection("声音素材/环境音","路边","flac",18,1.5);
            file("学习资料/摄影课.mp4",2);
            collection("学习资料/图书","摄影集","pdf",30,1);
            collection("学习资料/讲义","课程","pdf",24,1);
            collection("代码仓库/渲染工具","渲染","cpp",384,0.25);
            collection("代码仓库/样本","场景","json",20,1.75);
            result.Finish();
            return result;
        }
        internal List<PlanStep> TourPlan()
        {
            return new List<PlanStep>{
                new PlanStep(Index["/下载/海岸航拍.mov"],PlanAction.Move,"/旅行影像"),
                new PlanStep(Index["/下载/配乐合集.zip"],PlanAction.Move,"/声音素材"),
                new PlanStep(Index["/下载/字体样张.zip"],PlanAction.Move,"/设计项目"),
                new PlanStep(Index["/下载/旧版安装包.zip"],PlanAction.Recycle)
            };
        }
    }

    internal sealed partial class MainWindow
    {
        void OpenTour(bool preview)
        {
            if(operation!=null)return;
            var sample=Snapshot.Tour();
            ShowSnapshot(sample,"演示数据",null);
            if(data!=sample)return;
            var plan=sample.TourPlan();
            foreach(var step in plan)review.Add(step.Source);
            drafts.GetOrCreateValue(data).Steps=plan;UpdateReviewButton();
            if(preview)OpenStudio(null);
            else Toast("示例已载入  ·  按 Ctrl+M 对比整理前后");
        }
    }
}
