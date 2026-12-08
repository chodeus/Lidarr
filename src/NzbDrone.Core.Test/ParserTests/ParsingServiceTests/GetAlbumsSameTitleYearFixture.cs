using System;
using System.Collections.Generic;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    // Real repository, with releases lazy-loaded from the database as an album search reads them
    [TestFixture]
    public class GetAlbumsSameTitleYearFixture : DbTest<ParsingService, Album>
    {
        private Artist _artist;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumYearMatcher>(new AlbumYearMatcher());
            Mocker.SetConstant<IAlbumRepository>(Mocker.Resolve<AlbumRepository>());
            Mocker.SetConstant<IAlbumService>(Mocker.Resolve<AlbumService>());

            _artist = Builder<Artist>.CreateNew().With(a => a.ArtistMetadataId = 1).Build();
        }

        private Album GivenAlbum(string title, string albumType, DateTime releaseDate, params DateTime[] monitoredReleaseDates)
        {
            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ArtistMetadataId = _artist.ArtistMetadataId)
                .With(a => a.Title = title)
                .With(a => a.CleanTitle = title.CleanArtistName())
                .With(a => a.AlbumType = albumType)
                .With(a => a.ReleaseDate = releaseDate)
                .With(a => a.AnyReleaseOk = false)
                .Build());

            foreach (var date in monitoredReleaseDates)
            {
                Db.Insert(Builder<AlbumRelease>.CreateNew()
                    .With(r => r.Id = 0)
                    .With(r => r.AlbumId = album.Id)
                    .With(r => r.ForeignReleaseId = Guid.NewGuid().ToString())
                    .With(r => r.ReleaseDate = date)
                    .With(r => r.Monitored = true)
                    .Build());
            }

            return Mocker.Resolve<IAlbumService>().GetAlbum(album.Id);
        }

        private List<Album> SearchFor(Album searched, string releaseTitle)
        {
            var criteria = new AlbumSearchCriteria { Artist = _artist, Albums = new List<Album> { searched } };

            return Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(releaseTitle), _artist, criteria);
        }

        [Test]
        public void should_map_to_the_album_released_in_the_release_year_when_the_titles_differ_in_case()
        {
            var searched = GivenAlbum("Song Title", "Album", new DateTime(2025, 12, 24), new DateTime(2025, 12, 24));
            var other = GivenAlbum("Song title", "Single", new DateTime(2024, 3, 22));

            SearchFor(searched, "Artist Name - Song Title (2024) [EP] [FLAC Lossless / WEB]").Should().ContainSingle().Which.Id.Should().Be(other.Id);
        }

        [Test]
        public void should_map_to_the_other_album_when_its_stored_release_came_out_in_the_release_year()
        {
            var searched = GivenAlbum("Song Title", "Single", new DateTime(2006, 5, 1), new DateTime(2006, 5, 1));
            var other = GivenAlbum("Song Title", "Single", new DateTime(2000, 11, 6), new DateTime(2001, 8, 13));

            SearchFor(searched, "Artist Name - Song Title (2001) [Single] [FLAC Lossless / CD]").Should().ContainSingle().Which.Id.Should().Be(other.Id);
        }

        [Test]
        public void should_keep_the_searched_album_when_its_stored_release_came_out_in_the_release_year()
        {
            var searched = GivenAlbum("Song Title", "Single", new DateTime(2007, 10, 1), new DateTime(2008, 1, 28));
            GivenAlbum("Song Title", "Album", new DateTime(2008, 1, 28));

            SearchFor(searched, "Artist Name - Song Title (2008) [FLAC Lossless] [WEB]").Should().ContainSingle().Which.Id.Should().Be(searched.Id);
        }
    }
}
