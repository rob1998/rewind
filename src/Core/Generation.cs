using System;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace Rewind
{
    // One instance of the native task serves this server. Keep one-shot requests
    // out of plugin settings so a later settings save cannot replay a rebuild.
    internal sealed class Generation
    {
        private static readonly object Gate = new object();
        private static DateTime queuedUntil;
        private static Generation active;
        private int year, generated, total;

        public static bool Request(Action queue)
        {
            lock (Gate)
            {
                if (active != null || queuedUntil > DateTime.UtcNow) return false;
                queuedUntil = DateTime.UtcNow.AddMinutes(2);
            }
            try { queue(); return true; }
            catch
            {
                lock (Gate) queuedUntil = default;
                throw;
            }
        }

        public static void Run(string data, bool automatic, Action<Generation, bool> generate)
        {
            var run = new Generation();
            bool force;
            lock (Gate)
            {
                if (active != null) return;
                force = queuedUntil > DateTime.UtcNow;
                queuedUntil = default;
                if (!force && !automatic) return;
                active = run;
            }
            string result = "Failed";
            try
            {
                generate(run, force);
                result = "Completed";
            }
            catch (OperationCanceledException) { result = "Cancelled"; throw; }
            finally
            {
                lock (Gate)
                {
                    try
                    {
                        // A routine check with no pending accounts must not replace
                        // the date and counts of the last actual generation.
                        if (run.total > 0 || force || result != "Completed")
                        {
                            Directory.CreateDirectory(Path.Combine(data, "Rewind"));
                            Snapshots.Publish(FileName(data), new XElement("Generation",
                                new XAttribute("year", run.year),
                                new XAttribute("generated", run.generated),
                                new XAttribute("total", run.total),
                                new XAttribute("result", result),
                                new XAttribute("finishedUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
                            ).ToString());
                        }
                    }
                    finally { active = null; }
                }
            }
        }

        public void Begin(int edition, int count)
        {
            lock (Gate) { year = edition; total = count; }
        }

        public void Published() { lock (Gate) generated++; }

        private static string FileName(string data) => Path.Combine(data, "Rewind", "generation.xml");

        public static object Status(string data)
        {
            lock (Gate)
            {
                var running = active != null || queuedUntil > DateTime.UtcNow;
                var file = FileName(data);
                var last = !running && File.Exists(file) ? XElement.Load(file) : new XElement("Generation");
                return new
                {
                    running,
                    year = active?.year ?? (int?)last.Attribute("year") ?? 0,
                    generated = active?.generated ?? (int?)last.Attribute("generated") ?? 0,
                    total = active?.total ?? (int?)last.Attribute("total") ?? 0,
                    result = running ? "Running" : (string)last.Attribute("result") ?? "Never",
                    finishedUtc = (string)last.Attribute("finishedUtc")
                };
            }
        }
    }
}
