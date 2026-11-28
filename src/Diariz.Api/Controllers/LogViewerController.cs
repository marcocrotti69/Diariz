using Diariz.Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Diariz.Api.Controllers;

/// <summary>The external log viewer configured for this deployment, if any.</summary>
/// <param name="Url">Absolute http(s) address, or null when none is configured.</param>
public record LogViewerDto(string? Url);

/// <summary>Where administrators can read the services' logs. The viewer itself (e.g. Dozzle) runs beside
/// Diariz and reads Docker's logs; Diariz only links to it, so the API never needs access to Docker.</summary>
[ApiController]
[Authorize(Policy = "ReadAdminSettings")]
[Route("api/platform/log-viewer")]
public class LogViewerController(IOptions<LogViewerOptions> options) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Get the log viewer link")]
    [EndpointDescription(
        "The address of the external log viewer configured for this deployment (`Logs__ViewerUrl`), or null. " +
        "Only an absolute http or https address is returned; anything else counts as not configured.")]
    public LogViewerDto Get()
    {
        var raw = options.Value.ViewerUrl?.Trim();
        var usable = Uri.TryCreate(raw, UriKind.Absolute, out var uri)
                     && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        return new LogViewerDto(usable ? raw : null);
    }
}
