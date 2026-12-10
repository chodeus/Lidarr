using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Text;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.MediaFiles.TrackImport.Aggregation;
using NzbDrone.Core.MediaFiles.TrackImport.Aggregation.Aggregators;
using NzbDrone.Core.MediaFiles.TrackImport.Identification;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport
{
    [TestFixture]
    public class ImportDecisionMakerFixture : FileSystemTest<ImportDecisionMaker>
    {
        private List<IFileInfo> _fileInfos;
        private LocalTrack _localTrack;
        private Artist _artist;
        private Album _album;
        private AlbumRelease _albumRelease;
        private QualityModel _quality;

        private IdentificationOverrides _idOverrides;
        private ImportDecisionMakerConfig _idConfig;

        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumpass1;
        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumpass2;
        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumpass3;

        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumfail1;
        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumfail2;
        private Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>> _albumfail3;

        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _pass1;
        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _pass2;
        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _pass3;

        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _fail1;
        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _fail2;
        private Mock<IImportDecisionEngineSpecification<LocalTrack>> _fail3;

        [SetUp]
        public void Setup()
        {
            _albumpass1 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();
            _albumpass2 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();
            _albumpass3 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();

            _albumfail1 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();
            _albumfail2 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();
            _albumfail3 = new Mock<IImportDecisionEngineSpecification<LocalAlbumRelease>>();

            _pass1 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            _pass2 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            _pass3 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();

            _fail1 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            _fail2 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            _fail3 = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();

            _albumpass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());
            _albumpass2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());
            _albumpass3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());

            _albumfail1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_albumfail1"));
            _albumfail2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_albumfail2"));
            _albumfail3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_albumfail3"));

            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());
            _pass2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());
            _pass3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Accept());

            _fail1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_fail1"));
            _fail2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_fail2"));
            _fail3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>())).Returns(Decision.Reject("_fail3"));

            _artist = Builder<Artist>.CreateNew()
                .With(e => e.QualityProfileId = 1)
                .With(e => e.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                .Build();

            _album = Builder<Album>.CreateNew()
                .With(x => x.Artist = _artist)
                .Build();

            _albumRelease = Builder<AlbumRelease>.CreateNew()
                .With(x => x.Album = _album)
                .Build();

            _quality = new QualityModel(Quality.MP3_256);

            _localTrack = new LocalTrack
            {
                Artist = _artist,
                Quality = _quality,
                Tracks = new List<Track> { new Track() },
                Path = @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV.avi".AsOsAgnostic()
            };

            _idOverrides = new IdentificationOverrides
            {
                Artist = _artist
            };

            _idConfig = new ImportDecisionMakerConfig();

            GivenAudioFiles(new List<string> { @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV.avi".AsOsAgnostic() });

            Mocker.GetMock<IIdentificationService>()
                .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                {
                    var ret = new LocalAlbumRelease(tracks);
                    ret.AlbumRelease = _albumRelease;
                    return new List<LocalAlbumRelease> { ret };
                });

            Mocker.GetMock<IMediaFileService>()
                .Setup(c => c.FilterUnchangedFiles(It.IsAny<List<IFileInfo>>(), It.IsAny<FilterFilesType>()))
                .Returns((List<IFileInfo> files, FilterFilesType filter) => files);

            GivenSavedFiles();

            Mocker.GetMock<IHistoryService>()
                .Setup(x => x.Find(It.IsAny<string>(), It.IsAny<EntityHistoryEventType>()))
                .Returns(new List<EntityHistory>());

            GivenSpecifications(_albumpass1);
        }

        private void GivenSpecifications<T>(params Mock<IImportDecisionEngineSpecification<T>>[] mocks)
        {
            Mocker.SetConstant(mocks.Select(c => c.Object));
        }

        private void GivenAudioFiles(IEnumerable<string> videoFiles)
        {
            foreach (var file in videoFiles)
            {
                FileSystem.AddFile(file, new MockFileData(string.Empty));
            }

            _fileInfos = videoFiles.Select(x => DiskProvider.GetFileInfo(x)).ToList();
        }

        private void GivenAugmentationSuccess()
        {
            Mocker.GetMock<IAugmentingService>()
                  .Setup(s => s.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Callback<LocalTrack, bool>((localTrack, otherFiles) =>
                  {
                      localTrack.Tracks = _localTrack.Tracks;
                  });
        }

        [Test]
        public void should_call_all_album_specifications()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            var itemInfo = new ImportDecisionMakerInfo { DownloadClientItem = downloadClientItem };

            GivenAugmentationSuccess();
            GivenSpecifications(_albumpass1, _albumpass2, _albumpass3, _albumfail1, _albumfail2, _albumfail3);

            Subject.GetImportDecisions(_fileInfos, null, itemInfo, _idConfig);

            _albumfail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _albumfail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _albumfail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _albumpass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _albumpass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _albumpass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()), Times.Once());
        }

        [Test]
        public void should_call_all_track_specifications_if_album_accepted()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            var itemInfo = new ImportDecisionMakerInfo { DownloadClientItem = downloadClientItem };

            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetImportDecisions(_fileInfos, null, itemInfo, _idConfig);

            _fail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _fail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _fail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Once());
        }

        [Test]
        public void should_call_no_track_specifications_if_album_rejected()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            var itemInfo = new ImportDecisionMakerInfo { DownloadClientItem = downloadClientItem };

            GivenAugmentationSuccess();
            GivenSpecifications(_albumpass1, _albumpass2, _albumpass3, _albumfail1, _albumfail2, _albumfail3);
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetImportDecisions(_fileInfos, null, itemInfo, _idConfig);

            _fail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
            _fail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
            _fail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()), Times.Never());
        }

        [Test]
        public void should_return_rejected_if_only_album_spec_fails()
        {
            GivenSpecifications(_albumfail1);
            GivenSpecifications(_pass1);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_only_track_spec_fails()
        {
            GivenSpecifications(_albumpass1);
            GivenSpecifications(_fail1);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_album_spec_fails()
        {
            GivenSpecifications(_albumpass1, _albumfail1, _albumpass2, _albumpass3);
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_track_spec_fails()
        {
            GivenSpecifications(_albumpass1, _albumpass2, _albumpass3);
            GivenSpecifications(_pass1, _fail1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_approved_if_all_specs_pass()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_albumpass1, _albumpass2, _albumpass3);
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);

            result.Single().Approved.Should().BeTrue();
        }

        [Test]
        public void should_reject_more_than_one_version_of_an_album()
        {
            GivenAugmentationSuccess();

            GivenAudioFiles(new[]
            {
                @"C:\Test\Unsorted\release1\track1.mp3".AsOsAgnostic(),
                @"C:\Test\Unsorted\release2\track1.mp3".AsOsAgnostic()
            });

            Mocker.GetMock<IIdentificationService>()
                .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                {
                    var ret1 = new LocalAlbumRelease(tracks.Take(1).ToList());
                    ret1.AlbumRelease = _albumRelease;

                    var ret2 = new LocalAlbumRelease(tracks.Skip(1).ToList());
                    var albumRelease2 = Builder<AlbumRelease>.CreateNew()
                        .With(x => x.Album = _album)
                        .With(x => x.ForeignReleaseId = "anotherid")
                        .Build();
                    ret2.AlbumRelease = albumRelease2;

                    return new List<LocalAlbumRelease> { ret1, ret2 };
                });

            GivenSpecifications(_pass1);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);
            result.Count(x => x.Approved).Should().Be(1);
            result.Count(x => !x.Approved).Should().Be(1);
        }

        [Test]
        public void should_have_same_number_of_rejections_as_specs_that_failed()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            var result = Subject.GetImportDecisions(_fileInfos, null, null, _idConfig);
            result.Single().Rejections.Should().HaveCount(3);
        }

        [Test]
        public void should_not_blowup_the_process_due_to_failed_augment()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IAugmentingService>()
                  .Setup(c => c.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Throws<TestException>();

            GivenAudioFiles(new[]
                {
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic()
                });

            var decisions = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, _idConfig);

            Mocker.GetMock<IAugmentingService>()
                  .Verify(c => c.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()), Times.Exactly(_fileInfos.Count));

            ExceptionVerification.ExpectedErrors(3);
        }

        [Test]
        public void should_not_throw_if_release_not_identified()
        {
            GivenSpecifications(_pass1);

            GivenAudioFiles(new[]
                {
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic()
                });

            Mocker.GetMock<IIdentificationService>()
                .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                    {
                        return new List<LocalAlbumRelease> { new LocalAlbumRelease(tracks) };
                    });

            var decisions = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, _idConfig);

            Mocker.GetMock<IAugmentingService>()
                  .Verify(c => c.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()), Times.Exactly(_fileInfos.Count));

            decisions.Should().HaveCount(3);
            decisions.First().Rejections.Should().NotBeEmpty();
        }

        [Test]
        public void should_not_throw_if_tracks_are_not_found()
        {
            GivenSpecifications(_pass1);

            GivenAudioFiles(new[]
                {
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic(),
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic()
                });

            var decisions = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, _idConfig);

            Mocker.GetMock<IAugmentingService>()
                  .Verify(c => c.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()), Times.Exactly(_fileInfos.Count));

            decisions.Should().HaveCount(3);
            decisions.First().Rejections.Should().NotBeEmpty();
        }

        [Test]
        public void should_return_a_decision_when_exception_is_caught()
        {
            Mocker.GetMock<IAugmentingService>()
                  .Setup(c => c.Augment(It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Throws<TestException>();

            GivenAudioFiles(new[]
                {
                    @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.XviD-OSiTV".AsOsAgnostic()
                });

            Subject.GetImportDecisions(_fileInfos, _idOverrides, null, _idConfig).Should().HaveCount(1);

            ExceptionVerification.ExpectedErrors(1);
        }

        private ImportDecisionMakerInfo GivenDownload(string downloadId, params string[] grabTitles)
        {
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find(downloadId, EntityHistoryEventType.Grabbed))
                  .Returns(grabTitles.Select(t => new EntityHistory { EventType = EntityHistoryEventType.Grabbed, DownloadId = downloadId, SourceTitle = t, Date = DateTime.UtcNow }).ToList());

            return new ImportDecisionMakerInfo { DownloadClientItem = new DownloadClientItem { DownloadId = downloadId, Title = "Artist - Album" } };
        }

        [Test]
        public void should_give_downloaded_files_the_grab_title()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);
            GivenAudioFiles(new[]
            {
                @"C:\Test\Unsorted\Artist - Album\01 - Track.flac".AsOsAgnostic(),
                @"C:\Test\Unsorted\Artist - Album\02 - Track.flac".AsOsAgnostic()
            });

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Select(x => x.Item.SceneName).Should().Equal("Artist - Album (2020) [FLAC] [WEB]", "Artist - Album (2020) [FLAC] [WEB]");
        }

        [Test]
        public void should_give_downloaded_files_the_grab_flags()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var itemInfo = GivenDownload("dl-1");
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { Date = DateTime.UtcNow, Data = new Dictionary<string, string> { { "indexerFlags", "Freeleech" } } } });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.IndexerFlags.Should().Be(IndexerFlags.Freeleech);
        }

        [Test]
        public void should_give_downloaded_files_the_flags_of_the_latest_grab()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var itemInfo = GivenDownload("dl-1");
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory>
                  {
                      new EntityHistory { EventType = EntityHistoryEventType.Grabbed, Date = DateTime.UtcNow.AddDays(-2), Data = new Dictionary<string, string> { { "indexerFlags", "Freeleech" } } },
                      new EntityHistory { EventType = EntityHistoryEventType.Grabbed, Date = DateTime.UtcNow.AddDays(-1), Data = new Dictionary<string, string> { { "indexerFlags", "Halfleech" } } }
                  });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.IndexerFlags.Should().Be(IndexerFlags.Halfleech);
        }

        [Test]
        public void should_give_a_new_file_in_the_artist_folder_the_grab_title_and_flags()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var path = @"C:\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();
            GivenAudioFiles(new[] { path });
            GivenIdentifiedWith();
            GivenSavedFiles();

            var itemInfo = GivenDownload("dl-1");
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, SourceTitle = "Artist - Album (2020) [FLAC] [WEB]", Date = DateTime.UtcNow, Data = new Dictionary<string, string> { { "indexerFlags", "Freeleech" } } } });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.InArtistFolder.Should().BeTrue();
            result.Single().Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
            result.Single().Item.IndexerFlags.Should().Be(IndexerFlags.Freeleech);
        }

        [Test]
        public void should_score_and_decide_each_file_with_the_users_edits()
        {
            GivenAugmentationSuccess();

            var flacOnly = new Mock<IImportDecisionEngineSpecification<LocalTrack>>();
            flacOnly.Setup(s => s.IsSatisfiedBy(It.IsAny<LocalTrack>(), It.IsAny<DownloadClientItem>()))
                    .Returns((LocalTrack localTrack, DownloadClientItem item) => localTrack.Quality?.Quality == Quality.FLAC ? Decision.Accept() : Decision.Reject("Not FLAC"));
            GivenSpecifications(flacOnly);

            var scoredQualities = new List<Quality>();
            Mocker.GetMock<ILocalTrackCustomFormatCalculationService>()
                  .Setup(s => s.UpdateCustomFormats(It.IsAny<List<LocalTrack>>(), It.IsAny<bool>()))
                  .Callback<List<LocalTrack>, bool>((localTracks, newDownload) => scoredQualities.AddRange(localTracks.Select(x => x.Quality?.Quality)));

            var itemInfo = new ImportDecisionMakerInfo { ApplyUserEdits = localTrack => localTrack.Quality = new QualityModel(Quality.FLAC) };

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Approved.Should().BeTrue();
            scoredQualities.Should().Equal(Quality.FLAC);
        }

        [Test]
        public void should_score_each_release_before_the_album_specifications()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var scored = new List<CustomFormat> { new CustomFormat("Scored") { Id = 1 } };
            List<CustomFormat> seenByAlbumSpecification = null;

            Mocker.GetMock<ILocalTrackCustomFormatCalculationService>()
                  .Setup(s => s.UpdateCustomFormats(It.IsAny<List<LocalTrack>>(), true))
                  .Callback<List<LocalTrack>, bool>((localTracks, newDownload) => localTracks.ForEach(x => x.CustomFormats = scored));
            _albumpass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalAlbumRelease>(), It.IsAny<DownloadClientItem>()))
                       .Callback<LocalAlbumRelease, DownloadClientItem>((release, item) => seenByAlbumSpecification = release.LocalTracks.Single().CustomFormats)
                       .Returns(Decision.Accept());

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, new ImportDecisionMakerConfig { NewDownload = true });

            seenByAlbumSpecification.Should().BeSameAs(scored);
            result.Single().Item.CustomFormats.Should().BeSameAs(scored);
        }

        [Test]
        public void should_leave_scene_name_unset_when_built_with_develops_constructor()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");
            var subject = new ImportDecisionMaker(Mocker.Resolve<IEnumerable<IImportDecisionEngineSpecification<LocalTrack>>>(),
                                                  Mocker.Resolve<IEnumerable<IImportDecisionEngineSpecification<LocalAlbumRelease>>>(),
                                                  Mocker.Resolve<IMediaFileService>(),
                                                  Mocker.Resolve<IAudioTagService>(),
                                                  Mocker.Resolve<IAugmentingService>(),
                                                  Mocker.Resolve<IIdentificationService>(),
                                                  Mocker.Resolve<IRootFolderService>(),
                                                  Mocker.Resolve<IQualityProfileService>(),
                                                  TestLogger);

            var result = subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_leave_scene_name_unset_when_the_download_has_no_grab()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var itemInfo = GivenDownload("dl-1");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.SceneName.Should().BeNull();
        }

        // Oldest first, as MediaFileService orders them
        private void GivenSavedFiles(params TrackFile[] trackFiles)
        {
            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                  .Returns((List<string> paths) => trackFiles.Where(x => paths.Contains(x.Path, PathEqualityComparer.Instance)).ToLookup(x => x.Path, PathEqualityComparer.Instance));
        }

        private void GivenIdentifiedWith(params LocalTrack[] joinedLibraryTracks)
        {
            Mocker.GetMock<IIdentificationService>()
                .Setup(s => s.Identify(It.IsAny<List<LocalTrack>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerConfig>()))
                .Returns((List<LocalTrack> tracks, IdentificationOverrides idOverrides, ImportDecisionMakerConfig config) =>
                {
                    var ret = new LocalAlbumRelease(tracks) { AlbumRelease = _albumRelease, ExistingTracks = joinedLibraryTracks.ToList(), TrackMapping = new TrackMapping() };
                    ret.PopulateMatch();
                    return new List<LocalAlbumRelease> { ret };
                });
        }

        private static LocalTrack JoinedLibraryTrack(string path)
        {
            return new LocalTrack { Path = path, ExistingFile = true, AdditionalFile = true, Tracks = new List<Track> { new Track() } };
        }

        [Test]
        public void should_give_inputs_in_the_artist_folder_their_saved_title_and_downloaded_inputs_the_grab_title()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();
            var downloadedPath = @"C:\Test\Unsorted\Artist - Album\02 - Track.flac".AsOsAgnostic();
            GivenAudioFiles(new[] { libraryPath, downloadedPath });
            GivenIdentifiedWith();
            GivenSavedFiles(new TrackFile { Path = libraryPath, SceneName = "Artist - Album (2019) [FLAC] [CD]" });

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Should().HaveCount(2);
            result.Single(x => x.Item.Path == libraryPath).Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
            result.Single(x => x.Item.Path == downloadedPath).Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
        }

        [Test]
        public void should_give_library_files_their_saved_flags_and_downloaded_files_none()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();
            var downloadedPath = @"C:\Test\Unsorted\Artist - Album\02 - Track.flac".AsOsAgnostic();
            GivenAudioFiles(new[] { libraryPath, downloadedPath });
            GivenIdentifiedWith();
            GivenSavedFiles(new TrackFile { Path = libraryPath, IndexerFlags = IndexerFlags.Freeleech });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]"), new ImportDecisionMakerConfig { NewDownload = true });

            result.Single(x => x.Item.Path == libraryPath).Item.IndexerFlags.Should().Be(IndexerFlags.Freeleech);
            result.Single(x => x.Item.Path == downloadedPath).Item.IndexerFlags.Should().Be((IndexerFlags)0);
        }

        [Test]
        public void should_give_scanned_files_outside_the_artist_folder_their_saved_values()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var path = @"C:\Music\Artist - Album (2019)\01 - Track.flac".AsOsAgnostic();
            GivenAudioFiles(new[] { path });
            GivenIdentifiedWith();
            GivenSavedFiles(new TrackFile { Path = path, SceneName = "Artist - Album (2019) [FLAC] [CD]", IndexerFlags = IndexerFlags.Freeleech });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, new ImportDecisionMakerConfig());

            result.Single().Item.InArtistFolder.Should().BeFalse();
            result.Single().Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
            result.Single().Item.IndexerFlags.Should().Be(IndexerFlags.Freeleech);
        }

        [Test]
        public void should_take_a_library_files_saved_values_from_its_oldest_row()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Álbum\01 - Tráck.flac".AsOsAgnostic();
            GivenAudioFiles(new[] { libraryPath.Normalize(NormalizationForm.FormC) });
            GivenIdentifiedWith();
            GivenSavedFiles(new TrackFile { Path = libraryPath.Normalize(NormalizationForm.FormD), SceneName = "Artist - Album (2019) [FLAC] [CD]", IndexerFlags = IndexerFlags.Freeleech },
                            new TrackFile { Path = libraryPath.Normalize(NormalizationForm.FormC) });

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, null, new ImportDecisionMakerConfig());

            result.Single().Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
            result.Single().Item.IndexerFlags.Should().Be(IndexerFlags.Freeleech);
        }

        [Test]
        public void should_give_library_files_joined_to_the_release_their_saved_title()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Album\02 - Track.flac".AsOsAgnostic();
            GivenIdentifiedWith(JoinedLibraryTrack(libraryPath));
            GivenSavedFiles(new TrackFile { Path = libraryPath, SceneName = "Artist - Album (2019) [FLAC] [CD]" });

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Should().HaveCount(2);
            result.Single(x => x.Item.Path == libraryPath).Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
            result.Single(x => x.Item.Path != libraryPath).Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_leave_a_library_file_without_a_saved_title_unset(bool saved)
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Album\02 - Track.flac".AsOsAgnostic();
            GivenIdentifiedWith(JoinedLibraryTrack(libraryPath));
            GivenSavedFiles(saved ? new[] { new TrackFile { Path = libraryPath } } : Array.Empty<TrackFile>());

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single(x => x.Item.Path == libraryPath).Item.SceneName.Should().BeNull();
        }

        [Test]
        public void should_give_a_joined_file_outside_the_artist_folder_the_grab_title()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            var outsidePath = @"C:\Old Music\Artist\Album\02 - Track.flac".AsOsAgnostic();
            GivenIdentifiedWith(JoinedLibraryTrack(outsidePath));
            GivenSavedFiles(new TrackFile { Path = outsidePath, SceneName = "Artist - Album (2019) [FLAC] [CD]" });

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single(x => x.Item.Path == outsidePath).Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
        }

        [Test]
        public void should_not_look_up_saved_files_without_library_tracks()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            GivenIdentifiedWith();

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true });

            result.Single().Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
            Mocker.GetMock<IMediaFileService>().Verify(s => s.GetFilesByPaths(It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void should_keep_the_saved_title_of_a_library_file_that_identification_joins_to_the_release()
        {
            _artist.Path = @"C:\Music\Artist".AsOsAgnostic();
            _album.Title = "Album";
            _album.ArtistMetadata = new ArtistMetadata { ForeignArtistId = "artist-1", Name = "Artist" };
            _albumRelease.Media = new List<Medium> { new Medium { Number = 1, Format = "CD" } };
            _albumRelease.Country = new List<string>();
            _albumRelease.Label = new List<string>();
            _albumRelease.Tracks = new List<Track>
            {
                new Track { Title = "One", AbsoluteTrackNumber = 1, MediumNumber = 1, ArtistMetadata = _album.ArtistMetadata.Value },
                new Track { Title = "Two", AbsoluteTrackNumber = 2, MediumNumber = 1, ArtistMetadata = _album.ArtistMetadata.Value }
            };

            var downloadedPath = @"C:\Test\Unsorted\Artist - Album\01 - One.flac".AsOsAgnostic();
            var libraryPath = @"C:\Music\Artist\Album\02 - Two.flac".AsOsAgnostic();
            FileSystem.AddFile(libraryPath, new MockFileData(string.Empty));
            GivenAudioFiles(new[] { downloadedPath });

            Mocker.GetMock<IAudioTagService>()
                  .Setup(s => s.ReadTags(It.IsAny<string>()))
                  .Returns((string path) => new ParsedTrackInfo
                  {
                      ArtistTitle = "Artist",
                      AlbumTitle = "Album",
                      Title = path == libraryPath ? "Two" : "One",
                      TrackNumbers = new[] { path == libraryPath ? 2 : 1 },
                      DiscNumber = 1
                  });

            Mocker.GetMock<ICandidateService>()
                  .Setup(s => s.GetDbCandidatesFromTags(It.IsAny<LocalAlbumRelease>(), It.IsAny<IdentificationOverrides>(), It.IsAny<bool>()))
                  .Returns(new List<CandidateAlbumRelease>
                  {
                      new CandidateAlbumRelease(_albumRelease) { ExistingTracks = new List<TrackFile> { new TrackFile { Path = libraryPath, Quality = _quality } } }
                  });

            Mocker.GetMock<ITrackService>()
                  .Setup(s => s.GetTracksByReleases(It.IsAny<List<int>>()))
                  .Returns(new List<Track>());

            GivenSavedFiles(new TrackFile { Path = libraryPath, SceneName = "Artist - Album (2019) [FLAC] [CD]" });

            Mocker.SetConstant<IEnumerable<IAggregate<LocalTrack>>>(new List<IAggregate<LocalTrack>>());
            Mocker.SetConstant<IEnumerable<IAggregate<LocalAlbumRelease>>>(new List<IAggregate<LocalAlbumRelease>>());
            Mocker.SetConstant<IAugmentingService>(Mocker.Resolve<AugmentingService>());
            Mocker.SetConstant<IIdentificationService>(Mocker.Resolve<IdentificationService>());
            GivenSpecifications(_pass1);

            var itemInfo = GivenDownload("dl-1", "Artist - Album (2020) [FLAC] [WEB]");

            var result = Subject.GetImportDecisions(_fileInfos, _idOverrides, itemInfo, new ImportDecisionMakerConfig { NewDownload = true, SingleRelease = true, IncludeExisting = true });

            result.Should().HaveCount(2);
            result.Single(x => x.Item.Path == libraryPath).Item.SceneName.Should().Be("Artist - Album (2019) [FLAC] [CD]");
            result.Single(x => x.Item.Path == downloadedPath).Item.SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
        }
    }
}
