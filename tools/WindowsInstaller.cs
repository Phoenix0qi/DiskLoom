// Build a per-user Windows Installer package. Only standard MSI actions are used.
// Compile this standalone helper using tools/Release.ps1. No installer SDK is needed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class WindowsInstaller : IDisposable
{
    const string Msi="msi.dll";
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabase(string file,IntPtr mode,out uint h);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiDatabaseImport(uint db,string dir,string name);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db,string sql,out uint view);
    [DllImport(Msi)] static extern uint MsiViewExecute(uint view,uint record);
    [DllImport(Msi)] static extern uint MsiViewClose(uint view);
    [DllImport(Msi)] static extern uint MsiCreateRecord(uint fields);
    [DllImport(Msi)] static extern uint MsiRecordSetInteger(uint h,uint field,int value);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiRecordSetString(uint h,uint field,string value);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiRecordSetStream(uint h,uint field,string file);
    [DllImport(Msi)] static extern uint MsiDatabaseCommit(uint db);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiGetSummaryInformation(uint db,string file,uint total,out uint h);
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiSummaryInfoSetProperty(uint h,uint prop,uint type,int value,IntPtr time,string text);
    [DllImport(Msi)] static extern uint MsiSummaryInfoPersist(uint h);
    [DllImport(Msi)] static extern uint MsiCloseHandle(uint h);
    [DllImport(Msi)] static extern uint MsiGetLastErrorRecord();
    [DllImport(Msi,CharSet=CharSet.Unicode)] static extern uint MsiFormatRecord(uint product,uint record,StringBuilder text,ref uint length);
    static void Check(uint code,string label)
    {
        if(code==0)return;
        var text=new StringBuilder(4096);
        uint rec=MsiGetLastErrorRecord();
        if(rec!=0)try {uint size=4096;MsiFormatRecord(0,rec,text,ref size);} finally {MsiCloseHandle(rec);}
        throw new InvalidDataException(label+" ("+code+") "+text);
    }

    uint db;
    readonly bool test;
    readonly string directory,product,upgrade,component,name,folder,version;
    readonly Dictionary<string,string[]> fields=new Dictionary<string,string[]>();
    static string Id(){return Guid.NewGuid().ToString("B").ToUpperInvariant();}
    static string Quote(string name){return ((char)96)+name+((char)96);}
    const string Owner="Phoenix0qi";
    const string Repo="https://github.com/Phoenix0qi/DiskLoom";

    WindowsInstaller(string msi,string dir,string ver,bool probe)
    {
        directory=dir;test=probe;version=ver;
        // Keep UpgradeCode and component identity stable across releases. ProductCode changes
        // for each major upgrade. Test packages always have their own product and directory.
        product=test?Id():"{8D7DEA94-DD53-424C-8EC1-FFDF67BC2570}";
        upgrade=test?Id():"{C87A1856-8468-4CF4-99BC-15BEB4A013B3}";
        component=test?Id():"{EA699C1C-C9EF-4477-A910-C5D776E292D5}";
        folder=test?"DiskLoom-Test-"+product.Substring(1,8):"DiskLoom";
        name=test?folder:"盘序 DiskLoom";
        Check(MsiOpenDatabase(msi,new IntPtr(3),out db),"Open new MSI");
    }
    public void Dispose(){if(db!=0){MsiCloseHandle(db);db=0;}}
    void Query(string sql,uint record=0)
    {
        uint h;
        Check(MsiDatabaseOpenView(db,sql,out h),sql);
        try {Check(MsiViewExecute(h,record),sql);MsiViewClose(h);}
        finally {MsiCloseHandle(h);}
    }
    // Field notation follows IDT files. An uppercase type permits a null value.
    void Table(string table,int keys,string schema)
    {
        var columns=new List<string>();var types=new List<string>();
        foreach(var part in schema.Split(' ')) {
            var spec=part.Split(':');
            char kind=Char.ToLowerInvariant(spec[1][0]);
            string width=spec[1].Substring(1);
            string type=kind=='i'?(width=="2"?"SHORT":"LONG"):kind=='v'?"OBJECT":"CHAR("+width+")";
            string field=Quote(spec[0]);
            types.Add(field+" "+type+(Char.IsLower(spec[1][0])?" NOT NULL":"")+(kind=='l'?" LOCALIZABLE":""));
            columns.Add(field);
        }
        Query("CREATE TABLE "+Quote(table)+" ("+String.Join(", ",types)+" PRIMARY KEY "+String.Join(", ",columns.Take(keys))+")");
        fields[table]=columns.ToArray();
    }
    void Row(string table,params object[] values)
    {
        var columns=fields[table];
        if(values.Length!=columns.Length)throw new InvalidDataException("Column count "+table);
        uint r=MsiCreateRecord((uint)values.Length);
        try {
            for(int i=0;i<values.Length;i++) {
                object v=values[i];uint n=(uint)i+1;
                if(v==null)continue;
                if(v is int)Check(MsiRecordSetInteger(r,n,(int)v),table);
                else if(v is FileInfo)Check(MsiRecordSetStream(r,n,((FileInfo)v).FullName),table);
                else Check(MsiRecordSetString(r,n,(string)v),table);
            }
            Query("INSERT INTO "+Quote(table)+" ("+String.Join(",",columns)+") VALUES ("+
                String.Join(",",Enumerable.Repeat("?",values.Length))+")",r);
        }finally{MsiCloseHandle(r);}
    }
    void Prop(string k,string v){Row("Property",k,v);}
    void Summary()
    {
        const string idt="codepage.idt";
        File.WriteAllText(Path.Combine(directory,idt),"\r\n\r\n936\t_ForceCodepage\r\n",Encoding.ASCII);
        Check(MsiDatabaseImport(db,directory,idt),"Set database code page");
        uint h;Check(MsiGetSummaryInformation(db,null,18,out h),"Summary");
        try {
            Action<uint,string> text=(n,value)=>Check(MsiSummaryInfoSetProperty(h,n,30,0,IntPtr.Zero,value),"Summary "+n);
            Check(MsiSummaryInfoSetProperty(h,1,2,936,IntPtr.Zero,null),"Codepage");
            text(2,"Installation Database");text(3,name+" "+version);text(4,Owner);
            text(5,"Windows Installer, DiskLoom");text(6,"DiskLoom for Windows 10 and 11");
            text(7,"Intel;2052");text(9,Id());
            Check(MsiSummaryInfoSetProperty(h,14,3,500,IntPtr.Zero,null),"Schema version");
            // Long file names, embedded cabinet, no elevated privileges.
            Check(MsiSummaryInfoSetProperty(h,15,3,10,IntPtr.Zero,null),"Source flags");
            text(18,"DiskLoom package builder");Check(MsiSummaryInfoPersist(h),"Persist summary");
        }finally{MsiCloseHandle(h);}
    }
    void Content()
    {
        Table("Property",1,"Property:s72 Value:l0");
        Prop("ProductName",name);Prop("ProductVersion",version);Prop("ProductLanguage","2052");
        Prop("ProductCode",product);Prop("Manufacturer",Owner);Prop("UpgradeCode",upgrade);
        Prop("INSTALLLEVEL","1");Prop("ARPNOMODIFY","1");Prop("ARPPRODUCTICON","DiskLoom.exe");
        Prop("ARPURLINFOABOUT",Repo);Prop("ARPHELPLINK",Repo+"/issues");
        Prop("SecureCustomProperties","OLDLOOM;NEWLOOM;NETRELEASE");
        Prop("DefaultUIFont","BaseFont");
        Table("Upgrade",5,"UpgradeCode:s38 VersionMin:S20 VersionMax:S20 Language:S255 Attributes:i4 Remove:S255 ActionProperty:s72");
        Row("Upgrade",upgrade,"0.0.0",version,null,257,null,"OLDLOOM");
        Row("Upgrade",upgrade,version,null,null,2,null,"NEWLOOM");
        // AppSearch queries Signature even for value-only RegLocator searches.
        Table("Signature",1,"Signature:s72 FileName:s255 MinVersion:S20 MaxVersion:S20 MinSize:I4 MaxSize:I4 MinDate:I4 MaxDate:I4 Languages:S255");
        Table("AppSearch",2,"Property:s72 Signature_:s72");
        Table("RegLocator",1,"Signature_:s72 Root:i2 Key:s255 Name:S255 Type:I2");
        Row("RegLocator","NetFramework",2,@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",2);
        Row("AppSearch","NETRELEASE","NetFramework");
        Table("LaunchCondition",1,"Condition:s255 Description:l255");
        Row("LaunchCondition","Installed OR NOT NEWLOOM","本机已有更新版本的盘序。请先卸载新版本。");
        Row("LaunchCondition","Installed OR (NETRELEASE AND NETRELEASE >= \"#528040\")","需要 Microsoft .NET Framework 4.8 或更高版本。请先通过 Windows 更新安装。");
        Row("LaunchCondition","Installed OR (NOT ALLUSERS)","盘序仅支持为当前用户安装。请勿使用 ALLUSERS 参数。");
        Table("Directory",1,"Directory:s72 Directory_Parent:S72 DefaultDir:l255");
        Row("Directory","TARGETDIR",null,"SourceDir");
        Row("Directory","LocalAppDataFolder","TARGETDIR",".");
        Row("Directory","Programs","LocalAppDataFolder","Programs");
        Row("Directory","LoomDir","Programs",test?"DLTEST|"+folder:folder);
        Row("Directory","ProgramMenuFolder","TARGETDIR",".");
        Table("Component",1,"Component:s72 ComponentId:S38 Directory_:s72 Attributes:i2 Condition:S255 KeyPath:S72");
        Row("Component","Application",component,"LoomDir",4,null,"InstalledVersion");
        Table("Registry",1,"Registry:s72 Root:i2 Key:l255 Name:L255 Value:L0 Component_:s72");
        Row("Registry","InstalledVersion",1,@"Software\"+folder,"InstalledVersion",version,"Application");
        Table("Feature",1,"Feature:s38 Feature_Parent:S38 Title:L64 Description:L255 Display:I2 Level:i2 Directory_:S72 Attributes:i2");
        Row("Feature","Main",null,name,"磁盘空间图谱、整理预演和离线手册",1,1,"LoomDir",0);
        Table("FeatureComponents",2,"Feature_:s38 Component_:s72");Row("FeatureComponents","Main","Application");
        Table("File",1,"File:s72 Component_:s72 FileName:l255 FileSize:i4 Version:S72 Language:S20 Attributes:I2 Sequence:i2");
        var exe=new FileInfo(Path.Combine(directory,"DiskLoom.exe"));
        var notice=new FileInfo(Path.Combine(directory,"License.txt"));
        Row("File","AppExe","Application","DiskLoom.exe",checked((int)exe.Length),version+".0",null,512,1);
        Row("File","License","Application","License.txt",checked((int)notice.Length),null,null,512,2);
        Table("Media",1,"DiskId:i2 LastSequence:i4 DiskPrompt:L64 Cabinet:S255 VolumeLabel:S32 Source:S72");
        Row("Media",1,2,null,"#payload.cab",null,null);
        fields["_Streams"]=new[]{Quote("Name"),Quote("Data")};
        Row("_Streams","payload.cab",new FileInfo(Path.Combine(directory,"payload.cab")));
        Table("Icon",1,"Name:s72 Data:v0");
        Row("Icon","DiskLoom.exe",new FileInfo(Path.Combine(directory,"DiskLoom.ico")));
        Table("Shortcut",1,"Shortcut:s72 Directory_:s72 Name:l128 Component_:s72 Target:s72 Arguments:S255 Description:L255 Hotkey:I2 Icon_:S72 IconIndex:I2 ShowCmd:I2 WkDir:S72");
        Row("Shortcut","OpenDiskLoom","ProgramMenuFolder",(test?"DLTEST":"DiskLoom")+"|"+name,"Application","[#AppExe]",null,
            "可视化磁盘空间，预演文件整理",null,"DiskLoom.exe",0,1,"LoomDir");
        Table("RemoveFile",1,"FileKey:s72 Component_:s72 FileName:L255 DirProperty:s72 InstallMode:i2");
        Row("RemoveFile","AppDirectory","Application",null,"LoomDir",2);
    }
    void Sequence(string name,string actions)
    {
        Table(name,1,"Action:s72 Condition:S255 Sequence:I2");
        foreach(string item in actions.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)) {
            var a=item.Split(':');
            Row(name,a[0],a.Length==2?null:a[2].Replace('_',' '),Int32.Parse(a[1],CultureInfo.InvariantCulture));
        }
    }
    void Actions()
    {
        const string check="FindRelatedProducts:25 AppSearch:50 LaunchConditions:100 ValidateProductID:700 CostInitialize:800 FileCost:900 CostFinalize:1000 MigrateFeatureStates:1200 ";
        Sequence("InstallExecuteSequence",check+
            "InstallValidate:1400 InstallInitialize:1500 RemoveExistingProducts:1510:OLDLOOM ProcessComponents:1600 "+
            "UnpublishFeatures:1800 RemoveShortcuts:3200 RemoveRegistryValues:3300 RemoveFiles:3500 RemoveFolders:3600 "+
            "CreateFolders:3700 InstallFiles:4000 CreateShortcuts:4500 WriteRegistryValues:5000 "+
            "RegisterUser:6000 RegisterProduct:6100 PublishFeatures:6300 PublishProduct:6400 InstallFinalize:6600");
        Sequence("InstallUISequence",check+
            "WelcomeDlg:1230:NOT_Installed MaintenanceDlg:1240:Installed_AND_NOT_REMOVE_AND_NOT_REINSTALL "+
            "ProgressDlg:1280 ExecuteAction:1300 FinishDlg:-1 CancelDlg:-2 FailureDlg:-3");
        Sequence("AdminExecuteSequence","CostInitialize:800 FileCost:900 CostFinalize:1000 InstallValidate:1400 InstallInitialize:1500 InstallAdminPackage:3900 InstallFiles:4000 InstallFinalize:6600");
        Sequence("AdminUISequence","CostInitialize:800 FileCost:900 CostFinalize:1000 ExecuteAction:1300");
    }
    void Control(string dlg,string id,string type,int x,int y,int w,int h,int flags,string text,string next=null)
    {
        Row("Control",dlg,id,type,x,y,w,h,flags,null,text,next,null);
    }
    void Event(string dlg,string control,string kind,string arg,int order)
    {
        Row("ControlEvent",dlg,control,kind,arg,"1",order);
    }
    void Dialog(string id,string title,string body,string action,bool cancel=false)
    {
        Row("Dialog",id,50,50,336,194,7,"[ProductName] [ProductVersion]","Go","Go",cancel?"Cancel":"Go");
        Control(id,"Logo","Icon",17,18,30,30,0x600001,"AppIcon");
        Control(id,"Heading","Text",55,17,272,24,3,"{\\HeadingFont}"+title);
        Control(id,"Version","Text",55,41,265,16,3,"{\\InfoFont}DISKLOOM     /     [ProductVersion]     /     WINDOWS");
        Control(id,"Separator","Line",17,64,302,1,1,null);
        Control(id,"Text","Text",18,78,302,65,3,body);
        Control(id,"Rule","Line",0,147,336,1,1,null);
        Control(id,"Go","PushButton",cancel?171:248,160,71,22,3,action,cancel?"Cancel":"Go");
        if(id=="MaintenanceDlg"){
            Event(id,"Go","ReinstallMode","omus",1);
            Event(id,"Go","Reinstall","ALL",2);
        }
        Event(id,"Go","EndDialog","Return",3);
        if(cancel){
            Control(id,"Cancel","PushButton",248,160,71,22,3,"取消","Go");
            Event(id,"Cancel","EndDialog","Exit",1);
        }
    }
    void Dialogs()
    {
        Table("TextStyle",1,"TextStyle:s72 FaceName:l32 Size:i2 Color:I4 StyleBits:I2");
        Row("TextStyle","BaseFont","Microsoft YaHei UI",9,3741975,0);
        Row("TextStyle","InfoFont","Segoe UI",8,13521956,1);
        Row("TextStyle","HeadingFont","Microsoft YaHei UI",16,3741975,1);
        Table("Binary",1,"Name:s72 Data:v0");Row("Binary","AppIcon",new FileInfo(Path.Combine(directory,"DiskLoom.ico")));
        Table("Dialog",1,"Dialog:s72 HCentering:i2 VCentering:i2 Width:i2 Height:i2 Attributes:I4 Title:L128 Control_First:s50 Control_Default:S50 Control_Cancel:S50");
        Table("Control",2,"Dialog_:s72 Control:s50 Type:s20 X:i2 Y:i2 Width:i2 Height:i2 Attributes:I4 Property:S50 Text:L0 Control_Next:S50 Help:L50");
        Table("ControlEvent",5,"Dialog_:s72 Control_:s50 Event:s50 Argument:l255 Condition:S255 Ordering:I2");
        Table("EventMapping",3,"Dialog_:s72 Control_:s50 Event:s50 Attribute:s50");
        Dialog("WelcomeDlg","安装 "+name,"为当前用户安装，完成后可在开始菜单中搜索 DiskLoom。\r\n程序不会自动扫描或修改个人文件。\r\n\r\n安装位置  [LoomDir]","安装",true);
        Dialog("MaintenanceDlg","修复 "+name,"程序已经安装。选择修复可补全缺失的应用文件。\r\n\r\n如需移除，请打开 Windows 设置中的“已安装的应用”。","修复",true);
        Dialog("FinishDlg","操作完成","安装或修复后，请在开始菜单搜索 DiskLoom。\r\n首次使用可以选择“体验整理预演”。\r\n\r\n卸载不会清除你的快照、整理计划或偏好。","完成");
        Dialog("CancelDlg","已取消","本次操作已取消。需要时可以重新运行此安装包。","关闭");
        Dialog("FailureDlg","未能完成","请检查当前账户能否写入安装目录，并关闭正在运行的盘序。若仍失败，可先使用便携版。","关闭");
        Row("Dialog","ProgressDlg",50,50,336,122,5,"[ProductName] [ProductVersion]","Cancel",null,"Cancel");
        Control("ProgressDlg","Caption","Text",18,17,288,24,3,"{\\HeadingFont}正在处理，请稍候");
        Control("ProgressDlg","Progress","ProgressBar",18,57,300,11,65537,null);
        Row("EventMapping","ProgressDlg","Progress","SetProgress","Progress");
        Control("ProgressDlg","Cancel","PushButton",248,85,71,22,3,"取消","Cancel");
        Event("ProgressDlg","Cancel","EndDialog","Exit",1);
    }
    void Write()
    {
        Summary(); Content(); Actions(); Dialogs();
        Check(MsiDatabaseCommit(db),"Commit MSI");
        Console.WriteLine("Package   "+name+" "+version+" "+product);
        if(test) {
            File.WriteAllLines(Path.Combine(directory,"proof.txt"),new[]{product,folder});
        }
    }
    static int Main(string[] args)
    {
        try {
            if(args.Length<2 || args.Length>3 || (args.Length==3 && args[2]!="--test"))
                throw new ArgumentException("WindowsInstaller stagingDir output.msi [--test]");
            string dir=Path.GetFullPath(args[0]),dest=Path.GetFullPath(args[1]);
            if(File.Exists(dest))throw new IOException("Use a fresh staging path");
            string ver=System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(dir,"DiskLoom.exe")).Version.ToString(3);
            if(ver!="3.0.0")throw new InvalidOperationException("Assign a new ProductCode for a new release.");
            using(var installer=new WindowsInstaller(dest,dir,ver,args.Length==3))installer.Write();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
