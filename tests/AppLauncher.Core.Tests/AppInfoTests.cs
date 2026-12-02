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

    [Theory]
    [InlineData("68e3cfccae3a+68e3cfccae3a85cd5674e4ad56cda634647ce974", "68e3cfccae3a")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("1.2.3+abc", "1.2.3")]
    [InlineData("", "dev")]
    [InlineData(null, "dev")]
    [InlineData("+abc", "dev")]
    public void Clean_DropsTheDuplicatedCommitHash(string? raw, string expected)
    {
        Assert.Equal(expected, AppInfo.Clean(raw));
    }
}
