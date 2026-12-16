using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace DirectoryAtlas
{
    internal static class Appearance
    {
        internal sealed class Scheme
        {
            internal readonly string Name,Description;
            internal readonly bool Dark;
            internal readonly string[] Surfaces,Colors;
            internal Scheme(string name,string description,bool dark,string surfaces,string colors)
            {
                Name=name;Description=description;Dark=dark;
                Surfaces=surfaces.Split(' ');Colors=colors.Split(' ');
                if(Surfaces.Length!=14 || Colors.Length<FileTypes.Count) throw new InvalidOperationException("配色数据缺失。");
            }
        }
        // Chrome, canvas, panel, line, ink, muted, dim, accent, on-accent, active,
        // active outline, quiet, track, hover. The second row is chart colors.
        internal static readonly Scheme[] Schemes={
            new Scheme("云白","浅色 · 蓝与珊瑚",false,
                "EFF3FA F6F8FC FFFFFF DDE4F0 17233D 465878 566683 2459D3 FFFFFF E8EFFF B0C6FA F0F4FC E1E8F5 EAF1FC",
                "89ADFF FFA997 85D5E8 B7A2F8 F5CA76 94D6BC F3A5CC 9FC5FC ACB9D1 C9D88C F4AB7F C5AAEA"),
            new Scheme("陶砂","浅色 · 暖橙与烟蓝",false,
                "F5F0E9 F9F6F1 FFFEF9 E8DED2 302720 67584F 74645B A44219 FFFFFF FCE9DB EFB998 F6F2EC ECE3D8 F6ECE4",
                "F4A576 8FC3D4 EBC571 ADA2E3 E39286 98CAB3 BCAFA5 91AFE3 BFB7AE C0CE80 E7A7C3 AFD3DA"),
            new Scheme("花信","浅色 · 鸢尾与玫瑰",false,
                "F3F0FA F8F6FC FFFFFF E4DDF1 27203F 5B5071 6C5E80 7142BA FFFFFF F0E8FF CAB4F5 F4F0FB E8E1F5 F1EBFA",
                "BAA4FC F699BB 89C6F6 F8BE86 9CD8D1 B9CE82 9DAEEC D9A0EB AFB5CB 9FDBF4 E7A6A5 E5D381"),
            new Scheme("星夜","深色 · 钴蓝与浅紫",true,
                "10141E 161C29 1C2333 2D394F F0F4FF B8C4DC 9CAEC9 91B4FF 0E2049 233558 405C90 222D42 354158 263550",
                "345EB6 9D495E 24678C 6852AF 936125 306F70 994D86 4B69A0 485770 69602E 9A5237 79529F"),
            new Scheme("暮紫","深色 · 紫罗兰与柔粉",true,
                "171421 1C192A 241F34 39334C F8F3FF CDC1E1 B2A5C6 C3A4FF 2A164A 392B55 635084 302842 453B5A 392D4C",
                "7051B7 A14473 42639F 99523F 277285 6C7333 5250A5 914E9F 5A506B 346D91 A14F55 7C5D36"),
            new Scheme("石墨","深色 · 琥珀与雾蓝",true,
                "17181B 1D1E22 23252A 393B42 F6F5F3 C5C6CC A9ACB5 F7BB75 371F08 443322 725334 2D2F34 40424A 353331",
                "995429 366D93 82652D 69539E A44847 376B70 615C58 5361A1 515965 697036 A74467 437083")
        };
        static readonly string[] Keys={"Chrome","Canvas","Panel","Line","Ink","Muted","Dim","Accent","OnAccent","Active","ActiveLine","Quiet","Track","Hover",
            "Side","Card","Focus","Scroll","ButtonHover","ButtonPress","TileHover","TileEdge","Danger","Success","Shadow"};
        sealed class Token : INotifyPropertyChanged
        {
            internal readonly SolidColorBrush Brush;
            public Color Value {get;private set;}
            public event PropertyChangedEventHandler PropertyChanged;
            internal Token() {
                Brush=new SolidColorBrush();
                BindingOperations.SetBinding(Brush,SolidColorBrush.ColorProperty,new Binding("Value"){Source=this,Mode=BindingMode.OneWay});
            }
            internal void Update(Color color)
            {
                if(color==Value) return;
                Value=color;
                if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Value"));
            }
        }
        static readonly Token[] tones=new Token[Keys.Length];
        internal static int Current {get;private set;}
        internal static Scheme Selected {get{return Schemes[Current];}}
        public static bool IsDark {get{return Selected.Dark;}}
        public static bool Mica {get;private set;}
        internal static bool Motion {get{return !SystemParameters.HighContrast && SystemParameters.ClientAreaAnimation && motion;}}
        static bool motion;
        internal static void MotionSetting(bool value){motion=value;Settings.SetFlag("Motion",value);}
        public static void Register(Application app)
        {
            for(int i=0;i<Keys.Length;i++) {
                tones[i]=new Token();
                app.Resources["Atlas"+Keys[i]]=tones[i].Brush;
            }
            motion=Settings.Flag("Motion",true);
            Apply(ReadPreference());
        }
        public static SolidColorBrush Get(string key) {return (SolidColorBrush)Application.Current.Resources["Atlas"+key];}
        public static void Apply(bool dark)
        {
            int variant=(int)Settings.Number(dark?"DarkScheme":"LightScheme",0);
            Select((dark?3:0)+Math.Max(0,Math.Min(2,variant)),false);
        }
        internal static void Select(int index,bool remember)
        {
            if(index<0 || index>=Schemes.Length)throw new ArgumentOutOfRangeException("index");
            Current=index;
            Refresh();
            Palette.SetMode(IsDark);
            if(remember)Remember(IsDark);
        }
        static void Refresh()
        {
            var s=Selected;
            bool dark=s.Dark;
            for(int i=0;i<Keys.Length;i++)
            {
                string key=Keys[i];
                Color c;
                if (i<s.Surfaces.Length) c=Theme.Brush("#"+s.Surfaces[i]).Color;
                else switch(key)
                {
                    case "Side": c=Theme.Brush("#"+s.Surfaces[0]).Color;break;
                    case "Card": c=Theme.Brush("#"+s.Surfaces[2]).Color;break;
                    case "Focus": c=Theme.Brush("#"+s.Surfaces[7]).Color;break;
                    case "Scroll":c=Theme.Brush(dark?"#778197":"#8C97AD").Color;break;
                    case "ButtonHover":c=Theme.Brush(dark?"#16FFFFFF":"#1016254A").Color;break;
                    case "ButtonPress":c=Theme.Brush(dark?"#28FFFFFF":"#2116254A").Color;break;
                    case "TileHover":c=Theme.Brush(dark?"#20FFFFFF":"#29FFFFFF").Color;break;
                    case "TileEdge":c=Theme.Brush(dark?"#DEF5F7FF":"#CC19263F").Color;break;
                    case "Danger":c=Theme.Brush(dark?"#FF999E":"#BB253A").Color;break;
                    case "Success":c=Theme.Brush(dark?"#7CE0B8":"#0B704D").Color;break;
                    default:c=Theme.Brush(dark?"#66000000":"#19112048").Color;break;
                }
                if(SystemParameters.HighContrast) {
                    switch(key){
                        case "Ink":case "Dim":case "Muted":case "Accent":case "Danger":case "Success":case "Line":case "ActiveLine":
                            c=SystemColors.WindowTextColor;break;
                        case "OnAccent":c=SystemColors.WindowColor;break;
                        case "Focus":case "Scroll":c=SystemColors.HighlightColor;break;
                        case "Chrome":case "Side":case "Canvas":case "Panel":case "Card":case "Quiet":case "Active":case "Hover":
                            c=SystemColors.WindowColor;break;
                    }
                }
                else if(Mica && (key=="Chrome" || key=="Side" || key=="Card")) c.A=(byte)(key=="Card"?230:160);
                tones[i].Update(c);
            }
        }
        public static void UseMica(bool enabled) { Mica=enabled && !SystemParameters.HighContrast;Refresh(); }
        public static void Remember(bool dark)
        {
            Settings.Set("Theme",dark?"Dark":"Light");
            Settings.SetNumber(dark?"DarkScheme":"LightScheme",Current%3);
        }
        static bool ReadPreference()
        {
            var choice=Settings.Get("Theme");
            if(choice=="Dark")return true;
            if(choice=="Light")return false;
            try {
                var system=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1);
                return system is int && (int)system==0;
            }catch(Exception){return false;}
        }
    }
}
