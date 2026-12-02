using System.Runtime.Versioning;
using AppLauncher.Docker.Desktop;

namespace AppLauncher.Docker.Tests;

[SupportedOSPlatform("windows")]
public class Win32DockerWindowsTests
{
    [Theory]
    [InlineData("Docker Desktop", true)]
    [InlineData("Containers - Docker Desktop", true)]
    [InlineData("Dashboard - Docker Desktop", true)]
    [InlineData("Images - Docker Desktop", true)]
    [InlineData("", false)]
    [InlineData("Docker Desktop Installer", false)]
    [InlineData("Notepad", false)]
    [InlineData("My Docker Desktop notes", false)]
    [InlineData("docker desktop", false)]
    public void IsDashboardTitle_MatchesOnlyTheDashboard(string title, bool expected)
    {
        Assert.Equal(expected, Win32DockerWindows.IsDashboardTitle(title));
    }
}
