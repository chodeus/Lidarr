using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Parser.Model
{
    public class ParsedAlbumInfo
    {
        // Caps the library lookups per release
        private const int MaxQualifiers = 3;

        public string ReleaseTitle { get; set; }
        public string AlbumTitle { get; set; }
        public List<string> AlbumQualifiers { get; set; } = new List<string>();

        // "Red (Taylor's Version): … Chapter" goes on after its groups, so the lookup leaves them out
        public bool AlbumTitleContinues { get; set; }

        // The self-titled album it matched is named only inside a longer title, so the title may name another release
        public bool AlbumInLongerTitle { get; set; }
        public string ArtistName { get; set; }
        public string AlbumType { get; set; }
        public ArtistTitleInfo ArtistTitleInfo { get; set; }
        public QualityModel Quality { get; set; }
        public string ReleaseDate { get; set; }
        public int? ReleaseYear { get; set; }
        public YearMatchConfidence YearConfidence { get; set; }
        public bool Discography { get; set; }
        public int DiscographyStart { get; set; }
        public int DiscographyEnd { get; set; }
        public string ReleaseGroup { get; set; }
        public string ReleaseHash { get; set; }
        public string ReleaseVersion { get; set; }

        [JsonIgnore]
        public Dictionary<string, object> ExtraInfo { get; set; } = new Dictionary<string, object>();

        // Longest first, then the later brackets first, as a remix tag usually comes last; the plain title last
        public IEnumerable<string> AlbumTitles()
        {
            // Round groups up to the first square one, which is mostly a tag such as "[FLAC]" and is left to the remix check
            var qualifiers = AlbumTitleContinues ? new List<string>() : AlbumQualifiers.TakeWhile(q => q.StartsWith('(')).Take(MaxQualifiers).ToList();

            return Enumerable.Range(1, (1 << qualifiers.Count) - 1)
                .OrderByDescending(mask => BitOperations.PopCount((uint)mask))
                .ThenByDescending(mask => mask)
                .Select(mask => $"{AlbumTitle} {string.Join(" ", qualifiers.Where((_, i) => (mask & (1 << i)) != 0))}")
                .Append(AlbumTitle);
        }

        public override string ToString()
        {
            var albumString = "[Unknown Album]";

            if (AlbumTitle != null)
            {
                albumString = ReleaseYear.HasValue ? $"{AlbumTitle} ({ReleaseYear.Value})" : AlbumTitle;
            }

            return $"{ArtistName} - {albumString} {Quality}";
        }
    }
}
