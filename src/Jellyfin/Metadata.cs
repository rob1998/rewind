using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Rewind;

// Use the server's own model. Never open Jellyfin's application database.
internal sealed class Metadata(ILibraryManager library) : Playback.IMetadata
{
    private static long Timestamp(DateTime? date)
    {
        if (!date.HasValue || date.Value == DateTime.MinValue) return 0;
        var value = date.Value;
        if (value.Kind == DateTimeKind.Unspecified) value = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return new DateTimeOffset(value).ToUnixTimeSeconds();
    }

    public void Populate(IEnumerable<Playback.Play> plays, List<string[]> links, CancellationToken token)
    {
        var studioIds = new Dictionary<string, string>();
        var seen = new HashSet<Guid>();
        foreach (var group in plays.GroupBy(p => p.Id))
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParse(group.Key, out var itemId) || itemId == Guid.Empty) continue;
            var item = library.GetItemById(itemId);
            if (item == null) continue;
            BaseItem source = (item as Episode)?.Series ?? item;
            var sourceId = source.Id.ToString("N");
            foreach (var play in group)
            {
                play.Premiere = Timestamp(item.PremiereDate);
                play.Added = Timestamp(item.DateCreated);
                play.Source = sourceId;
                if (source is Series && !string.IsNullOrWhiteSpace(source.Name)) play.Group = source.Name;
            }

            // Credit each series once, even if a season has many watched episodes.
            if (!seen.Add(source.Id)) continue;
            foreach (var genre in source.Genres)
                links.Add([sourceId, "genres", "", genre]);
            foreach (var studio in source.Studios)
            {
                if (string.IsNullOrWhiteSpace(studio)) continue;
                if (!studioIds.TryGetValue(studio, out var studioId))
                {
                    studioId = library.GetStudio(studio)?.Id.ToString("N") ?? "";
                    studioIds[studio] = studioId;
                }
                links.Add([sourceId, "studios", studioId, studio]);
            }
            foreach (var person in library.GetPeople(source))
            {
                if (person.Type != PersonKind.Actor || string.IsNullOrWhiteSpace(person.Name)) continue;
                var id = library.GetPersonId(person.Name);
                links.Add([sourceId, "actors", id.ToString("N"), person.Name]);
            }
        }
    }
}
