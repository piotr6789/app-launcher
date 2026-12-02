using AppLauncher.App;
using AppLauncher.Core.Tests.Support;
using AppLauncher.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.Time.Testing;
using Rec = AppLauncher.Core.Reconciler.Reconciler;

namespace AppLauncher.App.Tests;

/// <summary>Entry point Avalonia's headless session uses to build the application.</summary>
public static class TestEntry
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<AppLauncher.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
}

/// <summary>One headless Avalonia session for all UI tests, plus helpers to build the window and take screenshots.</summary>
internal static class UiSession
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(TestEntry)));

    /// <summary>
    /// Runs the body on the UI thread and waits for it. Only the generic Func&lt;Task&lt;T&gt;&gt; overload of
    /// Dispatch really awaits: an async lambda without a result silently binds to a fire-and-forget
    /// overload and the test would end after its first await while still "passing". The completion flag
    /// makes any such early exit fail loudly.
    /// </summary>
    public static async Task Run(Func<Task> body)
    {
        var completed = false;
        await Session.Value.Dispatch<bool>(
            async () =>
            {
                await body();
                completed = true;
                return true;
            },
            TestContext.Current.CancellationToken);
        Assert.True(completed, "The UI test body did not run to its end (the headless session returned early).");
    }
    /// <summary>Directory for screenshots when APPLAUNCHER_SCREENSHOTS is set (used to refresh the README images).</summary>
    public static string? ScreenshotDirectory => Environment.GetEnvironmentVariable("APPLAUNCHER_SCREENSHOTS");

    /// <summary>A main window on the real reconciler and an in-memory Docker, like the production wiring.</summary>
    public sealed class Rig : IDisposable
    {
        private readonly ReconcileGateway _gateway;

        public Rig(Action<FakeWorld>? arrange = null, bool observeFirst = true)
        {
            World = new FakeWorld(FakeWorld.DefaultCatalog);
            arrange?.Invoke(World);
            _gateway = new ReconcileGateway(World.Catalog, new Rec(World.Catalog, World, World, World, World));
            Vm = new MainViewModel(World.Catalog, World, _gateway, new AvaloniaDispatcher(), new FakeTimeProvider(), targets: World);
            Window = new MainWindow { DataContext = Vm, Width = 960, Height = 720 };
            ObserveFirst = observeFirst;
        }

        public FakeWorld World { get; }

        public MainViewModel Vm { get; }

        public MainWindow Window { get; }

        private bool ObserveFirst { get; }

        public async Task ShowAsync()
        {
            Window.Show();
            if (ObserveFirst)
            {
                await Vm.RefreshAsync(TestContext.Current.CancellationToken);
            }

            Settle();
        }

        /// <summary>Lets layout, bindings and animations catch up.</summary>
        public void Settle(int frames = 12)
        {
            for (var i = 0; i < frames; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Window.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Thread.Sleep(40);
            }
        }

        public WriteableBitmap Capture()
        {
            Settle(2);
            return Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame was rendered");
        }

        /// <summary>The window as raw BGRA pixels scaled (bilinear) to the given size, for the README animation.</summary>
        public byte[] CaptureScaled(int width, int height)
        {
            var bitmap = Capture();
            using var buffer = bitmap.Lock();
            // Output is always BGRA; the headless Skia surface may deliver either byte order.
            int[] order;
            if (buffer.Format == Avalonia.Platform.PixelFormats.Bgra8888)
            {
                order = [0, 1, 2, 3];
            }
            else if (buffer.Format == Avalonia.Platform.PixelFormats.Rgba8888)
            {
                order = [2, 1, 0, 3];
            }
            else
            {
                throw new InvalidOperationException($"Unexpected pixel format {buffer.Format}");
            }

            var sourceWidth = buffer.Size.Width;
            var sourceHeight = buffer.Size.Height;
            var source = new byte[buffer.RowBytes * sourceHeight];
            System.Runtime.InteropServices.Marshal.Copy(buffer.Address, source, 0, source.Length);

            var result = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                var fy = Math.Clamp(((y + 0.5) * sourceHeight / height) - 0.5, 0, sourceHeight - 1);
                var y0 = (int)fy;
                var y1 = Math.Min(y0 + 1, sourceHeight - 1);
                var wy = fy - y0;
                for (var x = 0; x < width; x++)
                {
                    var fx = Math.Clamp(((x + 0.5) * sourceWidth / width) - 0.5, 0, sourceWidth - 1);
                    var x0 = (int)fx;
                    var x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    var wx = fx - x0;
                    for (var c = 0; c < 4; c++)
                    {
                        var channel = order[c];
                        var top = (source[(y0 * buffer.RowBytes) + (x0 * 4) + channel] * (1 - wx)) + (source[(y0 * buffer.RowBytes) + (x1 * 4) + channel] * wx);
                        var bottom = (source[(y1 * buffer.RowBytes) + (x0 * 4) + channel] * (1 - wx)) + (source[(y1 * buffer.RowBytes) + (x1 * 4) + channel] * wx);
                        result[(((y * width) + x) * 4) + c] = (byte)Math.Round((top * (1 - wy)) + (bottom * wy));
                    }
                }
            }

            return result;
        }

        public void SaveScreenshot(string name)
        {
            if (ScreenshotDirectory is { } dir)
            {
                Directory.CreateDirectory(dir);
                Capture().Save(Path.Combine(dir, name), new PngBitmapEncoderOptions());
            }
        }

        public void Dispose()
        {
            Window.AllowClose = true;
            Window.Close();
            Vm.Dispose();
            _gateway.Dispose();
        }
    }
}
