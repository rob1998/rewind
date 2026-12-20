using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;

using System.Text.Json;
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


        readonly ILibraryManager libraryManager;

        public Refresh(IApplicationPaths paths, IUserManager users, ILibraryManager libraryManager)
        {
            this.paths = paths;
            this.users = users;
            this.libraryManager = libraryManager;

        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
            yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.DailyTrigger, TimeOfDayTicks = TimeSpan.FromHours(3).Ticks };
        }

        public Task ExecuteAsync(IProgress<double> progress, CancellationToken token) => Task.Run(() =>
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
            var pending = users.GetUsers()
                .Where(u => u != null && u.Id != Guid.Empty)
                .Select(u => new { User = u, FileName = Snapshots.FileFor(data, u.Id, year) })
                .Where(x => force || !File.Exists(x.FileName) || !File.Exists(x.FileName + ".revision")
                    || File.ReadAllText(x.FileName + ".revision") != revision)
                .ToArray();
            run.Begin(year, pending.Length);
            if (pending.Length == 0) return;

            Directory.CreateDirectory(Path.GetDirectoryName(pending[0].FileName));

            int done = 0;
            var metadata = new Metadata(libraryManager);

            using (var db = new Playback(Path.Combine(data, "playback_reporting.db")))
            foreach (var entry in pending)
            {
                token.ThrowIfCancellationRequested();
                var user = entry.User;
                var recap = db.Generate(user.Id, 0, user.Username, year, token, metadata: metadata)
                    ?? new { year, empty = true };
                Snapshots.Publish(entry.FileName, JsonSerializer.Serialize(recap));
                Snapshots.Publish(entry.FileName + ".revision", revision);
                run.Published();
                progress.Report(100.0 * ++done / pending.Length);
            }
        }
    }
}
