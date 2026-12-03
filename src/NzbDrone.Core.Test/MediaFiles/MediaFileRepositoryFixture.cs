using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FizzWare.NBuilder;
using FluentAssertions;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class MediaFileRepositoryFixture : DbTest<MediaFileRepository, TrackFile>
    {
        private Artist _artist;
        private Album _album;
        private List<AlbumRelease> _releases;

        [SetUp]
        public void Setup()
        {
            var meta = Builder<ArtistMetadata>.CreateNew()
                .With(a => a.Id = 0)
                .Build();
            Db.Insert(meta);

            _artist = Builder<Artist>.CreateNew()
                .With(a => a.ArtistMetadataId = meta.Id)
                .With(a => a.Id = 0)
                .Build();
            Db.Insert(_artist);

            _album = Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ArtistMetadataId = _artist.ArtistMetadataId)
                .Build();
            Db.Insert(_album);

            _releases = Builder<AlbumRelease>.CreateListOfSize(2)
                .All()
                .With(a => a.Id = 0)
                .With(a => a.AlbumId = _album.Id)
                .TheFirst(1)
                .With(a => a.Monitored = true)
                .TheNext(1)
                .With(a => a.Monitored = false)
                .Build().ToList();
            Db.InsertMany(_releases);

            // seeded paths are rooted like saved rows: PathEqualityComparer throws on a bare name
            var files = Builder<TrackFile>.CreateListOfSize(10)
                .All()
                .With(c => c.Id = 0)
                .With(c => c.Quality = new QualityModel(Quality.MP3_192))
                .With(c => c.Path = $@"C:\Test\Other\{c.Path}.flac".AsOsAgnostic())
                .TheFirst(5)
                .With(c => c.AlbumId = _album.Id)
                .TheFirst(1)
                .With(c => c.Path = @"C:\Test\Path\Artist\somefile1.flac".AsOsAgnostic())
                .TheNext(1)
                .With(c => c.Path = @"C:\Test\Path\Artist\somefile2.flac".AsOsAgnostic())
                .BuildListOfNew();
            Db.InsertMany(files);

            var track = Builder<Track>.CreateListOfSize(10)
                .All()
                .With(a => a.Id = 0)
                .TheFirst(4)
                .With(a => a.AlbumReleaseId = _releases[0].Id)
                .TheFirst(1)
                .With(a => a.TrackFileId = files[0].Id)
                .TheNext(1)
                .With(a => a.TrackFileId = files[1].Id)
                .TheNext(1)
                .With(a => a.TrackFileId = files[2].Id)
                .TheNext(1)
                .With(a => a.TrackFileId = files[3].Id)
                .TheNext(1)
                .With(a => a.TrackFileId = files[4].Id)
                .With(a => a.AlbumReleaseId = _releases[1].Id)
                .TheNext(5)
                .With(a => a.TrackFileId = 0)
                .Build();
            Db.InsertMany(track);
        }

        [Test]
        public void get_files_by_artist()
        {
            VerifyData();
            var artistFiles = Subject.GetFilesByArtist(_artist.Id);
            VerifyEagerLoaded(artistFiles);

            artistFiles.Should().OnlyContain(c => c.Artist.Value.Id == _artist.Id);
        }

        [Test]
        public void get_unmapped_files()
        {
            VerifyData();
            var unmappedfiles = Subject.GetUnmappedFiles();
            VerifyUnmapped(unmappedfiles);

            unmappedfiles.Should().HaveCount(5);
        }

        [Test]
        public void get_files_by_release()
        {
            VerifyData();
            var firstReleaseFiles = Subject.GetFilesByRelease(_releases[0].Id);
            var secondReleaseFiles = Subject.GetFilesByRelease(_releases[1].Id);
            VerifyEagerLoaded(firstReleaseFiles);
            VerifyEagerLoaded(secondReleaseFiles);

            firstReleaseFiles.Should().HaveCount(4);
            secondReleaseFiles.Should().HaveCount(1);
        }

        [TestCase("C:\\Test\\Path")]
        [TestCase("C:\\Test\\Path\\")]
        public void get_files_by_base_path_should_cope_with_trailing_slash(string dir)
        {
            VerifyData();
            var firstReleaseFiles = Subject.GetFilesWithBasePath(dir.AsOsAgnostic());

            firstReleaseFiles.Should().HaveCount(2);
        }

        [TestCase("C:\\Test\\Path")]
        [TestCase("C:\\Test\\Path\\")]
        public void get_files_by_base_path_should_not_get_files_for_partial_path(string dir)
        {
            VerifyData();

            var files = Builder<TrackFile>.CreateListOfSize(2)
                .All()
                .With(c => c.Id = 0)
                .With(c => c.Quality = new QualityModel(Quality.MP3_192))
                .TheFirst(1)
                .With(c => c.Path = @"C:\Test\Path2\Artist\somefile1.flac".AsOsAgnostic())
                .TheNext(1)
                .With(c => c.Path = @"C:\Test\Path2\Artist\somefile2.flac".AsOsAgnostic())
                .BuildListOfNew();
            Db.InsertMany(files);

            var firstReleaseFiles = Subject.GetFilesWithBasePath(dir.AsOsAgnostic());
            firstReleaseFiles.Should().HaveCount(2);
        }

        [Test]
        public void get_file_by_path()
        {
            VerifyData();
            var file = Subject.GetFileWithPath(@"C:\Test\Path\Artist\somefile2.flac".AsOsAgnostic());

            file.Should().NotBeNull();
            file.Tracks.IsLoaded.Should().BeTrue();
            file.Tracks.Value.Should().NotBeNull();
            file.Tracks.Value.Should().NotBeEmpty();
            file.Album.IsLoaded.Should().BeTrue();
            file.Album.Value.Should().NotBeNull();
            file.Artist.IsLoaded.Should().BeTrue();
            file.Artist.Value.Should().NotBeNull();
        }

        [Test]
        public void get_files_by_paths_should_return_the_saved_file_at_each_known_path()
        {
            var saved = new TrackFile
            {
                Path = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic(),
                SceneName = "Artist - Album (2020) [FLAC] [WEB]",
                Quality = new QualityModel(Quality.FLAC)
            };
            Db.Insert(saved);

            var files = Subject.GetFilesByPaths(new List<string> { saved.Path, @"C:\Test\Music\Artist\Album\02 - Track.flac".AsOsAgnostic() });

            files.Should().ContainSingle();
            files.Single().Path.Should().Be(saved.Path);
            files.Single().SceneName.Should().Be("Artist - Album (2020) [FLAC] [WEB]");
        }

        [Test]
        public void get_files_by_paths_should_return_no_files_for_no_paths()
        {
            Subject.GetFilesByPaths(new List<string>()).Should().BeEmpty();
        }

        [Test]
        public void get_files_by_paths_should_read_every_batch()
        {
            var saved = Enumerable.Range(1, 1001)
                .Select(i => new TrackFile { Path = $@"C:\Test\Music\Artist\Album\{i:D4} - Track.flac".AsOsAgnostic(), Quality = new QualityModel(Quality.FLAC) })
                .ToList();
            Db.InsertMany(saved);

            var files = Subject.GetFilesByPaths(saved.Select(x => x.Path).ToList());

            files.Select(x => x.Path).Should().BeEquivalentTo(saved.Select(x => x.Path));
        }

        [Test]
        public void get_files_by_paths_should_return_each_file_once_when_its_path_repeats_in_another_batch()
        {
            var saved = Enumerable.Range(1, 501)
                .Select(i => new TrackFile { Path = $@"C:\Test\Music\Artist\Album\{i:D4} - Track.flac".AsOsAgnostic(), Quality = new QualityModel(Quality.FLAC) })
                .ToList();
            Db.InsertMany(saved);

            var files = Subject.GetFilesByPaths(saved.Select(x => x.Path).Append(saved[0].Path).ToList());

            files.Should().HaveCount(501);
            files.Select(x => x.Path).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void get_file_with_path_list_should_return_a_saved_file_with_its_tracks()
        {
            VerifyData();

            var files = Subject.GetFileWithPath(new List<string> { @"C:\Test\Path\Artist\somefile1.flac".AsOsAgnostic() });

            files.Should().ContainSingle();
            files.Single().Path.Should().Be(@"C:\Test\Path\Artist\somefile1.flac".AsOsAgnostic());
            files.Single().Tracks.IsLoaded.Should().BeTrue();
            files.Single().Tracks.Value.Should().ContainSingle();
        }

        [Test]
        public void get_file_with_path_list_should_read_only_the_requested_paths()
        {
            PosixOnly();

            var path = @"C:\Test\Music\Artíst\Álbum\01 - Tráck.flac".AsOsAgnostic();
            GivenSavedFile(path.Normalize(NormalizationForm.FormD));

            var target = new MemoryTarget { Layout = "${message}" };
            var rule = new LoggingRule("SqlBuilderExtensions", LogLevel.Trace, target);
            LogManager.Configuration.LoggingRules.Add(rule);
            LogManager.ReconfigExistingLoggers();

            try
            {
                Subject.GetFileWithPath(new List<string> { path.Normalize(NormalizationForm.FormC) }).Should().ContainSingle();
            }
            finally
            {
                LogManager.Configuration.LoggingRules.Remove(rule);
                LogManager.ReconfigExistingLoggers();
            }

            target.Logs.Should().ContainSingle().Which.Should().Contain("WHERE");
        }

        [Test]
        public void get_file_with_path_list_should_return_a_saved_file_without_tracks()
        {
            var saved = GivenSavedFile(@"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic());

            var files = Subject.GetFileWithPath(new List<string> { saved.Path });

            files.Should().ContainSingle();
            files.Single().Tracks.IsLoaded.Should().BeTrue();
            files.Single().Tracks.Value.Should().BeEmpty();
        }

        [Test]
        public void get_file_with_path_list_should_read_every_batch()
        {
            var saved = Enumerable.Range(1, 1001)
                .Select(i => new TrackFile { Path = $@"C:\Test\Music\Artist\Album\{i:D4} - Track.flac".AsOsAgnostic(), Quality = new QualityModel(Quality.FLAC) })
                .ToList();
            Db.InsertMany(saved);

            var files = Subject.GetFileWithPath(saved.Select(x => x.Path).ToList());

            files.Select(x => x.Path).Should().BeEquivalentTo(saved.Select(x => x.Path));
        }

        [TestCase(NormalizationForm.FormC, NormalizationForm.FormD)]
        [TestCase(NormalizationForm.FormD, NormalizationForm.FormC)]
        public void get_file_with_path_list_should_match_a_saved_path_in_another_unicode_form(NormalizationForm savedForm, NormalizationForm diskForm)
        {
            var path = @"C:\Test\Music\Artíst\Álbum\01 - Tráck.flac".AsOsAgnostic();
            path.Normalize(savedForm).Should().NotBe(path.Normalize(diskForm));
            var saved = GivenSavedFile(path.Normalize(savedForm));

            var files = Subject.GetFileWithPath(new List<string> { path.Normalize(diskForm) });

            files.Should().ContainSingle().Which.Path.Should().Be(saved.Path);
        }

        [Test]
        public void get_file_with_path_list_should_match_a_saved_path_that_mixes_unicode_forms()
        {
            var path = @"C:\Test\Music\Artíst\Álbum\01 - Tráck.flac".AsOsAgnostic();
            var mixed = Path.Combine(Path.GetDirectoryName(path).Normalize(NormalizationForm.FormC), Path.GetFileName(path).Normalize(NormalizationForm.FormD));
            var disk = path.Normalize(NormalizationForm.FormD);
            mixed.Should().NotBe(disk).And.NotBe(path.Normalize(NormalizationForm.FormC));
            var saved = GivenSavedFile(mixed);

            var files = Subject.GetFileWithPath(new List<string> { disk });

            files.Should().ContainSingle().Which.Path.Should().Be(saved.Path);
        }

        [Test]
        public void get_file_with_path_list_should_match_a_saved_path_that_is_not_clean()
        {
            var saved = GivenSavedFile(@"C:\Test\Music\Artist\\Album\01 - Track.flac".AsOsAgnostic());

            var files = Subject.GetFileWithPath(new List<string> { @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic() });

            files.Should().ContainSingle().Which.Path.Should().Be(saved.Path);
        }

        [Test]
        public void get_file_with_path_list_should_not_match_a_path_that_differs_only_in_case()
        {
            PosixOnly();

            GivenSavedFile(@"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic());

            Subject.GetFileWithPath(new List<string> { @"C:\Test\Music\Artist\ALBUM\01 - Track.flac".AsOsAgnostic() }).Should().BeEmpty();
        }

        [Test]
        public void get_file_with_path_list_should_match_a_path_that_differs_only_in_case_on_windows()
        {
            WindowsOnly();

            var saved = GivenSavedFile(@"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic());

            var files = Subject.GetFileWithPath(new List<string> { @"C:\Test\Music\Artist\ALBUM\01 - Track.flac".AsOsAgnostic() });

            files.Should().ContainSingle().Which.Path.Should().Be(saved.Path);
        }

        [Test]
        public void get_files_by_artist_should_only_return_tracks_for_monitored_releases()
        {
            VerifyData();
            var artistFiles = Subject.GetFilesByArtist(_artist.Id);
            VerifyEagerLoaded(artistFiles);

            artistFiles.Should().HaveCount(4);
        }

        [Test]
        public void get_files_by_album()
        {
            VerifyData();
            var files = Subject.GetFilesByAlbum(_album.Id);
            VerifyEagerLoaded(files);

            files.Should().OnlyContain(c => c.AlbumId == _album.Id);
        }

        [Test]
        public void get_files_by_album_should_only_return_tracks_for_monitored_releases()
        {
            VerifyData();
            var files = Subject.GetFilesByAlbum(_album.Id);
            VerifyEagerLoaded(files);

            files.Should().HaveCount(4);
        }

        private TrackFile GivenSavedFile(string path)
        {
            var file = new TrackFile { Path = path, Quality = new QualityModel(Quality.FLAC) };
            Db.Insert(file);

            return file;
        }

        private void VerifyData()
        {
            Db.All<Artist>().Should().HaveCount(1);
            Db.All<Album>().Should().HaveCount(1);
            Db.All<Track>().Should().HaveCount(10);
            Db.All<TrackFile>().Should().HaveCount(10);
        }

        private void VerifyEagerLoaded(List<TrackFile> files)
        {
            foreach (var file in files)
            {
                file.Tracks.IsLoaded.Should().BeTrue();
                file.Tracks.Value.Should().NotBeNull();
                file.Tracks.Value.Should().NotBeEmpty();
                file.Album.IsLoaded.Should().BeTrue();
                file.Album.Value.Should().NotBeNull();
                file.Artist.IsLoaded.Should().BeTrue();
                file.Artist.Value.Should().NotBeNull();
                file.Artist.Value.Metadata.IsLoaded.Should().BeTrue();
                file.Artist.Value.Metadata.Value.Should().NotBeNull();
            }
        }

        private void VerifyUnmapped(List<TrackFile> files)
        {
            foreach (var file in files)
            {
                file.Tracks.IsLoaded.Should().BeFalse();
                file.Tracks.Value.Should().NotBeNull();
                file.Tracks.Value.Should().BeEmpty();
                file.Album.IsLoaded.Should().BeFalse();
                file.Album.Value.Should().BeNull();
                file.Artist.IsLoaded.Should().BeFalse();
                file.Artist.Value.Should().BeNull();
            }
        }

        [Test]
        public void delete_files_by_album_should_work_if_join_fails()
        {
            Db.Delete(_album);
            Subject.DeleteFilesByAlbum(_album.Id);

            Db.All<TrackFile>().Where(x => x.AlbumId == _album.Id).Should().HaveCount(0);
        }
    }
}
