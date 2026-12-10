using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.ArtistCredits;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MusicTests.ArtistCreditTests
{
    [TestFixture]
    public class AlbumArtistCreditLookupFixture : CoreTest
    {
        private readonly Album _album = new Album { Id = 5 };
        private readonly Track _featured = new Track { ForeignTrackId = "track-1" };

        private void GivenCredit(bool writeToTags)
        {
            var credit = new AlbumArtistCredit { AlbumId = 5, Credit = "Artist Name, Guest Name & Other", Guests = "Guest Name & Other" };
            credit.Tracks.Add(new TrackArtistCredit { ForeignTrackId = "track-1", ForeignRecordingId = "recording-1", Credit = "Artist Name feat. Guest Name" });
            credit.Tracks.Add(new TrackArtistCredit { ForeignTrackId = "track-2", ForeignRecordingId = "recording-2", Credit = "" });
            credit.Tracks.Add(new TrackArtistCredit { ForeignTrackId = "track-4", ForeignRecordingId = "", Credit = "Other Artist" });
            AlbumArtistCreditLookup.Configure(id => id == 5 ? credit : null, () => writeToTags);
        }

        [TearDown]
        public void TearDown()
        {
            AlbumArtistCreditLookup.Reset();
        }

        [Test]
        public void should_return_no_guests_until_configured()
        {
            AlbumArtistCreditLookup.Guests(_album).Should().BeEmpty();
            AlbumArtistCreditLookup.TrackArtistTag(_album, _featured, "Artist Name").Should().Be("Artist Name");
        }

        [Test]
        public void should_return_the_stored_guests()
        {
            GivenCredit(false);

            AlbumArtistCreditLookup.Guests(_album).Should().Be("Guest Name & Other");
        }

        [Test]
        public void should_return_no_guests_for_an_unsaved_album()
        {
            GivenCredit(false);

            AlbumArtistCreditLookup.Guests(new Album()).Should().BeEmpty();
        }

        [Test]
        public void should_keep_the_track_artist_when_the_option_is_off()
        {
            GivenCredit(false);

            AlbumArtistCreditLookup.TrackArtistTag(_album, _featured, "Artist Name").Should().Be("Artist Name");
        }

        [Test]
        public void should_write_the_tracks_own_credit_when_the_option_is_on()
        {
            GivenCredit(true);

            AlbumArtistCreditLookup.TrackArtistTag(_album, _featured, "Artist Name").Should().Be("Artist Name feat. Guest Name");
        }

        [TestCase(6, "track-1")]
        [TestCase(5, "track-2")]
        [TestCase(5, "track-3")]
        public void should_keep_the_track_artist_without_a_stored_track_credit(int albumId, string trackId)
        {
            GivenCredit(true);

            AlbumArtistCreditLookup.TrackArtistTag(new Album { Id = albumId }, new Track { ForeignTrackId = trackId }, "Artist Name").Should().Be("Artist Name");
        }

        [Test]
        public void should_find_the_credit_by_recording_when_the_track_id_changed()
        {
            GivenCredit(true);

            AlbumArtistCreditLookup.TrackArtistTag(_album, new Track { ForeignTrackId = "re-entered", ForeignRecordingId = "recording-1" }, "Artist Name").Should().Be("Artist Name feat. Guest Name");
        }

        [Test]
        public void should_not_match_a_track_without_a_recording_id_by_recording()
        {
            GivenCredit(true);

            AlbumArtistCreditLookup.TrackArtistTag(_album, new Track { ForeignTrackId = "re-entered", ForeignRecordingId = "" }, "Artist Name").Should().Be("Artist Name");
        }
    }
}
