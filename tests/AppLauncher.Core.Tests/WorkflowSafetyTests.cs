using System.Text.RegularExpressions;

namespace AppLauncher.Core.Tests;

/// <summary>Guards the self-hosted runner: it must only ever run code that was merged to <c>main</c>.</summary>
public class WorkflowSafetyTests
{
    private static readonly string[] RiskyTriggers = ["pull_request", "pull_request_target", "issue_comment", "workflow_run"];

    public static TheoryData<string> Workflows()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(WorkflowsFolder(), "*.yml").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(file));
        }

        return data;
    }

    [Fact]
    public void WorkflowsExist() => Assert.NotEmpty(Directory.GetFiles(WorkflowsFolder(), "*.yml"));

    [Theory]
    [MemberData(nameof(Workflows))]
    public void SelfHostedRunner_NeverRunsUntrustedTriggers(string name)
    {
        var text = File.ReadAllText(Path.Combine(WorkflowsFolder(), name));
        if (!text.Contains("self-hosted", StringComparison.Ordinal))
        {
            return;
        }

        var onBlock = text.Split("jobs:", 2)[0];
        foreach (var trigger in RiskyTriggers)
        {
            Assert.False(
                Regex.IsMatch(onBlock, $@"^\s*{trigger}\s*:", RegexOptions.Multiline),
                $"{name} uses the self-hosted runner and the {trigger} trigger");
        }
    }

    [Fact]
    public void Deploy_IsLimitedToMainOfThisRepository()
    {
        var text = File.ReadAllText(Path.Combine(WorkflowsFolder(), "deploy.yml"));
        Assert.Contains("github.ref == 'refs/heads/main'", text, StringComparison.Ordinal);
        Assert.Contains("github.repository ==", text, StringComparison.Ordinal);
    }

    private static string WorkflowsFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".github", "workflows");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException(".github/workflows");
    }
}
