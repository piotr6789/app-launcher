using AppLauncher.Core.Docker;

namespace AppLauncher.Docker.Tests;

public class ContainerMappingTests
{
    [Theory]
    [InlineData("running", ContainerStatus.Running)]
    [InlineData("Exited", ContainerStatus.Exited)]
    [InlineData("created", ContainerStatus.Created)]
    [InlineData("paused", ContainerStatus.Paused)]
    [InlineData("restarting", ContainerStatus.Restarting)]
    [InlineData("dead", ContainerStatus.Dead)]
    [InlineData("removing", ContainerStatus.Unknown)]
    [InlineData(null, ContainerStatus.Unknown)]
    public void ParseStatus(string? state, ContainerStatus expected)
    {
        Assert.Equal(expected, ContainerMapping.ParseStatus(state));
    }

    [Theory]
    [InlineData("Up 3 minutes (healthy)", ContainerHealth.Healthy)]
    [InlineData("Up 3 minutes (unhealthy)", ContainerHealth.Unhealthy)]
    [InlineData("Up 5 seconds (health: starting)", ContainerHealth.Starting)]
    [InlineData("Up 3 minutes", ContainerHealth.None)]
    [InlineData("Exited (0) 2 hours ago", ContainerHealth.None)]
    [InlineData("", ContainerHealth.None)]
    [InlineData(null, ContainerHealth.None)]
    public void ParseHealth(string? text, ContainerHealth expected)
    {
        Assert.Equal(expected, ContainerMapping.ParseHealth(text));
    }
}
