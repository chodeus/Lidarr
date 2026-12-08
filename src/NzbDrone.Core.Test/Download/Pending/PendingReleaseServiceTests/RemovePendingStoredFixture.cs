using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Crypto;
using NzbDrone.Core.Download.Pending;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Download.Pending.PendingReleaseServiceTests
{
    // Real repository: the stored qualifiers decide which album each row maps to
    [TestFixture]
    public class RemovePendingStoredFixture : DbTest<PendingReleaseService, PendingRelease>
    {
        private Album _original;
        private Album _remix;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IPendingReleaseRepository>(Mocker.Resolve<PendingReleaseRepository>());

            _original = Builder<Album>.CreateNew().With(a => a.Id = 1).Build();
            _remix = Builder<Album>.CreateNew().With(a => a.Id = 2).Build();

            Mocker.GetMock<IArtistService>()
                  .Setup(s => s.GetArtists(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Artist> { new Artist { Id = 1 } });

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetAlbums(It.IsAny<ParsedAlbumInfo>(), It.IsAny<Artist>(), null))
                  .Returns((ParsedAlbumInfo parsed, Artist artist, SearchCriteriaBase criteria) =>
                      new List<Album> { parsed.AlbumQualifiers.Contains("(Some Remix)") ? _remix : _original });
        }

        private PendingRelease GivenPending(params string[] qualifiers)
        {
            return Db.Insert(new PendingRelease
            {
                ArtistId = 1,
                Title = "Artist Name - Album Title",
                Added = DateTime.UtcNow,
                ParsedAlbumInfo = new ParsedAlbumInfo { AlbumTitle = "Album Title", AlbumQualifiers = qualifiers.ToList() },
                Release = Builder<ReleaseInfo>.CreateNew().Build(),
                Reason = PendingReleaseReason.Delay
            });
        }

        [Test]
        public void should_keep_the_stored_same_title_release_of_the_other_album()
        {
            var original = GivenPending();
            var remix = GivenPending("(Some Remix)");
            GivenPending("(Some Remix)");

            Subject.RemovePendingQueueItems(HashConverter.GetHashInt31($"pending-{remix.Id}-album{_remix.Id}"));

            AllStoredModels.Select(p => p.Id).Should().Equal(original.Id);
        }
    }
}
