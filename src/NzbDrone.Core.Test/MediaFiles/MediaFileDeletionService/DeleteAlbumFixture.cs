using System.Collections.Generic;
using System.IO;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.Events;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.MediaFileDeletionService
{
    [TestFixture]
    public class DeleteAlbumFixture : CoreTest<Core.MediaFiles.MediaFileDeletionService>
    {
        private Artist _artist;
        private AlbumDeletedEvent _albumDeleted;

        [SetUp]
        public void Setup()
        {
            _artist = Builder<Artist>.CreateNew()
                                     .With(s => s.Path = Path.Combine(@"C:\Test\Music", "Artist Name"))
                                     .Build();

            var album = Builder<Album>.CreateNew()
                                      .With(a => a.Artist = _artist)
                                      .Build();

            _albumDeleted = new AlbumDeletedEvent(album, true, false) { TrackFilesToDelete = new List<TrackFile>() };

            Mocker.GetMock<IConfigService>()
                  .SetupGet(s => s.DeleteEmptyFolders)
                  .Returns(true);
        }

        [Test]
        public void should_recycle_only_the_files_still_on_disk()
        {
            var onDisk = new TrackFile { Path = Path.Combine(_artist.Path, "Album Title", "01 - Track.flac") };
            var gone = new TrackFile { Path = Path.Combine(_artist.Path, "Album Title", "02 - Track.flac") };
            _albumDeleted.TrackFilesToDelete = new List<TrackFile> { gone, onDisk };

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(onDisk.Path))
                  .Returns(true);

            Subject.HandleAsync(_albumDeleted);

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(s => s.DeleteFile(onDisk.Path, It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(s => s.DeleteFile(gone.Path, It.IsAny<string>()), Times.Never());
        }
    }
}
