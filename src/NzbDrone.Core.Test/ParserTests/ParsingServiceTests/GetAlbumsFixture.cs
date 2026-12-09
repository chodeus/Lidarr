using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    [TestFixture]
    public class GetAlbumsFixture : CoreTest<ParsingService>
    {
        private Artist _artist;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumYearMatcher>(new AlbumYearMatcher());

            _artist = Builder<Artist>.CreateNew().With(a => a.ArtistMetadataId = 1).Build();
        }

        private static Album GivenAlbum(int id, string title, string albumType, int year, params AlbumRelease[] releases)
        {
            return new Album
            {
                Id = id,
                ArtistMetadataId = 1,
                Title = title,
                CleanTitle = title.CleanArtistName(),
                AlbumType = albumType,
                ReleaseDate = new DateTime(year, 6, 1),
                AlbumReleases = new LazyLoaded<List<AlbumRelease>>(releases.ToList())
            };
        }

        private void GivenSameTitleAlbums(Album album, params Album[] others)
        {
            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.GetAlbumsByArtistMetadataId(album.ArtistMetadataId))
                .Returns(others.Prepend(album).ToList());
        }

        private AlbumSearchCriteria GivenSearchFor(Album album)
        {
            return new AlbumSearchCriteria { Artist = _artist, Albums = new List<Album> { album } };
        }

        // Stands in for the database lazy load of a stored album's releases
        private class CountingReleases : LazyLoaded<List<AlbumRelease>>
        {
            public int Loads { get; private set; }

            public override void LazyLoad()
            {
                Loads++;
                _value = new List<AlbumRelease>();
                IsLoaded = true;
            }
        }

        [TestCase("Artist Name - Song Title (2024) [EP] [FLAC Lossless / WEB]", "Album", 2025, "Single", 2024)]
        [TestCase("Artist Name - Song Title (2001) [Single] [UK 2001] [FLAC Lossless / CD / Log (100%) / Cue]", "Single", 2006, "Single", 2001)]
        [TestCase("Artist Name - Song Title - 2001 [FLAC 16bit] [WEB]", "Single", 2006, "Single", 2001)]
        public void should_map_a_search_result_to_the_same_title_album_released_in_its_year(string title, string searchedType, int searchedYear, string otherType, int otherYear)
        {
            var searched = GivenAlbum(1, "Song Title", searchedType, searchedYear);
            var other = GivenAlbum(2, "Song title", otherType, otherYear);
            GivenSameTitleAlbums(searched, other);

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(title), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(other);
        }

        [TestCase("Artist Name - Song Title (2024) [Single] [FLAC Lossless / WEB]", "Other", "Single")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Other", "Single")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Single", "Album")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "EP", "Album")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Single", "EP")]
        public void should_map_to_the_album_released_in_its_year_when_the_types_allow_it(string title, string searchedType, string otherType)
        {
            var searched = GivenAlbum(1, "Song Title", searchedType, 2025);
            var other = GivenAlbum(2, "Song Title", otherType, 2024);
            GivenSameTitleAlbums(searched, other);

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(title), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(other);
        }

        [TestCase("Artist Name - Song Title (2024) [Single] [FLAC Lossless / WEB]", "Single", "Other")]
        [TestCase("Artist Name - Song Title (2024) [Single] [FLAC Lossless / WEB]", "Album", "Other")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Album", "Single")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Album", "Other")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "Single", "Broadcast")]
        [TestCase("Artist Name - Song Title - 2024 [FLAC 16bit] [WEB]", "Album", "EP")]
        [TestCase("Artist Name - Song Title (2024) [FLAC Lossless / WEB]", "EP", "Single")]
        public void should_keep_the_searched_album_when_the_types_do_not_allow_a_move(string title, string searchedType, string otherType)
        {
            var searched = GivenAlbum(1, "Song Title", searchedType, 2025);
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", otherType, 2024));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(title), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
        }

        [TestCase("÷", true)]
        [TestCase("+", false)]
        public void should_compare_exact_titles_when_the_title_cleans_to_nothing(string otherTitle, bool moves)
        {
            var searched = GivenAlbum(1, "÷", "Album", 2025);
            var other = GivenAlbum(2, otherTitle, "Album", 2024);
            GivenSameTitleAlbums(searched, other);

            var parsed = new ParsedAlbumInfo { AlbumTitle = "÷", ReleaseYear = 2024, ReleaseDate = "2024", AlbumType = "Album" };

            Subject.GetAlbums(parsed, _artist, GivenSearchFor(searched)).Should().ContainSingle().Which.Should().BeSameAs(moves ? other : searched);
        }

        [Test]
        public void should_keep_the_searched_album_when_no_same_title_album_came_out_in_the_release_year()
        {
            var searched = GivenAlbum(1, "Song Title", "Album", 2025);
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", "Single", 2023));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2024) [EP] [FLAC Lossless / WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
        }

        [Test]
        public void should_keep_the_searched_album_when_both_came_out_in_the_release_year()
        {
            var searched = GivenAlbum(1, "Song Title", "Single", 2024);
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", "Single", 2024));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2024) [Single] [FLAC Lossless / WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
            Mocker.GetMock<IAlbumService>().Verify(s => s.GetAlbumsByArtistMetadataId(It.IsAny<int>()), Times.Never());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_keep_an_undated_searched_album(bool dated0001)
        {
            var searched = GivenAlbum(1, "Song Title", "Single", 2025);
            searched.ReleaseDate = dated0001 ? new DateTime(1, 1, 1) : null;
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", "Album", 2024));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2024) [FLAC Lossless / WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
        }

        [Test]
        public void should_not_read_releases_again_for_the_mapped_album_or_for_an_album_of_a_refused_type()
        {
            var searched = GivenAlbum(1, "Song Title", "Album", 2025);
            var storedSearched = GivenAlbum(1, "Song Title", "Album", 2025);
            var refused = GivenAlbum(3, "Song Title", "Other", 2023);
            var other = GivenAlbum(2, "Song Title", "Single", 2024);
            storedSearched.AlbumReleases = new CountingReleases();
            refused.AlbumReleases = new CountingReleases();

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.GetAlbumsByArtistMetadataId(1))
                .Returns(new List<Album> { storedSearched, refused, other });

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2024) [EP] [FLAC Lossless / WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(other);
            ((CountingReleases)storedSearched.AlbumReleases).Loads.Should().Be(0);
            ((CountingReleases)refused.AlbumReleases).Loads.Should().Be(0);
        }

        [Test]
        public void should_keep_the_searched_album_when_one_of_its_releases_came_out_in_the_release_year()
        {
            var searched = GivenAlbum(1, "Song Title", "Single", 2007, new AlbumRelease { ReleaseDate = new DateTime(2008, 1, 28), Monitored = true });
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", "Album", 2008));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2008) [FLAC Lossless] [WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
        }

        [TestCase("Artist Name - Song Title (2019) [Album] [FLAC Lossless / WEB]", "Album", 2020, "Single", 2019)]
        [TestCase("Artist Name - Song Title (2021) [Single] [FLAC Lossless / WEB]", "Single", 2022, "Album", 2021)]
        public void should_keep_the_searched_album_when_the_other_is_further_from_the_release_type(string title, string searchedType, int searchedYear, string otherType, int otherYear)
        {
            var searched = GivenAlbum(1, "Song Title", searchedType, searchedYear);
            GivenSameTitleAlbums(searched, GivenAlbum(2, "Song Title", otherType, otherYear));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(title), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
        }

        [Test]
        public void should_not_look_up_same_title_albums_when_the_release_has_no_year()
        {
            var searched = GivenAlbum(1, "Song Title", "Album", 2025);

            var result = Subject.GetAlbums(new ParsedAlbumInfo { AlbumTitle = "Song Title" }, _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(searched);
            Mocker.GetMock<IAlbumService>().Verify(s => s.GetAlbumsByArtistMetadataId(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_map_a_release_found_without_a_search_to_the_same_title_album_released_in_its_year()
        {
            var found = GivenAlbum(1, "Song Title", "Album", 2025);
            var other = GivenAlbum(2, "Song title", "Single", 2024);
            GivenSameTitleAlbums(found, other);

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.FindByTitleAndYear(_artist.ArtistMetadataId, "Song Title", 2024))
                .Returns(found);

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2024) [EP] [FLAC Lossless / WEB]"), _artist);

            result.Should().ContainSingle().Which.Should().BeSameAs(other);
        }

        [Test]
        public void should_map_an_inexact_match_to_the_same_title_album_released_in_its_year()
        {
            var searched = GivenAlbum(1, "Song Title", "Album", 1993);
            var other = GivenAlbum(2, "Song Title", "Album", 2003);
            GivenSameTitleAlbums(searched, other);

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.FindByTitleAndYearInexact(_artist.ArtistMetadataId, "Song Title", 2003))
                .Returns(searched);

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2003) [FLAC Lossless] [WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Should().BeSameAs(other);
        }

        [Test]
        public void should_take_the_album_closest_to_the_release_type_then_the_lowest_id()
        {
            var searched = GivenAlbum(1, "Song Title", "Album", 2026);
            GivenSameTitleAlbums(searched,
                GivenAlbum(5, "Song Title", "Single", 2025),
                GivenAlbum(3, "Song Title", "EP", 2025),
                GivenAlbum(4, "Song Title", "Single", 2025));

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2025) [Single] [FLAC Lossless / WEB]"), _artist, GivenSearchFor(searched));

            result.Should().ContainSingle().Which.Id.Should().Be(4);
        }

        [Test]
        public void should_not_fail_if_search_criteria_contains_multiple_albums_with_the_same_name()
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var albums = Builder<Album>.CreateListOfSize(2).All().With(x => x.Title = "IdenticalTitle").Build().ToList();
            var criteria = new AlbumSearchCriteria
            {
                Artist = artist,
                Albums = albums
            };

            var parsed = new ParsedAlbumInfo
            {
                AlbumTitle = "IdenticalTitle",
                ReleaseYear = null
            };

            Subject.GetAlbums(parsed, artist, criteria).Should().BeEquivalentTo(new List<Album>());

            Mocker.GetMock<IAlbumService>()
                .Verify(s => s.FindByTitleAndYear(artist.ArtistMetadataId, "IdenticalTitle", null), Times.Once());
        }

        [TestCase("Artist Name - Song Title (2001) [Album] [FLAC Lossless / WEB]", "Single", "Album")]
        [TestCase("Artist Name - Song Title (2001) [Single] [FLAC Lossless / WEB]", "Album", "Single")]
        public void should_use_release_type_to_pick_between_albums_with_the_same_title_and_year(string title, string otherType, string releaseType)
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var albums = Builder<Album>.CreateListOfSize(2)
                .All().With(x => x.Title = "Song Title").With(x => x.ReleaseDate = new DateTime(2001, 1, 1))
                .TheFirst(1).With(x => x.AlbumType = otherType)
                .TheNext(1).With(x => x.AlbumType = releaseType)
                .Build().ToList();
            var criteria = new ArtistSearchCriteria
            {
                Artist = artist,
                Albums = albums
            };

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle(title), artist, criteria);

            result.Should().ContainSingle().Which.Should().BeSameAs(albums[1]);
        }

        [Test]
        public void should_prefer_release_type_over_closer_year_between_albums_with_the_same_title()
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var albums = Builder<Album>.CreateListOfSize(2)
                .All().With(x => x.Title = "Song Title").With(x => x.ArtistMetadataId = 1)
                .TheFirst(1).With(x => x.AlbumType = "Single").With(x => x.ReleaseDate = new DateTime(2001, 1, 1))
                .TheNext(1).With(x => x.AlbumType = "Album").With(x => x.ReleaseDate = new DateTime(2002, 1, 1))
                .Build().ToList();
            var criteria = new ArtistSearchCriteria
            {
                Artist = artist,
                Albums = albums
            };

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.GetAlbumsByArtistMetadataId(1))
                .Returns(albums);

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2001) [Album] [FLAC Lossless / CD]"), artist, criteria);

            result.Should().ContainSingle().Which.Should().BeSameAs(albums[1]);
        }

        [Test]
        public void should_use_year_between_albums_with_the_same_title_when_the_release_has_no_type()
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var albums = Builder<Album>.CreateListOfSize(2)
                .All().With(x => x.Title = "Song Title")
                .TheFirst(1).With(x => x.AlbumType = null).With(x => x.ReleaseDate = new DateTime(2002, 1, 1))
                .TheNext(1).With(x => x.AlbumType = "Album").With(x => x.ReleaseDate = new DateTime(2001, 1, 1))
                .Build().ToList();
            var criteria = new ArtistSearchCriteria
            {
                Artist = artist,
                Albums = albums
            };

            var result = Subject.GetAlbums(Parser.Parser.ParseAlbumTitle("Artist Name - Song Title (2001) [FLAC Lossless / CD]"), artist, criteria);

            result.Should().ContainSingle().Which.Should().BeSameAs(albums[1]);
        }

        [Test]
        public void should_return_empty_when_album_title_is_null()
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var parsed = new ParsedAlbumInfo
            {
                AlbumTitle = null
            };

            var result = Subject.GetAlbums(parsed, artist, null);

            result.Should().BeEmpty();
        }

        [Test]
        public void should_use_year_for_disambiguation()
        {
            var artist = Builder<Artist>.CreateNew().Build();
            var album = Builder<Album>.CreateNew()
                .With(x => x.Title = "TestAlbum")
                .Build();

            var parsed = new ParsedAlbumInfo
            {
                AlbumTitle = "TestAlbum",
                ReleaseYear = 2020
            };

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.FindByTitleAndYear(artist.ArtistMetadataId, "TestAlbum", 2020))
                .Returns(album);

            Mocker.GetMock<IAlbumService>()
                .Setup(s => s.GetAlbumsByArtistMetadataId(album.ArtistMetadataId))
                .Returns(new List<Album> { album });

            var result = Subject.GetAlbums(parsed, artist, null);

            result.Should().HaveCount(1);
            result[0].Should().Be(album);
        }
    }
}
