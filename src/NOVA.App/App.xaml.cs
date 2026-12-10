namespace NOVA.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new MainPage())
        {
            Title = "NOVA",
            Width = 1120,
            Height = 700,
            MinimumWidth = 900,
            MinimumHeight = 560,
        };

#if WINDOWS
        // Fit to the work area. DeviceDisplay reports density 1.0 on Windows
        // even at 125%, so take the scale from the XAML root and resize the
        // native AppWindow (MAUI's Width/Height setters do not resize once the
        // window exists).
        var attempts = 0;
        void Fit()
        {
            try
            {
                if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native
                    || native.Content?.XamlRoot is not { } root)
                {
                    if (++attempts < 25)
                    {
                        window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), Fit);
                    }
                    return;
                }

                var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
                    native.AppWindow.Id,
                    Microsoft.UI.Windowing.DisplayAreaFallback.Primary);

                var scale = root.RasterizationScale <= 0 ? 1.0 : root.RasterizationScale;
                var work = area.WorkArea;

                var width = (int)Math.Min(1180 * scale, work.Width - 40);
                var height = (int)Math.Min(760 * scale, work.Height - 60);

                native.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
                    work.X + (work.Width - width) / 2,
                    work.Y + (work.Height - height) / 2,
                    width,
                    height));
                NOVA.App.Services.UiLog.Write($"fit scale={scale} work={work.Width}x{work.Height} -> {width}x{height}");
            }
            catch (Exception ex)
            {
                NOVA.App.Services.UiLog.Write("fit failed: " + ex);
            }
        }

        window.Activated += (_, _) => Fit();
        window.HandlerChanged += (_, _) => Fit();
#endif

        return window;
    }
}
