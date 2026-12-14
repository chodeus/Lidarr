using System.Collections.Generic;
using System.IO;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.ArtistCredits;
using NzbDrone.Core.Profiles.Tagging;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common.AutoMoq;

namespace NzbDrone.Core.Test.MusicTests.ArtistCreditTests
{
    [TestFixture]
    public class AudioTagCreditFixture : CoreTest<AudioTagService>
    {
        private readonly string _testdir = Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "Media");
        private string _copiedFile;
        private AlbumArtistCredit _credit;

        [SetUp]
        public void Setup()
        {
            Mocker.Resolve<IDiskProvider>(FileSystemType.Actual);

            Mocker.GetMock<ITaggingProfileService>()
                .Setup(x => x.GetSeededDefaultProfile())
                .Returns(() => new TaggingProfile());
        }

        [TearDown]
        public void Cleanup()
        {
            AlbumArtistCreditLookup.Reset();

            if (File.Exists(_copiedFile))
            {
                File.Delete(_copiedFile);
            }
        }

        private TrackFile GivenCreditedTrackfile(string filename, bool writeCredits)
        {
            _copiedFile = Path.Combine(_testdir, $"temp_{Path.GetRandomFileName()}{Path.GetExtension(filename)}");
            File.Copy(Path.Combine(_testdir, filename), _copiedFile);

            var meta = Builder<ArtistMetadata>.CreateNew().With(m => m.Name = "Artist Name").Build();
            var artist = Builder<Artist>.CreateNew().With(a => a.Metadata = meta).With(a => a.ArtistMetadataId = meta.Id).Build();
            var album = Builder<Album>.CreateNew().With(a => a.Artist = artist).Build();
            var release = Builder<AlbumRelease>.CreateNew()
                .With(r => r.Album = album)
                .With(r => r.Media = new List<Medium> { new Medium { Number = 1, Format = "Digital Media" } })
                .With(r => r.Country = new List<string>())
                .With(r => r.Label = new List<string>())
                .Build();
            var track = Builder<Track>.CreateNew()
                .With(t => t.AlbumRelease = release)
                .With(t => t.ArtistMetadata = meta)
                .With(t => t.MediumNumber = 1)
                .Build();
            release.Tracks = new List<Track> { track };

            _credit = new AlbumArtistCredit { AlbumId = album.Id, Credit = "Artist Name & Guest Name", Guests = "Guest Name" };
            AlbumArtistCreditLookup.Configure(id => id == album.Id ? _credit : null, () => writeCredits);

            return Builder<TrackFile>.CreateNew()
                .With(f => f.Path = _copiedFile)
                .With(f => f.Tracks = new List<Track> { track })
                .With(f => f.Artist = artist)
                .Build();
        }

        [TestCase("nin.flac")]
        [TestCase("nin.mp3")]
        public void should_keep_the_album_artist_and_write_the_tracks_own_credit(string filename)
        {
            var file = GivenCreditedTrackfile(filename, true);
            _credit.Tracks.Add(new TrackArtistCredit { ForeignTrackId = file.Tracks.Value[0].ForeignTrackId, Credit = "Artist Name feat. Guest Name" });

            Subject.WriteTags(file, false, true);

            var tag = Subject.ReadAudioTag(file.Path);
            tag.AlbumArtists.Should().Equal("Artist Name");
            tag.Performers.Should().Equal("Artist Name feat. Guest Name");
        }

        [Test]
        public void should_write_the_track_artist_until_the_tracks_credit_is_stored()
        {
            var file = GivenCreditedTrackfile("nin.flac", true);
            file.Tracks.Value[0].ArtistMetadata = new ArtistMetadata { Id = 99, Name = "Guest Name" };

            Subject.WriteTags(file, false, true);

            var tag = Subject.ReadAudioTag(file.Path);
            tag.AlbumArtists.Should().Equal("Artist Name");
            tag.Performers.Should().Equal("Guest Name");
        }

        [Test]
        public void should_write_no_credit_when_the_option_is_off()
        {
            var file = GivenCreditedTrackfile("nin.flac", false);
            file.Tracks.Value[0].ArtistMetadata = new ArtistMetadata { Id = 99, Name = "Guest Name" };
            _credit.Tracks.Add(new TrackArtistCredit { ForeignTrackId = file.Tracks.Value[0].ForeignTrackId, Credit = "Guest Name feat. Artist Name" });

            Subject.WriteTags(file, false, true);

            var tag = Subject.ReadAudioTag(file.Path);
            tag.AlbumArtists.Should().Equal("Artist Name");
            tag.Performers.Should().Equal("Guest Name");
        }
    }
}
