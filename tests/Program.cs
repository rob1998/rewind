using System;
using System.IO;
using System.Text.Json;
using Rewind;

var root=args[0];
var id=Guid.Parse("12345678-1111-2222-3333-444444444444");
void Check(bool valid) {if(!valid) throw new Exception("Smoke assertion failed.");}
var boundary = new DateTime(2026, 12, 1, 3, 0, 0);
Check(Publication.Season(boundary.AddTicks(-1), 12, 1) == 2025);
Check(Publication.Season(boundary, 12, 1) == 2026);
Check(Publication.Season(new DateTime(2027, 1, 1), 12, 1) == 2026);
Check(Publication.Season(new DateTime(2027, 2, 28, 3, 0, 0), 2, 29) == 2027);
using var db=new Playback(Path.Combine(root,"playback_reporting.db"));
using var lib=new Playback(Path.Combine(root,"library.db"));
var missing=JsonSerializer.SerializeToElement(db.Generate(id,9,"Test",2023,default,lib));
Check(missing.GetProperty("firstPosterId").GetString()=="25");
Check(missing.GetProperty("lastPosterId").GetString()=="902");
Check(missing.GetProperty("streakEnd").GetString()=="2023-01-02");
var result=JsonSerializer.SerializeToElement(db.Generate(id,9,"Test",2026,default,lib));
Check(result.GetProperty("firstPosterId").GetString()=="25");
Check(result.GetProperty("lastPosterId").GetString()=="1");
Check(result.GetProperty("monthlyPosterIds")[0].GetString()=="25");
Check(result.GetProperty("minutes").GetInt32()==5);
Check(result.GetProperty("plays").GetInt32()==2);
Check(result.GetProperty("streak").GetInt32()==2);
Check(result.GetProperty("topShows")[0].GetProperty("id").GetString()=="25");
Check(result.GetProperty("actors")[0].GetProperty("title").GetString()=="Actor");
Check(result.GetProperty("genres")[0].GetProperty("minutes").GetInt32()==3);
Check(result.GetProperty("studios")[0].GetProperty("minutes").GetInt32()==2);
void Standing(JsonElement recap,int rank,bool tied)
{
    var comparison=recap.GetProperty("comparison");
    Check(comparison.GetProperty("rank").GetInt32()==rank);
    Check(!comparison.TryGetProperty("total",out _));
    Check(comparison.GetProperty("tied").GetBoolean()==tied);
}
Standing(result,2,true);
Standing(JsonSerializer.SerializeToElement(db.Generate(Guid.NewGuid(),99,"First",2026,default)),1,false);
Standing(JsonSerializer.SerializeToElement(db.Generate(Guid.Parse("abcdefab111122223333444444444444"),900,"Tie",2026,default)),2,true);
for(int i=101; i<=108; i++)
    Standing(JsonSerializer.SerializeToElement(db.Generate(Guid.NewGuid(),i,"Others",2026,default)),4,true);
Check(result.GetProperty("actors")[0].GetProperty("titles").GetInt32()==2);
Check(result.GetProperty("actors")[0].GetProperty("posterIds").GetRawText()=="[\"25\",\"1\"]");
Check(result.GetProperty("genres")[0].GetProperty("posterIds")[0].GetString()=="25");
Check(result.GetProperty("studios")[0].GetProperty("posterIds")[0].GetString()=="1");
Check(result.GetProperty("top")[0].GetProperty("id").GetString()=="25");
Check(result.GetProperty("fastestPremiere").GetProperty("id").GetString()=="25");
Check(result.GetProperty("fastestLibrary").GetProperty("id").GetString()=="25");
var small=JsonSerializer.SerializeToElement(db.Generate(id,9,"Test",2025,default,lib));
Check(small.GetProperty("comparison").ValueKind==JsonValueKind.Null);
Check(small.GetProperty("repeat").GetProperty("id").GetString()=="25");
Check(small.GetProperty("actors")[0].GetProperty("titles").GetInt32()==1);
Check(db.Generate(Guid.NewGuid(),123,"Nobody",2026,default)==null);

using var partial = new Playback(Path.Combine(root,"partial.db"));
var fallback = JsonSerializer.SerializeToElement(db.Generate(id,9,"Test",2026,default,partial));
Check(fallback.GetProperty("minutes").GetInt32()==5);
Check(fallback.GetProperty("actors").ValueKind==JsonValueKind.Null);
Check(fallback.GetProperty("topShows")[0].GetProperty("id").GetString()=="25");
using var legacy = new Playback(Path.Combine(root,"legacy.db"));
var old = JsonSerializer.SerializeToElement(legacy.Generate(id,9,"Test",2024,default,legacy));
Check(old.GetProperty("minutes").GetInt32()==3);
Check(old.GetProperty("streak").GetInt32()==2);
Check(old.GetProperty("plays").GetInt32()==2);
Check(old.GetProperty("repeat").GetProperty("title").GetString()=="Legacy");
using var jellyfin = new Playback(Path.Combine(root,"jellyfin.db"));
var jf = JsonSerializer.SerializeToElement(jellyfin.Generate(id,0,"Test",2026,default));
Check(jf.GetProperty("minutes").GetInt32()==5);
Check(jf.GetProperty("plays").GetInt32()==2);
Check(jf.GetProperty("first").GetString()=="Series - s01e01 - One");
Check(jf.GetProperty("hours")[23].GetInt32()==1);
Check(jf.GetProperty("topShows")[0].GetProperty("episodes").GetInt32()==2);
Check(jf.GetProperty("top")[0].GetProperty("id").GetString()=="abcd1234111122223333444444444444");
try {
    db.Generate(id,9,"Test",2026,new System.Threading.CancellationToken(true));
    throw new Exception("Cancellation ignored");
} catch (OperationCanceledException) {}
var rich = JsonSerializer.SerializeToElement(jellyfin.Generate(id,0,"Test",2026,default,metadata:new TestMetadata()));
Check(rich.GetProperty("firstPosterId").GetString()==TestMetadata.Series);
Check(rich.GetProperty("monthlyPosterIds")[11].GetString()==TestMetadata.Series);
Check(rich.GetProperty("topShows")[0].GetProperty("id").GetString()==TestMetadata.Series);
Check(rich.GetProperty("actors")[0].GetProperty("titles").GetInt32()==1);
Check(rich.GetProperty("actors")[0].GetProperty("minutes").GetInt32()==5);
Check(rich.GetProperty("genres")[0].GetProperty("posterIds")[0].GetString()==TestMetadata.Series);
Check(rich.GetProperty("fastestLibrary").GetProperty("minutes").GetInt32()==1);
Check(rich.GetProperty("fastestPremiere").GetProperty("days").GetInt32()==0);
// A manual request is consumed once and never flips the saved automation switch.
JsonElement Report() => JsonSerializer.SerializeToElement(Generation.Status(root));
Check(Report().GetProperty("result").GetString() == "Never");
Check(Generation.Request(() => { }));
Check(!Generation.Request(() => throw new Exception("Duplicate request")));
Generation.Run(root, false, (run, force) => {
    Check(force);
    run.Begin(2026, 2);
    run.Published();
    Check(Report().GetProperty("running").GetBoolean());
    run.Published();
});
var recorded = Report();
Check(recorded.GetProperty("generated").GetInt32() == 2);
Check(recorded.GetProperty("result").GetString() == "Completed");
Generation.Run(root, false, (_, _) => throw new Exception("Paused task ran"));
Generation.Run(root, true, (run, force) => { Check(!force); run.Begin(2026, 0); });
Check(Report().GetRawText() == recorded.GetRawText());
try
{
    Generation.Run(root, true, (run, _) => {
        run.Begin(2026, 2);
        run.Published();
        throw new OperationCanceledException();
    });
}
catch (OperationCanceledException) { }
Check(Report().GetProperty("result").GetString() == "Cancelled");
Check(Report().GetProperty("generated").GetInt32() == 1);
try { Generation.Run(root, true, (_, _) => throw new IOException()); }
catch (IOException) { }
Check(Report().GetProperty("result").GetString() == "Failed");
try { Generation.Request(() => throw new InvalidOperationException()); }
catch (InvalidOperationException) { }
Check(!Report().GetProperty("running").GetBoolean());

Console.WriteLine("Rewind Emby, legacy and Jellyfin playback smoke tests passed.");

sealed class TestMetadata : Playback.IMetadata
{
    public const string Series = "feed1234111122223333444444444444";
    public void Populate(System.Collections.Generic.IEnumerable<Playback.Play> plays,
        System.Collections.Generic.List<string[]> links, System.Threading.CancellationToken token)
    {
        foreach (var play in plays)
        {
            play.Source = Series;
            play.Premiere = new DateTimeOffset(play.Start).ToUnixTimeSeconds();
            play.Added = play.Premiere - 60;
            links.Add([Series,"actors","abcd1234111122223333444444444440","Actor"]);
            links.Add([Series,"genres","","Drama"]);
        }
    }
}
