using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MediaBrowser.Model.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

[assembly: System.Runtime.InteropServices.Guid("bf594fbd-5811-46c0-a47c-9576241f0643")]

namespace Rewind
{
    public sealed class Settings : BasePluginConfiguration
    {
        public bool Automatic { get; set; } = true;
        public int Month { get; set; } = 12;
        public int Day { get; set; } = 1;
        public string PublicAddress { get; set; } = "";
        public int Revision { get; set; }

        public int Season(DateTime now) => Publication.Season(now, Month, Day);
    }

    public sealed class Plugin : BasePlugin<Settings>, IHasWebPages
    {
        internal static Plugin Instance { get; private set; }

        public Plugin(IApplicationPaths paths, IXmlSerializer serializer) : base(paths, serializer)
        {
            Instance = this;
        }

        public IEnumerable<PluginPageInfo> GetPages()
        {
            yield return new PluginPageInfo {
                Name = "Rewind", DisplayName = "Rewind", IsMainConfigPage = true,
                EmbeddedResourcePath = "Rewind.Settings.html"
            };
            yield return new PluginPageInfo {
                Name = "RewindSettingsJs", EmbeddedResourcePath = "Rewind.Settings.js"
            };
        }

        public override string Name => "Rewind";
        public override Guid Id => new Guid("bf594fbd-5811-46c0-a47c-9576241f0643");
        public override string Description => "Personal viewing recaps at /rewind/";
    }

    [Unauthenticated]
    [Route("/rewind/", "GET")]
    public sealed class RewindIndex : IReturn<object> { }
    [Unauthenticated]
    [Route("/rewind/style.css", "GET")]
    public sealed class RewindStyle : IReturn<object> { }
    [Unauthenticated]
    [Route("/rewind/app.js", "GET")]
    public sealed class RewindApp : IReturn<object> { }

    [Authenticated]
    [Route("/rewind/recap", "GET")]
    [Route("/rewind/recap.json", "GET")]
    public sealed class RewindRecap : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/rewind/admin/status", "GET")]
    public sealed class RewindStatus : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/rewind/admin/rebuild", "POST")]
    public sealed class RewindRebuild : IReturn<object> { }

    public sealed class RewindService : IService, IRequiresRequest
    {
        private readonly IAuthorizationContext auth;
        private readonly IHttpResultFactory results;
        private readonly IApplicationPaths paths;
        private readonly ITaskManager tasks;
        private readonly IJsonSerializer json;
        public IRequest Request { get; set; }

        public RewindService(IAuthorizationContext auth, IHttpResultFactory results, IApplicationPaths paths,
            ITaskManager tasks, IJsonSerializer json)
        {
            this.auth = auth;
            this.results = results;
            this.paths = paths;
            this.tasks = tasks;
            this.json = json;
        }

        private object Respond(byte[] bytes, string type) =>
            results.GetResult(Request, bytes, type, new Dictionary<string, string>
            {
                ["Cache-Control"] = "private, no-store",
                ["X-Content-Type-Options"] = "nosniff",
                ["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; connect-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
                ["X-Frame-Options"] = "DENY",
                ["Referrer-Policy"] = "no-referrer"
            });

        private object Asset(string name, string type)
        {
            using (var stream = typeof(Plugin).Assembly.GetManifestResourceStream(name))
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return Respond(buffer.ToArray(), type);
            }
        }

        public object Get(RewindIndex request)
        {
            // Preserve any proxy prefix when normalizing a missing trailing slash.
            var path = Request.RawUrl.Split('?')[0];
            if (path.EndsWith("/rewind/", StringComparison.OrdinalIgnoreCase) && !path.EndsWith("/rewind/", StringComparison.Ordinal))
                return results.GetRedirectResult("../rewind/");
            if (path.EndsWith("/rewind", StringComparison.OrdinalIgnoreCase))
                return results.GetRedirectResult("rewind/");
            return Asset("index.html", "text/html; charset=utf-8");
        }
        public object Get(RewindStyle request) => Asset("style.css", "text/css");
        public object Get(RewindApp request) => Asset("app.js", "application/javascript");

        private object AdminStatus(bool rebuild)
        {
            var info = auth.GetAuthorizationInfo(Request);
            if (info?.User?.Policy?.IsAdministrator != true || info.User.InternalId != info.UserId)
                throw new UnauthorizedAccessException();

            if (rebuild)
                Generation.Request(() => tasks.QueueScheduledTask<Refresh>());
            var status = Generation.Status(paths.DataPath);
            return Respond(Encoding.UTF8.GetBytes(json.SerializeToString(status)), "application/json");
        }

        public object Get(RewindStatus request) => AdminStatus(false);
        public object Post(RewindRebuild request) => AdminStatus(true);

        public object Get(RewindRecap request)
        {
            var info = auth.GetAuthorizationInfo(Request);
            if (info == null || info.UserId <= 0 || info.User?.InternalId != info.UserId || info.User.Id == Guid.Empty)
                throw new UnauthorizedAccessException();

            var file = Snapshots.Published(paths.DataPath, info.User.Id, Plugin.Instance.Configuration.Season(DateTime.Now));
            if (!File.Exists(file)) throw new FileNotFoundException("No recap available");
            return Respond(File.ReadAllBytes(file), "application/json");
        }
    }
}
