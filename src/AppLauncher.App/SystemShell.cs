using System.Diagnostics;
using AppLauncher.Presentation;

namespace AppLauncher.App;

/// <summary>Opens local addresses in the default browser. Anything that is not a local http(s) address is refused.</summary>
public sealed class SystemShell : IShell
{
    public void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.Host is not ("localhost" or "127.0.0.1"))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
