using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport.Specifications;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport.Specifications
{
    [TestFixture]
    public class AlbumUpgradeSpecificationFixture : CoreTest<AlbumUpgradeSpecification>
    {
        private const long TrackSize = 400L * 1024 * 1024;

        private Artist _artist;
        private AlbumRelease _currentRelease;
        private AlbumRelease _newRelease;
        private CustomFormat _cd;
        private CustomFormat _web;
        private CustomFormat _oneToTwoGb;

        [SetUp]
        public void Setup()
        {
            _cd = new CustomFormat("CD", new ReleaseTitleSpecification { Value = @"\bCD\b" }) { Id = 1 };
            _web = new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 2 };
            _oneToTwoGb = new CustomFormat("1 to 2 GB", new SizeSpecification { Min = 1, Max = 2 }) { Id = 3 };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { _cd, _web, _oneToTwoGb });

            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());

            _artist = new Artist
            {
                Metadata = new ArtistMetadata { Name = "Artist" },
                QualityProfile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(),
                    FormatItems = new List<ProfileFormatItem>
                    {
                        new ProfileFormatItem { Format = _cd, Score = 10 },
                        new ProfileFormatItem { Format = _web, Score = 50 },
                        new ProfileFormatItem { Format = _oneToTwoGb, Score = 20 }
                    }
                }
            };

            var album = new Album { Id = 1, Artist = _artist };
            _currentRelease = new AlbumRelease { Id = 10, Monitored = true, Album = album };
            _newRelease = new AlbumRelease { Id = 11, Monitored = false, Album = album };
            album.AlbumReleases = new List<AlbumRelease> { _currentRelease, _newRelease };
        }

        private TrackFile SavedFile(int id, Quality quality, string sceneName)
        {
            return new TrackFile
            {
                Id = id,
                Quality = new QualityModel(quality),
                SceneName = sceneName,
                Path = $"/music/Artist/Album/0{id} - Artist - Song {id}.flac",
                Size = TrackSize
            };
        }

        private void GivenCurrentFiles(params TrackFile[] files)
        {
            _currentRelease.Tracks = files.Select(f => new Track { Id = f.Id, TrackFileId = f.Id, TrackFile = f }).ToList();
        }

        // As LocalTrackCustomFormatCalculationService sets them: formats under the new name, then under the original name
        private LocalTrack NewFile(int number, Quality quality, List<CustomFormat> formats, List<CustomFormat> originalNameFormats = null)
        {
            var profile = _artist.QualityProfile.Value;
            originalNameFormats ??= formats;

            return new LocalTrack
            {
                Path = $"/downloads/Album/0{number} - Song {number}.flac",
                Quality = new QualityModel(quality),
                Artist = _artist,
                CustomFormats = formats,
                CustomFormatScore = profile.CalculateCustomFormatScore(formats),
                OriginalFileNameCustomFormats = originalNameFormats,
                OriginalFileNameCustomFormatScore = profile.CalculateCustomFormatScore(originalNameFormats)
            };
        }

        // A library file of the current release, joined into the candidate by identification
        private LocalTrack LibraryFile(TrackFile savedFile)
        {
            var localTrack = NewFile(savedFile.Id, savedFile.Quality.Quality, new List<CustomFormat>());
            localTrack.Path = savedFile.Path;

            return localTrack;
        }

        private LocalAlbumRelease Incoming(AlbumRelease release, params LocalTrack[] localTracks)
        {
            return new LocalAlbumRelease(localTracks.ToList()) { AlbumRelease = release };
        }

        [Test]
        public void should_reject_a_release_switch_to_a_lower_quality()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC]"));

            var result = Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.MP3_320, new List<CustomFormat> { _web })), null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not an upgrade for existing album file(s)");
        }

        [Test]
        public void should_reject_a_release_switch_that_scores_lower_at_the_same_quality()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));

            var result = Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd })), null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [WEB] (50)");
        }

        [Test]
        public void should_accept_a_release_switch_that_scores_the_same()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));

            Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _web })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_lower_score_when_it_is_a_quality_upgrade()
        {
            GivenCurrentFiles(SavedFile(1, Quality.MP3_320, "Artist - Album (2015) [MP3 320] [WEB]"));

            Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_compare_a_new_file_only_with_current_files_of_its_quality()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"),
                              SavedFile(2, Quality.MP3_320, "Artist - Album (2015) [MP3 320]"));

            Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.MP3_320, new List<CustomFormat> { _cd })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_name_the_rename_when_the_original_name_would_have_passed()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));

            var result = Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd }, new List<CustomFormat> { _cd, _web })), null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). AfterRename: [CD] (10) do not improve on Existing: [WEB] (50) even though BeforeRename: [CD, WEB] (60) did.");
        }

        [Test]
        public void should_not_compare_a_library_file_joined_into_the_new_release_with_itself()
        {
            var savedFile = SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]");
            GivenCurrentFiles(savedFile);

            Subject.IsSatisfiedBy(Incoming(_newRelease, LibraryFile(savedFile), NewFile(2, Quality.FLAC, new List<CustomFormat> { _web })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_not_score_the_current_files_when_the_new_release_holds_only_them()
        {
            var savedFile = SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]");
            GivenCurrentFiles(savedFile);

            Subject.IsSatisfiedBy(Incoming(_newRelease, LibraryFile(savedFile)), null).Accepted.Should().BeTrue();

            Mocker.GetMock<ICustomFormatService>().Verify(s => s.All(), Times.Never());
        }

        [Test]
        public void should_score_the_current_files_by_their_release_size()
        {
            GivenCurrentFiles(Enumerable.Range(1, 3).Select(i => SavedFile(i, Quality.FLAC, "Artist - Album (2015) [FLAC]")).ToArray());

            var result = Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd })), null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [1 to 2 GB] (20)");
        }

        [Test]
        public void should_accept_a_quality_upgrade_when_a_current_track_has_lost_its_saved_file()
        {
            _currentRelease.Tracks = new List<Track>
            {
                new Track { Id = 1, TrackFileId = 1, TrackFile = SavedFile(1, Quality.MP3_320, "Artist - Album (2015) [MP3 320]") },
                new Track { Id = 2, TrackFileId = 2, TrackFile = new LazyLoaded<TrackFile>(null) }
            };

            Subject.IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat>())), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_leave_a_same_release_replacement_to_the_track_check()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));

            Subject.IsSatisfiedBy(Incoming(_currentRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_not_check_formats_when_built_with_develops_constructor()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));

            new AlbumUpgradeSpecification(TestLogger).IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.FLAC, new List<CustomFormat> { _cd })), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_still_reject_a_lower_quality_when_built_with_develops_constructor()
        {
            GivenCurrentFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC]"));

            new AlbumUpgradeSpecification(TestLogger).IsSatisfiedBy(Incoming(_newRelease, NewFile(1, Quality.MP3_320, new List<CustomFormat> { _web })), null).Reason.Should().Be("Not an upgrade for existing album file(s)");
        }
    }
}
