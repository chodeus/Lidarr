using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Music.ArtistCredits;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MusicTests.ArtistCreditTests
{
    [TestFixture]
    public class MusicBrainzArtistCreditProxyFixture : CoreTest<MusicBrainzArtistCreditProxy>
    {
        private const string Json = @"{""artist-credit"":[
            {""name"":""Artist Name"",""joinphrase"":"" feat. "",""artist"":{""id"":""primary-id"",""name"":""Artist Name""}},
            {""name"":""Credited Guest"",""joinphrase"":"""",""artist"":{""id"":""guest-id"",""name"":""Canonical Guest""}}]}";

        private const string ReleaseGroupId = "3f8a1d2e-0000-4000-8000-000000000001";

        private void GivenResponse(HttpStatusCode status, string content = "")
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), content, status));
        }

        [Test]
        public void should_parse_the_credited_names_and_join_phrases()
        {
            var names = MusicBrainzArtistCreditProxy.Parse(Json);

            names.Should().HaveCount(2);
            names[0].JoinPhrase.Should().Be(" feat. ");
            names[1].Name.Should().Be("Credited Guest");
            names[1].ForeignArtistId.Should().Be("guest-id");
        }

        [Test]
        public void should_treat_a_release_group_without_a_credit_as_no_credit()
        {
            MusicBrainzArtistCreditProxy.Parse(@"{""id"":""x""}").Should().BeEmpty();
        }

        [Test]
        public void should_read_missing_fields_as_empty()
        {
            var names = MusicBrainzArtistCreditProxy.Parse(@"{""artist-credit"":[{""name"":null}]}");

            names.Should().ContainSingle();
            names[0].Name.Should().BeEmpty();
            names[0].ForeignArtistId.Should().BeEmpty();
            names[0].JoinPhrase.Should().BeEmpty();
        }

        [Test]
        public void should_not_ask_musicbrainz_about_an_id_it_did_not_issue()
        {
            Subject.GetCredit("deezer:12345", null).Album.Should().BeEmpty();

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_not_follow_redirects()
        {
            GivenResponse(HttpStatusCode.OK, Json);

            Subject.GetCredit(ReleaseGroupId, null);

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.Is<HttpRequest>(r => !r.AllowAutoRedirect && r.Url.FullUri.Contains(ReleaseGroupId))), Times.Once());
        }

        private const string MergedIntoId = "3f8a1d2e-0000-4000-8000-000000000002";

        private void GivenRedirectTo(string location, HttpStatusCode status = HttpStatusCode.MovedPermanently)
        {
            var redirect = new HttpHeader();
            redirect["location"] = location;

            var calls = 0;
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => calls++ == 0
                      ? new HttpResponse(r, redirect, string.Empty, status)
                      : new HttpResponse(r, new HttpHeader(), Json, HttpStatusCode.OK));
        }

        [TestCase(HttpStatusCode.MovedPermanently)]
        [TestCase(HttpStatusCode.Found)]
        [TestCase(HttpStatusCode.TemporaryRedirect)]
        [TestCase(HttpStatusCode.PermanentRedirect)]
        public void should_follow_the_redirect_of_a_merged_release_group(HttpStatusCode status)
        {
            GivenRedirectTo($"https://musicbrainz.org/ws/2/release-group/{MergedIntoId}?inc=artist-credits&fmt=json", status);

            Subject.GetCredit(ReleaseGroupId, null).Album.Should().HaveCount(2);

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains(MergedIntoId) && !r.AllowAutoRedirect)), Times.Once());
        }

        [TestCase("https://example.com/somewhere")]
        [TestCase("https://musicbrainz.org:8443/ws/2/release-group/3f8a1d2e-0000-4000-8000-000000000002")]
        [TestCase("http://musicbrainz.org/ws/2/release-group/3f8a1d2e-0000-4000-8000-000000000002")]
        public void should_not_follow_a_redirect_off_musicbrainz(string location)
        {
            GivenRedirectTo(location);

            Subject.GetCredit(ReleaseGroupId, null).Should().BeNull();

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.IsAny<HttpRequest>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase(HttpStatusCode.BadRequest)]
        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.Gone)]
        public void should_store_no_credit_for_a_permanent_answer(HttpStatusCode status)
        {
            GivenResponse(status);

            Subject.GetCredit(ReleaseGroupId, null).Album.Should().BeEmpty();
        }

        [Test]
        public void should_leave_the_user_agent_to_lidarr()
        {
            GivenResponse(HttpStatusCode.OK, Json);

            Subject.GetCredit(ReleaseGroupId, null);

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.Is<HttpRequest>(r => r.Headers.GetSingleValue("User-Agent") == null)), Times.Once());
        }

        [Test]
        public void should_return_the_credit()
        {
            GivenResponse(HttpStatusCode.OK, Json);

            Subject.GetCredit(ReleaseGroupId, null).Album.Should().HaveCount(2);
        }

        [Test]
        public void should_return_an_empty_credit_for_an_unknown_release_group()
        {
            GivenResponse(HttpStatusCode.NotFound);

            Subject.GetCredit(ReleaseGroupId, null).Album.Should().BeEmpty();
        }

        [Test]
        public void should_return_null_when_musicbrainz_is_unavailable()
        {
            GivenResponse(HttpStatusCode.ServiceUnavailable);

            Subject.GetCredit(ReleaseGroupId, null).Should().BeNull();
        }

        [Test]
        public void should_return_null_when_the_request_fails()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Throws(new WebException("timeout"));

            Subject.GetCredit(ReleaseGroupId, null).Should().BeNull();
        }

        public const string ReleaseId = "4c1a5e2b-0000-4000-8000-000000000003";

        // Shaped as MusicBrainz answers a release lookup with artist-credits, recordings and release-groups
        public const string ReleaseJson = @"{""id"":""4c1a5e2b-0000-4000-8000-000000000003"",
            ""release-group"":{""id"":""3f8a1d2e-0000-4000-8000-000000000001"",""artist-credit"":[{""name"":""Artist Name"",""joinphrase"":"""",""artist"":{""id"":""primary-id""}}]},
            ""media"":[
                {""position"":1,""tracks"":[
                    {""id"":""track-1"",""number"":""1"",""recording"":{""id"":""recording-1""},""artist-credit"":[
                        {""name"":""Artist Name"",""joinphrase"":"" feat. "",""artist"":{""id"":""primary-id""}},
                        {""name"":""Credited Guest"",""joinphrase"":"""",""artist"":{""id"":""guest-id""}}]},
                    {""id"":""track-2"",""number"":""2"",""recording"":{""id"":""recording-2""},""artist-credit"":[{""name"":""Artist Name"",""joinphrase"":"""",""artist"":{""id"":""primary-id""}}]}]},
                {""position"":2,""tracks"":[
                    {""id"":""track-3"",""number"":""1"",""recording"":{""id"":""recording-3""},""artist-credit"":[{""name"":""Credited Guest"",""joinphrase"":"""",""artist"":{""id"":""guest-id""}}]}]}]}";

        [Test]
        public void should_read_the_album_credit_and_each_tracks_credit_from_one_release_lookup()
        {
            GivenResponse(HttpStatusCode.OK, ReleaseJson);

            var credits = Subject.GetCredit(ReleaseGroupId, ReleaseId);

            credits.Album.Should().ContainSingle(a => a.Name == "Artist Name");
            credits.Tracks.Select(t => $"{t.ForeignTrackId}/{t.ForeignRecordingId}={t.Credit}").Should().Equal("track-1/recording-1=Artist Name feat. Credited Guest", "track-2/recording-2=Artist Name", "track-3/recording-3=Credited Guest");
            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.Is<HttpRequest>(r => r.Url.FullUri.Contains($"/release/{ReleaseId}?inc=artist-credits+recordings+release-groups"))), Times.Once());
            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.IsAny<HttpRequest>()), Times.Once());
        }

        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.Gone)]
        public void should_read_the_release_groups_credit_when_musicbrainz_has_no_such_release(HttpStatusCode status)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => r.Url.FullUri.Contains("/release-group/")
                      ? new HttpResponse(r, new HttpHeader(), Json, HttpStatusCode.OK)
                      : new HttpResponse(r, new HttpHeader(), "", status));

            var credits = Subject.GetCredit(ReleaseGroupId, ReleaseId);

            credits.Album.Should().HaveCount(2);
            credits.Tracks.Should().BeEmpty();
        }

        [Test]
        public void should_not_fall_back_to_the_release_group_when_the_release_cannot_be_read_now()
        {
            GivenResponse(HttpStatusCode.ServiceUnavailable);

            Subject.GetCredit(ReleaseGroupId, ReleaseId).Should().BeNull();

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.IsAny<HttpRequest>()), Times.Once());
        }

        [TestCase("<html>MusicBrainz is down for maintenance</html>")]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase(@"{""artist-credit"":[""Artist Name""],""release-group"":{""artist-credit"":[""Artist Name""]}}")]
        public void should_return_null_for_an_answer_that_is_not_a_credit(string body)
        {
            GivenResponse(HttpStatusCode.OK, body);

            Subject.GetCredit(ReleaseGroupId, ReleaseId).Should().BeNull();
            Subject.GetCredit(ReleaseGroupId, null).Should().BeNull();
        }
    }
}
