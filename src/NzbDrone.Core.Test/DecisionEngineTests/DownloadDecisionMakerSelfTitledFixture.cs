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
    // Real parser, ParsingService and repository, as a search for a self-titled album reads its results
    [TestFixture]
    public class DownloadDecisionMakerSelfTitledFixture : DbTest<DownloadDecisionMaker, Album>
    {
        private Artist _artist;
        private Album _album;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IAlbumYearMatcher>(new AlbumYearMatcher());
            Mocker.SetConstant<IAlbumRepository>(Mocker.Resolve<AlbumRepository>());
            Mocker.SetConstant<IAlbumService>(Mocker.Resolve<AlbumService>());
            Mocker.SetConstant<IParsingService>(Mocker.Resolve<ParsingService>());
            Mocker.SetConstant<IEnumerable<IDecisionEngineSpecification>>(new IDecisionEngineSpecification[]
            {
                Mocker.Resolve<AlbumInLongerTitleSpecification>(),
                Mocker.Resolve<YearMatchSpecification>()
            });

            _artist = new Artist
            {
                ArtistMetadataId = 1,
                CleanName = "Artist A".CleanArtistName(),
                Metadata = new ArtistMetadata { Name = "Artist A" }
            };

            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ArtistMetadataId = _artist.ArtistMetadataId)
                .With(a => a.Title = "Artist A")
                .With(a => a.CleanTitle = "Artist A".CleanArtistName())
                .With(a => a.AlbumType = "Album")
                .With(a => a.ReleaseDate = new DateTime(2006, 7, 1))
                .With(a => a.AnyReleaseOk = false)
                .Build());

            _album = Mocker.Resolve<IAlbumService>().GetAlbum(album.Id);
        }

        private DownloadDecision SearchFor(string releaseTitle)
        {
            var criteria = new AlbumSearchCriteria { Artist = _artist, Albums = new List<Album> { _album } };

            return Subject.GetSearchDecision(new List<ReleaseInfo> { new ReleaseInfo { Title = releaseTitle } }, criteria).Single();
        }

        // One per route: the normal parse can't read it, reads another artist, or reads an album the inexact match takes for this one
        [TestCase("Artist A - 1975-02-12: Artist A's Live Show: Some Hall (2006) [Bootleg] [FLAC Lossless / DVD]")]
        [TestCase("Artist A performed by Other Act - Lullaby Renditions of Artist A (2006) [Album] [FLAC Lossless / CD]")]
        [TestCase("Artist A - Back to the Artist A - 2006 [FLAC 16bit]")]
        public void should_reject_a_result_naming_the_album_only_inside_a_longer_title(string releaseTitle)
        {
            var decision = SearchFor(releaseTitle);

            decision.Approved.Should().BeFalse();
            decision.Rejections.Select(r => r.Reason).Should().Equal("Names Artist A only inside a longer title");
            decision.RemoteAlbum.Albums.Select(a => a.Id).Should().Equal(_album.Id);
        }

        [TestCase("Artist A Artist A FLAC")]
        [TestCase("Artist A - 1975-02-12: Artist A (2006) [Bootleg] [FLAC Lossless / DVD]")]
        [TestCase("Artist A - Artsit A (2006) [FLAC]")]
        [TestCase("Artist A - Artist A Deluxe Edition (2006) [FLAC]")]
        public void should_accept_a_result_not_naming_the_album_only_inside_a_longer_title(string releaseTitle)
        {
            var decision = SearchFor(releaseTitle);

            decision.Approved.Should().BeTrue();
            decision.RemoteAlbum.Albums.Select(a => a.Id).Should().Equal(_album.Id);
        }

        [Test]
        public void should_check_the_year_of_a_title_only_the_search_criteria_can_read()
        {
            var decision = SearchFor("Artist A - 1975-02-12: Artist A (2026) [Bootleg] [FLAC Lossless / DVD]");

            decision.Approved.Should().BeFalse();
            decision.Rejections.Select(r => r.Reason).Should().ContainSingle(r => r.StartsWith("Release year 2026 does not match album year 2006"));
        }
    }
}
