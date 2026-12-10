using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class ImportApprovedTracksReimportFixture : DbTest<ImportApprovedTracks, TrackFile>
    {
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";

        private Artist _artist;
        private Album _album;
        private AlbumRelease _release;
        private string _path;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IMediaFileRepository>(Mocker.Resolve<MediaFileRepository>());
            Mocker.SetConstant<IMediaFileService>(Mocker.Resolve<MediaFileService>());

            _artist = Builder<Artist>.CreateNew()
                .With(a => a.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                .With(a => a.Path = @"C:\Test\Music\Artist".AsOsAgnostic())
                .Build();

            _album = Builder<Album>.CreateNew().With(a => a.Artist = _artist).Build();
            _release = Builder<AlbumRelease>.CreateNew().With(r => r.AlbumId = _album.Id).With(r => r.Monitored = true).Build();
            _album.AlbumReleases = new List<AlbumRelease> { _release };

            _path = Path.Combine(_artist.Path, "Album", "01 - Track.flac");
        }

        private TrackFile GivenSavedFile(string sceneName, string path = null)
        {
            return Db.Insert(Builder<TrackFile>.CreateNew()
                .With(f => f.Path = path ?? _path)
                .With(f => f.AlbumId = _album.Id)
                .With(f => f.SceneName = sceneName)
                .With(f => f.Quality = new QualityModel(Quality.FLAC))
                .BuildNew());
        }

        private List<ImportResult> Reimport(string path = null, string releaseGroup = null, IndexerFlags indexerFlags = 0, DownloadClientItem downloadClientItem = null)
        {
            var localTrack = new LocalTrack
            {
                Artist = _artist,
                Album = _album,
                Release = _release,
                Tracks = Builder<Track>.CreateListOfSize(1).Build().ToList(),
                Path = path ?? _path,
                Quality = new QualityModel(Quality.FLAC),
                FileTrackInfo = new ParsedTrackInfo(),
                ReleaseGroup = releaseGroup,
                IndexerFlags = indexerFlags,
                ExistingFile = true
            };

            return Subject.Import(new List<ImportDecision<LocalTrack>> { new ImportDecision<LocalTrack>(localTrack) }, false, downloadClientItem);
        }

        private TrackFile ReimportedFile(TrackFile saved, string path = null, string releaseGroup = null, IndexerFlags indexerFlags = 0, DownloadClientItem downloadClientItem = null)
        {
            Reimport(path, releaseGroup, indexerFlags, downloadClientItem).Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            var stored = AllStoredModels.Should().ContainSingle().Subject;
            stored.Id.Should().NotBe(saved.Id);
            stored.Path.Should().Be(path ?? _path);

            return stored;
        }

        [Test]
        public void should_keep_the_saved_grab_title_when_a_library_file_is_reimported()
        {
            var saved = GivenSavedFile(GrabTitle);

            var results = Reimport();

            results.Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            var stored = AllStoredModels.Should().ContainSingle().Subject;
            stored.Id.Should().NotBe(saved.Id);
            stored.SceneName.Should().Be(GrabTitle);
        }

        [TestCase(NormalizationForm.FormD, NormalizationForm.FormC)]
        [TestCase(NormalizationForm.FormC, NormalizationForm.FormD)]
        public void should_replace_a_saved_row_spelled_in_another_unicode_form(NormalizationForm savedForm, NormalizationForm diskForm)
        {
            var path = Path.Combine(_artist.Path, "Álbum", "01 - Tráck.flac");
            var saved = GivenSavedFile(GrabTitle, path.Normalize(savedForm));

            ReimportedFile(saved, path.Normalize(diskForm)).SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_replace_a_saved_row_whose_path_is_not_clean()
        {
            var saved = GivenSavedFile(GrabTitle, @"C:\Test\Music\Artist\\Album\01 - Track.flac".AsOsAgnostic());

            ReimportedFile(saved).SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_replace_a_saved_row_spelled_in_another_case_on_windows()
        {
            WindowsOnly();

            var saved = GivenSavedFile(GrabTitle, Path.Combine(_artist.Path, "ALBUM", "01 - Track.flac"));

            ReimportedFile(saved).SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_keep_the_saved_row_of_another_file_whose_path_differs_only_in_case()
        {
            PosixOnly();

            // The lookup reads every saved path, so the case sibling is a candidate PathEquals must reject
            GivenSavedFile(GrabTitle, @"C:\Test\Music\Artist\\Album\01 - Track.flac".AsOsAgnostic());
            var sibling = GivenSavedFile("Sibling", Path.Combine(_artist.Path, "ALBUM", "01 - Track.flac"));

            Reimport().Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            var stored = AllStoredModels;
            stored.Should().HaveCount(2);
            stored.Should().ContainSingle(x => x.Path == _path).Which.SceneName.Should().Be(GrabTitle);
            stored.Should().ContainSingle(x => x.Id == sibling.Id).Which.SceneName.Should().Be("Sibling");
        }

        [Test]
        public void should_replace_every_saved_row_of_the_file_with_one_keeping_the_oldest_rows_values()
        {
            var path = Path.Combine(_artist.Path, "Álbum", "01 - Tráck.flac");
            var oldest = GivenSavedFile(GrabTitle, path.Normalize(NormalizationForm.FormD));
            oldest.DateAdded = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            oldest.ReleaseGroup = "SAVED";
            Db.Update(oldest);
            GivenSavedFile(null, path.Normalize(NormalizationForm.FormC));

            var stored = ReimportedFile(oldest, path.Normalize(NormalizationForm.FormC));

            stored.SceneName.Should().Be(GrabTitle);
            stored.DateAdded.Should().Be(oldest.DateAdded);
            stored.ReleaseGroup.Should().Be("SAVED");
        }

        [Test]
        public void should_replace_a_files_clean_and_unclean_saved_rows_keeping_the_older_rows_values()
        {
            var unclean = GivenSavedFile(GrabTitle, @"C:\Test\Music\Artist\\Album\01 - Track.flac".AsOsAgnostic());
            unclean.DateAdded = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            unclean.ReleaseGroup = "SAVED";
            Db.Update(unclean);
            GivenSavedFile(null);

            var stored = ReimportedFile(unclean);

            stored.SceneName.Should().Be(GrabTitle);
            stored.DateAdded.Should().Be(unclean.DateAdded);
            stored.ReleaseGroup.Should().Be("SAVED");
        }

        [Test]
        public void should_keep_the_values_of_the_mapped_row_over_an_older_unmapped_row_of_the_file()
        {
            var path = Path.Combine(_artist.Path, "Álbum", "01 - Tráck.flac");
            var unmapped = GivenSavedFile(null, path.Normalize(NormalizationForm.FormD));
            unmapped.AlbumId = 0;
            Db.Update(unmapped);
            GivenSavedFile(GrabTitle, path.Normalize(NormalizationForm.FormC));

            ReimportedFile(unmapped, path.Normalize(NormalizationForm.FormC)).SceneName.Should().Be(GrabTitle);
        }

        [Test]
        public void should_keep_the_saved_original_file_path()
        {
            var saved = GivenSavedFile(null);
            saved.OriginalFilePath = "Artist - Album (2020) [FLAC] [WEB]/01 - Track.flac";
            Db.Update(saved);

            ReimportedFile(saved).OriginalFilePath.Should().Be("Artist - Album (2020) [FLAC] [WEB]/01 - Track.flac");
        }

        [Test]
        public void should_store_the_path_under_its_grandparent_folder_for_a_library_file_with_no_saved_row()
        {
            Reimport().Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            AllStoredModels.Should().ContainSingle().Which.OriginalFilePath.Should().Be(Path.Combine("Album", "01 - Track.flac"));
        }

        [TestCase(null, "SAVED")]
        [TestCase("", "SAVED")]
        [TestCase("NEW", "NEW")]
        public void should_keep_the_saved_date_added_and_the_saved_release_group_unless_the_reimport_has_one(string releaseGroup, string expected)
        {
            var saved = GivenSavedFile(GrabTitle);
            saved.DateAdded = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            saved.ReleaseGroup = "SAVED";
            Db.Update(saved);

            var stored = ReimportedFile(saved, releaseGroup: releaseGroup);
            stored.DateAdded.Should().Be(saved.DateAdded);
            stored.ReleaseGroup.Should().Be(expected);
        }

        [Test]
        public void should_keep_a_library_files_own_flags_when_a_download_is_imported_with_it()
        {
            var saved = GivenSavedFile(GrabTitle);
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, Date = DateTime.UtcNow, Data = new Dictionary<string, string> { { "indexerFlags", "Halfleech" } } } });

            ReimportedFile(saved, indexerFlags: IndexerFlags.Freeleech, downloadClientItem: new DownloadClientItem { DownloadId = "dl-1" })
                .IndexerFlags.Should().Be(IndexerFlags.Freeleech);
        }

        [TestCase(IndexerFlags.Halfleech)]
        [TestCase((IndexerFlags)0)]
        public void should_save_the_flags_a_downloaded_track_carries_not_the_grabs(IndexerFlags flags)
        {
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-1", EntityHistoryEventType.Grabbed))
                  .Returns(new List<EntityHistory> { new EntityHistory { EventType = EntityHistoryEventType.Grabbed, Date = DateTime.UtcNow, Data = new Dictionary<string, string> { { "indexerFlags", "Freeleech" } } } });
            Mocker.GetMock<IUpgradeMediaFiles>()
                  .Setup(s => s.UpgradeTrackFile(It.IsAny<TrackFile>(), It.IsAny<LocalTrack>(), It.IsAny<bool>()))
                  .Returns(new TrackFileMoveResult());

            var localTrack = new LocalTrack
            {
                Artist = _artist,
                Album = _album,
                Release = _release,
                Tracks = Builder<Track>.CreateListOfSize(1).Build().ToList(),
                Path = @"C:\Test\Downloads\Album\01 - Track.flac".AsOsAgnostic(),
                Quality = new QualityModel(Quality.FLAC),
                FileTrackInfo = new ParsedTrackInfo(),
                IndexerFlags = flags
            };

            Subject.Import(new List<ImportDecision<LocalTrack>> { new ImportDecision<LocalTrack>(localTrack) }, false, new DownloadClientItem { DownloadId = "dl-1" })
                   .Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            AllStoredModels.Should().ContainSingle().Which.IndexerFlags.Should().Be(flags);
        }
    }
}
