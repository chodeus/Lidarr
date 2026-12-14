using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Housekeeping.Housekeepers;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Music;
using NzbDrone.Core.Music.ArtistCredits;
using NzbDrone.Core.Music.Events;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MusicTests.ArtistCreditTests
{
    [TestFixture]
    public class AlbumArtistCreditRefreshFixture : DbTest<AlbumArtistCreditRepository, AlbumArtistCredit>
    {
        private const string FirstRelease = "bbbbbbbb-0000-0000-0000-000000000001";
        private const string SecondRelease = "bbbbbbbb-0000-0000-0000-000000000002";

        private AlbumRepository _albums;
        private ArtistMetadata _primary;
        private ArtistMetadata _guest;
        private NamingConfig _naming;
        private AlbumArtistCreditService _service;

        [SetUp]
        public void Setup()
        {
            _albums = Mocker.Resolve<AlbumRepository>();
            var metadata = Mocker.Resolve<ArtistMetadataRepository>();
            _primary = metadata.Insert(new ArtistMetadata { ForeignArtistId = "aaaaaaaa-0000-0000-0000-000000000001", Name = "Primary" });
            _guest = metadata.Insert(new ArtistMetadata { ForeignArtistId = "aaaaaaaa-0000-0000-0000-000000000002", Name = "Guest" });

            _naming = NamingConfig.Default;
            _naming.RenameTracks = true;
            _naming.StandardTrackFormat = "{Album Title}{ (Album Guests)}";
            Mocker.GetMock<INamingConfigService>().Setup(c => c.GetConfig()).Returns(() => _naming);

            Mocker.SetConstant<IAlbumArtistCreditRepository>(Subject);
            _service = Mocker.Resolve<AlbumArtistCreditService>();
            _service.Handle(new ApplicationStartedEvent());
        }

        [TearDown]
        public void ResetLookup()
        {
            AlbumArtistCreditLookup.Reset();
        }

        private Album GivenAlbum(string title, int addedYear, ArtistMetadata artist = null)
        {
            return _albums.Insert(new Album
            {
                Title = title,
                CleanTitle = title.ToLowerInvariant(),
                ForeignAlbumId = Guid.NewGuid().ToString(),
                ArtistMetadataId = (artist ?? _primary).Id,
                AlbumType = "Single",
                Added = new DateTime(addedYear, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        }

        private void GivenFile(Album album)
        {
            Db.Insert(Builder<TrackFile>.CreateNew().With(f => f.Id = 0).With(f => f.AlbumId = album.Id).With(f => f.Path = $"/music/{album.Id}.flac").With(f => f.Quality = new QualityModel(Quality.FLAC)).Build());
        }

        private void GivenCredit(Func<string, List<AlbumArtistCreditName>> credit)
        {
            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Setup(p => p.GetCredit(It.IsAny<string>(), It.IsAny<string>()))
                .Returns<string, string>((group, release) => credit(group) is { } names ? new MusicBrainzCredits { Album = names } : null);
        }

        private AlbumRelease GivenRelease(Album album, string foreignReleaseId, bool monitored)
        {
            var release = Builder<AlbumRelease>.CreateNew()
                .With(r => r.Id = 0)
                .With(r => r.AlbumId = album.Id)
                .With(r => r.ForeignReleaseId = foreignReleaseId)
                .With(r => r.Monitored = monitored)
                .Build();

            return Mocker.Resolve<ReleaseRepository>().Insert(release);
        }

        private void GivenTrackCredit(string credit)
        {
            Mocker.GetMock<IMusicBrainzArtistCreditProxy>()
                .Setup(p => p.GetCredit(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(() => new MusicBrainzCredits { Album = PrimaryOnly(), Tracks = new List<TrackArtistCredit> { new TrackArtistCredit { ForeignTrackId = "track-1", Credit = credit } } });
        }

        private List<AlbumArtistCreditName> PrimaryAndGuest()
        {
            return new List<AlbumArtistCreditName>
            {
                new AlbumArtistCreditName { Name = "Primary", ForeignArtistId = _primary.ForeignArtistId, JoinPhrase = " & " },
                new AlbumArtistCreditName { Name = "Guest", ForeignArtistId = _guest.ForeignArtistId, JoinPhrase = "" }
            };
        }

        private List<AlbumArtistCreditName> PrimaryOnly()
        {
            return new List<AlbumArtistCreditName> { new AlbumArtistCreditName { Name = "Primary", ForeignArtistId = _primary.ForeignArtistId, JoinPhrase = "" } };
        }

        private string FolderName(Album album)
        {
            Mocker.GetMock<IQualityDefinitionService>()
                  .Setup(v => v.Get(It.IsAny<Quality>()))
                  .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));
            Mocker.GetMock<ICustomFormatService>().Setup(v => v.All()).Returns(new List<CustomFormat>());

            var artist = new Artist { Name = "Primary", Metadata = _primary };
            var track = new Track { Title = "Song", AlbumRelease = new AlbumRelease { Media = new List<Medium> { new Medium { Number = 1 } } }, MediumNumber = 1, ArtistMetadata = _primary };
            var file = new TrackFile { Quality = new QualityModel(Quality.FLAC) };

            return Mocker.Resolve<FileNameBuilder>().BuildTrackFileName(new List<Track> { track }, artist, album, file);
        }

        [Test]
        public void should_not_let_albums_that_always_fail_starve_the_rest_of_the_queue()
        {
            var failing = Enumerable.Range(0, 5).Select(i => GivenAlbum($"Failing {i}", 2025)).ToList();
            var healthy = GivenAlbum("Healthy", 2010);
            var failingIds = failing.Select(a => a.ForeignAlbumId).ToHashSet();
            GivenCredit(id => failingIds.Contains(id) ? null : PrimaryAndGuest());

            _service.Execute(new RefreshAlbumArtistCreditsCommand());
            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.FindByAlbumId(healthy.Id).Should().NotBeNull();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_neither_return_nor_keep_the_credit_of_an_album_deleted_while_it_was_fetched()
        {
            var album = GivenAlbum("Song", 2020);
            GivenCredit(_ =>
            {
                _albums.Delete(album.Id);
                _service.Handle(new AlbumDeletedEvent(album, false, false));
                return PrimaryAndGuest();
            });

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.FindByAlbumId(album.Id).Should().BeNull();

            Mocker.Resolve<CleanupOrphanedAlbumArtistCredits>().Clean();
            Subject.All().Should().NotContain(c => c.AlbumId == album.Id);
        }

        [Test]
        public void should_name_guests_against_the_albums_current_artist()
        {
            var album = GivenAlbum("Song", 2020);
            GivenCredit(_ => PrimaryAndGuest());
            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            album.ArtistMetadataId = _guest.Id;
            _albums.Update(album);

            AlbumArtistCreditLookup.Guests(album).Should().Be("Primary");
        }

        [Test]
        public void should_fetch_the_credits_of_a_new_album_and_its_same_titled_sibling_right_away()
        {
            var solo = GivenAlbum("Song", 2020);
            Subject.Insert(new AlbumArtistCredit { AlbumId = solo.Id, Credit = "Primary", Guests = "", Artists = PrimaryOnly(), LastFetched = DateTime.UtcNow });
            var featuring = GivenAlbum("Song", 2021);
            GivenAlbum("Unrelated", 2022);
            GivenCredit(_ => PrimaryAndGuest());

            RefreshAlbumArtistCreditsCommand pushed = null;
            Mocker.GetMock<IManageCommandQueue>()
                  .Setup(q => q.Push(It.IsAny<RefreshAlbumArtistCreditsCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                  .Callback<RefreshAlbumArtistCreditsCommand, CommandPriority, CommandTrigger>((c, _, _) => pushed = c);

            _service.Handle(new AlbumAddedEvent(featuring));
            pushed.AlbumIds.Should().BeEquivalentTo(new[] { featuring.Id, solo.Id });

            _service.Execute(pushed);

            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(It.IsAny<string>(), It.IsAny<string>()), Times.Once());
            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(featuring.ForeignAlbumId, It.IsAny<string>()), Times.Once());
            FolderName(featuring).Should().NotBe(FolderName(solo));
        }

        [Test]
        public void should_fetch_right_away_for_same_titled_albums_an_artist_refresh_added()
        {
            var first = GivenAlbum("Song", 2020);
            var second = GivenAlbum("Song", 2021);
            var unrelated = GivenAlbum("Other Song", 2021);

            RefreshAlbumArtistCreditsCommand pushed = null;
            Mocker.GetMock<IManageCommandQueue>()
                  .Setup(q => q.Push(It.IsAny<RefreshAlbumArtistCreditsCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                  .Callback<RefreshAlbumArtistCreditsCommand, CommandPriority, CommandTrigger>((c, _, _) => pushed = c);

            _service.Handle(new AlbumInfoRefreshedEvent(new Artist(), new List<Album> { first, second, unrelated }, new List<Album>(), new List<Album>()));

            pushed.AlbumIds.Should().BeEquivalentTo(new[] { first.Id, second.Id });
            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.IsAny<RefreshAlbumArtistCreditsCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_not_fetch_right_away_when_an_artist_refresh_added_no_same_titled_albums()
        {
            var album = GivenAlbum("Song", 2020);

            _service.Handle(new AlbumInfoRefreshedEvent(new Artist(), new List<Album> { album }, new List<Album>(), new List<Album>()));

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.IsAny<RefreshAlbumArtistCreditsCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }

        [Test]
        public void should_update_a_credit_another_run_stored_while_this_one_fetched_it()
        {
            var album = GivenAlbum("Song", 2020);
            GivenCredit(_ =>
            {
                Subject.Insert(new AlbumArtistCredit { AlbumId = album.Id, Credit = "Primary", Guests = "", Artists = PrimaryOnly(), LastFetched = DateTime.UtcNow.AddDays(-100) });
                return PrimaryAndGuest();
            });

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.All().Where(c => c.AlbumId == album.Id).Should().ContainSingle().Which.Credit.Should().Be("Primary & Guest");
        }

        [Test]
        public void should_update_the_stored_credit_of_an_album_deleted_during_the_fetch()
        {
            var album = GivenAlbum("Song", 2020);
            Subject.Insert(new AlbumArtistCredit { AlbumId = album.Id, Credit = "Primary", Guests = "", Artists = PrimaryOnly(), LastFetched = DateTime.UtcNow.AddDays(-100) });
            GivenCredit(_ =>
            {
                _albums.DeleteMany(new List<Album> { album });
                return PrimaryAndGuest();
            });

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.All().Where(c => c.AlbumId == album.Id).Should().ContainSingle();
        }

        [Test]
        public void should_not_fetch_an_album_another_run_fetched_since_this_one_started()
        {
            var first = GivenAlbum("Song", 2021);
            var second = GivenAlbum("Other Song", 2020);
            GivenCredit(id =>
            {
                if (id == first.ForeignAlbumId)
                {
                    Subject.Insert(new AlbumArtistCredit { AlbumId = second.Id, Credit = "Primary", Guests = "", Artists = PrimaryOnly(), LastFetched = DateTime.UtcNow });
                }

                return PrimaryAndGuest();
            });

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(second.ForeignAlbumId, It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_not_back_off_albums_that_failed_in_a_run_for_just_added_albums()
        {
            var album = GivenAlbum("Song", 2020);
            GivenCredit(_ => null);
            _service.Execute(new RefreshAlbumArtistCreditsCommand { AlbumIds = new List<int> { album.Id } });

            GivenCredit(_ => PrimaryAndGuest());
            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.FindByAlbumId(album.Id).Should().NotBeNull();
        }

        [Test]
        public void should_not_fetch_right_away_for_an_album_without_a_same_titled_sibling()
        {
            var album = GivenAlbum("Song", 2020);
            GivenAlbum("Other Song", 2020);

            _service.Handle(new AlbumAddedEvent(album));

            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(q => q.Push(It.IsAny<RefreshAlbumArtistCreditsCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }

        [TestCase("{Album Title}{ (Album Guests)}")]
        [TestCase("{Album Title} {AlbumGuests}")]
        [TestCase("{Album Title} {album.guests}")]
        [TestCase("{Album Title}{_Album_Guests_}")]
        public void should_warn_when_the_guests_of_an_album_with_files_change(string format)
        {
            _naming.StandardTrackFormat = format;
            var album = GivenAlbum("Song", 2020);
            GivenFile(album);
            GivenCredit(_ => PrimaryAndGuest());

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_warn_when_the_naming_leaves_out_guests()
        {
            _naming.StandardTrackFormat = "{Album Title}";
            var album = GivenAlbum("Song", 2020);
            GivenFile(album);
            GivenCredit(_ => PrimaryAndGuest());

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            ExceptionVerification.ExpectedWarns(0);
        }

        [Test]
        public void should_not_warn_for_an_album_without_files_or_without_guests()
        {
            var withoutFiles = GivenAlbum("Song", 2020);
            var withoutGuests = GivenAlbum("Other Song", 2020);
            GivenFile(withoutGuests);
            GivenCredit(id => id == withoutFiles.ForeignAlbumId ? PrimaryAndGuest() : PrimaryOnly());

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            ExceptionVerification.ExpectedWarns(0);
        }

        [Test]
        public void should_store_the_track_credits_of_the_monitored_release()
        {
            var album = GivenAlbum("Album", 2020);
            GivenRelease(album, FirstRelease, true);
            GivenRelease(album, SecondRelease, false);
            GivenTrackCredit("Primary feat. Guest");

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(album.ForeignAlbumId, FirstRelease), Times.Once());
            var stored = Subject.FindByAlbumId(album.Id);
            stored.ReleaseId.Should().Be(FirstRelease);
            stored.Tracks.Should().ContainSingle(t => t.ForeignTrackId == "track-1" && t.Credit == "Primary feat. Guest");
        }

        [Test]
        public void should_fetch_the_track_credits_again_when_the_monitored_release_changes()
        {
            var album = GivenAlbum("Album", 2020);
            var first = GivenRelease(album, FirstRelease, true);
            var second = GivenRelease(album, SecondRelease, false);
            GivenTrackCredit("Primary");
            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            first.Monitored = false;
            second.Monitored = true;
            Mocker.Resolve<ReleaseRepository>().UpdateMany(new List<AlbumRelease> { first, second });
            _service.Execute(new RefreshAlbumArtistCreditsCommand());
            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(album.ForeignAlbumId, FirstRelease), Times.Once());
            Mocker.GetMock<IMusicBrainzArtistCreditProxy>().Verify(p => p.GetCredit(album.ForeignAlbumId, SecondRelease), Times.Once());
            Subject.FindByAlbumId(album.Id).ReleaseId.Should().Be(SecondRelease);
        }

        // null: a row from before track credits; "": a row stored before the album had a release
        [TestCase(FirstRelease, 1)]
        [TestCase(SecondRelease, 1)]
        [TestCase("", 1)]
        [TestCase(null, 0)]
        public void should_warn_when_the_track_credits_of_an_album_with_files_change(string storedRelease, int warnings)
        {
            _naming.StandardTrackFormat = "{Album Title}";
            Mocker.GetMock<IConfigService>().SetupGet(c => c.WriteAlbumArtistCredits).Returns(true);
            var album = GivenAlbum("Album", 2020);
            GivenRelease(album, FirstRelease, true);
            GivenFile(album);
            var stored = new AlbumArtistCredit { AlbumId = album.Id, Credit = "Primary", Guests = "", ReleaseId = storedRelease, LastFetched = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
            stored.Tracks.Add(new TrackArtistCredit { ForeignTrackId = "track-1", Credit = "Primary" });
            Subject.Insert(stored);
            GivenTrackCredit("Primary feat. Guest");

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            Subject.FindByAlbumId(album.Id).Tracks.Single().Credit.Should().Be("Primary feat. Guest");
            ExceptionVerification.ExpectedWarns(warnings);
        }

        [Test]
        public void should_tag_each_track_with_the_credit_musicbrainz_gives_its_release()
        {
            var proxy = Mocker.Resolve<MusicBrainzArtistCreditProxy>();
            Mocker.GetMock<IMusicBrainzArtistCreditProxy>()
                .Setup(p => p.GetCredit(It.IsAny<string>(), It.IsAny<string>()))
                .Returns<string, string>((group, release) => proxy.GetCredit(group, release));
            Mocker.GetMock<IHttpClient>()
                .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), MusicBrainzArtistCreditProxyFixture.ReleaseJson, HttpStatusCode.OK));
            Mocker.GetMock<IConfigService>().SetupGet(c => c.WriteAlbumArtistCredits).Returns(true);
            var album = GivenAlbum("Album", 2020);
            GivenRelease(album, MusicBrainzArtistCreditProxyFixture.ReleaseId, true);

            _service.Execute(new RefreshAlbumArtistCreditsCommand());

            AlbumArtistCreditLookup.TrackArtistTag(album, new Track { ForeignTrackId = "track-1", ForeignRecordingId = "recording-1" }, "Primary").Should().Be("Artist Name feat. Credited Guest");
            AlbumArtistCreditLookup.TrackArtistTag(album, new Track { ForeignTrackId = "re-entered", ForeignRecordingId = "recording-3" }, "Primary").Should().Be("Credited Guest");
            AlbumArtistCreditLookup.TrackArtistTag(album, new Track { ForeignTrackId = "track-9", ForeignRecordingId = "recording-9" }, "Primary").Should().Be("Primary");
        }
    }
}
