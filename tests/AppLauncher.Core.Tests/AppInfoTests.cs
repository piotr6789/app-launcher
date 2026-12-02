namespace AppLauncher.Core.Tests;

public class AppInfoTests
{
    [Fact]
    public void Name_IsStable()
    {
        Assert.Equal("AppLauncher", AppInfo.Name);
    }

    [Fact]
    public void Version_IsNeverEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppInfo.Version));
    }
}
