namespace AppLauncher.Core.Catalog;

/// <summary>
/// Where the monitoring hub's Prometheus scrapes an app, from inside the shared <c>monitoring</c>
/// network. The launcher registers it only while the app's Monitoring switch is on, so a switched-off
/// app never shows up as "down".
/// </summary>
/// <param name="Address">Network alias and port, e.g. <c>myinvoices-app:8000</c>.</param>
/// <param name="Job">The <c>job</c> label (dashboards and alert rules filter on it).</param>
/// <param name="App">The <c>app</c> label.</param>
public sealed record MetricsTarget(string Address, string Job, string App);
