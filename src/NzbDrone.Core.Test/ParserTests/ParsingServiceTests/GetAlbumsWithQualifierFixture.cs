using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    // The real album lookup, so a qualifier spelled in another case still finds its album by clean title
    [TestFixture]
    public class GetAlbumsWithQualifierFixture : DbTest<ParsingService, Album>
    {
        private Artist _artist;
        private Album _original;
        private Album _remix;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumYearMatcher>(new AlbumYearMatcher());
            Mocker.SetConstant<IAlbumRepository>(Mocker.Resolve<AlbumRepository>());
            Mocker.SetConstant<IAlbumService>(Mocker.Resolve<AlbumService>());

            _artist = Builder<Artist>.CreateNew().With(a => a.ArtistMetadataId = 1).Build();
            _original = GivenAlbum("Leave a Trace", new DateTime(2015, 9, 11));
            _remix = GivenAlbum("Leave a Trace (Goldroom remix)", new DateTime(2015, 12, 18));
        }

        private Album GivenAlbum(string title, DateTime releaseDate)
        {
            var album = Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ArtistMetadataId = _artist.ArtistMetadataId)
                .With(a => a.Title = title)
                .With(a => a.CleanTitle = title.CleanArtistName())
                .With(a => a.ReleaseDate = releaseDate)
                .Build();

            return Db.Insert(album);
        }

        private static ParsedAlbumInfo GivenParsed(string title, params string[] qualifiers)
        {
            return new ParsedAlbumInfo { AlbumTitle = title, AlbumQualifiers = qualifiers.ToList(), ReleaseYear = 2015 };
        }

        [Test]
        public void should_take_the_album_named_with_the_qualifier()
        {
            Subject.GetAlbums(GivenParsed("Leave a Trace", "(Goldroom Remix)"), _artist).Should().ContainSingle().Which.Id.Should().Be(_remix.Id);
        }

        [Test]
        public void should_take_the_album_named_with_the_qualifier_when_searching_for_another()
        {
            var criteria = new AlbumSearchCriteria { Artist = _artist, Albums = new List<Album> { _original } };

            Subject.GetAlbums(GivenParsed("Leave a Trace", "(Goldroom Remix)"), _artist, criteria).Should().ContainSingle().Which.Id.Should().Be(_remix.Id);
        }

        [Test]
        public void should_take_the_plain_title_when_no_album_carries_the_qualifier()
        {
            Subject.GetAlbums(GivenParsed("Leave a Trace", "(Four Tet Remix)"), _artist).Should().ContainSingle().Which.Id.Should().Be(_original.Id);
        }

        [Test]
        public void should_take_the_plain_title_without_a_qualifier()
        {
            Subject.GetAlbums(GivenParsed("Leave a Trace"), _artist).Should().ContainSingle().Which.Id.Should().Be(_original.Id);
        }

        [Test]
        public void should_take_the_album_named_with_every_qualifier()
        {
            GivenAlbum("When We Were Young (The Logical Song)", new DateTime(2015, 3, 1));
            var remix = GivenAlbum("When We Were Young (The Logical Song) (Steve Aoki & KAAZE remix)", new DateTime(2015, 5, 1));

            Subject.GetAlbums(GivenParsed("When We Were Young", "(The Logical Song)", "(Steve Aoki & KAAZE Remix)"), _artist)
                .Should().ContainSingle().Which.Id.Should().Be(remix.Id);
        }

        [Test]
        public void should_drop_the_last_qualifier_when_no_album_carries_them_all()
        {
            var single = GivenAlbum("When We Were Young (The Logical Song)", new DateTime(2015, 3, 1));

            Subject.GetAlbums(GivenParsed("When We Were Young", "(The Logical Song)", "(Seth Hills Remix)"), _artist)
                .Should().ContainSingle().Which.Id.Should().Be(single.Id);
        }
    }
}
