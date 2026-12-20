using System;
using System.IO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MediaBrowser.Common.Api;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Tasks;
using MediaBrowser.Controller.Library;

namespace Rewind;

[ApiController]
[Route("rewind")]
public sealed class RewindController(IApplicationPaths paths, IUserManager users, ITaskManager tasks) : ControllerBase
{
    private void Protect()
    {
        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; connect-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    }

    private IActionResult Asset(string name, string mime)
    {
        Protect();
        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream(name);
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        if (name == "index.html")
            text = text.Replace("content=\"Emby\"", "content=\"Jellyfin\"", StringComparison.Ordinal);
        return Content(text, mime);
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Index() =>
        Request.Path.Value?.EndsWith("/rewind/", StringComparison.Ordinal) == true
            ? Asset("index.html", "text/html; charset=utf-8")
            : Redirect(Request.Path.Value?.EndsWith("/", StringComparison.Ordinal) == true ? "../rewind/" : "rewind/");

    [AllowAnonymous, HttpGet("app.js")]
    public IActionResult Script() => Asset("app.js", "application/javascript; charset=utf-8");

    [AllowAnonymous, HttpGet("style.css")]
    public IActionResult Style() => Asset("style.css", "text/css; charset=utf-8");

    [Authorize(Policy = Policies.RequiresElevation), HttpGet("admin/status")]
    public IActionResult GenerationStatus()
    {
        Protect();
        return Ok(Generation.Status(paths.DataPath));
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpPost("admin/rebuild")]
    public IActionResult Rebuild()
    {
        Protect();
        Generation.Request(() => tasks.QueueScheduledTask<Refresh>());
        return Ok(Generation.Status(paths.DataPath));
    }

    [Authorize, HttpGet("recap")]
    public IActionResult Recap()
    {
        Protect();
        if (!Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id)
            || id == Guid.Empty || users.GetUserById(id) == null)
            return Unauthorized();

        var file = Snapshots.Published(paths.DataPath, id, Plugin.Instance.Configuration.Season(DateTime.Now));
        if (!System.IO.File.Exists(file)) return NotFound();
        return File(System.IO.File.ReadAllBytes(file), "application/json");
    }
}
