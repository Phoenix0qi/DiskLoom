using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DirectoryAtlas
{
    internal sealed class ScrollIndicators
    {
        static readonly DependencyProperty InstalledProperty = DependencyProperty.RegisterAttached(
            "Installed", typeof(bool), typeof(ScrollIndicators), new PropertyMetadata(false));
        readonly ScrollBar bar;
        readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
        bool pressed;

        public static void Register()
        {
            EventManager.RegisterClassHandler(typeof(ScrollViewer), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnViewerLoaded));
            // A viewer in a collapsed pane can be loaded before its template exists.
            // The first extent change is the earliest reliable point for that template.
            EventManager.RegisterClassHandler(typeof(ScrollViewer),ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((sender,e)=>{
                    if(e.OriginalSource==sender && (e.ExtentHeightChange!=0 || e.ExtentWidthChange!=0 || e.ViewportHeightChange!=0 || e.ViewportWidthChange!=0))
                        OnViewerLoaded(sender,e);
                }),true);
        }

        static void OnViewerLoaded(object sender, RoutedEventArgs e)
        {
            var viewer = (ScrollViewer)sender;
            if (e.OriginalSource != viewer || viewer.Template == null) return;
            var content = viewer.Template.FindName("PART_ScrollContentPresenter", viewer) as FrameworkElement;
            if (content == null) return;
            Install(viewer, content, "PART_VerticalScrollBar");
            Install(viewer, content, "PART_HorizontalScrollBar");
        }

        static void Install(ScrollViewer viewer, FrameworkElement content, string name)
        {
            var bar = viewer.Template.FindName(name, viewer) as ScrollBar;
            if (bar == null || (bool)bar.GetValue(InstalledProperty)) return;
            var grid = VisualTreeHelper.GetParent(bar) as Grid;
            if (grid == null) return;
            var child = content;
            while (child != null && VisualTreeHelper.GetParent(child) != grid)
                child = VisualTreeHelper.GetParent(child) as FrameworkElement;
            if (child == null) return;

            Grid.SetColumn(bar, Grid.GetColumn(child)); Grid.SetColumnSpan(bar, Grid.GetColumnSpan(child));
            Grid.SetRow(bar, Grid.GetRow(child)); Grid.SetRowSpan(bar, Grid.GetRowSpan(child));
            Panel.SetZIndex(bar, 5); bar.Margin = new Thickness(0);
            bar.Style = (Style)Application.Current.FindResource("AtlasScrollBar");
            bool vertical = bar.Orientation == Orientation.Vertical;
            bar.Width = vertical ? 12 : double.NaN; bar.Height = vertical ? double.NaN : 12;
            bar.HorizontalAlignment = vertical ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            bar.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Bottom;
            bar.SetValue(InstalledProperty, true);
            new ScrollIndicators(viewer, bar);
            if(vertical)new WheelMotion(viewer);
        }

        ScrollIndicators(ScrollViewer viewer, ScrollBar scrollBar)
        {
            bar = scrollBar;
            bar.Tag = "Quiet"; bar.Opacity = SystemParameters.HighContrast ? 1 : 0;
            idle.Tick += delegate { idle.Stop(); Update(false); };
            viewer.ScrollChanged += delegate(object sender, ScrollChangedEventArgs e) {
                if (e.OriginalSource == viewer && (bar.Orientation == Orientation.Vertical ? e.VerticalChange : e.HorizontalChange) != 0)
                    Pulse();
            };
            bar.MouseEnter += delegate { Update(false); };
            bar.MouseLeave += delegate { Pulse(); };
            bar.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(delegate {
                pressed = true; Update(false);
            }), true);
            bar.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(delegate {
                pressed = false; Pulse();
            }), true);
            bar.IsMouseCaptureWithinChanged += delegate {
                if (!bar.IsMouseCaptureWithin) pressed = false;
                Pulse();
            };
            viewer.Unloaded += delegate { idle.Stop(); pressed = false; Update(false); };
        }

        void Pulse()
        {
            idle.Stop();
            if (!bar.IsVisible) return;
            Update(true); idle.Start();
        }

        void Update(bool recent)
        {
            string state = pressed || bar.IsMouseCaptureWithin ? "Full"
                : recent || bar.IsMouseOver || SystemParameters.HighContrast ? "Thin" : "Quiet";
            if (Equals(bar.Tag, state)) return;
            bar.Tag = state;
            double target = state == "Quiet" ? 0 : 1, start = bar.Opacity;
            bar.BeginAnimation(UIElement.OpacityProperty, null);
            bar.Opacity = target;
            if (start != target && Appearance.Motion)
                bar.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(start, target,
                    TimeSpan.FromMilliseconds(target == 0 ? 500 : 100)) { FillBehavior = FillBehavior.Stop });
        }
    }
}
