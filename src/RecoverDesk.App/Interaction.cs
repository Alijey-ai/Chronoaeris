using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace RecoverDesk.App;

public static class Interaction
{
    public static readonly DependencyProperty HoverProperty=DependencyProperty.RegisterAttached(
        "Hover",typeof(bool),typeof(Interaction),new PropertyMetadata(false,Changed));
    public static void SetHover(DependencyObject control,bool value)=>control.SetValue(HoverProperty,value);
    public static bool GetHover(DependencyObject control)=>(bool)control.GetValue(HoverProperty);
    private static void Changed(DependencyObject source,DependencyPropertyChangedEventArgs e)
    {
        if (source is not Button button) return;
        if ((bool)e.NewValue) { button.MouseEnter+=Animate; button.MouseLeave+=Animate; }
        else { button.MouseEnter-=Animate; button.MouseLeave-=Animate; }
    }
    internal static bool Reduced(FrameworkElement element)
    {
        var window=Window.GetWindow(element);
        var main=window as MainWindow ?? window?.Owner as MainWindow;
        return main?.ReducedMotion ?? (SystemParameters.HighContrast || !SystemParameters.ClientAreaAnimation);
    }

    internal static void Reveal(FrameworkElement panel)
    {
        if (!panel.IsLoaded || Reduced(panel)) return;
        panel.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.62,1,TimeSpan.FromMilliseconds(145)){
            EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut },
            FillBehavior=FillBehavior.Stop });
    }
    private static void Animate(object sender,MouseEventArgs e)
    {
        if (sender is not Button b || b.Template?.FindName("Hover",b) is not Border overlay) return;
        if (Reduced(b)) return;
        overlay.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(b.IsMouseOver?0:1,b.IsMouseOver?1:0,
            TimeSpan.FromMilliseconds(105)){FillBehavior=FillBehavior.Stop});
    }
}
