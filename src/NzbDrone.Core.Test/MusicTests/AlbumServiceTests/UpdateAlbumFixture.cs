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

            _oldRelease = GivenRelease("old", true, 2, 1, new DateTime(1983, 1, 20, 0, 0, 0, DateTimeKind.Utc));
            _newRelease = GivenRelease("new", false, 3, 2, new DateTime(1983, 3, 1, 0, 0, 0, DateTimeKind.Utc));

            // Runs where the event aggregator would run the handlers: before UpdateAlbum returns
            Mocker.GetMock<IEventAggregator>()
                .Setup(x => x.PublishEvent(It.IsAny<AlbumEditedEvent>()))
                .Callback<AlbumEditedEvent>(e =>
                {
                    _statsAtEvent = Mocker.Resolve<ArtistStatisticsRepository>().ArtistStatistics(_artist.Id);
                    Mocker.Resolve<AlbumEditedService>().Handle(e);
                });
        }

        private AlbumRelease GivenRelease(string name, bool monitored, int trackCount, int trackFileId, DateTime releaseDate)
        {
            var release = Builder<AlbumRelease>.CreateNew()
                .With(r => r.AlbumId = _album.Id)
                .With(r => r.ForeignReleaseId = name)
                .With(r => r.Monitored = monitored)
                .With(r => r.ReleaseDate = releaseDate)
                .With(r => r.OldForeignReleaseIds = new List<string> { $"{name}-before" })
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

        private Album GivenEdit(params int[] monitoredIds)
        {
            var album = Subject.GetAlbum(_album.Id);
            album.Artist = _artist;

            // As the edit dialog sends them: no release dates or old release ids
            album.AlbumReleases = new[] { _newRelease.Id, _oldRelease.Id }.Union(monitoredIds)
                .Select(id => new AlbumRelease { Id = id, AlbumId = _album.Id, Monitored = monitoredIds.Contains(id) })
                .ToList();

            return album;
        }

        private void VerifyStoredReleases(AlbumRelease monitored)
        {
            var stored = Mocker.Resolve<ReleaseRepository>().FindByAlbum(_album.Id);

            stored.Where(r => r.Monitored).Select(r => r.Id).Should().Equal(monitored.Id);
            stored.Single(r => r.Id == _oldRelease.Id).ReleaseDate.Should().Be(new DateTime(1983, 1, 20, 0, 0, 0, DateTimeKind.Utc));
            stored.Single(r => r.Id == _oldRelease.Id).OldForeignReleaseIds.Should().Equal("old-before");
            stored.Single(r => r.Id == _newRelease.Id).ReleaseDate.Should().Be(new DateTime(1983, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            stored.Single(r => r.Id == _newRelease.Id).OldForeignReleaseIds.Should().Equal("new-before");
        }

        private void VerifyFilesStayLinked()
        {
            var tracks = Mocker.Resolve<TrackRepository>().All().ToList();
            tracks.Where(t => t.AlbumReleaseId == _oldRelease.Id).Should().OnlyContain(t => t.TrackFileId == 1);
            tracks.Where(t => t.AlbumReleaseId == _newRelease.Id).Should().OnlyContain(t => t.TrackFileId == 2);

            Mocker.GetMock<IManageCommandQueue>()
                .Verify(x => x.Push(It.IsAny<RescanFoldersCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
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

        [Test]
        public void an_edit_from_the_dialog_should_keep_the_release_dates_and_old_release_ids()
        {
            var album = GivenEdit(_oldRelease.Id);
            album.Title = "Edited";

            Subject.UpdateAlbum(album);

            VerifyStoredReleases(_oldRelease);
            VerifyFilesStayLinked();
        }

        [Test]
        public void switching_the_monitored_release_from_the_dialog_should_keep_the_release_dates_and_old_release_ids()
        {
            Subject.UpdateAlbum(GivenEdit(_newRelease.Id));

            VerifyStoredReleases(_newRelease);
            _statsAtEvent.Single().TotalTrackCount.Should().Be(3);
        }

        [TestCase(0)]
        [TestCase(2)]
        public void an_edit_without_exactly_one_monitored_release_should_keep_the_stored_one(int monitoredCount)
        {
            Subject.UpdateAlbum(GivenEdit(new[] { _newRelease.Id, _oldRelease.Id }.Take(monitoredCount).ToArray()));

            VerifyStoredReleases(_oldRelease);
            VerifyFilesStayLinked();
        }

        [Test]
        public void an_edit_naming_another_albums_release_should_change_neither_album()
        {
            var otherRelease = Builder<AlbumRelease>.CreateNew()
                .With(r => r.AlbumId = _album.Id + 1)
                .With(r => r.ForeignReleaseId = "other")
                .With(r => r.Monitored = true)
                .BuildNew();
            Db.Insert(otherRelease);

            Subject.UpdateAlbum(GivenEdit(otherRelease.Id));

            VerifyStoredReleases(_oldRelease);
            VerifyFilesStayLinked();
            Mocker.Resolve<ReleaseRepository>().Get(otherRelease.Id).AlbumId.Should().Be(_album.Id + 1);
        }
    }
}
