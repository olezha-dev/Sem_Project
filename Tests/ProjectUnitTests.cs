using System.Data;
using System.Net;
using Project.ORM;
using project.Server;
using Xunit;

public sealed class ProjectUnitTests
{
    [Fact]
    public void CatalogRendersLinksAndEscapesCardTitle()
    {
        var html = Handler.RenderCatalog("<ul><!-- saved-cards --></ul>", [(42, "<Ace>")]);

        Assert.Contains("href=\"/card?id=42\"", html);
        Assert.Contains("src=\"/card/image?id=42\"", html);
        Assert.Contains("alt=\"&lt;Ace&gt;\"", html);
        Assert.DoesNotContain("<!-- saved-cards -->", html);
    }

    [Theory]
    [InlineData("GET", "/catalog")]
    [InlineData("get", "/catalog/")]
    [InlineData("HEAD", "/catalog")]
    public void ReadRequestsResolveToGetHandler(string method, string path)
    {
        var router = new Router();
        Func<HttpListenerContext, Task> handler = _ => Task.CompletedTask;
        router.Register("get", "/catalog/", handler);

        Assert.Same(handler, router.Resolve(method, path));
    }

    [Fact]
    public void PostAndGetCanHaveDifferentHandlers()
    {
        var router = new Router();
        Func<HttpListenerContext, Task> get = _ => Task.CompletedTask;
        Func<HttpListenerContext, Task> post = _ => Task.CompletedTask;
        router.Register("GET", "/login", get);
        router.Register("POST", "/login", post);

        Assert.Same(get, router.Resolve("GET", "/login"));
        Assert.Same(post, router.Resolve("POST", "/login"));
    }

    [Fact]
    public void UnregisteredRouteUsesFallbackWhenConfigured()
    {
        Func<HttpListenerContext, Task> fallback = _ => Task.CompletedTask;

        Assert.Same(fallback, new Router(fallback).Resolve("GET", "/missing"));
        Assert.Null(new Router().Resolve("GET", "/missing"));
    }

    [Fact]
    public void SvgAndCssHaveBrowserCompatibleContentTypes()
    {
        Assert.Equal("image/svg+xml", project.ContentTypes.Types[".SVG"]);
        Assert.Equal("text/css", project.ContentTypes.Types[".css"]);
    }

    [Fact]
    public void OrmMapsDatabaseColumnsToCard()
    {
        using var rows = new DataTable();
        rows.Columns.Add("id", typeof(int));
        rows.Columns.Add("title", typeof(string));
        rows.Columns.Add("image_url", typeof(string));
        rows.Columns.Add("description", typeof(string));
        rows.Columns.Add("suit", typeof(string));
        rows.Rows.Add(42, "Ace", "/static/ace.png", "Sample card", "Spades");
        using var reader = rows.CreateDataReader();
        Assert.True(reader.Read());

        Assert.Equal(new Card(42, "Ace", "/static/ace.png", "Sample card", "Spades"), ORM.ReadCard(reader));
    }
}
