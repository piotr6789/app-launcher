using System.Text;
using AppLauncher.Core.Compose;
using CliWrap;

namespace AppLauncher.Docker;

/// <summary><see cref="IProcessRunner"/> backed by CliWrap. Runs windowless and captures output.</summary>
public sealed class CliProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken = default)
    {
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        var command = Cli.Wrap(executable)
            .WithArguments(arguments)
            .WithEnvironmentVariables(environment.ToDictionary(kv => kv.Key, kv => (string?)kv.Value))
            .WithValidation(CommandResultValidation.None)
            .WithStandardOutputPipe(PipeTarget.ToStringBuilder(stdout))
            .WithStandardErrorPipe(PipeTarget.ToStringBuilder(stderr));

        if (workingDirectory is not null)
        {
            command = command.WithWorkingDirectory(workingDirectory);
        }

        var result = await command.ExecuteAsync(cancellationToken).ConfigureAwait(false);
        return new ProcessResult(result.ExitCode, stdout.ToString(), stderr.ToString());
    }
}
