namespace AppLauncher.Docker.Desktop;

/// <summary>Controls the Docker Desktop dashboard window.</summary>
public interface IDockerWindows
{
    /// <summary>Applies the mode to every Docker Desktop dashboard window currently open; returns how many changed.</summary>
    int Apply(DockerWindowMode mode);
}
