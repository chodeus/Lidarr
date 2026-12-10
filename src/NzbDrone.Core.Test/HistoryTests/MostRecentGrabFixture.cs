using System;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.History;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.HistoryTests
{
    [TestFixture]
    public class MostRecentGrabFixture : DbTest<EntityHistoryService, EntityHistory>
    {
        private Artist _artist;
        private Album _album;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IHistoryRepository>(Mocker.Resolve<EntityHistoryRepository>());

            _artist = Db.Insert(Builder<Artist>.CreateNew().BuildNew());
            _album = Db.Insert(Builder<Album>.CreateNew().With(a => a.ArtistMetadataId = _artist.ArtistMetadataId).BuildNew());

            GivenHistory("dl-1", EntityHistoryEventType.Grabbed, "Artist - Album [FLAC] [CD]", -4);
            GivenHistory("dl-1", EntityHistoryEventType.Grabbed, "Artist - Album [FLAC] [WEB]", -2);
            GivenHistory("dl-1", EntityHistoryEventType.Grabbed, "Artist - Album [MP3] [CD]", -3);
            GivenHistory("dl-1", EntityHistoryEventType.TrackFileImported, "01 - Track", -1);
            GivenHistory("dl-2", EntityHistoryEventType.Grabbed, "Artist - Other Album [FLAC]", 0);
            GivenHistory(null, EntityHistoryEventType.Grabbed, "Artist - Grab Without Download Id [FLAC]", 1);
            GivenHistory("", EntityHistoryEventType.Grabbed, "Artist - Grab With Empty Download Id [FLAC]", 1);
        }

        private void GivenHistory(string downloadId, EntityHistoryEventType eventType, string sourceTitle, int days)
        {
            Storage.Insert(Builder<EntityHistory>.CreateNew()
                .With(h => h.ArtistId = _artist.Id)
                .With(h => h.AlbumId = _album.Id)
                .With(h => h.DownloadId = downloadId)
                .With(h => h.EventType = eventType)
                .With(h => h.SourceTitle = sourceTitle)
                .With(h => h.Date = DateTime.UtcNow.AddDays(days))
                .With(h => h.Quality = new QualityModel(Quality.FLAC))
                .BuildNew());
        }

        [Test]
        public void should_return_the_latest_grab_of_the_download()
        {
            Subject.MostRecentGrab("dl-1").SourceTitle.Should().Be("Artist - Album [FLAC] [WEB]");
        }

        [Test]
        public void should_return_null_when_the_download_has_no_grab()
        {
            Subject.MostRecentGrab("dl-3").Should().BeNull();
        }

        [TestCase(null)]
        [TestCase("")]
        public void should_return_null_without_a_download_id(string downloadId)
        {
            Subject.MostRecentGrab(downloadId).Should().BeNull();
        }
    }
}
