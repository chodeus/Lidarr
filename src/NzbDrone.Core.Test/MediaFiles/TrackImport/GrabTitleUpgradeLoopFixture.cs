using System;
using System.Collections.Generic;
using System.IO;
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
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport
{
    // #99: a WEB grab renamed "[CD]" on import must not be grabbed again, nor replaced by a smaller release of the same grab
    [TestFixture]
    public class GrabTitleUpgradeLoopFixture : CoreTest
    {
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";

        private Artist _artist;
        private Album _album;
        private AlbumRelease _release;
        private AlbumRelease _smallerRelease;
        private List<TrackFile> _filesOnDisk;

        [SetUp]
        public void Setup()
        {
            var formats = new List<CustomFormat>
            {
                new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 1 },
                new CustomFormat("CD", new ReleaseTitleSpecification { Value = @"\[CD\]" }) { Id = 2 }
            };

            _artist = new Artist
            {
                Name = "Artist",
                Path = @"C:\Test\Music\Artist".AsOsAgnostic(),
                QualityProfile = new QualityProfile
                {
                    Items = Qualities.QualityFixture.GetDefaultQualities(),
                    Cutoff = Quality.FLAC.Id,
                    CutoffFormatScore = 50,
                    UpgradeAllowed = true,
                    AllowSmallerReleaseUpgrades = true,
                    FormatItems = new List<ProfileFormatItem>
                    {
                        new ProfileFormatItem { Format = formats[0], Score = 50 },
                        new ProfileFormatItem { Format = formats[1], Score = 3 }
                    }
                }
            };

            _album = new Album { Id = 1, Title = "Album", ReleaseDate = new DateTime(2020, 1, 1) };
            _release = GivenRelease(10, true, 3);
            _smallerRelease = GivenRelease(11, false, 2);
            _album.AlbumReleases = new List<AlbumRelease> { _release, _smallerRelease };

            _filesOnDisk = _release.Tracks.Value.Select(t => new TrackFile
            {
                Id = t.Id,
                Path = Path.Combine(_artist.Path, "Album (2020)", $"Artist - Album [CD] - {t.AbsoluteTrackNumber:00} - {t.Title}.flac"),
                Size = 30_000_000,
                Quality = new QualityModel(Quality.FLAC),
                SceneName = GrabTitle
            }).ToList();

            foreach (var track in _release.Tracks.Value)
            {
                track.TrackFileId = track.Id;
                track.TrackFile = _filesOnDisk.Single(f => f.Id == track.Id);
            }

            var namingConfig = NamingConfig.Default;
            namingConfig.RenameTracks = true;
            namingConfig.StandardTrackFormat = "{Artist Name} - {Album Title} [{Medium Format}] - {track:00} - {Track Title}";

            Mocker.GetMock<INamingConfigService>().Setup(s => s.GetConfig()).Returns(namingConfig);
            Mocker.GetMock<IQualityDefinitionService>().Setup(s => s.Get(It.IsAny<Quality>())).Returns<Quality>(q => Quality.DefaultQualityDefinitions.First(d => d.Quality == q));
            Mocker.GetMock<ICustomFormatService>().Setup(s => s.All()).Returns(formats);
            Mocker.GetMock<IMediaFileService>().Setup(s => s.GetFilesByAlbum(_album.Id)).Returns(_filesOnDisk);
            Mocker.GetMock<ITrackService>().Setup(s => s.TracksWithoutFiles(_album.Id)).Returns(new List<Track>());

            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());
            Mocker.SetConstant<IBuildFileNames>(Mocker.Resolve<FileNameBuilder>());
            Mocker.Resolve<UpgradableSpecification>();
            Mocker.Resolve<UpgradeDiskSpecification>();
        }

        private AlbumRelease GivenRelease(int id, bool monitored, int trackCount)
        {
            return new AlbumRelease
            {
                Id = id,
                Monitored = monitored,
                Album = _album,
                Media = new List<Medium> { new Medium { Number = 1, Format = "CD" } },
                Tracks = Enumerable.Range(1, trackCount)
                                   .Select(n => new Track { Id = (id * 100) + n, Title = $"Title {n}", AbsoluteTrackNumber = n, MediumNumber = 1 })
                                   .ToList()
            };
        }

        [Test]
        public void should_not_grab_the_web_release_again_once_its_files_are_named_cd()
        {
            var remoteAlbum = new RemoteAlbum
            {
                Artist = _artist,
                Albums = new List<Album> { _album },
                ParsedAlbumInfo = new ParsedAlbumInfo { Quality = new QualityModel(Quality.FLAC) }
            };

            var decision = Mocker.Resolve<CutoffSpecification>().IsSatisfiedBy(remoteAlbum, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().StartWith("Existing files meets cutoff");
        }

        [Test]
        public void should_not_replace_the_files_with_a_smaller_release_of_the_same_grab()
        {
            var localTracks = _smallerRelease.Tracks.Value.Select(t => new LocalTrack
            {
                Path = Path.Combine(@"C:\Test\Downloads\Artist - Album".AsOsAgnostic(), $"{t.AbsoluteTrackNumber:00} - {t.Title}.flac"),
                Size = 30_000_000,
                SceneName = GrabTitle,
                Quality = new QualityModel(Quality.FLAC),
                Artist = _artist,
                Album = _album,
                Release = _smallerRelease,
                Tracks = new List<Track> { t }
            }).ToList();

            Mocker.Resolve<LocalTrackCustomFormatCalculationService>().UpdateCustomFormats(localTracks, newDownload: true);
            var decision = Mocker.Resolve<MoreTracksSpecification>().IsSatisfiedBy(new LocalAlbumRelease(localTracks) { AlbumRelease = _smallerRelease }, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be("Has fewer tracks than existing release");
        }
    }
}
