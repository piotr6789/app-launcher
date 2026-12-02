using AppLauncher.Core.Catalog;

namespace AppLauncher.Core.Tests;

public class CatalogLoaderTests
{
    private const string Valid = """
        {
          "apps": [{
            "id": "demo", "displayName": "Demo", "repoPath": "{root}/demo", "composeProject": "demo",
            "homeVariable": "DEMO_HOME", "homePath": "{root}/demo-prod",
            "services": [{ "name": "web" }, { "name": "exporter", "role": "monitoring" }]
          }],
          "hub": {
            "id": "hub", "displayName": "Hub", "repoPath": "{root}/hub", "composeProject": "monitoring",
            "services": [{ "name": "grafana" }]
          }
        }
        """;

    [Fact]
    public void Parse_ExpandsRootToken()
    {
        var catalog = CatalogLoader.Parse(Valid, @"C:\projekty\");

        var app = Assert.Single(catalog.Apps);
        Assert.Equal(@"C:\projekty/demo", app.RepoPath);
        Assert.Equal(@"C:\projekty/demo-prod", app.HomePath);
    }

    [Fact]
    public void Parse_ReadsRolesAndDefaults()
    {
        var app = CatalogLoader.Parse(Valid, "R").Apps[0];

        Assert.Equal("web", Assert.Single(app.AppServices).Name);
        Assert.Equal("exporter", Assert.Single(app.MonitoringServices).Name);
        Assert.Equal("docker-compose.yml", app.ComposeFile);
    }

    [Fact]
    public void Find_ReturnsAppById()
    {
        var catalog = CatalogLoader.Parse(Valid, "R");

        Assert.NotNull(catalog.Find("demo"));
        Assert.Null(catalog.Find("nope"));
    }

    [Fact]
    public void Parse_AllowsCommentsAndTrailingCommas()
    {
        var json = "// note\n" + Valid.Replace("\"hub\": {", "\"hub\": {\n/* c */", StringComparison.Ordinal);

        Assert.NotNull(CatalogLoader.Parse(json, "R"));
    }

    [Theory]
    [InlineData("{}", "'hub' is missing")]
    [InlineData("{ \"hub\": null, \"apps\": [] }", "'hub' is missing")]
    [InlineData("not json", "JSON error")]
    public void Parse_RejectsMissingParts(string json, string expected)
    {
        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Parse(json, "R"));

        Assert.Contains(ex.Problems, p => p.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_ReportsAllProblemsAtOnce()
    {
        var json = Valid
            .Replace("\"id\": \"demo\"", "\"id\": \"Demo App\"", StringComparison.Ordinal)
            .Replace("\"composeProject\": \"demo\"", "\"composeProject\": \"monitoring\"", StringComparison.Ordinal)
            .Replace("\"homePath\": \"{root}/demo-prod\",", string.Empty, StringComparison.Ordinal);

        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Parse(json, "R"));

        Assert.Contains(ex.Problems, p => p.Contains("id must be lowercase", StringComparison.Ordinal));
        Assert.Contains(ex.Problems, p => p.Contains("used by more than one app", StringComparison.Ordinal));
        Assert.Contains(ex.Problems, p => p.Contains("set together", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_RejectsAppWithOnlyMonitoringServices()
    {
        var json = Valid.Replace("{ \"name\": \"web\" }, ", string.Empty, StringComparison.Ordinal);

        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Parse(json, "R"));

        Assert.Contains(ex.Problems, p => p.Contains("role 'app'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("http://localhost:8000", true)]
    [InlineData("https://127.0.0.1:3000/d", true)]
    [InlineData("http://example.com", false)]
    [InlineData("file:///c:/x", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("localhost:8000", false)]
    public void Parse_AcceptsOnlyLocalHttpUrls(string url, bool valid)
    {
        var json = Valid.Replace("\"id\": \"demo\",", $"\"id\": \"demo\", \"url\": \"{url}\",", StringComparison.Ordinal);

        if (valid)
        {
            Assert.Equal(url, CatalogLoader.Parse(json, "R").Apps[0].Url);
        }
        else
        {
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Parse(json, "R"));
            Assert.Contains(ex.Problems, p => p.Contains("url must be", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ShippedDefaultCatalog_IsValid()
    {
        var path = FindUp("catalog/apps.default.json");

        var catalog = CatalogLoader.Load(path, @"C:\projekty");

        Assert.Equal(["my-invoices", "my-offers-agent"], catalog.Apps.Select(a => a.Id));
        Assert.Equal("monitoring", catalog.Hub.ComposeProject);
        Assert.True(catalog.Hub.PassEnvFile);
        Assert.Equal("http://localhost:3000", catalog.Hub.Url);
        Assert.Equal("http://localhost:8000", catalog.Apps[0].Url);
    }

    private static string FindUp(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(relative);
    }
}
