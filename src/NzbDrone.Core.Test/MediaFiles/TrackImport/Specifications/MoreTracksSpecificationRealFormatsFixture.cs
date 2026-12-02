using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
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
    // The grab's UpgradeDiskSpecification and this import step on one album, with the real format calculation; only the stores are stubbed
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
            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());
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

            _album = new Album { Id = 1 };
            _existingRelease = new AlbumRelease { Id = 10, Monitored = true, Album = _album };
            _smallerRelease = new AlbumRelease { Id = 11, Monitored = false, Album = _album };
            _album.AlbumReleases = new List<AlbumRelease> { _existingRelease, _smallerRelease };

            Mocker.GetMock<ITrackService>()
                  .Setup(s => s.TracksWithoutFiles(_album.Id))
                  .Returns(new List<Track>());
        }

        // As an import leaves them: no scene name, so each file is scored by the name Lidarr gave it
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

        // The download that brought the files on disk, as history keeps it
        private void GivenFilesGrabbedAs(string title)
        {
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.GetByAlbum(_album.Id, EntityHistoryEventType.TrackFileImported))
                  .Returns(Enumerable.Range(1, 3).Select(i => new EntityHistory { EventType = EntityHistoryEventType.TrackFileImported, TrackId = i, DownloadId = "dl-0", Date = DateTime.UtcNow.AddDays(-300) }).ToList());

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-0", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, SourceTitle = title, Quality = new QualityModel(Quality.FLAC), Date = DateTime.UtcNow.AddDays(-301) } });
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

        private bool ImportAccepts(string title)
        {
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, SourceTitle = title, Quality = new QualityModel(Quality.FLAC), Date = DateTime.UtcNow.AddHours(-1) } });

            return Subject.IsSatisfiedBy(SmallerRelease(title, 30_000_000), new DownloadClientItem { DownloadId = "dl-1" }).Accepted;
        }

        private LocalAlbumRelease SmallerRelease(string folder, long trackSize)
        {
            return new LocalAlbumRelease(Enumerable.Range(1, 2).Select(i => new LocalTrack
            {
                Path = $"/downloads/{folder}/0{i} - Song {i}.flac",
                Quality = new QualityModel(Quality.FLAC),
                Artist = _artist,
                Size = trackSize
            }).ToList())
            {
                AlbumRelease = _smallerRelease
            };
        }

        // chodeus/Lidarr#99: the first case's files score 3 by name; the grab that brought them, which scores 50 (the cutoff), is ignored at both steps
        [TestCase("[CD]", StoreGrab, true)]
        [TestCase("[WEB]", StoreGrab, false)]
        [TestCase("[CD]", "Artist - Album (2015) [CD] [FLAC]", false)]
        public void should_decide_a_smaller_release_as_the_grab_did(string fileNameTag, string grabTitle, bool upgrade)
        {
            GivenFilesOnDisk(fileNameTag);
            GivenFilesGrabbedAs("Artist - Album [FLAC 16bit] [WEB]");

            GrabAccepts(grabTitle).Should().Be(upgrade, "the grab's verdict");
            ImportAccepts(grabTitle).Should().Be(upgrade, "the import must match the grab");
        }

        [Test]
        public void should_read_a_size_condition_by_the_album_size_without_a_grab()
        {
            GivenBigAlbumsScore(0.5, -100);
            GivenFilesOnDisk("[CD]", 400_000_000);

            Subject.IsSatisfiedBy(SmallerRelease("Artist - Album", 400_000_000), null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_score_each_new_file_by_its_own_quality_and_formats_without_a_grab()
        {
            _artist.QualityProfile.Value.Cutoff = Quality.FLAC_24.Id;
            GivenFilesOnDisk("[CD]");
            var release = SmallerRelease("Artist - Album", 30_000_000);
            release.LocalTracks[0].Path = "/downloads/Artist - Album/01 - Song 1 [WEB].flac";
            release.LocalTracks[1].Quality = new QualityModel(Quality.FLAC_24);

            Subject.IsSatisfiedBy(release, null).Accepted.Should().BeTrue("each new file is an upgrade over the files on disk");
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
