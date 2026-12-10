using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;
using NzbDrone.Test.Common.AutoMoq;

namespace NzbDrone.Core.Test.MediaFiles.DiskScanServiceTests
{
    [TestFixture]
    public class DeleteEmptyFoldersFixture : CoreTest<DiskScanService>
    {
        private string _rootFolder;
        private Artist _artist;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IDiskProvider>(Mocker.Resolve<IDiskProvider>(FileSystemType.Actual));
            Mocker.SetConstant<IDeleteMediaFiles>(Mocker.Resolve<Core.MediaFiles.MediaFileDeletionService>());

            _rootFolder = Path.Combine(TempFolder, "Music");
            _artist = new Artist { Id = 1, Path = Path.Combine(_rootFolder, "Artist Name") };

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.DeleteEmptyFolders)
                .Returns(true);

            Mocker.GetMock<IRootFolderService>()
                .Setup(s => s.GetBestRootFolder(It.IsAny<string>()))
                .Returns(new RootFolder { Path = _rootFolder });

            // Artist lists the scan reads beyond those set up below come back empty, not null
            Mocker.GetMock<IArtistService>().SetReturnsDefault(new List<Artist>());

            Mocker.GetMock<IArtistService>()
                .Setup(s => s.GetArtists(It.IsAny<List<int>>()))
                .Returns(new List<Artist> { _artist });

            Mocker.GetMock<IArtistService>()
                .Setup(s => s.AllArtistPaths())
                .Returns(new Dictionary<int, string> { { _artist.Id, _artist.Path } });

            Mocker.GetMock<IMakeImportDecision>()
                .Setup(v => v.GetImportDecisions(It.IsAny<List<IFileInfo>>(), It.IsAny<IdentificationOverrides>(), It.IsAny<ImportDecisionMakerInfo>(), It.IsAny<ImportDecisionMakerConfig>()))
                .Returns(new List<ImportDecision<LocalTrack>>());

            Mocker.GetMock<IMediaFileService>()
                .Setup(v => v.GetFilesWithBasePath(It.IsAny<string>()))
                .Returns(new List<TrackFile>());
        }

        private static string GivenFolder(params string[] parts)
        {
            var path = Path.Combine(parts);
            Directory.CreateDirectory(path);

            return path;
        }

        private static void GivenFile(params string[] parts)
        {
            var path = Path.Combine(parts);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "audio");
        }

        private void ScanArtist()
        {
            Subject.Scan(new List<string> { _artist.Path }, artistIds: new List<int> { _artist.Id });
        }

        [Test]
        public void should_remove_an_empty_album_folder_when_scanning_its_artist()
        {
            GivenFolder(_artist.Path, "Album A");
            GivenFile(_artist.Path, "Album B", "01 - Track.flac");

            ScanArtist();

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeFalse();
            Directory.Exists(Path.Combine(_artist.Path, "Album B")).Should().BeTrue();
        }

        [Test]
        public void should_keep_an_empty_album_folder_when_delete_empty_folders_is_off()
        {
            GivenFolder(_artist.Path, "Album A");
            GivenFile(_artist.Path, "Album B", "01 - Track.flac");

            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.DeleteEmptyFolders)
                .Returns(false);

            ScanArtist();

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeTrue();
        }

        [Test]
        public void should_remove_empty_album_folders_only_for_artists_in_a_scanned_root_folder()
        {
            var otherRootArtist = Path.Combine(TempFolder, "Other Music", "Other Artist");

            GivenFolder(_artist.Path, "Album A");
            GivenFile(_artist.Path, "Album B", "01 - Track.flac");
            GivenFolder(otherRootArtist, "Album C");
            GivenFile(otherRootArtist, "Album D", "01 - Track.flac");

            Mocker.GetMock<IArtistService>()
                .Setup(s => s.AllArtistPaths())
                .Returns(new Dictionary<int, string> { { 1, _artist.Path }, { 2, otherRootArtist } });

            Subject.Scan(new List<string> { _rootFolder });

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeFalse();
            Directory.Exists(Path.Combine(otherRootArtist, "Album C")).Should().BeTrue();
        }

        [Test]
        public void should_remove_an_artist_folder_left_with_only_empty_album_folders()
        {
            var otherArtist = Path.Combine(_rootFolder, "Other Artist");

            GivenFolder(_artist.Path, "Album A", "CD 1");
            GivenFolder(_artist.Path, "Album B");
            GivenFile(otherArtist, "Album C", "01 - Track.flac");

            Subject.Scan(new List<string> { _rootFolder });

            Directory.Exists(_artist.Path).Should().BeFalse();
            Directory.Exists(Path.Combine(otherArtist, "Album C")).Should().BeTrue();
        }

        [Test]
        public void should_not_walk_into_or_remove_a_linked_folder()
        {
            PosixOnly();

            var outside = GivenFolder(TempFolder, "Elsewhere", "Placeholder");
            GivenFile(_artist.Path, "Album B", "01 - Track.flac");
            Directory.CreateSymbolicLink(Path.Combine(_artist.Path, "Linked"), Path.GetDirectoryName(outside));

            ScanArtist();

            Directory.Exists(outside).Should().BeTrue();
            Directory.Exists(Path.Combine(_artist.Path, "Linked")).Should().BeTrue();
        }

        [Test]
        public void should_remove_the_empty_album_folders_beside_a_folder_it_cannot_read()
        {
            PosixOnly();

            var locked = GivenFolder(_artist.Path, "Locked");
            GivenFolder(locked, "Inside");
            GivenFolder(_artist.Path, "Album A");
            GivenFile(_artist.Path, "Album B", "01 - Track.flac");
            File.SetUnixFileMode(locked, UnixFileMode.None);

            try
            {
                ScanArtist();
            }
            finally
            {
                File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Directory.Exists(Path.Combine(_artist.Path, "Album A")).Should().BeFalse();
            Directory.Exists(locked).Should().BeTrue();
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
