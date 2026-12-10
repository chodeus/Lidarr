using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Music.ArtistCredits
{
    public class AlbumArtistCredit : ModelBase
    {
        public AlbumArtistCredit()
        {
            Artists = new List<AlbumArtistCreditName>();
            Tracks = new List<TrackArtistCredit>();
        }

        public int AlbumId { get; set; }
        public string Credit { get; set; }
        public string Guests { get; set; }
        public List<AlbumArtistCreditName> Artists { get; set; }
        public DateTime LastFetched { get; set; }

        // The album's monitored release at the last fetch: when another release is monitored, the track credits are fetched again; null on rows from before track credits
        public string ReleaseId { get; set; }
        public List<TrackArtistCredit> Tracks { get; set; }

        public static AlbumArtistCredit For(int albumId, List<AlbumArtistCreditName> artists, string primaryForeignArtistId, DateTime fetched)
        {
            var credit = new AlbumArtistCredit
            {
                AlbumId = albumId,
                Artists = artists,
                Credit = Join(artists),
                LastFetched = fetched
            };

            credit.Guests = credit.GuestsFor(primaryForeignArtistId);

            return credit;
        }

        // A credit that leaves out the album's own artist (a duo credited as its members) names no guests.
        public string GuestsFor(string primaryForeignArtistId)
        {
            return Artists.Any(a => a.ForeignArtistId == primaryForeignArtistId)
                ? Join(Artists.Where(a => a.ForeignArtistId != primaryForeignArtistId).ToList())
                : string.Empty;
        }

        public bool SameTrackCredits(AlbumArtistCredit other)
        {
            return Tracks.Select(t => (t.ForeignTrackId, t.Credit)).SequenceEqual(other.Tracks.Select(t => (t.ForeignTrackId, t.Credit)));
        }

        // The last name's join phrase is dropped: it only ever links to a name left out of this list.
        public static string Join(List<AlbumArtistCreditName> artists)
        {
            return string.Concat(artists.Select((a, i) => i < artists.Count - 1 ? a.Name + a.JoinPhrase : a.Name));
        }
    }

    public class TrackArtistCredit : IEmbeddedDocument
    {
        public string ForeignTrackId { get; set; }
        public string ForeignRecordingId { get; set; }
        public string Credit { get; set; }
    }

    public class AlbumArtistCreditName : IEmbeddedDocument
    {
        public string Name { get; set; }
        public string ForeignArtistId { get; set; }
        public string JoinPhrase { get; set; }
    }
}
