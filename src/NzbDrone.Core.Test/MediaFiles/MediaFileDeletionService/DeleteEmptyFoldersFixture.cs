using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common.AutoMoq;

namespace NzbDrone.Core.Test.MediaFiles.MediaFileDeletionService
{
    [TestFixture]
    public class DeleteEmptyFoldersFixture : CoreTest<Core.MediaFiles.MediaFileDeletionService>
    {
        private Artist _artist;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IDiskProvider>(Mocker.Resolve<IDiskProvider>(FileSystemType.Actual));
            Mocker.SetConstant<IRecycleBinProvider>(Mocker.Resolve<RecycleBinProvider>());

            _artist = new Artist { Path = Path.Combine(TempFolder, "Music", "Artist Name") };

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.DeleteEmptyFolders)
                  .Returns(true);
        }

        private string GivenFile(params string[] parts)
        {
            var path = Path.Combine(new[] { _artist.Path }.Concat(parts).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "audio");

            return path;
        }

        private void GivenDeleteEmptyFoldersOff()
        {
            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.DeleteEmptyFolders)
                  .Returns(false);
        }

        private void DeleteTrackFile(string path, DeleteMediaFileReason reason)
        {
            if (reason != DeleteMediaFileReason.MissingFromDisk)
            {
                File.Delete(path);
            }

            Subject.Handle(new TrackFileDeletedEvent(new TrackFile { Path = path, Artist = _artist }, reason));
        }

        private void DeleteAlbum(params string[] paths)
        {
            var album = new Album { Artist = _artist };
            var files = paths.Select(p => new TrackFile { Path = p }).ToList();

            Subject.HandleAsync(new AlbumDeletedEvent(album, true, false) { TrackFilesToDelete = files });
        }

        [Test]
        public void should_remove_the_album_folder_its_last_track_file_left()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            GivenFile("Album B", "01 - Track.flac");

            DeleteTrackFile(track, DeleteMediaFileReason.Manual);

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeFalse();
            Directory.Exists(Path.Combine(_artist.Path, "Album B")).Should().BeTrue();
        }

        [Test]
        public void should_remove_the_old_album_folder_when_an_upgrade_deletes_its_last_track_file()
        {
            var oldTrack = GivenFile("Album (2019)", "01 - Track.flac");
            GivenFile("Other Album", "01 - Track.flac");

            DeleteTrackFile(oldTrack, DeleteMediaFileReason.Upgrade);

            Directory.Exists(Path.Combine(_artist.Path, "Album (2019)")).Should().BeFalse();
            Directory.Exists(Path.Combine(_artist.Path, "Other Album")).Should().BeTrue();
        }

        [Test]
        public void should_remove_the_artist_folder_when_its_last_album_folder_empties()
        {
            var track = GivenFile("Album A", "01 - Track.flac");

            DeleteTrackFile(track, DeleteMediaFileReason.Manual);

            Directory.Exists(_artist.Path).Should().BeFalse();
        }

        [Test]
        public void should_keep_an_album_folder_that_still_holds_a_file()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            GivenFile("Album A", "cover.jpg");

            DeleteTrackFile(track, DeleteMediaFileReason.Manual);

            File.Exists(Path.Combine(_artist.Path, "Album A", "cover.jpg")).Should().BeTrue();
        }

        [Test]
        public void should_keep_an_emptied_album_folder_when_delete_empty_folders_is_off()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            GivenFile("Album B", "01 - Track.flac");
            GivenDeleteEmptyFoldersOff();

            DeleteTrackFile(track, DeleteMediaFileReason.Manual);

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeTrue();
        }

        [Test]
        public void should_leave_folders_alone_for_a_track_file_missing_from_disk()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            GivenFile("Album B", "01 - Track.flac");
            File.Delete(track);

            DeleteTrackFile(track, DeleteMediaFileReason.MissingFromDisk);

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeTrue();
        }

        [Test]
        public void should_leave_other_empty_folders_alone_when_a_track_file_stays_on_disk()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            Directory.CreateDirectory(Path.Combine(_artist.Path, "Album C"));

            Subject.Handle(new TrackFileDeletedEvent(new TrackFile { Path = track, Artist = _artist }, DeleteMediaFileReason.Manual));

            File.Exists(track).Should().BeTrue();
            Directory.Exists(Path.Combine(_artist.Path, "Album C")).Should().BeTrue();
        }

        [Test]
        public void should_skip_an_artist_folder_that_is_not_on_disk()
        {
            var track = Path.Combine(_artist.Path, "Album A", "01 - Track.flac");

            Subject.Handle(new TrackFileDeletedEvent(new TrackFile { Path = track, Artist = _artist }, DeleteMediaFileReason.Manual));

            Directory.Exists(_artist.Path).Should().BeFalse();
        }

        [Test]
        public void should_remove_a_deleted_albums_folder_and_its_disc_folders()
        {
            var disc1 = GivenFile("Album A", "CD1", "01 - Track.flac");
            var disc2 = GivenFile("Album A", "CD2", "01 - Track.flac");
            GivenFile("Album B", "01 - Track.flac");

            DeleteAlbum(disc1, disc2);

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeFalse();
            Directory.Exists(Path.Combine(_artist.Path, "Album B")).Should().BeTrue();
        }

        [Test]
        public void should_keep_a_deleted_albums_folder_when_delete_empty_folders_is_off()
        {
            var track = GivenFile("Album A", "01 - Track.flac");
            GivenFile("Album B", "01 - Track.flac");
            GivenDeleteEmptyFoldersOff();

            DeleteAlbum(track);

            File.Exists(track).Should().BeFalse();
            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeTrue();
        }

        [Test]
        public void should_skip_a_deleted_albums_artist_folder_that_is_not_on_disk()
        {
            DeleteAlbum(Path.Combine(_artist.Path, "Album A", "01 - Track.flac"));

            Directory.Exists(_artist.Path).Should().BeFalse();
        }

        [Test]
        public void should_keep_the_artist_folder_when_a_deleted_albums_folder_is_already_gone()
        {
            GivenFile("Album B", "01 - Track.flac");

            DeleteAlbum(Path.Combine(_artist.Path, "Album A", "01 - Track.flac"));

            Directory.Exists(Path.Combine(_artist.Path, "Album B")).Should().BeTrue();
        }
    }
}
