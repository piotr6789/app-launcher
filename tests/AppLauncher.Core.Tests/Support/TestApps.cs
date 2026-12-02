using AppLauncher.Core.Catalog;
using AppLauncher.Core.Docker;

namespace AppLauncher.Core.Tests.Support;

internal static class TestApps
{
    public static AppDefinition Offers { get; } = new()
    {
        Id = "offers",
        DisplayName = "Offers",
        RepoPath = @"C:\repo\offers",
        ComposeFile = "docker-compose.yml",
        ComposeProject = "offers-agent",
        HomeVariable = "AGENT_HOME",
        HomePath = @"C:\prod\offers",
        Services =
        [
            new ServiceDefinition("agent"),
            new ServiceDefinition("bot"),
            new ServiceDefinition("metrics", ServiceRole.Monitoring),
        ],
    };

    public static ContainerInfo Container(
        string service,
        ContainerStatus status,
        ContainerHealth health = ContainerHealth.None,
        string project = "offers-agent") =>
        new($"id-{service}", $"{project}-{service}-1", project, service, status, health);
}
