using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Rewind
{
    internal sealed class Playback : IDisposable
    {
        private IntPtr db;
        // Emby targets netstandard2.0, which predates NativeLibrary.SetDllImportResolver.
        // Use the OS SQLite ABI directly, including the versioned Linux runtime soname.
        static readonly bool Windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        static readonly bool Mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        static class Win
        {
            const string Library = "winsqlite3.dll";
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_close(IntPtr db);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_step(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_finalize(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_column_bytes(IntPtr statement, int index);
        }
        static class Apple
        {
            const string Library = "/usr/lib/libsqlite3.dylib";
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_close(IntPtr db);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_step(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_finalize(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_column_bytes(IntPtr statement, int index);
        }
        static class Linux
        {
            const string Library = "libsqlite3.so.0";
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_close(IntPtr db);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_step(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_finalize(IntPtr statement);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
            [DllImport(Library, CallingConvention=CallingConvention.Cdecl)] public static extern int sqlite3_column_bytes(IntPtr statement, int index);
        }
        static int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs) =>
            Windows ? Win.sqlite3_open_v2(path, out db, flags, vfs) : Mac ? Apple.sqlite3_open_v2(path, out db, flags, vfs) : Linux.sqlite3_open_v2(path, out db, flags, vfs);
        static int sqlite3_close(IntPtr db) =>
            Windows ? Win.sqlite3_close(db) : Mac ? Apple.sqlite3_close(db) : Linux.sqlite3_close(db);
        static int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail) =>
            Windows ? Win.sqlite3_prepare_v2(db, sql, length, out statement, tail) : Mac ? Apple.sqlite3_prepare_v2(db, sql, length, out statement, tail) : Linux.sqlite3_prepare_v2(db, sql, length, out statement, tail);
        static int sqlite3_step(IntPtr statement) =>
            Windows ? Win.sqlite3_step(statement) : Mac ? Apple.sqlite3_step(statement) : Linux.sqlite3_step(statement);
        static int sqlite3_finalize(IntPtr statement) =>
            Windows ? Win.sqlite3_finalize(statement) : Mac ? Apple.sqlite3_finalize(statement) : Linux.sqlite3_finalize(statement);
        static IntPtr sqlite3_column_text(IntPtr statement, int index) =>
            Windows ? Win.sqlite3_column_text(statement, index) : Mac ? Apple.sqlite3_column_text(statement, index) : Linux.sqlite3_column_text(statement, index);
        static int sqlite3_column_bytes(IntPtr statement, int index) =>
            Windows ? Win.sqlite3_column_bytes(statement, index) : Mac ? Apple.sqlite3_column_bytes(statement, index) : Linux.sqlite3_column_bytes(statement, index);

        static byte[] Utf(string s) => Encoding.UTF8.GetBytes(s + "\0");
        public Playback(string path)
        {
            if (sqlite3_open_v2(Utf(path), out db, 1 /* SQLITE_OPEN_READONLY */, IntPtr.Zero) != 0)
            {
                Dispose();
                throw new InvalidOperationException("Cannot open Playback Reporting database read-only.");
            }
        }
        public void Dispose()
        {
            if (db != IntPtr.Zero) sqlite3_close(db);
            db = IntPtr.Zero;
        }
        static string Read(IntPtr stmt, int index)
        {
            var ptr = sqlite3_column_text(stmt, index);
            if (ptr == IntPtr.Zero) return "";
            var bytes = new byte[sqlite3_column_bytes(stmt,index)];
            Marshal.Copy(ptr,bytes,0,bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        IEnumerable<string[]> Rows(string sql, int count, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (sqlite3_prepare_v2(db, Utf(sql), -1, out var stmt, IntPtr.Zero) != 0)
                throw new InvalidOperationException("Check PlaybackActivity schema.");
            try
            {
                int rc;
                while ((rc = sqlite3_step(stmt)) == 100)
                {
                    token.ThrowIfCancellationRequested();
                    yield return Enumerable.Range(0,count).Select(i=>Read(stmt,i)).ToArray();
                }
                if (rc != 101) throw new InvalidOperationException("Playback read failed, SQLite " + rc);
            }
            finally { sqlite3_finalize(stmt); }
        }
        internal interface IMetadata
        {
            void Populate(IEnumerable<Play> plays, List<string[]> links, CancellationToken token);
        }

        internal sealed class Play
        {
            public DateTime Start;
            public string Title, Group, Id, Source;
            public string PosterId => Source ?? Id;
            public bool Movie;
            public long Seconds, Premiere, Added;
        }
        static long Min(long seconds) => (seconds + 30) / 60;

        static IEnumerable<string> Batches(IEnumerable<string> ids)
        {
            return ids.Select((id,i)=>new {id,i}).GroupBy(x=>x.i/400)
                .Select(g=>string.Join(",",g.Select(x=>x.id)));
        }

        Dictionary<string,object[]> Credits(List<Play> plays, CancellationToken token)
        {
            // Some library versions have playback metadata but no compatible credits tables.
            var columns = new HashSet<string>(Rows("PRAGMA table_info(MediaItems)",2,token)
                .Select(r=>r[1]), StringComparer.OrdinalIgnoreCase);
            if (!columns.Contains("Id")) return null;
            string Field(string name) => columns.Contains(name) ? name : "NULL";
            var byId=plays.Where(p=>long.TryParse(p.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n>0)
                .ToLookup(p=>p.Id);
            foreach(var ids in Batches(byId.Select(g=>g.Key)))
            foreach(var row in Rows($"SELECT Id,{Field("SeriesId")},{Field("PremiereDate")},{Field("DateCreated")} FROM MediaItems WHERE Id IN ({ids})",4,token))
            foreach(var p in byId[row[0]])
            {
                long.TryParse(row[2],out p.Premiere);
                long.TryParse(row[3],out p.Added);
                p.Source=(!p.Movie && long.TryParse(row[1],out var series) && series>0) ?
                    series.ToString(CultureInfo.InvariantCulture) : p.Id;
            }

            // Re-imports can invalidate historical episode IDs. Only recover a
            // series when the complete logged show name is unambiguous.
            var missing=plays.Where(p=>!p.Movie && p.Source==null && p.Group!=p.Title).ToLookup(p=>p.Group);
            if (missing.Count>0 && columns.Contains("Type") && columns.Contains("Name"))
            {
                foreach(var row in Rows("SELECT Name,min(Id) FROM MediaItems WHERE Type=6 GROUP BY Name HAVING count(*)=1",2,token))
                    if (long.TryParse(row[1],out var id) && id>0)
                        foreach(var p in missing[row[0]]) p.Source=id.ToString(CultureInfo.InvariantCulture);
            }
            var links = new List<string[]>();
            foreach(var ids in Batches(plays.Select(p=>p.Source).Where(id=>id!=null).Distinct()))
                links.AddRange(Rows($@"SELECT l.ItemId,CASE l.Type WHEN 2 THEN 'genres' ELSE 'studios' END,m.Id,m.Name
                    FROM ItemLinks2 l JOIN MediaItems m ON m.Id=l.LinkedId
                    WHERE l.ItemId IN ({ids}) AND l.Type IN (2,3)
                    UNION SELECT p.ItemId,'actors',m.Id,m.Name FROM ItemPeople2 p
                    JOIN MediaItems m ON m.Id=p.PersonId WHERE p.ItemId IN ({ids}) AND p.PersonType=0",4,token));
            return RankCredits(plays,links);
        }

        static Dictionary<string,object[]> RankCredits(List<Play> plays,List<string[]> links)
        {
            var totals=plays.Where(p=>p.Source!=null).GroupBy(p=>p.Source)
                .ToDictionary(g=>g.Key,g=>new {seconds=g.Sum(p=>p.Seconds),plays=g.Count()});
            return new[]{"actors","studios","genres"}.ToDictionary(k=>k,k=>links
                .Where(r=>r[1]==k && r[3]!="" && totals.ContainsKey(r[0]))
                .GroupBy(r=>new {id=r[2],title=r[3]})
                .Select(g=>new {g.Key.id,g.Key.title,ids=g.Select(r=>r[0]).Distinct()
                    .OrderByDescending(id=>totals[id].seconds).ThenBy(id=>id,StringComparer.Ordinal).ToArray()})
                .Select(g=>new {g.id,g.title,posterIds=g.ids,titles=g.ids.Length,
                    seconds=g.ids.Sum(id=>totals[id].seconds),plays=g.ids.Sum(id=>totals[id].plays)})
                .OrderByDescending(x=>k=="actors" ? x.titles : 0)
                .ThenByDescending(x=>x.seconds).ThenBy(x=>x.title,StringComparer.Ordinal).Take(5)
                .Select(x=>(object)new {x.id,x.title,x.plays,x.titles,x.posterIds,minutes=Min(x.seconds)}).ToArray());
        }

        public object Generate(Guid user, long internalId, string name, int year, CancellationToken token, Playback library=null, IMetadata metadata=null)
        {
            var columns = new HashSet<string>(Rows("PRAGMA table_info(PlaybackActivity)",2,token).Select(r=>r[1]), StringComparer.OrdinalIgnoreCase);
            if (user==Guid.Empty) throw new ArgumentException("A valid user ID is required.");
            if (year<1 || year>9999) throw new ArgumentOutOfRangeException(nameof(year));
            var pause = columns.Contains("PauseDuration") ? "max(0,coalesce(CAST(PauseDuration AS INTEGER),0))" : "0";
            var duration = $"CAST(PlayDuration AS INTEGER)-{pause}";
            var accounts = internalId > 0 ? FormattableString.Invariant($"'{user:N}','{internalId}'") : $"'{user:N}'";
            // Playback Reporting stores server-local wall time. Preserve its calendar day even
            // when Jellyfin appends an offset or fractional seconds.
            var valid = FormattableString.Invariant($@"DateCreated LIKE '{year:D4}-%'
                AND date(substr(DateCreated,1,10),'+0 days')=substr(DateCreated,1,10)
                AND substr(DateCreated,12,2) BETWEEN '00' AND '23'
                AND time(substr(DateCreated,12,8)) IS NOT NULL
                AND ItemType IN ('Movie','Episode') AND {duration}>=1");
            var item = columns.Contains("ItemId") ? "ItemId" : "NULL";
            const string account = "replace(lower(trim(CAST(UserId AS TEXT), ' {}')), '-', '')";
            // All interpolated values are fixed expressions or strongly typed identifiers.
            var sql = FormattableString.Invariant($@"SELECT substr(DateCreated,1,19),ItemName,ItemType,{item},{duration}
                FROM PlaybackActivity WHERE {valid}
                AND {account} IN ({accounts}) ORDER BY substr(DateCreated,1,10),substr(DateCreated,12),rowid");
            var plays = new List<Play>();
            foreach (var r in Rows(sql,5,token))
            {
                if (!long.TryParse(r[4],out var seconds) || seconds < 1) continue;
                if (!DateTime.TryParseExact(r[0].Replace('T',' '),
                    new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm" },
                    CultureInfo.InvariantCulture,DateTimeStyles.None,out var start)) continue;
                var title = string.IsNullOrWhiteSpace(r[1]) ? "Untitled" : r[1].Trim();
                bool movie = r[2]=="Movie";
                var group = movie ? title : Regex.Split(title, @" - s[0-9]+e[0-9]+ - ", RegexOptions.IgnoreCase)[0].Trim();
                plays.Add(new Play {
                    Start=start,
                    Title=title, Group=group.Length==0 ? title : group, Movie=movie,
                    Id=r[3], Seconds=seconds
                });
            }
            if (plays.Count==0) return null;
            Dictionary<string,object[]> credits = null;
            try
            {
                if (metadata!=null)
                {
                    var links = new List<string[]>();
                    metadata.Populate(plays,links,token);
                    credits = RankCredits(plays,links);
                }
                else credits = library?.Credits(plays,token);
            }
            catch (InvalidOperationException) when (!token.IsCancellationRequested)
            {
                // Incompatible or busy library. Playback totals remain valid on their own.
            }
            var dates=plays.GroupBy(p=>p.Start.Date).OrderBy(g=>g.Key).ToList();
            int streak=0, run=0;
            DateTime? previous=null;
            var streakEnd=dates[0].Key;
            foreach(var day in dates)
            {
                run=previous.HasValue && (day.Key-previous.Value).Days==1 ? run+1 : 1;
                if (run>streak) { streak=run; streakEnd=day.Key; }
                previous=day.Key;
            }
            var peak=dates.OrderByDescending(g=>g.Sum(p=>p.Seconds)).First();
            var months=Enumerable.Range(1,12).Select(m=>plays.Where(p=>p.Start.Month==m).ToList()).ToList();
            var titles=plays.GroupBy(p=>new {p.Title,p.Id}).Select(g=>new {
                title=g.Key.Title, seconds=g.Sum(p=>p.Seconds), plays=g.Count(), id=g.First().PosterId
            }).OrderByDescending(t=>t.seconds).ThenBy(t=>t.title,StringComparer.Ordinal).ToList();
            var groups=plays.GroupBy(p=>new {p.Group,p.Movie,source=p.Movie?p.Id:p.Source}).Select(g=>new {
                title=g.Key.Group, movie=g.Key.Movie, seconds=g.Sum(p=>p.Seconds), plays=g.Count(),
                episodes=g.Select(p=>p.Id==""?p.Title:p.Id).Distinct().Count(),
                id=g.Key.Movie ? g.First().Id : g.Select(p=>p.Source).FirstOrDefault(id=>id!=null)
            }).OrderByDescending(g=>g.seconds).ThenBy(g=>g.title,StringComparer.Ordinal).ToList();
            var repeat=titles.OrderByDescending(t=>t.plays).First();
            var starts=plays.Where(p=>p.Seconds>=120 && p.Id!="").GroupBy(p=>p.Id).Select(g=>g.First()).ToList();
            var fastestPremiere=starts.Where(p=>p.Premiere>0 && p.Premiere<253402300800L)
                .Select(p=>new {title=p.Title,id=p.PosterId,days=(p.Start.Date-DateTimeOffset.FromUnixTimeSeconds(p.Premiere).LocalDateTime.Date).Days})
                .Where(x=>x.days>=0).OrderBy(x=>x.days).FirstOrDefault();
            var fastestLibrary=starts.Where(p=>p.Added>0)
                .Select(p=>new {title=p.Title,id=p.PosterId,elapsed=new DateTimeOffset(p.Start).ToUnixTimeSeconds()-p.Added})
                .Where(x=>x.elapsed>=0).OrderBy(x=>x.elapsed).Select(x=>new {x.title,x.id,minutes=x.elapsed/60}).FirstOrDefault();
            long watched=plays.Sum(p=>p.Seconds);
            var peers=Rows(FormattableString.Invariant($@"SELECT count(*),
                count(CASE WHEN total > {watched} THEN 1 END),
                count(CASE WHEN total = {watched} THEN 1 END) FROM (
                SELECT sum({duration}) AS total FROM PlaybackActivity
                WHERE {valid}
                AND {account} NOT IN ('',{accounts})
                GROUP BY {account})"),3,token).Single();
            int population=int.Parse(peers[0]);
            var comparison=population>=10 ? new {
                rank=1+int.Parse(peers[1]),tied=int.Parse(peers[2])>0
            } : null;
            var winners=months.Select(m=>m.GroupBy(p=>new {p.Group,p.Movie,p.Source})
                .OrderByDescending(g=>g.Sum(p=>p.Seconds)).ThenBy(g=>g.Key.Group,StringComparer.Ordinal)
                .FirstOrDefault()?.First()).ToArray();
            return new {
                fastestPremiere,fastestLibrary,comparison,
                actors=credits?["actors"], studios=credits?["studios"], genres=credits?["genres"],
                name,year,minutes=Min(watched),plays=plays.Count,days=dates.Count,streak,
                streakEnd=streakEnd.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                months=months.Select(m=>Min(m.Sum(p=>p.Seconds))).ToArray(),
                hours=Enumerable.Range(0,24).Select(h=>plays.Count(p=>p.Start.Hour==h)).ToArray(),
                monthlyWinners=winners.Select(p=>p?.Group).ToArray(),
                monthlyPosterIds=winners.Select(p=>p?.PosterId).ToArray(),
                firstPosterId=plays.First().PosterId,lastPosterId=plays.Last().PosterId,
                first=plays.First().Title,last=plays.Last().Title,movies=plays.Count(p=>p.Movie),episodes=plays.Count(p=>!p.Movie),unique=titles.Count,
                busiestDay=new {date=peak.Key.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),minutes=Min(peak.Sum(p=>p.Seconds)),plays=peak.Count()},
                top=titles.Take(5).Select(t=>new {t.title,t.plays,t.id,minutes=Min(t.seconds)}).ToArray(),
                repeat=repeat.plays>1 ? new {repeat.title,repeat.plays,repeat.id,minutes=Min(repeat.seconds)} : null,
                favorites=groups.Take(5).Select(t=>new {t.title,t.plays,t.id,minutes=Min(t.seconds)}).ToArray(),
                topShows=groups.Where(g=>!g.movie).OrderByDescending(g=>g.episodes).Take(5).Select(t=>new {t.title,t.plays,t.episodes,t.id,minutes=Min(t.seconds)}).ToArray(),
                topMovies=groups.Where(g=>g.movie).Take(5).Select(t=>new {t.title,t.plays,t.id,minutes=Min(t.seconds)}).ToArray()
            };
        }
    }
}
