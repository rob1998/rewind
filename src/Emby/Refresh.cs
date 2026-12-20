using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Model.Tasks;

namespace Rewind
{
    public sealed class Refresh : IScheduledTask
    {
        public string Name => "Refresh Rewind";
        public string Key => "RewindRefresh";
        public string Category => "Rewind";
        public string Description => "Publish annual recaps for all accounts. Catch up on missed runs and requested rebuilds.";
        readonly IApplicationPaths paths;
        readonly IUserManager users;
        readonly IJsonSerializer json;

        public Refresh(IApplicationPaths paths, IUserManager users, IJsonSerializer json)
        {
            this.paths = paths;
            this.users = users;
            this.json = json;
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            yield return new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerStartup };
            yield return new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerDaily, TimeOfDayTicks = TimeSpan.FromHours(3).Ticks };
        }

        private static Playback OpenLibrary(string path)
        {
            if (!File.Exists(path)) return null;
            try { return new Playback(path); }
            catch (InvalidOperationException) { return null; }
        }

        public Task Execute(CancellationToken token, IProgress<double> progress) => Task.Run(() =>
        {
            var settings = Plugin.Instance.Configuration;
            Generation.Run(paths.DataPath, settings.Automatic, (run, force) =>
                Generate(settings, run, force, token, progress));
        }, token);

        private void Generate(Settings settings, Generation run, bool force, CancellationToken token, IProgress<double> progress)
        {

            int year = settings.Season(DateTime.Now);
            string revision = settings.Revision.ToString(CultureInfo.InvariantCulture);
            string data = paths.DataPath;
            // Each marker is committed only after publishing that account's snapshot.
            // A cancelled or failed task therefore resumes with the first pending user.
            var pending = users.GetUserList(new UserQuery())
                .Where(u => u != null && u.Id != Guid.Empty && u.InternalId > 0)
                .Select(u => new { User = u, FileName = Snapshots.FileFor(data, u.Id, year) })
                .Where(x => force || !File.Exists(x.FileName) || !File.Exists(x.FileName + ".revision")
                    || File.ReadAllText(x.FileName + ".revision") != revision)
                .ToArray();
            run.Begin(year, pending.Length);
            if (pending.Length == 0) return;

            Directory.CreateDirectory(Path.GetDirectoryName(pending[0].FileName));
            string libraryPath = Path.Combine(data, "library.db");
            int done = 0;
            using (var library = OpenLibrary(libraryPath))
            using (var db = new Playback(Path.Combine(data, "playback_reporting.db")))
            foreach (var entry in pending)
            {
                token.ThrowIfCancellationRequested();
                var user = entry.User;
                var recap = db.Generate(user.Id, user.InternalId, user.Name, year, token, library)
                    ?? new { year, empty = true };
                Snapshots.Publish(entry.FileName, json.SerializeToString(recap));
                Snapshots.Publish(entry.FileName + ".revision", revision);
                run.Published();
                progress.Report(100.0 * ++done / pending.Length);
            }
        }
    }
}
