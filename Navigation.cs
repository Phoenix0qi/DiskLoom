using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace DirectoryAtlas
{
    internal sealed partial class MainWindow
    {
        readonly Dictionary<Entry,SideRow> navigationRows=new Dictionary<Entry,SideRow>();
        SideRow linkedRow;
        internal void LinkSide(Entry entry)
        {
            SideRow next=null;
            if(side.IsVisible) {
                while(entry!=null && !navigationRows.TryGetValue(entry,out next)) entry=entry.Parent;
            }
            if(next==linkedRow)return;
            if(linkedRow!=null)linkedRow.Linked=false;
            linkedRow=next;
            if(next==null)return;
            next.Linked=true;
            // A hover must not change the keyboard selection, breadcrumb or expansion state.
            var box=side.ItemContainerGenerator.ContainerFromItem(next) as ListViewItem;
            if(box!=null && box.IsVisible) {
                double y=box.TranslatePoint(new Point(0,0),side).Y;
                if(y>=30 && y+box.ActualHeight<=side.ActualHeight)return;
            }
            if(Mouse.Captured==null)side.ScrollIntoView(next);
        }

        bool quitting,ending;
        WindowState parkedState;
#if !ATLAS_TEST
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip trayMenu;
        System.Drawing.Icon trayIcon;
#endif
        void OnSessionEnding(object sender,SessionEndingCancelEventArgs e) { ending=true; }
        internal bool ShouldPark()
        {
            return !quitting && !ending && !closeAfterOperation && IsVisible && Settings.Flag("TrayOnClose",false);
        }

        internal bool ParkWindow()
        {
            if(closed || !IsVisible)return false;
            try {
                parkedState=WindowState==WindowState.Maximized?WindowState.Maximized:WindowState.Normal;
                SaveBounds();
#if !ATLAS_TEST
                using(var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("app.ico"))
                using(var source=new System.Drawing.Icon(stream,32,32))
                    trayIcon=(System.Drawing.Icon)source.Clone();
                trayMenu=new Forms.ContextMenuStrip();
                trayMenu.Items.Add("打开盘序",null,delegate{ Dispatcher.BeginInvoke(new Action(RestoreWindow)); });
                trayMenu.Items.Add("退出",null,delegate{ Dispatcher.BeginInvoke(new Action(QuitFromTray)); });
                tray=new Forms.NotifyIcon {Icon=trayIcon,Text="盘序 DiskLoom  ·  单击打开",ContextMenuStrip=trayMenu};
                tray.MouseClick+=delegate(object s,Forms.MouseEventArgs e) {
                    if(e.Button==Forms.MouseButtons.Left)Dispatcher.BeginInvoke(new Action(RestoreWindow));
                };
                tray.Visible=true;
#endif
                Hide();
                return true;
            } catch(Exception) {
                ReleaseIcon();
                Toast("托盘暂不可用，请使用任务栏最小化。");
                return false;
            }
        }
        internal void RestoreWindow()
        {
            if(closed || IsVisible)return;
            WindowState=parkedState;Show();Activate();ReleaseIcon();
        }
        internal void QuitFromTray()
        {
            if(closed)return;
            RestoreWindow();quitting=true;
            try { Close(); } finally { if(!closed)quitting=false; }
        }
        void ReleaseIcon()
        {
#if !ATLAS_TEST
            if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
            if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
            if(trayIcon!=null){trayIcon.Dispose();trayIcon=null;}
#endif
        }
        void ReleaseTray()
        {
            ReleaseIcon();
            if(Application.Current!=null)Application.Current.SessionEnding-=OnSessionEnding;
        }
    }

    internal sealed class WheelMotion
    {
        readonly ScrollViewer viewer;
        readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
        double from,target;
        internal WheelMotion(ScrollViewer viewer)
        {
            this.viewer=viewer;
            viewer.PreviewMouseWheel+=Wheel;
            viewer.Unloaded+=delegate{Stop();};
            viewer.IsVisibleChanged+=delegate{if(!viewer.IsVisible)Stop();};
            viewer.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler(delegate{Stop();}),true);
            viewer.PreviewKeyDown+=delegate{Stop();};
        }
        internal static double Destination(double start,double delta,int lines,double screen,double extent)
        {
            double step=lines<0?screen*.92:Math.Min(lines*23.0,screen*.92);
            return Math.Max(0,Math.Min(extent,start-delta/120*step));
        }
        void Wheel(object sender,MouseWheelEventArgs e)
        {
            if(e.Handled || !Appearance.Motion || Keyboard.Modifiers!=ModifierKeys.None || viewer.ScrollableHeight<1 ||
                e.Delta==0 || SystemParameters.WheelScrollLines==0 || Mouse.Captured!=null) { Stop();return; }
            if(viewer.CanContentScroll && (!(viewer.TemplatedParent is ItemsControl) ||
                VirtualizingPanel.GetScrollUnit(viewer.TemplatedParent)!=ScrollUnit.Pixel))return;
            if(viewer.TemplatedParent is System.Windows.Controls.Primitives.TextBoxBase)return;
            var child=e.OriginalSource as DependencyObject;
            while(child!=null && child!=viewer) {
                var nested=child as ScrollViewer;
                if(nested!=null && nested.ScrollableHeight>0)return;
                child=child is Visual?VisualTreeHelper.GetParent(child):LogicalTreeHelper.GetParent(child);
            }
            from=viewer.VerticalOffset;
            double start=elapsed.IsRunning && (target-from)*e.Delta<0 ? target : from;
            target=Destination(start,e.Delta,SystemParameters.WheelScrollLines,viewer.ViewportHeight,viewer.ScrollableHeight);
            if(Math.Abs(target-from)<.01){Stop();return;}
            if(!elapsed.IsRunning)CompositionTarget.Rendering+=Frame;
            elapsed.Restart();e.Handled=true;
        }
        void Frame(object sender,EventArgs e)
        {
            double t=Math.Min(1,elapsed.Elapsed.TotalMilliseconds/142.0);
            if(t==1 || !Appearance.Motion) {Stop();viewer.ScrollToVerticalOffset(target);return;}
            viewer.ScrollToVerticalOffset(target+(from-target)*(1-t)*(1-t)*(1-t));
        }
        void Stop()
        {
            if(!elapsed.IsRunning)return;
            CompositionTarget.Rendering-=Frame;elapsed.Reset();
        }
    }
}
