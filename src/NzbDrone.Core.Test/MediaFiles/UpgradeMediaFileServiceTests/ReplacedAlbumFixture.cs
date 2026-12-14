using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.UpgradeMediaFileServiceTests
{
    [TestFixture]
    public class ReplacedAlbumFixture : DbTest<UpgradeMediaFileService, TrackFile>
    {
        private TrackFile _oldFile;
        private LocalTrack _localTrack;
        private HashSet<string> _recycled;
        private List<TrackFileDeletedEvent> _deletedEvents;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IMediaFileRepository>(Mocker.Resolve<MediaFileRepository>());
            Mocker.SetConstant<IMediaFileService>(Mocker.Resolve<MediaFileService>());

            _oldFile = Builder<TrackFile>.CreateNew()
                .With(f => f.Id = 0)
                .With(f => f.AlbumId = 1)
                .With(f => f.Quality = new QualityModel(Quality.MP3_320))
                .With(f => f.Path = @"C:\Music\Artist\Album\01 - Track.mp3".AsOsAgnostic())
                .BuildNew();
            Db.Insert(_oldFile);

            // Loaded the way the upgrade specifications leave it on the identified track
            _localTrack = new LocalTrack
            {
                Artist = new Artist { Path = @"C:\Music\Artist".AsOsAgnostic() },
                Tracks = new List<Track>
                {
                    new Track { TrackFileId = _oldFile.Id, TrackFile = new LazyLoaded<TrackFile>(_oldFile) }
                }
            };

            _recycled = new HashSet<string>();
            _deletedEvents = new List<TrackFileDeletedEvent>();

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FolderExists(It.IsAny<string>()))
                .Returns(true);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetParentFolder(It.IsAny<string>()))
                .Returns<string>(p => Path.GetDirectoryName(p));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(It.IsAny<string>()))
                .Returns<string>(p => !_recycled.Contains(p));

            Mocker.GetMock<IRecycleBinProvider>()
                .Setup(r => r.DeleteFile(It.IsAny<string>(), It.IsAny<string>()))
                .Callback<string, string>((p, _) => _recycled.Add(p));

            Mocker.GetMock<IEventAggregator>()
                .Setup(e => e.PublishEvent(It.IsAny<TrackFileDeletedEvent>()))
                .Callback<TrackFileDeletedEvent>(_deletedEvents.Add);
        }

        private void GivenTheImportReplacedTheAlbum()
        {
            Mocker.Resolve<IRecycleBinProvider>().DeleteFile(_oldFile.Path, "Album");
            Mocker.Resolve<IMediaFileService>().Delete(_oldFile, DeleteMediaFileReason.Upgrade);
        }

        [Test]
        public void should_not_delete_again_a_file_the_import_already_removed()
        {
            GivenTheImportReplacedTheAlbum();

            var result = Subject.UpgradeTrackFile(new TrackFile(), _localTrack);

            result.OldFiles.Select(f => f.Id).Should().Equal(_oldFile.Id);
            _deletedEvents.Should().ContainSingle();
            Mocker.GetMock<IRecycleBinProvider>().Verify(r => r.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Once());
            ExceptionVerification.ExpectedWarns(0);
        }

        [Test]
        public void should_delete_a_file_that_is_still_stored()
        {
            var result = Subject.UpgradeTrackFile(new TrackFile(), _localTrack);

            result.OldFiles.Select(f => f.Id).Should().Equal(_oldFile.Id);
            _deletedEvents.Should().ContainSingle().Which.Reason.Should().Be(DeleteMediaFileReason.Upgrade);
            _recycled.Should().Equal(_oldFile.Path);
            AllStoredModels.Should().BeEmpty();
            ExceptionVerification.ExpectedWarns(0);
        }
    }
}
