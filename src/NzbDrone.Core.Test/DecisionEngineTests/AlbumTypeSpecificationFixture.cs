using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class AlbumTypeSpecificationFixture : CoreTest<AlbumTypeSpecification>
    {
        private RemoteAlbum GivenRelease(string title, params string[] albumTypes)
        {
            return GivenReleaseFrom(nameof(TorrentDownloadProtocol), title, albumTypes);
        }

        private RemoteAlbum GivenReleaseFrom(string protocol, string title, params string[] albumTypes)
        {
            var albums = new List<Album>();

            foreach (var albumType in albumTypes)
            {
                albums.Add(Builder<Album>.CreateNew().With(a => a.AlbumType = albumType).Build());
            }

            return new RemoteAlbum
            {
                Artist = Builder<Artist>.CreateNew().Build(),
                Albums = albums,
                ParsedAlbumInfo = Parser.Parser.ParseAlbumTitle(title),
                Release = new ReleaseInfo { Title = title, DownloadProtocol = protocol }
            };
        }

        [TestCase("Artist Name - Song Title (2001) [Album] [FLAC Lossless / WEB]", "Single", "Release type Album doesn't match album type Single")]
        [TestCase("Artist Name - Song Title (2001) [Live album] [FLAC Lossless / WEB]", "Single", "Release type Album doesn't match album type Single")]
        [TestCase("Artist Name - Album Title (2001) [Single] [FLAC Lossless / CD / Log (100%)]", "Album", "Release type Single doesn't match album type Album")]
        public void should_reject_single_against_album(string title, string albumType, string reason)
        {
            var decision = Subject.IsSatisfiedBy(GivenRelease(title, albumType), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(reason);
        }

        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / CD]", "EP", "Album")]
        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / CD]", "Other", "Album")]
        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / CD]", null, "Album")]
        public void should_reject_when_any_album_is_two_types_apart(string title, string firstType, string secondType)
        {
            var decision = Subject.IsSatisfiedBy(GivenRelease(title, firstType, secondType), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be("Release type Single doesn't match album type Album");
        }

        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / CD]", "EP")]
        [TestCase("Artist Name - Song Title (2001) [EP] [FLAC Lossless / WEB]", "Single")]
        [TestCase("Artist Name - Album Title (2001) [EP] [FLAC Lossless / WEB]", "Album")]
        [TestCase("Artist Name - Album Title (2001) [Album] [FLAC Lossless / WEB]", "EP")]
        [TestCase("Artist Name - Album Title (2001) [Album] [FLAC Lossless / WEB]", "Album")]
        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / WEB]", "Single")]
        public void should_accept_neighbouring_or_same_type(string title, string albumType)
        {
            Subject.IsSatisfiedBy(GivenRelease(title, albumType), null).Accepted.Should().BeTrue();
        }

        [TestCase("Artist Name - Song Title (Some Remix) (2001) [Remix] [FLAC Lossless / WEB]", "Album")]
        [TestCase("Artist Name - Song Title (2001) [FLAC Lossless] [WEB]", "Album")]
        [TestCase("Artist Name - Song Title (2001) [Album] [FLAC Lossless / WEB]", "Broadcast")]
        [TestCase("Artist Name - Song Title (2001) [Album] [FLAC Lossless / WEB]", "Other")]
        public void should_accept_when_either_type_is_unknown(string title, string albumType)
        {
            Subject.IsSatisfiedBy(GivenRelease(title, albumType), null).Accepted.Should().BeTrue();
        }

        [TestCase(nameof(UsenetDownloadProtocol))]
        [TestCase("StoreDownloadProtocol")]
        public void should_accept_type_conflict_from_other_protocols(string protocol)
        {
            Subject.IsSatisfiedBy(GivenReleaseFrom(protocol, "Artist Name - Song Title (2001) [album] [FLAC Lossless] [WEB]", "Single"), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_discography_with_release_type()
        {
            var remoteAlbum = GivenRelease("Artist Name - Complete Discography (2001) [Anthology] [FLAC Lossless / CD]", "Album", "Single");

            remoteAlbum.ParsedAlbumInfo.Discography.Should().BeTrue();
            remoteAlbum.ParsedAlbumInfo.AlbumType.Should().Be("Album");
            Subject.IsSatisfiedBy(remoteAlbum, null).Accepted.Should().BeTrue();
        }
    }
}
