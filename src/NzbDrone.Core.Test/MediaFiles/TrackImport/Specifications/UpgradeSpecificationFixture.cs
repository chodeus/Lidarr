using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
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
    public class UpgradeSpecificationFixture : CoreTest<UpgradeSpecification>
    {
        private const long TrackSize = 400L * 1024 * 1024;

        private Artist _artist;
        private Album _album;
        private LocalTrack _localTrack;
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

            _artist = Builder<Artist>.CreateNew()
                                     .With(e => e.Metadata = new ArtistMetadata { Name = "Artist" })
                                     .With(e => e.QualityProfile = new QualityProfile
                                     {
                                         Items = Qualities.QualityFixture.GetDefaultQualities(),
                                         FormatItems = new List<ProfileFormatItem>
                                         {
                                             new ProfileFormatItem { Format = _cd, Score = 10 },
                                             new ProfileFormatItem { Format = _web, Score = 50 },
                                             new ProfileFormatItem { Format = _oneToTwoGb, Score = 20 }
                                         }
                                     }).Build();

            _album = Builder<Album>.CreateNew().Build();

            _localTrack = new LocalTrack
            {
                Path = @"C:\Test\Imagine Dragons\Imagine.Dragons.Song.1.mp3",
                Quality = new QualityModel(Quality.MP3_256, new Revision(version: 1)),
                Artist = _artist,
                Album = _album,
                Release = new AlbumRelease()
            };
        }

        private TrackFile SavedFile(int id, Quality quality, string sceneName, long size = TrackSize)
        {
            return new TrackFile
            {
                Id = id,
                Quality = new QualityModel(quality),
                SceneName = sceneName,
                Path = $"/music/Artist/Album/0{id} - Artist - Song {id}.flac",
                Size = size
            };
        }

        // The new file replaces the first track's file; every track is on the release, as identification maps them
        private void GivenRelease(params Track[] tracks)
        {
            _localTrack.Tracks = tracks.Take(1).ToList();
            _localTrack.Release.Tracks = tracks.ToList();
        }

        private void GivenReleaseFiles(params TrackFile[] files)
        {
            GivenRelease(files.Select(f => new Track { Id = f.Id, TrackFileId = f.Id, TrackFile = f }).ToArray());
        }

        // As LocalTrackCustomFormatCalculationService sets them: formats under the new name, then under the original name
        private void GivenNewFile(Quality quality, List<CustomFormat> formats, List<CustomFormat> originalNameFormats = null)
        {
            var profile = _artist.QualityProfile.Value;

            _localTrack.Quality = new QualityModel(quality);
            _localTrack.CustomFormats = formats;
            _localTrack.CustomFormatScore = profile.CalculateCustomFormatScore(formats);
            _localTrack.OriginalFileNameCustomFormats = originalNameFormats ?? formats;
            _localTrack.OriginalFileNameCustomFormatScore = profile.CalculateCustomFormatScore(_localTrack.OriginalFileNameCustomFormats);
        }

        [Test]
        public void should_return_true_if_no_existing_trackFile()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.TrackFileId = 0)
                                                     .With(e => e.TrackFile = null)
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_no_existing_trackFile_for_multi_tracks()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.TrackFileId = 0)
                                                     .With(e => e.TrackFile = null)
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_upgrade_for_existing_trackFile()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.MP3_192, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_upgrade_for_existing_trackFile_for_multi_tracks()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.MP3_192, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_existing_trackFile()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.FLAC, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_existing_trackFile_for_multi_tracks()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.FLAC, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_an_upgrade_for_one_existing_trackFile_for_multi_track()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(2)
                                                     .TheFirst(1)
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.MP3_192, new Revision(version: 1))
                                                                                }))
                                                     .TheNext(1)
                                                     .With(e => e.TrackFileId = 2)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                                                new TrackFile
                                                                                {
                                                                                    Quality = new QualityModel(Quality.FLAC, new Revision(version: 1))
                                                                                }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_not_a_revision_upgrade_and_prefers_propers()
        {
            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DownloadPropersAndRepacks)
                  .Returns(ProperDownloadTypes.PreferAndUpgrade);

            _localTrack.Tracks = Builder<Track>.CreateListOfSize(1)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                                         new TrackFile
                                                         {
                                                             Quality = new QualityModel(Quality.MP3_256, new Revision(version: 2))
                                                         }))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_not_a_revision_upgrade_and_does_not_prefer_propers()
        {
            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DownloadPropersAndRepacks)
                  .Returns(ProperDownloadTypes.DoNotPrefer);

            GivenRelease(Builder<Track>.CreateListOfSize(1)
                                       .All()
                                       .With(e => e.TrackFileId = 1)
                                       .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                           new TrackFile
                                           {
                                               Quality = new QualityModel(Quality.MP3_256, new Revision(version: 2)),
                                               Path = "/music/Artist/Album/01 - Artist - Song 1.mp3"
                                           }))
                                       .Build()
                                       .ToArray());

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_when_comparing_to_a_lower_quality_proper()
        {
            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DownloadPropersAndRepacks)
                  .Returns(ProperDownloadTypes.DoNotPrefer);

            _localTrack.Quality = new QualityModel(Quality.FLAC);

            GivenRelease(Builder<Track>.CreateListOfSize(1)
                                       .All()
                                       .With(e => e.TrackFileId = 1)
                                       .With(e => e.TrackFile = new LazyLoaded<TrackFile>(
                                           new TrackFile
                                           {
                                               Quality = new QualityModel(Quality.FLAC, new Revision(version: 2)),
                                               Path = "/music/Artist/Album/01 - Artist - Song 1.flac"
                                           }))
                                       .Build()
                                       .ToArray());

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_track_file_is_null()
        {
            _localTrack.Tracks = Builder<Track>.CreateListOfSize(2)
                                                     .All()
                                                     .With(e => e.TrackFileId = 1)
                                                     .With(e => e.TrackFile = new LazyLoaded<TrackFile>(null))
                                                     .Build()
                                                     .ToList();

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_upgrade_to_custom_format_score()
        {
            GivenReleaseFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [CD]"));
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _web });

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_not_upgrade_to_custom_format_score_but_is_upgrade_to_quality()
        {
            GivenReleaseFiles(SavedFile(1, Quality.MP3_320, "Artist - Album (2015) [MP3 320] [WEB]"));
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_custom_format_score_is_equal()
        {
            GivenReleaseFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _web });

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_not_upgrade_to_custom_format_score()
        {
            GivenReleaseFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            var result = Subject.IsSatisfiedBy(_localTrack, null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [WEB] (50)");
        }

        [Test]
        public void should_return_false_and_a_specific_reason_if_not_upgrade_to_custom_format_score_after_local_file_rename_but_was_before()
        {
            GivenReleaseFiles(SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]"));
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd }, new List<CustomFormat> { _cd, _web });

            var result = Subject.IsSatisfiedBy(_localTrack, null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). AfterRename: [CD] (10) do not improve on Existing: [WEB] (50) even though BeforeRename: [CD, WEB] (60) did.");
        }

        // A rescan re-decides a changed library file; its path may be saved in another Unicode form
        [TestCase("/music/Artist/Album/01 - Café.flac", "/music/Artist/Album/01 - Café.flac")]
        [TestCase("/music/Artist/Album/01 - Café.flac", "/music/Artist/Album/01 - Café.flac")]
        public void should_return_true_if_the_new_file_is_its_own_saved_file(string savedPath, string path)
        {
            var savedFile = SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC] [WEB]");
            savedFile.Path = savedPath;
            _localTrack.Path = path;

            GivenReleaseFiles(savedFile);
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            Subject.IsSatisfiedBy(_localTrack, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_score_the_saved_file_by_its_release_size()
        {
            GivenReleaseFiles(Enumerable.Range(1, 3).Select(i => SavedFile(i, Quality.FLAC, "Artist - Album (2015) [FLAC]")).ToArray());
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            var result = Subject.IsSatisfiedBy(_localTrack, null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [1 to 2 GB] (20)");
        }

        [Test]
        public void should_size_the_release_by_the_saved_files_it_can_load()
        {
            var tracks = Enumerable.Range(1, 3)
                                   .Select(i => SavedFile(i, Quality.FLAC, "Artist - Album (2015) [FLAC]"))
                                   .Select(f => new Track { Id = f.Id, TrackFileId = f.Id, TrackFile = f })
                                   .Append(new Track { Id = 4, TrackFileId = 4, TrackFile = new LazyLoaded<TrackFile>(null) })
                                   .ToArray();

            GivenRelease(tracks);
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            Subject.IsSatisfiedBy(_localTrack, null).Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [1 to 2 GB] (20)");
        }

        [Test]
        public void should_count_a_file_shared_by_two_tracks_once_in_the_release_size()
        {
            var sharedFile = SavedFile(1, Quality.FLAC, "Artist - Album (2015) [FLAC]", 1536L * 1024 * 1024);

            GivenRelease(new Track { Id = 1, TrackFileId = 1, TrackFile = sharedFile },
                         new Track { Id = 2, TrackFileId = 1, TrackFile = sharedFile });
            GivenNewFile(Quality.FLAC, new List<CustomFormat> { _cd });

            Subject.IsSatisfiedBy(_localTrack, null).Reason.Should().Be("Not a Custom Format upgrade for existing track file(s). New: [CD] (10) do not improve on Existing: [1 to 2 GB] (20)");
        }
    }
}
