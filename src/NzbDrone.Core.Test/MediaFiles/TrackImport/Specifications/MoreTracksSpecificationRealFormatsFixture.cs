using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.MediaFiles.TrackImport.Specifications;
using NzbDrone.Core.Music;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport.Specifications
{
    // The grab's UpgradeDiskSpecification and this import step on one album, with the real track scorer, naming and format calculation; only the stores are stubbed
    [TestFixture]
    public class MoreTracksSpecificationRealFormatsFixture : CoreTest<MoreTracksSpecification>
    {
        private const string StoreGrab = "Artist - Album (2015) [album] [FLAC Lossless] [WEB]";

        private Artist _artist;
        private Album _album;
        private AlbumRelease _existingRelease;
        private AlbumRelease _smallerRelease;

        [SetUp]
        public void Setup()
        {
            var namingConfig = NamingConfig.Default;
            namingConfig.RenameTracks = true;
            namingConfig.StandardTrackFormat = "{track:00} - {Artist Name} - {Track Title}";

            Mocker.GetMock<INamingConfigService>().Setup(s => s.GetConfig()).Returns(namingConfig);
            Mocker.GetMock<IQualityDefinitionService>().Setup(s => s.Get(It.IsAny<Quality>())).Returns<Quality>(q => Quality.DefaultQualityDefinitions.First(d => d.Quality == q));

            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());
            Mocker.SetConstant<IBuildFileNames>(Mocker.Resolve<FileNameBuilder>());
            Mocker.Resolve<UpgradableSpecification>();
            Mocker.Resolve<UpgradeDiskSpecification>();

            var cd = new CustomFormat("CD", new ReleaseTitleSpecification { Value = @"[\[(][^\]\)]*\bCD\b" }) { Id = 1 };
            var web = new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"[\[(][^\]\)]*\bWEB\b" }) { Id = 2 };
            var lossless = new CustomFormat("Lossless", new ReleaseTitleSpecification { Value = @"\bLossless\b" }) { Id = 3 };

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { cd, web, lossless });

            _artist = new Artist
            {
                Metadata = new ArtistMetadata { Name = "Artist" },
                QualityProfile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(Quality.MP3_320, Quality.FLAC, Quality.FLAC_24),
                    Cutoff = Quality.FLAC.Id,
                    CutoffFormatScore = 50,
                    MinUpgradeFormatScore = 1,
                    FormatItems = new List<ProfileFormatItem>
                    {
                        new ProfileFormatItem { Format = cd, Score = 3 },
                        new ProfileFormatItem { Format = web, Score = 50 },
                        new ProfileFormatItem { Format = lossless, Score = 30 }
                    },
                    UpgradeAllowed = true,
                    AllowSmallerReleaseUpgrades = true
                }
            };

            _album = new Album { Id = 1, Title = "Album", ReleaseDate = new DateTime(2015, 1, 1) };
            _existingRelease = new AlbumRelease { Id = 10, Monitored = true, Album = _album };
            _smallerRelease = new AlbumRelease
            {
                Id = 11,
                Monitored = false,
                Album = _album,
                Media = new List<Medium> { new Medium { Number = 1, Format = "CD" } },
                Tracks = Enumerable.Range(1, 2).Select(i => new Track { Id = 1100 + i, Title = $"Song {i}", AbsoluteTrackNumber = i, MediumNumber = 1 }).ToList()
            };
            _album.AlbumReleases = new List<AlbumRelease> { _existingRelease, _smallerRelease };

            Mocker.GetMock<ITrackService>()
                  .Setup(s => s.TracksWithoutFiles(_album.Id))
                  .Returns(new List<Track>());
        }

        // Files with no grab in history keep no scene name, so each is scored by the name Lidarr gave it
        private void GivenFilesOnDisk(string nameTag, long trackSize = 30_000_000)
        {
            var files = Enumerable.Range(1, 3).Select(i => new TrackFile
            {
                Id = i,
                AlbumId = _album.Id,
                Quality = new QualityModel(Quality.FLAC),
                Path = $"/music/Artist/Album (2015)/0{i} - Artist - Song {i} {nameTag} [FLAC].flac",
                Size = trackSize,
                DateAdded = DateTime.UtcNow.AddDays(-300)
            }).ToList();

            _existingRelease.Tracks = files.Select(f => new Track { Id = f.Id, TrackFileId = f.Id, TrackFile = f }).ToList();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByAlbum(_album.Id))
                  .Returns(files);
        }

        private bool GrabAccepts(string title)
        {
            var remoteAlbum = new RemoteAlbum
            {
                Artist = _artist,
                Albums = new List<Album> { _album },
                ParsedAlbumInfo = Parser.Parser.ParseAlbumTitle(title),
                Release = new ReleaseInfo { Title = title, Size = 60_000_000 }
            };

            remoteAlbum.ParsedAlbumInfo.Quality.Quality.Should().Be(Quality.FLAC, "the grab must differ from the files by its formats alone");
            remoteAlbum.CustomFormats = Mocker.Resolve<ICustomFormatCalculationService>().ParseCustomFormat(remoteAlbum, remoteAlbum.Release.Size);

            return Mocker.Resolve<UpgradeDiskSpecification>().IsSatisfiedBy(remoteAlbum, null).Accepted;
        }

        private bool ImportAccepts(string grabTitle)
        {
            return ImportAccepts(SmallerRelease(grabTitle, 30_000_000), grabTitle);
        }

        // As the import decides: the grab title as scene name, every file scored, then the album specs
        private bool ImportAccepts(LocalAlbumRelease release, string grabTitle)
        {
            release.LocalTracks.ForEach(x => x.SceneName = grabTitle);
            Mocker.Resolve<LocalTrackCustomFormatCalculationService>().UpdateCustomFormats(release.LocalTracks, newDownload: true);

            return Subject.IsSatisfiedBy(release, null).Accepted;
        }

        private LocalAlbumRelease SmallerRelease(string folder, long trackSize)
        {
            return new LocalAlbumRelease(_smallerRelease.Tracks.Value.Select(t => new LocalTrack
            {
                Path = $"/downloads/{folder}/0{t.AbsoluteTrackNumber} - {t.Title}.flac",
                Quality = new QualityModel(Quality.FLAC),
                Artist = _artist,
                Album = _album,
                Release = _smallerRelease,
                Tracks = new List<Track> { t },
                Size = trackSize
            }).ToList())
            {
                AlbumRelease = _smallerRelease
            };
        }

        // The import scores the new files by the grab title, as the grab scored the release
        [TestCase("[CD]", StoreGrab, true)]
        [TestCase("[WEB]", StoreGrab, false)]
        [TestCase("[CD]", "Artist - Album (2015) [CD] [FLAC]", false)]
        public void should_decide_a_smaller_release_as_the_grab_did(string fileNameTag, string grabTitle, bool upgrade)
        {
            GivenFilesOnDisk(fileNameTag);

            GrabAccepts(grabTitle).Should().Be(upgrade, "the grab's verdict");
            ImportAccepts(grabTitle).Should().Be(upgrade, "the import must match the grab");
        }

        // The first case fails if the new files are sized one by one, the second if the files on disk are
        [TestCase(400_000_000, 400_000_000, null, false)]
        [TestCase(400_000_000, 200_000_000, "Artist - Album (2015) [CD] [FLAC]", true)]
        public void should_read_a_size_condition_by_the_album_size_on_both_sides(long trackSizeOnDisk, long newTrackSize, string grabTitle, bool accepted)
        {
            GivenBigAlbumsScore(0.5, -100);
            GivenFilesOnDisk("[CD]", trackSizeOnDisk);

            ImportAccepts(SmallerRelease("Artist - Album", newTrackSize), grabTitle).Should().Be(accepted);
        }

        [Test]
        public void should_score_each_new_file_by_its_own_quality_and_formats_without_a_grab()
        {
            _artist.QualityProfile.Value.Cutoff = Quality.FLAC_24.Id;
            GivenFilesOnDisk("[CD]");
            var release = SmallerRelease("Artist - Album", 30_000_000);
            release.LocalTracks[0].Path = "/downloads/Artist - Album/01 - Song 1 [WEB].flac";
            release.LocalTracks[1].Quality = new QualityModel(Quality.FLAC_24);

            ImportAccepts(release, null).Should().BeTrue("each new file is an upgrade over the files on disk");
        }

        [Test]
        public void should_count_a_file_that_backs_two_tracks_once_as_the_grab_does()
        {
            const string grabTitle = "Artist - Album (2015) [CD] [FLAC]";
            GivenBigAlbumsScore(0.7, -100);
            GivenFilesOnDisk("[CD]", 200_000_000);
            var shared = _existingRelease.Tracks.Value[0];
            _existingRelease.Tracks.Value.Add(new Track { Id = 4, TrackFileId = shared.TrackFileId, TrackFile = shared.TrackFile });

            GrabAccepts(grabTitle).Should().BeFalse("the grab's verdict");
            ImportAccepts(grabTitle).Should().BeFalse("the import must match the grab");
        }

        private void GivenBigAlbumsScore(double minGigabytes, int score)
        {
            var big = new CustomFormat("Big", new SizeSpecification { Min = minGigabytes, Max = 100 }) { Id = 4 };
            var formats = Mocker.Resolve<ICustomFormatService>().All().Append(big).ToList();
            Mocker.GetMock<ICustomFormatService>().Setup(s => s.All()).Returns(formats);
            _artist.QualityProfile.Value.FormatItems.Add(new ProfileFormatItem { Format = big, Score = score });
        }
    }
}
