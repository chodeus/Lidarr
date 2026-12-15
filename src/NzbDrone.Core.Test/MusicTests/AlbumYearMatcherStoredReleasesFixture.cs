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

        [TestCase(2018, true)]
        [TestCase(2014, false)]
        public void should_match_a_year_far_from_the_album_by_its_stored_releases(int year, bool matches)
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
                .With(r => r.ReleaseDate = new DateTime(2018, 6, 1))
                .With(r => r.Monitored = true)
                .Build());

            new AlbumYearMatcher().Match(Subject.Get(album.Id), year).IsMatch.Should().Be(matches);
        }
    }
}
