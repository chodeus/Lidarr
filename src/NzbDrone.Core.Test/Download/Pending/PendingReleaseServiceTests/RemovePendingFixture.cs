using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Crypto;
using NzbDrone.Core.Download.Pending;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Download.Pending.PendingReleaseServiceTests
{
    [TestFixture]
    public class RemovePendingFixture : CoreTest<PendingReleaseService>
    {
        private List<PendingRelease> _pending;
        private Album _album;

        [SetUp]
        public void Setup()
        {
            _pending = new List<PendingRelease>();

            _album = Builder<Album>.CreateNew()
                                       .Build();

            Mocker.GetMock<IPendingReleaseRepository>()
                  .Setup(s => s.All())
                  .Returns(_pending);

            Mocker.GetMock<IArtistService>()
                  .Setup(s => s.GetArtist(It.IsAny<int>()))
                  .Returns(new Artist());

            Mocker.GetMock<IArtistService>()
                  .Setup(s => s.GetArtists(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Artist> { new Artist() });

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetAlbums(It.IsAny<ParsedAlbumInfo>(), It.IsAny<Artist>(), null))
                  .Returns(new List<Album> { _album });
        }

        private void AddPending(int id, string album, params string[] qualifiers)
        {
            _pending.Add(new PendingRelease
            {
                Id = id,
                Title = "Artist.Title-Album.Title.abc-Lidarr",
                ParsedAlbumInfo = new ParsedAlbumInfo { AlbumTitle = album, AlbumQualifiers = qualifiers.ToList() },
                Release = Builder<ReleaseInfo>.CreateNew().Build()
            });
        }

        [Test]
        public void should_remove_same_release()
        {
            AddPending(id: 1, album: "Album");

            var queueId = HashConverter.GetHashInt31(string.Format("pending-{0}-album{1}", 1, _album.Id));

            Subject.RemovePendingQueueItems(queueId);

            AssertRemoved(1);
        }

        [Test]
        public void should_remove_multiple_releases_release()
        {
            AddPending(id: 1, album: "Album 1");
            AddPending(id: 2, album: "Album 2");
            AddPending(id: 3, album: "Album 3");
            AddPending(id: 4, album: "Album 3");

            var queueId = HashConverter.GetHashInt31(string.Format("pending-{0}-album{1}", 3, _album.Id));

            Subject.RemovePendingQueueItems(queueId);

            AssertRemoved(3, 4);
        }

        [Test]
        public void should_not_remove_diffrent_albums()
        {
            AddPending(id: 1, album: "Album 1");
            AddPending(id: 2, album: "Album 1");
            AddPending(id: 3, album: "Album 2");
            AddPending(id: 4, album: "Album 3");

            var queueId = HashConverter.GetHashInt31(string.Format("pending-{0}-album{1}", 1, _album.Id));

            Subject.RemovePendingQueueItems(queueId);

            AssertRemoved(1, 2);
        }

        [TestCase(2, 2, 3)]
        [TestCase(1, 1, 4)]
        public void should_remove_only_the_same_title_mapped_to_the_same_album(int target, params int[] removed)
        {
            var remix = Builder<Album>.CreateNew().With(a => a.Id = _album.Id + 1).Build();

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetAlbums(It.Is<ParsedAlbumInfo>(p => p.AlbumQualifiers.Contains("(Some Remix)")), It.IsAny<Artist>(), null))
                  .Returns(new List<Album> { remix });

            AddPending(1, "Album 1");
            AddPending(2, "Album 1", "(Some Remix)");
            AddPending(3, "Album 1", "(Some Remix)");
            AddPending(4, "Album 1", "(Deluxe Edition)");

            var queueId = HashConverter.GetHashInt31(string.Format("pending-{0}-album{1}", target, target == 2 ? remix.Id : _album.Id));

            Subject.RemovePendingQueueItems(queueId);

            AssertRemoved(removed);
        }

        [Test]
        public void should_remove_the_target_when_a_later_mapping_would_move_it_to_another_album()
        {
            var remix = Builder<Album>.CreateNew().With(a => a.Id = _album.Id + 1).Build();

            Mocker.GetMock<IParsingService>()
                  .SetupSequence(s => s.GetAlbums(It.IsAny<ParsedAlbumInfo>(), It.IsAny<Artist>(), null))
                  .Returns(new List<Album> { _album })
                  .Returns(new List<Album> { remix });

            AddPending(1, "Album 1", "(Some Remix)");

            var queueId = HashConverter.GetHashInt31(string.Format("pending-{0}-album{1}", 1, _album.Id));

            Subject.RemovePendingQueueItems(queueId);

            AssertRemoved(1);
        }

        private void AssertRemoved(params int[] ids)
        {
            Mocker.GetMock<IPendingReleaseRepository>().Verify(c => c.DeleteMany(It.Is<IEnumerable<int>>(s => s.SequenceEqual(ids))));
        }
    }
}
