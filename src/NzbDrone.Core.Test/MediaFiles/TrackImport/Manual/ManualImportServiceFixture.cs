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
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.MediaFiles.TrackImport.Aggregation;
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
                  .Returns(new TrackedDownload { DownloadItem = new DownloadClientItem { DownloadId = "dl-1", Title = "Artist - Album" } });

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

        // The saved-or-grab precedence is the decision maker's rule, so it runs for real, not mocked; only the given files have a saved row
        private void GivenRealGrabValues(params TrackFile[] savedFiles)
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                  .Returns((List<string> paths) => savedFiles.Where(x => paths.Contains(x.Path)).ToLookup(x => x.Path, PathEqualityComparer.Instance));

            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalTrack>>>(new List<IImportDecisionEngineSpecification<LocalTrack>>());
            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalAlbumRelease>>>(new List<IImportDecisionEngineSpecification<LocalAlbumRelease>>());

            var decisionMaker = Mocker.Resolve<ImportDecisionMaker>();
            Mocker.SetConstant<IMakeImportDecision>(decisionMaker);
            Mocker.SetConstant<ISetSavedOrGrabValues>(decisionMaker);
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

        // The real decision maker, detecting MP3-320 and identifying every file as the given release (and track); a test that scores calls GivenRealScoring first
        private void GivenRealDecisions(AlbumRelease release, Track track = null, params IImportDecisionEngineSpecification<LocalTrack>[] trackSpecifications)
        {
            Mocker.GetMock<IAugmentingService>()
                  .Setup(s => s.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Callback<LocalTrack, bool>((localTrack, otherFiles) => localTrack.Quality = new QualityModel(Quality.MP3_320));

            Mocker.GetMock<IIdentificationService>()
                  .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                  {
                      var mapping = new TrackMapping();
                      if (track != null)
                      {
                          tracks.ForEach(x => mapping.Mapping.Add(x, Tuple.Create(track, new Distance())));
                      }

                      var identified = new LocalAlbumRelease(tracks) { AlbumRelease = release, ExistingTracks = new List<LocalTrack>(), TrackMapping = mapping };
                      identified.PopulateMatch();
                      return new List<LocalAlbumRelease> { identified };
                  });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.FilterUnchangedFiles(It.IsAny<List<IFileInfo>>(), It.IsAny<FilterFilesType>()))
                  .Returns((List<IFileInfo> files, FilterFilesType filter) => files);

            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalTrack>>>(trackSpecifications);
            Mocker.SetConstant<IEnumerable<IImportDecisionEngineSpecification<LocalAlbumRelease>>>(new List<IImportDecisionEngineSpecification<LocalAlbumRelease>>());
            Mocker.SetConstant<IMakeImportDecision>(Mocker.Resolve<ImportDecisionMaker>());
        }

        [Test]
        public void should_give_a_downloaded_file_its_grab_title()
        {
            GivenRealGrabValues();

            GivenManualImport(_downloadedPath, "dl-1");

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_give_a_downloaded_file_in_the_artist_folder_its_grab_title()
        {
            GivenRealGrabValues();

            GivenManualImport(_libraryPath, "dl-1");

            var item = _imported.Should().ContainSingle().Subject.Item;
            item.ExistingFile.Should().BeTrue();
            item.SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_keep_the_saved_title_of_a_library_file()
        {
            GivenRealGrabValues(new TrackFile { Path = _libraryPath, SceneName = "Artist - Album (2019) [FLAC] [CD]" });

            GivenManualImport(_libraryPath, "dl-1");

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
        }

        [TestCase(IndexerFlags.Halfleech)]
        [TestCase((IndexerFlags)0)]
        public void should_import_with_the_flags_of_the_row_over_the_grabs(IndexerFlags rowFlags)
        {
            GivenRealGrabValues();
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, DownloadId = "dl-1", SourceTitle = GrabTitle, Date = DateTime.UtcNow, Data = new Dictionary<string, string> { { "indexerFlags", "Freeleech" } } } });

            Subject.Execute(new ManualImportCommand
            {
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = _downloadedPath, ArtistId = 1, AlbumId = 1, AlbumReleaseId = 1, TrackIds = new List<int> { 1 }, Quality = new QualityModel(Quality.FLAC), DownloadId = "dl-1", IndexerFlags = (int)rowFlags }
                },
                ImportMode = ImportMode.Auto
            });

            var item = _imported.Should().ContainSingle().Subject.Item;
            item.SceneName.Should().Be(GrabTitle);
            item.IndexerFlags.Should().Be(rowFlags);
        }

        [Test]
        public void should_leave_scene_name_unset_when_built_with_develops_constructor()
        {
            GivenRealGrabValues();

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
            GivenRealGrabValues();

            GivenManualImport(_downloadedPath, null);

            _imported.Should().ContainSingle().Which.Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_give_every_downloaded_file_of_the_album_its_grab_title()
        {
            GivenRealGrabValues();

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

            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            GivenRealDecisions(new AlbumRelease { Album = album });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, DownloadId = "dl-1", Quality = new QualityModel(Quality.FLAC), ReleaseGroup = "GRP", IndexerFlags = (int)IndexerFlags.Freeleech }
            });

            result.Should().ContainSingle().Which.CustomFormats.Select(f => f.Name).Should().BeEquivalentTo("WEB", "Group", "Freeleech");
        }

        [Test]
        public void should_score_an_edited_row_by_its_grab_title_when_its_download_is_no_longer_tracked()
        {
            GivenRealScoring();
            Mocker.GetMock<ICustomFormatService>()
                  .Setup(s => s.All())
                  .Returns(new List<CustomFormat> { new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 1 } });
            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("dl-1"))
                  .Returns((TrackedDownload)null);

            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            GivenRealDecisions(new AlbumRelease { Album = album });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, DownloadId = "dl-1", Quality = new QualityModel(Quality.FLAC) }
            });

            result.Should().ContainSingle().Which.CustomFormats.Select(f => f.Name).Should().BeEquivalentTo("WEB");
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

            GivenRealDecisions(release);
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                  .Returns((List<string> paths) => paths.Where(x => x == _libraryPath)
                                                        .Select(x => new TrackFile { Path = x, SceneName = "Artist - Album (2019) [FLAC] [WEB]", IndexerFlags = IndexerFlags.Freeleech })
                                                        .ToLookup(x => x.Path, PathEqualityComparer.Instance));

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

            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Title = "Album", Artist = artist };
            var release = new AlbumRelease { Album = album, Media = new List<Medium> { new Medium { Number = 1 } } };
            var track = new Track { Title = "Renamed Title", AbsoluteTrackNumber = 1, MediumNumber = 1 };
            GivenRealDecisions(release, track);

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = new QualityModel(Quality.MP3_320) }
            });

            result.Should().ContainSingle().Which.CustomFormats.Select(f => f.Name).Should().Equal("Renamed");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_decide_an_edited_row_with_its_own_quality(bool flac)
        {
            var flacOnly = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            flacOnly.Setup(s => s.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()))
                    .Returns((LocalTrack localTrack, DownloadClientItem item) => localTrack.Quality?.Quality == Quality.FLAC ? Decision.Accept() : Decision.Reject("Not an upgrade for existing track file(s)"));

            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            GivenRealDecisions(new AlbumRelease { Album = album }, new Track { Title = "Track" }, flacOnly.Object);

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = new QualityModel(flac ? Quality.FLAC : Quality.MP3_320) }
            });

            var row = result.Should().ContainSingle().Subject;
            row.Quality.Quality.Should().Be(flac ? Quality.FLAC : Quality.MP3_320);
            row.Rejections.Select(r => r.Reason).Should().Equal(flac ? Array.Empty<string>() : new[] { "Not an upgrade for existing track file(s)" });
        }

        [TestCase(false, null, "DETECTED")]
        [TestCase(true, "", "DETECTED")]
        [TestCase(true, "GRP", "GRP")]
        public void should_keep_the_detected_quality_and_release_group_a_row_leaves_unset(bool unknownQuality, string releaseGroup, string expectedGroup)
        {
            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            GivenRealDecisions(new AlbumRelease { Album = album }, new Track { Title = "Track" });

            Mocker.GetMock<IAugmentingService>()
                  .Setup(s => s.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Callback<LocalTrack, bool>((localTrack, otherFiles) =>
                  {
                      localTrack.Quality = new QualityModel(Quality.MP3_320);
                      localTrack.ReleaseGroup = "DETECTED";
                  });

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = unknownQuality ? new QualityModel(Quality.Unknown) : null, ReleaseGroup = releaseGroup }
            });

            var row = result.Should().ContainSingle().Subject;
            row.Quality.Quality.Should().Be(Quality.MP3_320);
            row.ReleaseGroup.Should().Be(expectedGroup);
        }

        [Test]
        public void should_keep_the_edits_of_a_row_whose_file_cannot_be_read()
        {
            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            GivenRealDecisions(new AlbumRelease { Album = album }, new Track { Title = "Track" });

            Mocker.GetMock<IAugmentingService>()
                  .Setup(s => s.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Throws(new AugmentingFailedException("Unable to parse file"));

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = new QualityModel(Quality.FLAC), ReleaseGroup = "GRP" }
            });

            var row = result.Should().ContainSingle().Subject;
            row.Rejections.Select(r => r.Reason).Should().Equal("Unable to parse file");
            row.Quality.Quality.Should().Be(Quality.FLAC);
            row.ReleaseGroup.Should().Be("GRP");
        }

        [Test]
        public void should_leave_a_joined_library_file_with_no_row_as_it_was_found()
        {
            var artist = new Artist { Id = 1, Name = "Artist", Path = @"C:\Test\Music\Artist".AsOsAgnostic(), QualityProfileId = 1 };
            var album = new Album { Id = 1, Artist = artist };
            var release = new AlbumRelease { Album = album };
            GivenRealDecisions(release, new Track { Title = "Track" });

            Mocker.GetMock<IIdentificationService>()
                  .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                  .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                  {
                      var joined = new LocalTrack { Path = _libraryPath, Quality = new QualityModel(Quality.FLAC), ReleaseGroup = "LIB", Tracks = new List<Track>() };
                      var identified = new LocalAlbumRelease(tracks) { AlbumRelease = release, ExistingTracks = new List<LocalTrack> { joined }, TrackMapping = new TrackMapping() };
                      identified.PopulateMatch();
                      return new List<LocalAlbumRelease> { identified };
                  });
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                  .Returns((List<string> paths) => new List<TrackFile>().ToLookup(x => x.Path, PathEqualityComparer.Instance));

            var result = Subject.UpdateItems(new List<ManualImportItem>
            {
                new ManualImportItem { Path = _downloadedPath, Artist = artist, Album = album, Quality = new QualityModel(Quality.MP3_320), ReleaseGroup = "GRP", IndexerFlags = (int)IndexerFlags.Freeleech }
            });

            var joinedRow = result.Should().ContainSingle(x => x.Path == _libraryPath).Subject;
            joinedRow.Quality.Quality.Should().Be(Quality.FLAC);
            joinedRow.ReleaseGroup.Should().Be("LIB");
            joinedRow.IndexerFlags.Should().Be(0);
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
            GivenRealDecisions(null);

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
