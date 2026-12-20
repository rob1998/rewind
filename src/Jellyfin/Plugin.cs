using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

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

        public override string Name => "Rewind";
        public override Guid Id => new Guid("3e8b085c-9d8b-4768-8b5a-d6e375279fe6");
        public override string Description => "Personal viewing recaps at /rewind/";

        public IEnumerable<PluginPageInfo> GetPages()
        {
            yield return new PluginPageInfo { Name = "Rewind", EmbeddedResourcePath = "Rewind.Settings.html" };
        }
    }
}
