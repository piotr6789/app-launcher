using AppLauncher.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.VisualTree;
using static AppLauncher.App.Tests.UiSession;

namespace AppLauncher.App.Tests;

public class UiTests
{
    private static List<ToggleButton> Switches(Rig rig) =>
        [.. rig.Window.GetVisualDescendants().OfType<ToggleButton>()];

    private static List<Border> Skeletons(Rig rig) =>
        [.. rig.Window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("skeleton") && b.IsEffectivelyVisible)];

    private static int DistinctColors(Avalonia.Media.Imaging.WriteableBitmap bitmap)
    {
        using var buffer = bitmap.Lock();
        var colors = new HashSet<int>();
        var stride = buffer.RowBytes;
        for (var y = 0; y < buffer.Size.Height; y += 7)
        {
            for (var x = 0; x < buffer.Size.Width; x += 7)
            {
                colors.Add(System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address, (y * stride) + (x * 4)));
            }
        }

        return colors.Count;
    }

    [Fact]
    public Task WhileLoading_SkeletonsAreShown_AndNoCards() => Run(async () =>
    {
        using var rig = new Rig(observeFirst: false);
        await rig.ShowAsync();

        Assert.True(rig.Vm.IsLoading);
        Assert.Equal(3, Skeletons(rig).Count(b => b.Width == 56)); // one tile per placeholder card
        Assert.DoesNotContain(Switches(rig), s => s.IsEffectivelyVisible);
    });

    [Fact]
    public Task AfterTheFirstObservation_EachAppHasTwoSwitches_AndSkeletonsAreGone() => Run(async () =>
    {
        using var rig = new Rig();
        await rig.ShowAsync();

        Assert.False(rig.Vm.IsLoading);
        Assert.Empty(Skeletons(rig));
        Assert.Equal(4, Switches(rig).Count(s => s.IsEffectivelyVisible)); // 2 apps x (Running, Monitoring)
    });

    [Fact]
    public Task FlippingARunningSwitch_InTheUi_StartsDockerAndTheApp() => Run(async () =>
    {
        using var rig = new Rig();
        await rig.ShowAsync();

        var running = Switches(rig).First(); // first app, Running
        running.IsChecked = true;
        await rig.Vm.WaitForIdleAsync();
        rig.Settle();

        Assert.True(rig.World.DockerAvailable);
        Assert.True(rig.World.AppRunning("invoices"));
        Assert.True(rig.Vm.Cards[0].IsRunning);
        Assert.Equal("Docker on", rig.Vm.DockerText);
    });

    [Fact]
    public Task TheSwitchTracksTheViewModel_WhenTheStateChangesUnderneath() => Run(async () =>
    {
        using var rig = new Rig(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("offers", monitoring: true);
        });
        await rig.ShowAsync();

        var switches = Switches(rig);
        Assert.False(switches[0].IsChecked); // invoices running
        Assert.True(switches[2].IsChecked); // offers running
        Assert.True(switches[3].IsChecked); // offers monitoring
    });

    [Fact]
    public Task APressedSwitch_ReactsToTheMouse() => Run(async () =>
    {
        using var rig = new Rig();
        await rig.ShowAsync();
        var toggle = Switches(rig).First();
        var centre = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), rig.Window)!.Value;

        rig.Window.MouseDown(centre, Avalonia.Input.MouseButton.Left);
        rig.Window.MouseUp(centre, Avalonia.Input.MouseButton.Left);
        await rig.Vm.WaitForIdleAsync();

        Assert.True(rig.Vm.Cards[0].IsRunning);
    });

    [Fact]
    public Task DuringARun_TheProgressFooterIsShownWithTheStepText() => Run(async () =>
    {
        using var rig = new Rig();
        await rig.ShowAsync();
        var hold = new TaskCompletionSource();
        rig.World.OnStep = _ => hold.Task;

        rig.Vm.Cards[0].IsRunning = true;
        rig.Settle();

        var footer = rig.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("footer"));
        Assert.Contains("show", footer.Classes);
        Assert.Equal(1.0, footer.Opacity, 2);
        Assert.Contains("Starting", rig.Vm.ProgressText, StringComparison.Ordinal);

        hold.SetResult();
        await rig.Vm.WaitForIdleAsync();
        rig.Settle(25);
        Assert.DoesNotContain("show", footer.Classes);
        Assert.Equal(0.0, footer.Opacity, 2);
    });

    [Fact]
    public Task AnErrorNotice_IsShown_AndCanBeDismissedWithTheButton() => Run(async () =>
    {
        using var rig = new Rig(w => w.DockerAvailable = true);
        await rig.ShowAsync();
        rig.World.FailWhen = key => key.StartsWith("start:", StringComparison.Ordinal);

        rig.Vm.Cards[0].IsRunning = true;
        await rig.Vm.WaitForIdleAsync();
        rig.Settle();

        var notice = rig.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("notice"));
        Assert.Contains("error", notice.Classes);
        var button = notice.GetVisualDescendants().OfType<Button>().Single();
        button.Command!.Execute(null);
        rig.Settle();

        Assert.Empty(rig.Vm.Notices);
    });

    [Fact]
    public Task TheWindowRenders_InBothThemes_WithRealContent() => Run(async () =>
    {
        using var rig = new Rig(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
        });
        await rig.ShowAsync();

        var light = DistinctColors(rig.Capture());
        rig.Window.RequestedThemeVariant = ThemeVariant.Dark;
        rig.Settle();
        var dark = DistinctColors(rig.Capture());

        Assert.True(light > 40, $"light theme looks blank ({light} colours)");
        Assert.True(dark > 40, $"dark theme looks blank ({dark} colours)");
    });

    [Fact]
    public Task Screenshots_AreWrittenWhenRequested()
    {
        Assert.SkipUnless(ScreenshotDirectory is not null, "Set APPLAUNCHER_SCREENSHOTS=<folder> to refresh the README images");
        return Run(WriteScreenshots);
    }

    private static async Task WriteScreenshots()
    {

        using (var loading = new Rig(observeFirst: false))
        {
            await loading.ShowAsync();
            loading.SaveScreenshot("loading.png");
        }

        using (var rig = new Rig(w =>
        {
            w.DockerAvailable = true;
            w.RunApp("invoices");
            w.RunApp("offers", monitoring: true);
            w.RunHub();
        }))
        {
            await rig.ShowAsync();
            rig.Settle(30);
            rig.SaveScreenshot("overview.png");
            rig.Window.RequestedThemeVariant = ThemeVariant.Dark;
            rig.Settle(10);
            rig.SaveScreenshot("overview-dark.png");
        }

        using (var cold = new Rig())
        {
            await cold.ShowAsync();
            cold.Settle(30);
            cold.SaveScreenshot("docker-off.png");
            var hold = new TaskCompletionSource();
            cold.World.OnStep = key => key == "start:offers:agent,bot" ? hold.Task : Task.CompletedTask;
            cold.Vm.Cards[1].IsRunning = true;
            for (var i = 0; i < 80 && !cold.Vm.Cards[1].IsWorking; i++)
            {
                await Task.Delay(25);
                cold.Settle(1);
            }

            cold.Settle(30);
            cold.SaveScreenshot("starting.png");
            hold.SetResult();
            await cold.Vm.WaitForIdleAsync();
        }
    }

    [Fact]
    public Task Demo_AnimationIsWrittenWhenRequested()
    {
        Assert.SkipUnless(ScreenshotDirectory is not null, "Set APPLAUNCHER_SCREENSHOTS=<folder> to refresh the README animation");
        return Run(WriteDemo);
    }

    /// <summary>Records one short story: app on (Docker starts), monitoring on (hub starts), second app, all off.</summary>
    private static async Task WriteDemo()
    {
        const int width = 640;
        const int height = 480;
        using var rig = new Rig();
        rig.World.OnStep = _ => Task.Delay(650);
        await rig.ShowAsync();
        rig.Settle(25);

        var frames = new List<byte[]>();
        void Grab(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                frames.Add(rig.CaptureScaled(width, height));
            }
        }

        async Task UntilIdle()
        {
            Grab(3);
            for (var i = 0; i < 300 && rig.Vm.IsBusy; i++)
            {
                Grab();
                await Task.Yield();
            }

            Grab(2);
        }

        Grab(8);
        rig.Vm.Cards[1].IsRunning = true;
        await UntilIdle();
        Grab(6);
        rig.Vm.Cards[1].IsMonitoring = true;
        await UntilIdle();
        Grab(6);
        rig.Vm.Cards[0].IsRunning = true;
        await UntilIdle();
        Grab(6);
        rig.Vm.AllOffCommand.Execute(null);
        await UntilIdle();
        Grab(10);

        GifWriter.Write(Path.Combine(ScreenshotDirectory!, "demo.gif"), frames, width, height, delayHundredths: 9);
    }

    [Fact]
    public Task TheWindowKeepsTheSystemTitleBar_SoItCanBeDragged_AndNothingOverlapsIt() => Run(async () =>
    {
        using var rig = new Rig();
        await rig.ShowAsync();

        // An extended client area hid the drag bar under the header and drew the title next to it.
        Assert.False(rig.Window.ExtendClientAreaToDecorationsHint);
        Assert.False(rig.Window.IsExtendedIntoWindowDecorations);
        var header = rig.Window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "App Launcher");
        var top = header.TranslatePoint(new Point(0, 0), rig.Window)!.Value.Y;
        Assert.True(top >= 10, $"the header starts {top}px from the top of the client area");
    });
}
