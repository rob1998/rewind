using System;
using System.IO;
using System.Globalization;

namespace Rewind
{
    internal static class Snapshots
    {
        public static string FileFor(string data, Guid user, int year) =>
            Path.Combine(data, "Rewind", year.ToString(CultureInfo.InvariantCulture), user.ToString("N") + ".json");

        public static string Published(string data, Guid user, int year)
        {
            string target = FileFor(data, user, year);
            return File.Exists(target) ? target : FileFor(data, user, year - 1);
        }

        public static void Publish(string file, string content)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, content);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { File.Delete(temp); }
        }
    }

    internal static class Publication
    {
        public static int Season(DateTime now, int month, int requestedDay)
        {
            if (month < 1 || month > 12 || requestedDay < 1 || requestedDay > 31)
                throw new InvalidOperationException("Invalid snapshot date.");
            int day = Math.Min(requestedDay, DateTime.DaysInMonth(now.Year, month));
            return now >= new DateTime(now.Year, month, day, 3, 0, 0) ? now.Year : now.Year - 1;
        }
    }
}
