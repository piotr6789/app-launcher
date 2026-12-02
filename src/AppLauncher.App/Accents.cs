using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AppLauncher.App;

/// <summary>The pastel palette: every card gets its own accent for the app tile.</summary>
public static class Accents
{
    private static readonly (string Light, string Strong)[] Palette =
    [
        ("#C9BBFF", "#9985FF"), // lavender
        ("#A5EBCD", "#5FD0A5"), // mint
        ("#FFCDB0", "#FF9E7C"), // peach
        ("#ABD4FF", "#6FB2FF"), // sky
        ("#FFC2D4", "#FF8FB0"), // rose
    ];

    /// <summary>Diagonal gradient used for the app tile.</summary>
    public static FuncValueConverter<int, IBrush?> Gradient { get; } = new(index =>
    {
        var (light, strong) = Palette[Math.Abs(index) % Palette.Length];
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = [new GradientStop(Color.Parse(light), 0), new GradientStop(Color.Parse(strong), 1)],
        };
    });

    /// <summary>Soft shadow colour matching the tile.</summary>
    public static FuncValueConverter<int, BoxShadows> Glow { get; } = new(index =>
    {
        var (_, strong) = Palette[Math.Abs(index) % Palette.Length];
        return BoxShadows.Parse($"0 6 16 0 #55{strong.TrimStart('#')}");
    });
}
