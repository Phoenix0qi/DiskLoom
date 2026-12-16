using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace DirectoryAtlas
{
    internal static class UiScale
    {
        internal static int Percent {get;private set;}
        static readonly DependencyProperty Attached=DependencyProperty.RegisterAttached("ScaleAttached",typeof(bool),typeof(UiScale),new PropertyMetadata(false));
        static int Clamp(int percent){return Math.Max(80,Math.Min(150,percent));}
        internal static void Register()
        {
            Percent=Clamp((int)Settings.Number("ScalePercent",100));
            EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler(Attach));
            EventManager.RegisterClassHandler(typeof(Window),Keyboard.PreviewKeyDownEvent,new KeyEventHandler(Keys));
            EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler(ScalePopup));
            EventManager.RegisterClassHandler(typeof(ToolTip),ToolTip.OpenedEvent,new RoutedEventHandler(ScalePopup));
        }
        static void ScalePopup(object sender,RoutedEventArgs e)
        {
            var control=(FrameworkElement)sender;
            if(control==e.OriginalSource) control.LayoutTransform=new ScaleTransform(Percent/100.0,Percent/100.0);
        }
        static void Attach(object sender,RoutedEventArgs e)
        {
            var w=(Window)sender;
            if(w!=e.OriginalSource || (bool)w.GetValue(Attached))return;
            w.SetValue(Attached,true);
            TextOptions.SetTextRenderingMode(w,TextRenderingMode.Grayscale);
            TextOptions.SetTextFormattingMode(w,TextFormattingMode.Ideal);
            w.SizeChanged+=delegate{Apply(w,false);};
            Apply(w,true);
        }
        static void Keys(object sender,KeyEventArgs e)
        {
            if (e.Handled || (Keyboard.Modifiers!=ModifierKeys.Control && Keyboard.Modifiers!=(ModifierKeys.Control|ModifierKeys.Shift)))return;
            int? next=Next(Percent,e.Key);
            if(!next.HasValue)return;
            e.Handled=true;
            Set(next.Value);
        }
        internal static int? Next(int old,Key key)
        {
            if(key==Key.Add || key==Key.OemPlus)return Clamp(old+10);
            if(key==Key.Subtract || key==Key.OemMinus)return Clamp(old-10);
            if(key==Key.D0 || key==Key.NumPad0)return 100;
            return null;
        }
        internal static void Set(int percent)
        {
            Percent=Clamp(percent);Settings.SetNumber("ScalePercent",Percent);
            foreach(Window w in Application.Current.Windows.OfType<Window>().ToArray()) if(w.IsLoaded)Apply(w,true);
        }
        static void Apply(Window w,bool resize)
        {
            var element=w.Content as FrameworkElement;
            if (element==null)return;
            var main=w as MainWindow;
            var area=SystemParameters.WorkArea;
            double zoom=Percent/100.0;
            double minWidth=main!=null?804:w is PlanStudio?870:Math.Max(300,w.MinWidth-10);
            double minHeight=main!=null?456:w is PlanStudio?511:Math.Max(210,w.MinHeight-30);
            if(resize && zoom>1 && w.WindowState==WindowState.Normal && w.SizeToContent==SizeToContent.Manual) {
                if(!Double.IsNaN(w.Width) && w.Width<minWidth*zoom+14)w.Width=Math.Min(area.Width,minWidth*zoom+14);
                if(!Double.IsNaN(w.Height) && w.Height<minHeight*zoom+44)w.Height=Math.Min(area.Height,minHeight*zoom+44);
                if(w.Left>=area.Left && w.Left<area.Right && w.Left+w.Width>area.Right)w.Left=Math.Max(area.Left,area.Right-w.Width);
                if(w.Top>=area.Top && w.Top<area.Bottom && w.Top+w.Height>area.Bottom)w.Top=Math.Max(area.Top,area.Bottom-w.Height);
            }
            if(zoom>1 && w.ActualWidth>0 && w.ActualHeight>0 && w.SizeToContent==SizeToContent.Manual) {
                double availableWidth=w.ActualWidth-(main==null?14:0),availableHeight=w.ActualHeight-(main==null?40:0);
                zoom=Math.Max(1,Math.Min(zoom,Math.Min(availableWidth/minWidth,availableHeight/minHeight)));
            }
            var old=element.LayoutTransform as ScaleTransform;
            if(old==null || Math.Abs(old.ScaleX-zoom)>.001)element.LayoutTransform=new ScaleTransform(zoom,zoom);
            if(main!=null)main.Scaled(zoom,resize && w.IsVisible && w.IsActive);
        }
    }

    internal sealed partial class MainWindow
    {
        StackPanel captionButtons;
        internal void Scaled(double actual,bool show)
        {
            var chrome=WindowChrome.GetWindowChrome(this);
            if (chrome!=null && !chrome.IsFrozen) chrome.CaptionHeight=50*actual;
            if(Appearance.Mica && captionButtons!=null) captionButtons.Width=140/actual;
            UpdateThemeControls();
            if(show) Toast("界面缩放  "+Math.Round(actual*100)+"%"+(actual*100<UiScale.Percent-.5?"  ·  拉宽窗口可继续放大":"  ·  Ctrl+0 还原"));
        }
        internal void UseScheme(int index)
        {
            Appearance.Select(index,true);
            SetAppearance(Appearance.IsDark,false);
        }

        internal ContextMenu SchemeMenu()
        {
            var m=Theme.Menu();
            for(int i=0;i<Appearance.Schemes.Length;i++) {
                int id=i;
                var s=Appearance.Schemes[i];
                if(i==3)Theme.Separator(m);
                var item=Theme.Item(m,s.Name,null,()=>UseScheme(id));
                item.IsChecked=Appearance.Current==i;
                var line=Theme.GridCols(34,58,88,56);
                var icon=new Border { Background=Theme.Brush("#"+s.Surfaces[0]),BorderBrush=Theme.Brush("#"+s.Surfaces[3]),
                    BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Width=27,Height=26,HorizontalAlignment=HorizontalAlignment.Left,
                    Child=Theme.Outline(s.Dark?Theme.MoonShape:Theme.SunShape,15,Theme.Brush("#"+s.Surfaces[7]))};
                Theme.Put(line,icon);Theme.Put(line,Theme.Text(s.Name,13.5,Theme.TextColor,FontWeights.SemiBold),1);
                Theme.Put(line,Theme.Text(s.Description.Split('·')[1].Trim(),12,Theme.Muted),2);
                var colors=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
                foreach(int j in new[]{0,1,2,3})colors.Children.Add(new Border{Width=12,Height=14,CornerRadius=new CornerRadius(3),Margin=new Thickness(2,0,0,0),Background=Theme.Brush("#"+s.Colors[j])});
                Theme.Put(line,colors,3);
                item.Header=line;
                AutomationProperties.SetName(item,s.Name+"  "+s.Description);
            }
            Theme.Separator(m);
            Theme.Item(m,"放大界面","\uE8A3",()=>UiScale.Set(UiScale.Percent+10),UiScale.Percent<150).InputGestureText="Ctrl +";
            Theme.Item(m,"缩小界面","\uE71F",()=>UiScale.Set(UiScale.Percent-10),UiScale.Percent>80).InputGestureText="Ctrl −";
            Theme.Item(m,"还原缩放    "+UiScale.Percent+"%","\uE777",()=>UiScale.Set(100)).InputGestureText="Ctrl 0";
            return m;
        }
        void AppearanceMenu()
        {
            var m=SchemeMenu();m.PlacementTarget=themeButton;m.Placement=PlacementMode.Bottom;m.IsOpen=true;
        }
    }

    internal static class Motion
    {
        static readonly IEasingFunction Out=MakeEase();
        static IEasingFunction MakeEase(){var e=new CubicEase{EasingMode=EasingMode.EaseOut};e.Freeze();return e;}
        internal static void Reveal(FrameworkElement view)
        {
            if(!Appearance.Motion || view==null || !view.IsLoaded)return;
            view.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.64,1,TimeSpan.FromMilliseconds(156)){
                EasingFunction=Out,FillBehavior=FillBehavior.Stop});
        }
        internal static void Install(Button b)
        {
            b.RenderTransformOrigin=new Point(.5,.5);
            b.PreviewMouseLeftButtonDown+=delegate {
                if(!Appearance.Motion || !b.IsEnabled)return;
                var press=new ScaleTransform(1,1);b.RenderTransform=press;
                var anim=new DoubleAnimation(1,.966,TimeSpan.FromMilliseconds(82)){EasingFunction=Out};
                press.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
                press.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
            };
            Action release=()=>{
                var press=b.RenderTransform as ScaleTransform;
                if(press==null || press.IsFrozen)return;
                var anim=new DoubleAnimation(1,TimeSpan.FromMilliseconds(152)){EasingFunction=Out,FillBehavior=FillBehavior.Stop};
                press.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
                press.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
            };
            b.PreviewMouseLeftButtonUp+=delegate{release();};b.LostMouseCapture+=delegate{release();};b.MouseLeave+=delegate{release();};
        }
    }
}
