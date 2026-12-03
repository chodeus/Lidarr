using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.Music;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.TrackImport
{
    [TestFixture]
    public class LocalTrackCustomFormatCalculationServiceFixture : CoreTest<LocalTrackCustomFormatCalculationService>
    {
        private const string DownloadPath = @"C:\Test\Downloads\Artist - Album\01 - Original Title.flac";
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";

        private NamingConfig _namingConfig;
        private Artist _artist;
        private Album _album;
        private AlbumRelease _release;

        [SetUp]
        public void Setup()
        {
            var formats = new List<CustomFormat>
            {
                new CustomFormat("Renamed", new ReleaseTitleSpecification { Value = @"^Artist - Album - 01 - Renamed Title\.flac$" }) { Id = 1 },
                new CustomFormat("Original", new ReleaseTitleSpecification { Value = "Original Title" }) { Id = 2 },
                new CustomFormat("WEB", new ReleaseTitleSpecification { Value = @"\bWEB\b" }) { Id = 3 },
                new CustomFormat("Big", new SizeSpecification { Min = 0.5, Max = 1 }) { Id = 4 }
            };

            _artist = new Artist
            {
                Name = "Artist",
                Path = @"C:\Test\Music\Artist".AsOsAgnostic(),
                QualityProfile = new QualityProfile { FormatItems = formats.Select(f => new ProfileFormatItem { Format = f, Score = f.Id * 10 }).ToList() }
            };
            _album = new Album { Id = 1, Title = "Album", ReleaseDate = new DateTime(2020, 1, 1) };
            _release = new AlbumRelease { Media = new List<Medium> { new Medium { Number = 1, Format = "CD" } } };

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameTracks = true;

            Mocker.GetMock<INamingConfigService>().Setup(s => s.GetConfig()).Returns(_namingConfig);
            Mocker.GetMock<IQualityDefinitionService>().Setup(s => s.Get(It.IsAny<Quality>())).Returns<Quality>(q => Quality.DefaultQualityDefinitions.First(d => d.Quality == q));
            Mocker.GetMock<ICustomFormatService>().Setup(s => s.All()).Returns(formats);
            Mocker.SetConstant<ICustomFormatCalculationService>(Mocker.Resolve<CustomFormatCalculationService>());
            Mocker.SetConstant<IBuildFileNames>(Mocker.Resolve<FileNameBuilder>());
        }

        // Tracks as identification gives them: not yet linked to their release, which naming reads
        private LocalTrack GivenTrack(string path = DownloadPath, long size = 0, string sceneName = GrabTitle, int number = 1, Album album = null)
        {
            return new LocalTrack
            {
                Path = path.AsOsAgnostic(),
                Size = size,
                SceneName = sceneName,
                Quality = new QualityModel(Quality.FLAC),
                Artist = _artist,
                Album = album ?? _album,
                Release = _release,
                Tracks = new List<Track> { new Track { Title = "Renamed Title", AbsoluteTrackNumber = number, MediumNumber = 1 } }
            };
        }

        private static IEnumerable<string> Names(List<CustomFormat> formats) => formats.Select(f => f.Name);

        [Test]
        public void should_update_custom_formats_on_local_track()
        {
            var localTrack = GivenTrack();

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            localTrack.FileNameUsedForCustomFormatCalculation.Should().Be(Path.Combine("Album (2020)", "Artist - Album - 01 - Renamed Title.flac"));
            Names(localTrack.CustomFormats).Should().BeEquivalentTo("Renamed", "WEB");
            localTrack.CustomFormatScore.Should().Be(10 + 30);
            Names(localTrack.OriginalFileNameCustomFormats).Should().BeEquivalentTo("Original", "WEB");
            localTrack.OriginalFileNameCustomFormatScore.Should().Be(20 + 30);
        }

        [Test]
        public void should_take_the_original_name_as_release_title_without_a_grab_title()
        {
            var localTrack = GivenTrack(sceneName: null);

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            Names(localTrack.CustomFormats).Should().BeEquivalentTo("Renamed", "Original");
        }

        [Test]
        public void should_score_a_multi_disc_file_by_its_name_without_the_medium_folder()
        {
            _release.Media.Add(new Medium { Number = 2, Format = "CD" });
            var localTrack = GivenTrack();

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            localTrack.FileNameUsedForCustomFormatCalculation.Should().Be(Path.Combine("Album (2020)", "CD 01", "Artist - Album - 01 - Renamed Title.flac"));
            Names(localTrack.CustomFormats).Should().Contain("Renamed");
        }

        [Test]
        public void should_score_the_original_name_when_renaming_is_off()
        {
            _namingConfig.RenameTracks = false;
            var localTrack = GivenTrack();

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            localTrack.FileNameUsedForCustomFormatCalculation.Should().Be("01 - Original Title.flac");
            Names(localTrack.CustomFormats).Should().BeEquivalentTo("Original", "WEB");
        }

        [Test]
        public void should_score_a_file_matched_to_no_track_by_its_own_name()
        {
            var localTrack = GivenTrack();
            localTrack.Tracks = new List<Track>();

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            localTrack.FileNameUsedForCustomFormatCalculation.Should().Be("01 - Original Title.flac");
            Names(localTrack.CustomFormats).Should().BeEquivalentTo("Original", "WEB");
        }

        [Test]
        public void should_score_a_file_whose_name_cannot_be_built_by_its_own_name()
        {
            _namingConfig.StandardTrackFormat = string.Empty;
            var localTrack = GivenTrack();

            Subject.UpdateCustomFormats(new List<LocalTrack> { localTrack }, newDownload: true);

            localTrack.FileNameUsedForCustomFormatCalculation.Should().Be("01 - Original Title.flac");
            Names(localTrack.CustomFormats).Should().BeEquivalentTo("Original", "WEB");
            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase(true, new[] { true, true, false, false })]
        [TestCase(false, new[] { true, true, true, false })]
        public void should_size_each_albums_new_and_library_files_as_separate_albums(bool newDownload, bool[] big)
        {
            var localTracks = new List<LocalTrack>
            {
                GivenTrack(size: 300.Megabytes()),
                GivenTrack(@"C:\Test\Downloads\Artist - Album\02 - Original Title.flac", 300.Megabytes(), number: 2),
                GivenTrack(@"C:\Test\Music\Artist\Album (2020)\Artist - Album - 03 - Kept.flac", 100.Megabytes(), number: 3),
                GivenTrack(@"C:\Test\Downloads\Artist - Other\01 - Other.flac", 300.Megabytes(), album: new Album { Id = 2, Title = "Other" })
            };

            Subject.UpdateCustomFormats(localTracks, newDownload);

            localTracks.Select(x => Names(x.CustomFormats).Contains("Big")).Should().Equal(big);
        }
    }
}
