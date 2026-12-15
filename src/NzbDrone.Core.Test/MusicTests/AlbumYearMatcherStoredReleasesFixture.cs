using System;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Music;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MusicTests
{
    [TestFixture]
    public class AlbumYearMatcherStoredReleasesFixture : DbTest<AlbumRepository, Album>
    {
        [Test]
        public void should_read_the_releases_of_a_stored_album()
        {
            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ReleaseDate = new DateTime(2007, 10, 1))
                .With(a => a.AnyReleaseOk = false)
                .Build());

            Db.Insert(Builder<AlbumRelease>.CreateNew()
                .With(r => r.Id = 0)
                .With(r => r.AlbumId = album.Id)
                .With(r => r.ForeignReleaseId = Guid.NewGuid().ToString())
                .With(r => r.ReleaseDate = new DateTime(2008, 1, 28))
                .With(r => r.Monitored = true)
                .Build());

            AlbumYearMatcher.IsReleasedInYear(Subject.Get(album.Id), 2008).Should().BeTrue();
        }

        private Album GivenAlbumFrom1981WithRelease(DateTime? releaseDate)
        {
            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ReleaseDate = new DateTime(1981, 2, 2))
                .With(a => a.AnyReleaseOk = false)
                .Build());

            Db.Insert(Builder<AlbumRelease>.CreateNew()
                .With(r => r.Id = 0)
                .With(r => r.AlbumId = album.Id)
                .With(r => r.ForeignReleaseId = Guid.NewGuid().ToString())
                .With(r => r.ReleaseDate = releaseDate)
                .With(r => r.Monitored = true)
                .Build());

            return Subject.Get(album.Id);
        }

        [TestCase(2018, true)]
        [TestCase(2014, false)]
        public void should_match_a_year_far_from_the_album_by_its_stored_releases(int year, bool matches)
        {
            var album = GivenAlbumFrom1981WithRelease(new DateTime(2018, 6, 1));

            new AlbumYearMatcher().Match(album, year).IsMatch.Should().Be(matches);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_not_match_a_year_far_from_the_album_by_an_undated_stored_release(bool yearOne)
        {
            var album = GivenAlbumFrom1981WithRelease(yearOne ? new DateTime(1, 1, 1) : null);

            new AlbumYearMatcher().Match(album, 2018).IsMatch.Should().BeFalse();
        }
    }
}
