using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Disk;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.MediaFiles.TrackImport.Identification;
using NzbDrone.Core.MediaFiles.TrackImport.Manual;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Music;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport.Manual
{
    [TestFixture]
    public class ManualImportServiceFixture : FileSystemTest<ManualImportService>
    {
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";

        private readonly string _downloadedPath = @"C:\Test\Downloads\Artist - Album\01 - Track.flac".AsOsAgnostic();
        private readonly string _libraryPath = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();

        private List<ImportDecision<LocalTrack>> _imported;

        [SetUp]
        public void Setup()
        {
            _imported = new List<ImportDecision<LocalTrack>>();

            FileSystem.AddFile(_downloadedPath, new MockFileData(string.Empty));
            FileSystem.AddFile(_libraryPath, new MockFileData(string.Empty));

            Mocker.GetMock<IArtistService>()
                  .Setup(s => s.GetArtist(1))
                  .Returns(new Artist { Id = 1, Path = @"C:\Test\Music\Artist".AsOsAgnostic() });

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolder(It.IsAny<string>()))
                  .Returns(new RootFolder { Path = @"C:\Test\Music".AsOsAgnostic() });

            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("dl-1"))
                  .Returns(new TrackedDownload { DownloadItem = new DownloadClientItem { DownloadId = "dl-1" } });

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, DownloadId = "dl-1", SourceTitle = GrabTitle, Date = DateTime.UtcNow } });

            Mocker.GetMock<IImportApprovedTracks>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision<LocalTrack>>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Callback<List<ImportDecision<LocalTrack>>, bool, DownloadClientItem, ImportMode>((decisions, replace, item, mode) => _imported.AddRange(decisions))
                  .Returns(new List<ImportResult>());

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerInfo>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns(new List<ImportDecision<LocalTrack>>());
        }

        private void VerifyDecisionsUseDownload(string downloadId)
        {
            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.Is<ImportDecisionMakerInfo>(i => i.DownloadClientItem.DownloadId == downloadId), It.IsAny<ImportDecisionMakerConfig>()), Times.Once());
        }

        private void GivenManualImport(string path, string downloadId, ManualImportService subject = null)
        {
            (subject ?? Subject).Execute(new ManualImportCommand
            {
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile
                    {
                        Path = path,
                        ArtistId = 1,
                        AlbumId = 1,
                        AlbumReleaseId = 1,
                        TrackIds = new List<int> { 1 },
                        Quality = new QualityModel(Quality.FLAC),
                        DownloadId = downloadId
                    }
                },
                ImportMode = ImportMode.Auto
            });
        }

        private void GivenRealScoring()
        {
            var namingConfig = NamingConfig.Default;
            namingConfig.RenameTracks = true;
            namingConfig.StandardTrackFormat = "{Artist Name} - {Track Title} [{Quality Title}]";
            Mocker.GetMock<INamingConfigService>().Setup(s => s.GetConfig()).Returns(namingConfig);
            Mocker.GetMock<IQualityDefinitionService>().Setup(s => s.Get(It.IsAny<Quality>())).Returns<Quality>(q => Quality.DefaultQualityDefinitions.First(d => d.Quality == q));

            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());
            Mocker.SetConstant<IBuildFileNames>(Mocker.Resolve<FileNameBuilder>());
            Mocker.SetConstant<ILocalTrackCustomFormatCalculationService>(Mocker.Resolve<LocalTrackCustomFormatCalculationService>());
        }

        [Test]
        public void should_give_a_downloaded_file_its_grab_title()
        {
            GivenManualImport(_downloadedPath, "dl-1");

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_not_give_a_file_in_the_artist_folder_the_grab_title()
        {
            GivenManualImport(_libraryPath, "dl-1");

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_leave_scene_name_unset_when_built_with_develops_constructor()
        {
            var subject = new ManualImportService(Mocker.Resolve<IDiskProvider>(),
                                                  Mocker.Resolve<IParsingService>(),
                                                  Mocker.Resolve<IRootFolderService>(),
                                                  Mocker.Resolve<IDiskScanService>(),
                                                  Mocker.Resolve<IMakeImportDecision>(),
                                                  Mocker.Resolve<ICustomFormatCalculationService>(),
                                                  Mocker.Resolve<IArtistService>(),
                                                  Mocker.Resolve<IAlbumService>(),
                                                  Mocker.Resolve<IReleaseService>(),
                                                  Mocker.Resolve<ITrackService>(),
                                                  Mocker.Resolve<IAudioTagService>(),
                                                  Mocker.Resolve<IImportApprovedTracks>(),
                                                  Mocker.Resolve<ITrackedDownloadService>(),
                                                  Mocker.Resolve<IDownloadedTracksImportService>(),
                                                  Mocker.Resolve<IProvideImportItemService>(),
                                                  Mocker.Resolve<IEventAggregator>(),
                                                  TestLogger);

            GivenManualImport(_downloadedPath, "dl-1", subject);

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_leave_scene_name_unset_without_a_download_id()
        {
            GivenManualImport(_downloadedPath, null);

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_give_every_downloaded_file_of_the_album_its_grab_title()
        {
            var secondPath = @"C:\Test\Downloads\Artist - Album\02 - Track.flac".AsOsAgnostic();
            FileSystem.AddFile(secondPath, new MockFileData(string.Empty));

            Subject.Execute(new ManualImportCommand
            {
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = secondPath, ArtistId = 1, AlbumId = 1, AlbumReleaseId = 1, TrackIds = new List<int> { 2 }, Quality = new QualityModel(Quality.FLAC) },
                    new ManualImportFile { Path = _downloadedPath, ArtistId = 1, AlbumId = 1, AlbumReleaseId = 1, TrackIds = new List<int> { 1 }, Quality = new QualityModel(Quality.FLAC), DownloadId = "dl-1" }
                },
                ImportMode = ImportMode.Auto
            });

            _imported.Select(x => x.Item.SceneName).Should().Equal(GrabTitle, GrabTitle);
            Mocker.GetMock<IHistoryService>().Verify(s => s.Find(It.IsAny<string>(), It.IsAny<EntityHistoryEventType>()), Times.Once());
        }

        [Test]
        public void should_decide_an_edited_row_with_its_download()
        {
            var album = new Album { Id = 1 };

            Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _libraryPath, Album = album },
                new ManualImportItem { Path = _downloadedPath, Album = album, DownloadId = "dl-1" }
            });

            VerifyDecisionsUseDownload("dl-1");
        }

        [Test]
        public void should_score_an_edited_row_by_its_grab_title_release_group_and_flags()
        {
            GivenRealScoring();
            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat>
                  {
                      new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 1 },
                      new CustomFormat("Group", new ReleaseGroupSpecification { Value = "^GRP$" }) { Id = 2 },
                      new CustomFormat("Freeleech", new IndexerFlagSpecification { Value = (int)IndexerFlags.Freeleech }) { Id = 3 }
                  });

            var artist = new Artist { Id = 1, Name = "Artist" };
            var album = new Album { Id = 1 };

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerInfo>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns(new List<ImportDecision<LocalTrack>>
                  {
                      new ImportDecision<LocalTrack>(new LocalTrack { Path = _downloadedPath, Artist = artist, Album = album, Tracks = new List<Track>(), SceneName = GrabTitle, ReleaseGroup = "OTHER" })
                  });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, DownloadId = "dl-1", Quality = new QualityModel(Quality.FLAC), ReleaseGroup = "GRP", IndexerFlags = (int)IndexerFlags.Freeleech }
            });

            result.Should().ContainSingle().Which.CustomFormats.Select(f => f.Name).Should().BeEquivalentTo("WEB", "Group", "Freeleech");
        }

        [Test]
        public void should_show_a_library_row_with_its_saved_flags_and_score_it_by_its_saved_title_and_flags()
        {
            GivenRealScoring();
            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat>
                  {
                      new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 1 },
                      new CustomFormat("Freeleech", new IndexerFlagSpecification { Value = (int)IndexerFlags.Freeleech }) { Id = 2 }
                  });

            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var release = new AlbumRelease { Album = new Album { Id = 1, Artist = artist } };

            Mocker.GetMock<IIdentificationService>()
                  .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                  {
                      var identified = new LocalAlbumRelease(tracks) { AlbumRelease = release, ExistingTracks = new List<LocalTrack>(), TrackMapping = new TrackMapping() };
                      identified.PopulateMatch();
                      return new List<LocalAlbumRelease> { identified };
                  });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.FilterUnchangedFiles(It.IsAny<List<IFileInfo>>(), It.IsAny<FilterFilesType>()))
                  .Returns((List<IFileInfo> files, FilterFilesType filter) => files);
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                  .Returns((List<string> paths) => paths.Where(x => x == _libraryPath)
                                                        .Select(x => new TrackFile { Path = x, SceneName = "Artist - Album (2019) [FLAC] [WEB]", IndexerFlags = IndexerFlags.Freeleech })
                                                        .ToLookup(x => x.Path, PathEqualityComparer.Instance));

            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalTrack>>>(new List<IImportDecisionEngineSpecification<LocalTrack>>());
            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalAlbumRelease>>>(new List<IImportDecisionEngineSpecification<LocalAlbumRelease>>());
            Mocker.SetConstant<IMakeImportDecision>(Mocker.Resolve<ImportDecisionMaker>());

            var result = Subject.GetMediaFiles(_libraryPath, null, null, FilterFilesType.None, false);

            var row = result.Should().ContainSingle().Subject;
            row.IndexerFlags.Should().Be((int)IndexerFlags.Freeleech);
            row.CustomFormats.Select(f => f.Name).Should().BeEquivalentTo("WEB", "Freeleech");
        }

        [Test]
        public void should_score_an_edited_row_by_its_renamed_name_with_the_rows_quality()
        {
            GivenRealScoring();
            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { new CustomFormat("Renamed", new ReleaseTitleSpecification { Value = @"^Artist - Renamed Title \[MP3-320\]\.flac$" }) { Id = 1 } });

            var artist = new Artist { Id = 1, Name = "Artist" };
            var album = new Album { Id = 1, Title = "Album" };
            var release = new AlbumRelease { Media = new List<Medium> { new Medium { Number = 1 } } };
            var track = new Track { Title = "Renamed Title", AbsoluteTrackNumber = 1, MediumNumber = 1 };

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerInfo>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns(new List<ImportDecision<LocalTrack>>
                  {
                      new ImportDecision<LocalTrack>(new LocalTrack { Path = _downloadedPath, Artist = artist, Album = album, Release = release, Tracks = new List<Track> { track }, Quality = new QualityModel(Quality.FLAC) })
                  });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = new QualityModel(Quality.MP3_320) }
            });

            result.Should().ContainSingle().Which.CustomFormats.Select(f => f.Name).Should().Equal("Renamed");
        }

        [Test]
        public void should_score_the_files_of_a_manual_import_before_importing_them()
        {
            var scored = new List<CustomFormat> { new CustomFormat("Scored") { Id = 1 } };
            List<CustomFormat> seenByImport = null;

            Mocker.GetMock<ILocalTrackCustomFormatCalculationService>()
                  .Setup(s => s.UpdateCustomFormats(It.IsAny<List<LocalTrack>>(), true))
                  .Callback<List<LocalTrack>, bool>((localTracks, newDownload) => localTracks.ForEach(x => x.CustomFormats = scored));
            Mocker.GetMock<IImportApprovedTracks>()
                  .Setup(s => s.Import(It.IsAny<List<ImportDecision<LocalTrack>>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()))
                  .Callback<List<ImportDecision<LocalTrack>>, bool, DownloadClientItem, ImportMode>((decisions, replace, item, mode) => seenByImport = decisions.Single().Item.CustomFormats)
                  .Returns(new List<ImportResult>());

            GivenManualImport(_downloadedPath, "dl-1");

            seenByImport.Should().BeSameAs(scored);
        }

        [Test]
        public void should_return_no_formats_for_an_edited_row_without_an_artist()
        {
            GivenRealScoring();
            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 1 } });

            Mocker.GetMock<IMakeImportDecision>()
                  .Setup(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerInfo>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns(new List<ImportDecision<LocalTrack>>
                  {
                      new ImportDecision<LocalTrack>(new LocalTrack { Path = _downloadedPath, Tracks = new List<Track>(), SceneName = GrabTitle })
                  });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, DownloadId = "dl-1", Quality = new QualityModel(Quality.FLAC) }
            });

            result.Should().ContainSingle().Which.CustomFormats.Should().BeEmpty();
        }

        [TestCase(null)]
        [TestCase("dl-gone")]
        public void should_decide_an_edited_row_without_a_download_when_none_is_tracked(string downloadId)
        {
            Mocker.SetConstant<ICacheManager>(new CacheManager());
            Mocker.SetConstant<ITrackedDownloadService>(Mocker.Resolve<TrackedDownloadService>());

            Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Album = new Album { Id = 1 }, DownloadId = downloadId }
            });

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(s => s.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.Is<ImportDecisionMakerInfo>(i => i.DownloadClientItem == null), It.IsAny<ImportDecisionMakerConfig>()), Times.Once());
        }

        [Test]
        public void should_decide_a_single_file_download_with_its_download()
        {
            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("dl-1"))
                  .Returns(new TrackedDownload
                  {
                      DownloadItem = new DownloadClientItem { DownloadId = "dl-1" },
                      ImportItem = new DownloadClientItem { DownloadId = "dl-1", OutputPath = new OsPath(_downloadedPath) }
                  });

            Subject.GetMediaFiles(null, "dl-1", null, FilterFilesType.None, false);

            VerifyDecisionsUseDownload("dl-1");
        }
    }
}
