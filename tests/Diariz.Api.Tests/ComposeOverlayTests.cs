using System.Text.RegularExpressions;

namespace Diariz.Api.Tests;

/// <summary>Guards the optional compose overlays (switched on with COMPOSE_FILE in deploy/.env) on the two
/// properties that break silently rather than loudly.
///
/// <para><b>Project name.</b> Volume names are prefixed with the compose project name. An overlay without
/// <c>name: diariz</c> run on its own (or with a different project directory) would create a fresh
/// <c>ollama_data</c> volume and re-download gigabytes of models, with nothing failing.</para>
///
/// <para><b>Log viewer exposure.</b> Dozzle reads the Docker socket, and Docker's API through that socket is
/// control of the host - the <c>:ro</c> mount does not change that. What keeps it safe is that the port is
/// bound to loopback and that its actions and shell stay off. An edit that publishes it on all interfaces
/// would still "work", which is exactly why it is asserted.</para></summary>
public class ComposeOverlayTests
{
    private static readonly string DeployDir = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "deploy");

    public static TheoryData<string> Overlays() => new()
    {
        "docker-compose.ollama.yml",
        "docker-compose.logs.yml",
        "docker-compose.observability.yml",
    };

    [Theory]
    [MemberData(nameof(Overlays))]
    public void Overlay_KeepsTheDiarizProjectName(string file)
    {
        var text = File.ReadAllText(Path.Combine(DeployDir, file));

        Assert.Matches(new Regex(@"^name:\s*diariz\s*$", RegexOptions.Multiline), text);
    }

    [Fact]
    public void LogViewer_IsPublishedOnLoopbackOnly_WithActionsAndShellOff()
    {
        var text = File.ReadAllText(Path.Combine(DeployDir, "docker-compose.logs.yml"));

        var ports = Regex.Matches(text, @"^\s*-\s*""?([^""\s]+:\d+:\d+)""?\s*$", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToList();
        Assert.NotEmpty(ports);
        Assert.All(ports, p => Assert.StartsWith("127.0.0.1:", p));

        Assert.Contains("/var/run/docker.sock:/var/run/docker.sock:ro", text);
        Assert.Matches(@"DOZZLE_ENABLE_ACTIONS:\s*""false""", text);
        Assert.Matches(@"DOZZLE_ENABLE_SHELL:\s*""false""", text);
    }
}
