using System;
using System.Collections.Generic;

namespace NzbDrone.Core.Music
{
    public static class AlbumTypeRank
    {
        private static readonly Dictionary<string, int> Ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { PrimaryAlbumType.Single.Name, 0 },
            { PrimaryAlbumType.EP.Name, 1 },
            { PrimaryAlbumType.Album.Name, 2 }
        };

        // Single 0, EP 1, Album 2; null for any other type or none
        public static int? Of(string type)
        {
            return type != null && Ranks.TryGetValue(type, out var rank) ? rank : null;
        }

        // Steps apart on Single, EP, Album; null when either type is another one or unknown
        public static int? Distance(string firstType, string secondType)
        {
            var first = Of(firstType);
            var second = Of(secondType);

            return first.HasValue && second.HasValue ? Math.Abs(first.Value - second.Value) : null;
        }
    }
}
