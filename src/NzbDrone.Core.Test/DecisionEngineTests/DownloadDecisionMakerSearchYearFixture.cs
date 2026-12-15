using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    // Real parser, ParsingService and repository, with releases read from the database as a search reads them
    [TestFixture]
    public class DownloadDecisionMakerSearchYearFixture : DbTest<DownloadDecisionMaker, Album>
    {
        // The artist credit doesn't match the searched artist, so the search re-parses it against the searched album
        private const string ReleaseTitle = "Artist A & Guest B - Album Title (2026) [Single] [FLAC Lossless / WEB]";

        private Artist _artist;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumYearMatcher>(new AlbumYearMatcher());
            Mocker.SetConstant<IAlbumRepository>(Mocker.Resolve<AlbumRepository>());
            Mocker.SetConstant<IAlbumService>(Mocker.Resolve<AlbumService>());
            Mocker.SetConstant<IParsingService>(Mocker.Resolve<ParsingService>());
            Mocker.SetConstant<IEnumerable<IDecisionEngineSpecification>>(new[] { Mocker.Resolve<YearMatchSpecification>() });

            _artist = new Artist
            {
                ArtistMetadataId = 1,
                CleanName = "Artist A".CleanArtistName(),
                Metadata = new ArtistMetadata { Name = "Artist A" }
            };
        }

        private Album GivenAlbum(DateTime releaseDate, params DateTime[] monitoredReleaseDates)
        {
            return GivenAlbum("Album Title", releaseDate, monitoredReleaseDates);
        }

        private Album GivenAlbum(string title, DateTime releaseDate, params DateTime[] monitoredReleaseDates)
        {
            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ArtistMetadataId = _artist.ArtistMetadataId)
                .With(a => a.Title = title)
                .With(a => a.CleanTitle = title.CleanArtistName())
                .With(a => a.AlbumType = "Single")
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

        private DownloadDecision SearchFor(Album album, string releaseTitle = ReleaseTitle)
        {
            var criteria = new AlbumSearchCriteria { Artist = _artist, Albums = new List<Album> { album } };

            return Subject.GetSearchDecision(new List<ReleaseInfo> { new ReleaseInfo { Title = releaseTitle } }, criteria).Single();
        }

        [Test]
        public void should_reject_a_search_result_more_than_five_years_from_the_album()
        {
            var decision = SearchFor(GivenAlbum(new DateTime(2016, 5, 1)));

            decision.Approved.Should().BeFalse();
            decision.Rejections.Select(r => r.Reason).Should().ContainSingle(r => r.StartsWith("Release year 2026 does not match album year 2016"));
        }

        [Test]
        public void should_accept_a_search_result_within_five_years_of_the_album()
        {
            var decision = SearchFor(GivenAlbum(new DateTime(2023, 5, 1)));

            decision.Approved.Should().BeTrue();
            decision.RemoteAlbum.ParsedAlbumInfo.ReleaseYear.Should().Be(2026);
        }

        [Test]
        public void should_accept_a_search_result_from_a_year_the_album_has_a_release_in()
        {
            var decision = SearchFor(GivenAlbum(new DateTime(2016, 5, 1), new DateTime(2026, 2, 1)));

            decision.Approved.Should().BeTrue();
            decision.RemoteAlbum.ParsedAlbumInfo.ReleaseYear.Should().Be(2026);
        }

        [Test]
        public void should_keep_the_searched_album_when_another_album_came_out_in_the_release_year()
        {
            var searched = GivenAlbum(new DateTime(2016, 5, 1), new DateTime(2026, 2, 1));
            GivenAlbum("Album Title (Remixes)", new DateTime(2026, 3, 1));

            var decision = SearchFor(searched);

            decision.Approved.Should().BeTrue();
            decision.RemoteAlbum.Albums.Select(a => a.Id).Should().Equal(searched.Id);
        }

        [Test]
        public void should_not_move_a_search_result_to_another_album_from_its_year()
        {
            var searched = GivenAlbum(new DateTime(2016, 5, 1));
            GivenAlbum("Album Title (Remixes)", new DateTime(2026, 3, 1));

            var decision = SearchFor(searched);

            decision.Approved.Should().BeFalse();
            decision.RemoteAlbum.Albums.Select(a => a.Id).Should().Equal(searched.Id);
        }

        [Test]
        public void should_not_take_a_year_in_the_album_title_as_the_release_year()
        {
            // Without tags the first parse reads the title's year as the release year
            var decision = SearchFor(GivenAlbum("Album Title 1984", new DateTime(2010, 5, 1)), "Artist A & Guest B - Album Title 1984");

            decision.Approved.Should().BeTrue();
        }

        [Test]
        public void should_check_the_year_when_the_album_title_holds_its_digits_inside_a_longer_number()
        {
            var decision = SearchFor(GivenAlbum("Album Title 20260", new DateTime(2016, 5, 1)), "Artist A & Guest B - Album Title 20260 (2026) [Single] [FLAC Lossless / WEB]");

            decision.Approved.Should().BeFalse();
            decision.Rejections.Select(r => r.Reason).Should().ContainSingle(r => r.StartsWith("Release year 2026 does not match album year 2016"));
        }
    }
}
