using System;
using System.Linq;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Music.ArtistCredits
{
    // Static so the tag writer and naming need no new constructor parameters: other branches of this build
    // change those constructors, and a changed signature would break the merge. AlbumArtistCreditService sets it.
    public static class AlbumArtistCreditLookup
    {
        // Swapped as one object so a reader never pairs a new find with an old option.
        private static Source _source = new Source(_ => null, () => false);

        public static void Configure(Func<int, AlbumArtistCredit> find, Func<bool> writeToTags)
        {
            _source = new Source(find, writeToTags);
        }

        public static void Reset()
        {
            Configure(_ => null, () => false);
        }

        /// <summary>The credited names besides the album's primary artist, or empty.</summary>
        public static string Guests(Album album)
        {
            return album?.Id > 0 ? _source.Find(album.Id)?.Guests ?? string.Empty : string.Empty;
        }

        /// <summary>The track's own credit from MusicBrainz when that option is on and it is stored, else the track artist's name.</summary>
        public static string TrackArtistTag(Album album, Track track, string trackArtistName)
        {
            var source = _source;
            if (!source.WriteToTags() || !(album?.Id > 0))
            {
                return trackArtistName;
            }

            // A re-entered tracklist gets new track ids but keeps its recordings
            var tracks = source.Find(album.Id)?.Tracks;
            var credit = (tracks?.FirstOrDefault(t => t.ForeignTrackId == track.ForeignTrackId)
                ?? tracks?.FirstOrDefault(t => track.ForeignRecordingId.IsNotNullOrWhiteSpace() && t.ForeignRecordingId == track.ForeignRecordingId))?.Credit;

            return string.IsNullOrWhiteSpace(credit) ? trackArtistName : credit;
        }

        private class Source
        {
            public Source(Func<int, AlbumArtistCredit> find, Func<bool> writeToTags)
            {
                Find = find;
                WriteToTags = writeToTags;
            }

            public Func<int, AlbumArtistCredit> Find { get; }
            public Func<bool> WriteToTags { get; }
        }
    }
}
