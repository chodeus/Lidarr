using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    // Real release and track lookups: the check reads every release of the album
    [TestFixture]
    public class RemixReleaseSpecificationFixture : DbTest<RemixReleaseSpecification, Album>
    {
        private ArtistMetadata _metadata;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IReleaseRepository>(Mocker.Resolve<ReleaseRepository>());
            Mocker.SetConstant<ITrackRepository>(Mocker.Resolve<TrackRepository>());
            Mocker.SetConstant<IReleaseService>(Mocker.Resolve<ReleaseService>());
            Mocker.SetConstant<ITrackService>(Mocker.Resolve<TrackService>());

            _metadata = Db.Insert(Builder<ArtistMetadata>.CreateNew().With(m => m.Id = 0).Build());
        }

        private Album GivenAlbum(string title, params string[][] releaseTracks)
        {
            var album = Db.Insert(Builder<Album>.CreateNew()
                .With(a => a.Id = 0)
                .With(a => a.ForeignAlbumId = Guid.NewGuid().ToString())
                .With(a => a.ArtistMetadataId = _metadata.Id)
                .With(a => a.Title = title)
                .Build());

            foreach (var tracks in releaseTracks)
            {
                var release = Db.Insert(Builder<AlbumRelease>.CreateNew()
                    .With(r => r.Id = 0)
                    .With(r => r.ForeignReleaseId = Guid.NewGuid().ToString())
                    .With(r => r.AlbumId = album.Id)
                    .Build());

                foreach (var trackTitle in tracks)
                {
                    Db.Insert(Builder<Track>.CreateNew()
                        .With(t => t.Id = 0)
                        .With(t => t.ForeignTrackId = Guid.NewGuid().ToString())
                        .With(t => t.ForeignRecordingId = Guid.NewGuid().ToString())
                        .With(t => t.AlbumReleaseId = release.Id)
                        .With(t => t.ArtistMetadataId = _metadata.Id)
                        .With(t => t.Title = trackTitle)
                        .Build());
                }
            }

            return album;
        }

        private static RemoteAlbum GivenRelease(string qualifiers, Album album)
        {
            var parsed = new ParsedAlbumInfo { AlbumTitle = album.Title, AlbumQualifiers = qualifiers?.Split('|').ToList() ?? new List<string>() };

            return new RemoteAlbum
            {
                Release = new ReleaseInfo { Title = $"Artist - {album.Title} {qualifiers} (2024) [FLAC]" },
                ParsedAlbumInfo = parsed,
                Albums = new List<Album> { album }
            };
        }

        private static RemoteAlbum GivenParsedRelease(string releaseTitle, Album album)
        {
            return new RemoteAlbum
            {
                Release = new ReleaseInfo { Title = releaseTitle },
                ParsedAlbumInfo = Parser.Parser.ParseAlbumTitle(releaseTitle),
                Albums = new List<Album> { album }
            };
        }

        [TestCase("Artist.Name-Album.Title.(Some.Remixer.Remix)-(CAT123)-SINGLE-WEB-FLAC-2023-GRP", "Album Title", "Album Title (radio edit)", false)]
        [TestCase("Artist.Name-Album.Title.(Some.Remixer.Remix)-(CAT123)-SINGLE-WEB-FLAC-2023-GRP", "Album Title", "Album Title (Some Remixer remix)", true)]
        [TestCase("Artist.Name-Album.Title.(Some.Remixer.Remix)-(CAT123)-SINGLE-WEB-FLAC-2023-GRP", "Album Title (Some Remixer remix)", "Album Title (radio edit)", true)]
        [TestCase("Artist Name-Album Title (Some Remixer Remix)-(CAT123)-WEB-2025-GRP", "Album Title", "Album Title (radio edit)", false)]
        public void should_read_a_remix_bracket_the_parsed_album_title_keeps(string releaseTitle, string albumTitle, string track, bool accepted)
        {
            var album = GivenAlbum(albumTitle, new[] { "Album Title", track });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease(releaseTitle, album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : $"(Some Remixer Remix) isn't on {albumTitle}");
        }

        [Test]
        public void should_reject_a_remix_group_a_colon_follows()
        {
            var album = GivenAlbum("Album Title", new[] { "Album Title", "Album Title (radio edit)" });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease("Artist Name - Album Title (Some Remixer Remix): Chapter (2024) [FLAC]", album), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be("(Some Remixer Remix) isn't on Album Title");
        }

        [TestCase("Artist Name - Album Title [Some Remixer Remix] MP3 320kbps  CBR", "Album Title (radio edit)", false)]
        [TestCase("Artist Name - Album Title [Some Remixer Remix] MP3 320kbps  CBR", "Album Title (Some Remixer remix)", true)]
        [TestCase("Artist Name - Album Title [Some Remixer Remix]-WEB-FLAC-2016 FLAC  16bit 44.1kHz", "Album Title (radio edit)", false)]
        [TestCase("Artist Name - Album Title (2020) [Remix] [FLAC]", "Album Title (radio edit)", true)]
        public void should_read_a_square_remix_group_after_the_album_title(string releaseTitle, string track, bool accepted)
        {
            var album = GivenAlbum("Album Title", new[] { "Album Title", track });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease(releaseTitle, album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : "[Some Remixer Remix] isn't on Album Title");
        }

        [TestCase("Artist Name - Album Title Remixes (2020) [FLAC]", "Album Title Remixes")]
        [TestCase("Artist_Name-Album_Title_Some_Remixer_Remix-WEB-2020-GRP", "Album Title Some Remixer Remix")]
        [TestCase("Artist Name - Album Title {Some Remixer remix} [FLAC 16bit] [WEB]", "Album Title {Some Remixer remix")]
        public void should_reject_a_remix_outside_brackets_the_album_does_not_list(string releaseTitle, string remix)
        {
            var album = GivenAlbum("Album Title", new[] { "Album Title", "Album Title (radio edit)" });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease(releaseTitle, album), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be($"{remix} isn't on Album Title");
        }

        [TestCase("Artist Name - Album Title Remixes (2020) [FLAC]", "Album Title", "Album Title (Other Remixer remix)")]
        [TestCase("Artist Name - Album Title Remixes (2020) [FLAC]", "Album Title (Remixes, Pt. 1)", "Album Title")]
        [TestCase("Artist Name - Album Title VIP (2020) [FLAC]", "Album Title V.I.P", "Album Title V.I.P")]
        public void should_accept_a_remix_outside_brackets_the_album_lists(string releaseTitle, string albumTitle, string track)
        {
            var album = GivenAlbum(albumTitle, new[] { track });

            Subject.IsSatisfiedBy(GivenParsedRelease(releaseTitle, album), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_find_the_remixer_of_each_remix_bracket_on_its_own_track()
        {
            var album = GivenAlbum("Song Title", new[] { "Song Title (Some Remixer remix)", "Song Title (Other Remixer remix)" });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease("Artist Name - Song Title (Some Remixer Remix) (Other Remixer Remix) (2020) [FLAC]", album), null);

            decision.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_find_one_remixer_in_the_album_title_and_another_on_a_track()
        {
            var album = GivenAlbum("Kids (Soulwax remix)", new[] { "Kids (MSTRKRFT remix)" });

            Subject.IsSatisfiedBy(GivenRelease("(Soulwax _ MSTRKRFT Remixes)", album), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_find_each_remixer_a_parsed_title_separates_with_an_underscore()
        {
            var album = GivenAlbum("Track One / Track Two", new[] { "Track One (Some Remixer remix)", "Track Two (Other Remixer remix)" });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease("Artist Name - Track One _ Track Two (Some Remixer _ Other Remixer Remixes) FLAC", album), null);

            decision.Accepted.Should().BeTrue();
        }

        [TestCase("(Netsky Remix)")]
        [TestCase("(Netsky Bootleg)")]
        [TestCase("(Netsky Mix)")]
        [TestCase("(Netsky Edit)")]
        [TestCase("(Netsky Dub)")]
        [TestCase("(Netsky 2 Mix)")]
        [TestCase("(Eric Prydz Private Remix)")]
        [TestCase("(Remixes)")]
        [TestCase("(Remix Bundle)")]
        [TestCase("(with Netsky Remix)")]
        [TestCase("(featuring Netsky Remix)")]
        public void should_reject_a_remix_the_album_does_not_list(string qualifier)
        {
            var album = GivenAlbum("Satisfaction", new[]
            {
                "Satisfaction", "Satisfaction (radio edit)", "Satisfaction (original mix)", "Satisfaction (dub mix)", "Satisfaction (Dub)",
                "Satisfaction (clean edit)", "Satisfaction (album edit)", "Satisfaction (vocal mix)", "Satisfaction (short edit)"
            });

            var decision = Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be($"{qualifier} isn't on Satisfaction");
        }

        [TestCase("Kids", "(Soulwax Remix)", "Kids (Soulwax remix)")]
        [TestCase("Kids", "(Remixes)", "Kids (Soulwax remix)")]
        [TestCase("Ghosts", "(Jóhann Remix)", "Ghosts (Johann remix)")]
        [TestCase("Tether", "(Eric Prydz Private Remix)", "Tether (Eric Prydz remix)")]
        [TestCase("Out of Time", "(Remix Bundle)", "Out of Time (Kaytranada remix)")]
        [TestCase("Kids", "(2019 Remix)", "Kids (MSTRKRFT remix)")]
        [TestCase("Kids", "(12\" Remix)", "Kids (MSTRKRFT remix)")]
        [TestCase("Kids", "(Netsky 2019 Remix)", "Kids (Netsky remix)")]
        [TestCase("Kids", "(Netsky Edit)", "Kids (Netsky edit)")]
        [TestCase("Kids", "(Netsky 2 Mix)", "Kids (Netsky 2 mix)")]
        [TestCase("Kids", "(with Netsky Remix)", "Kids (Netsky remix)")]
        [TestCase("Kids", "(featuring Netsky Remix)", "Kids (Netsky remix)")]
        [TestCase("Higher Ground / If You Want Me to Stay", "(Remixes)", "Higher Ground (Ben’s mix)")]
        [TestCase("Flowers", "(Remixes)", "Flowers (Sunship edit)")]
        [TestCase("Titanium", "(Remixes)", "Titanium (Pirapus bootleg)")]
        public void should_accept_a_remix_a_track_lists(string albumTitle, string qualifier, string track)
        {
            var album = GivenAlbum(albumTitle, new[] { albumTitle, track });

            Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_a_remix_listed_on_another_release_of_the_album()
        {
            var album = GivenAlbum("Kids", new[] { "Kids" }, new[] { "Kids", "Kids (Soulwax remix)" });

            Subject.IsSatisfiedBy(GivenRelease("(Soulwax Remix)", album), null).Accepted.Should().BeTrue();
        }

        [TestCase("Gold Dust (10th Anniversary Remixes)", true)]
        [TestCase("Gold Dust", false)]
        public void should_accept_a_remix_a_release_title_names(string releaseTitle, bool accepted)
        {
            var album = GivenAlbum("Gold Dust", new[] { "Gold Dust (radio edit)", "Gold Dust (Bou & Used remix)" });
            var release = Db.Single<AlbumRelease>();
            release.Title = releaseTitle;
            Db.Update(release);

            var decision = Subject.IsSatisfiedBy(GivenRelease("(10th Anniversary Remixes)", album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : "(10th Anniversary Remixes) isn't on Gold Dust");
        }

        [TestCase("When We Were Young (Seth Hills remix)", true)]
        [TestCase("When We Were Young (BENNETT remix)", false)]
        public void should_check_only_the_qualifier_that_names_the_remix(string track, bool accepted)
        {
            var album = GivenAlbum("When We Were Young (The Logical Song)", new[] { "When We Were Young (The Logical Song)", track });

            var decision = Subject.IsSatisfiedBy(GivenRelease("(The Logical Song)|(Seth Hills Remix)", album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : "(Seth Hills Remix) isn't on When We Were Young (The Logical Song)");
        }

        [TestCase("Satisfaction (808 State remix)", true)]
        [TestCase("Satisfaction (Maribou State remix)", false)]
        public void should_keep_the_number_in_a_remixer_name(string track, bool accepted)
        {
            var album = GivenAlbum("Satisfaction", new[] { "Satisfaction", track });

            var decision = Subject.IsSatisfiedBy(GivenRelease("(808 State Remix)", album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : "(808 State Remix) isn't on Satisfaction");
        }

        [TestCase(true, "A Track Called Jack (Low Steppa Deep Vibe)", "I Want Your Soul (Enrico Sangiuliano remix)")]
        [TestCase(false, "A Track Called Jack", "I Want Your Soul (Enrico Sangiuliano remix)")]
        public void should_find_each_remixer_on_some_track(bool accepted, params string[] tracks)
        {
            var album = GivenAlbum("A Track Called Jack / I Want Your Soul", tracks);

            var decision = Subject.IsSatisfiedBy(GivenRelease("(Low Steppa _ Enrico Sangiuliano Remixes)", album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : "(Low Steppa _ Enrico Sangiuliano Remixes) isn't on A Track Called Jack / I Want Your Soul");
        }

        [TestCase("(X Remix)", false, "Kids (Soulwax remix)")]
        [TestCase("(X Remix)", true, "Kids (X remix)")]
        [TestCase("(X Ambassadors Remix)", false, "Kids (The Ambassadors remix)")]
        [TestCase("(X Ambassadors Remix)", true, "Kids (X Ambassadors remix)")]
        [TestCase("(Project X Remix)", false, "Kids (Project Pablo remix)")]
        [TestCase("(Project X Remix)", true, "Kids (Project X remix)")]
        [TestCase("(Soulwax x MSTRKRFT Remix)", true, "Kids (Soulwax remix)", "Kids (MSTRKRFT remix)")]
        [TestCase("(Soulwax x MSTRKRFT Remix)", false, "Kids (Soulwax remix)")]
        public void should_read_x_as_a_separator_only_between_names(string qualifier, bool accepted, params string[] tracks)
        {
            var album = GivenAlbum("Kids", tracks.Prepend("Kids").ToArray());

            var decision = Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : $"{qualifier} isn't on Kids");
        }

        [TestCase("(Some Remixer’s Mix)", true, "Kids (Some Remixer remix)")]
        [TestCase("(Some Remixer's Remix)", true, "Kids (Some Remixer remix)")]
        [TestCase("(Some Remixer’s Mix)", false, "Kids (Other Remixer remix)")]
        public void should_read_a_possessive_remixer_as_the_name(string qualifier, bool accepted, string track)
        {
            var album = GivenAlbum("Kids", new[] { "Kids", track });

            var decision = Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null);

            decision.Accepted.Should().Be(accepted);
            decision.Reason.Should().Be(accepted ? null : $"{qualifier} isn't on Kids");
        }

        [Test]
        public void should_reject_when_one_of_the_albums_does_not_list_the_remix()
        {
            var remoteAlbum = GivenRelease("(Soulwax Remix)", GivenAlbum("Kids", new[] { "Kids (Soulwax remix)" }));
            remoteAlbum.Albums.Add(GivenAlbum("Time to Pretend", new[] { "Time to Pretend" }));

            Subject.IsSatisfiedBy(remoteAlbum, null).Reason.Should().Be("(Soulwax Remix) isn't on Time to Pretend");
        }

        [TestCase("Leave a Trace (Goldroom remix)", "(Goldroom Remix)")]
        [TestCase("Out of Time (Remix Bundle)", "(Remix Bundle)")]
        [TestCase("Kids (Soulwax mix)", "(Soulwax Remix)")]
        public void should_accept_a_remix_the_album_title_names(string albumTitle, string qualifier)
        {
            var album = GivenAlbum(albumTitle);

            Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null).Accepted.Should().BeTrue();
        }

        [TestCase("(Original Mix)")]
        [TestCase("(Bootleg)")]
        [TestCase("(Radio Edit)")]
        [TestCase("(DJ Mix)")]
        [TestCase("(2019 Mix)")]
        [TestCase("(Deluxe Edition)")]
        [TestCase(null)]
        public void should_accept_a_qualifier_that_is_not_a_remix(string qualifier)
        {
            var album = GivenAlbum("Satisfaction", new[] { "Satisfaction" });

            Subject.IsSatisfiedBy(GivenRelease(qualifier, album), null).Accepted.Should().BeTrue();
        }

        [TestCase("Galantis - Heartbreak Anthem (with David Guetta & Little Mix) (2021) [FLAC]")]
        [TestCase("Galantis - Heartbreak Anthem (feat. Little Mix) (2021) [FLAC]")]
        [TestCase("Galantis - Heartbreak Anthem (ft. Little Mix) (2021) [FLAC]")]
        [TestCase("Galantis - Heartbreak Anthem (featuring Little Mix) (2021) [FLAC]")]
        public void should_accept_a_credit_whose_artist_ends_in_a_mix_word(string releaseTitle)
        {
            var album = GivenAlbum("Heartbreak Anthem", new[] { "Heartbreak Anthem" });

            Subject.IsSatisfiedBy(GivenParsedRelease(releaseTitle, album), null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_a_remix_named_in_a_credit()
        {
            var album = GivenAlbum("Heartbreak Anthem", new[] { "Heartbreak Anthem" });

            var decision = Subject.IsSatisfiedBy(GivenParsedRelease("Galantis - Heartbreak Anthem (with Little Mix) (Netsky Remix) (2021) [FLAC]", album), null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be("(Netsky Remix) isn't on Heartbreak Anthem");
        }
    }
}
