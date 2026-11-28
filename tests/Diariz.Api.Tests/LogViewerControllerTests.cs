using Diariz.Api.Configuration;
using Diariz.Api.Controllers;
using Microsoft.Extensions.Options;

namespace Diariz.Api.Tests;

/// <summary>The link to an external log viewer (e.g. Dozzle) offered on Platform settings > Maintenance. It is
/// deployment configuration (<c>Logs__ViewerUrl</c>), so the only rules are: show it when it is a usable web
/// address, and say nothing otherwise.</summary>
public class LogViewerControllerTests
{
    private static LogViewerDto Get(string? url) =>
        new LogViewerController(Options.Create(new LogViewerOptions { ViewerUrl = url })).Get();

    [Fact]
    public void ReturnsTheConfiguredViewer()
    {
        Assert.Equal("http://localhost:8082", Get("http://localhost:8082").Url);
    }

    [Fact]
    public void TrimsTheConfiguredValue()
    {
        Assert.Equal("https://logs.example.test/", Get("  https://logs.example.test/  ").Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("localhost:8082")]            // not absolute
    [InlineData("javascript:alert(1)")]       // never a link the page would follow
    [InlineData("file:///var/log/syslog")]
    public void ReturnsNoViewer_WhenItIsNotAWebAddress(string? url)
    {
        Assert.Null(Get(url).Url);
    }
}
