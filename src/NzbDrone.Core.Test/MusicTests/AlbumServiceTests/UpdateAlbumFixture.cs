using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.ArtistStats;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.Events;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MusicTests.AlbumServiceTests
{
    [TestFixture]
    public class UpdateAlbumFixture : DbTest<AlbumService, Album>
    {
        private Artist _artist;
        private Album _album;
        private AlbumRelease _oldRelease;
        private AlbumRelease _newRelease;
        private List<AlbumStatistics> _statsAtEvent;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumRepository>(Mocker.Resolve<AlbumRepository>());
            Mocker.SetConstant<IReleaseRepository>(Mocker.Resolve<ReleaseRepository>());
            Mocker.SetConstant<ITrackRepository>(Mocker.Resolve<TrackRepository>());
            Mocker.SetConstant<IReleaseService>(Mocker.Resolve<ReleaseService>());
            Mocker.SetConstant<ITrackService>(Mocker.Resolve<TrackService>());

            _artist = Builder<Artist>.CreateNew()
                .With(a => a.ArtistMetadataId = 10)
                .With(a => a.Path = "/music/Artist")
                .BuildNew();
            Db.Insert(_artist);

            _album = Builder<Album>.CreateNew()
                .With(a => a.ArtistMetadataId = 10)
                .With(a => a.ReleaseDate = DateTime.Today.AddDays(-5))
                .BuildNew();
            Db.Insert(_album);

            _oldRelease = GivenRelease("old", true, 2, 1);
            _newRelease = GivenRelease("new", false, 3, 2);

            // Runs where the event aggregator would run the handlers: before UpdateAlbum returns
            Mocker.GetMock<IEventAggregator>()
                .Setup(x => x.PublishEvent(It.IsAny<AlbumEditedEvent>()))
                .Callback<AlbumEditedEvent>(e =>
                {
                    _statsAtEvent = Mocker.Resolve<ArtistStatisticsRepository>().ArtistStatistics(_artist.Id);
                    Mocker.Resolve<AlbumEditedService>().Handle(e);
                });
        }

        private AlbumRelease GivenRelease(string name, bool monitored, int trackCount, int trackFileId)
        {
            var release = Builder<AlbumRelease>.CreateNew()
                .With(r => r.AlbumId = _album.Id)
                .With(r => r.ForeignReleaseId = name)
                .With(r => r.Monitored = monitored)
                .BuildNew();
            Db.Insert(release);

            var tracks = Builder<Track>.CreateListOfSize(trackCount)
                .All()
                .With(t => t.Id = 0)
                .With(t => t.AlbumReleaseId = release.Id)
                .With(t => t.ArtistMetadataId = 10)
                .With(t => t.TrackFileId = trackFileId)
                .With(t => t.ForeignTrackId = $"{name}-{Guid.NewGuid()}")
                .BuildListOfNew();
            Db.InsertMany(tracks);

            return release;
        }

        [Test]
        public void switching_the_monitored_release_should_count_the_new_release_and_unlink_the_old_one()
        {
            var album = Subject.GetAlbum(_album.Id);
            album.Artist = _artist;
            album.AlbumReleases.LazyLoad();
            album.AlbumReleases.Value.Single(r => r.Id == _oldRelease.Id).Monitored = false;
            album.AlbumReleases.Value.Single(r => r.Id == _newRelease.Id).Monitored = true;

            Subject.UpdateAlbum(album);

            _statsAtEvent.Single().TotalTrackCount.Should().Be(3);

            var tracks = Mocker.Resolve<TrackRepository>().All().ToList();
            tracks.Where(t => t.AlbumReleaseId == _oldRelease.Id).Should().HaveCount(2).And.OnlyContain(t => t.TrackFileId == 0);
            tracks.Where(t => t.AlbumReleaseId == _newRelease.Id).Should().HaveCount(3).And.OnlyContain(t => t.TrackFileId == 2);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(x => x.Push(It.Is<RescanFoldersCommand>(c => c.Folders.Single() == _artist.Path), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void an_edit_that_keeps_the_monitored_release_should_leave_the_files_linked()
        {
            var album = Subject.GetAlbum(_album.Id);
            album.Artist = _artist;
            album.AlbumReleases.LazyLoad();
            album.Title = "Edited";

            Subject.UpdateAlbum(album);

            _statsAtEvent.Single().TotalTrackCount.Should().Be(2);

            var tracks = Mocker.Resolve<TrackRepository>().All().ToList();
            tracks.Where(t => t.AlbumReleaseId == _oldRelease.Id).Should().HaveCount(2).And.OnlyContain(t => t.TrackFileId == 1);
            tracks.Where(t => t.AlbumReleaseId == _newRelease.Id).Should().HaveCount(3).And.OnlyContain(t => t.TrackFileId == 2);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(x => x.Push(It.IsAny<RescanFoldersCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }
    }
}
