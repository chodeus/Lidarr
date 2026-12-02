using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class ImportApprovedTracksReimportFixture : DbTest<ImportApprovedTracks, TrackFile>
    {
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";

        private Artist _artist;
        private Album _album;
        private AlbumRelease _release;
        private string _path;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IMediaFileRepository>(Mocker.Resolve<MediaFileRepository>());
            Mocker.SetConstant<IMediaFileService>(Mocker.Resolve<MediaFileService>());

            _artist = Builder<Artist>.CreateNew()
                .With(a => a.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                .With(a => a.Path = @"C:\Test\Music\Artist".AsOsAgnostic())
                .Build();

            _album = Builder<Album>.CreateNew().With(a => a.Artist = _artist).Build();
            _release = Builder<AlbumRelease>.CreateNew().With(r => r.AlbumId = _album.Id).With(r => r.Monitored = true).Build();
            _album.AlbumReleases = new List<AlbumRelease> { _release };

            _path = Path.Combine(_artist.Path, "Album", "01 - Track.flac");
        }

        private TrackFile GivenSavedFile(string sceneName)
        {
            return Db.Insert(Builder<TrackFile>.CreateNew()
                .With(f => f.Path = _path)
                .With(f => f.AlbumId = _album.Id)
                .With(f => f.SceneName = sceneName)
                .With(f => f.Quality = new QualityModel(Quality.FLAC))
                .BuildNew());
        }

        private List<ImportResult> Reimport()
        {
            var localTrack = new LocalTrack
            {
                Artist = _artist,
                Album = _album,
                Release = _release,
                Tracks = Builder<Track>.CreateListOfSize(1).Build().ToList(),
                Path = _path,
                Quality = new QualityModel(Quality.FLAC),
                FileTrackInfo = new ParsedTrackInfo(),
                ExistingFile = true
            };

            return Subject.Import(new List<ImportDecision<LocalTrack>> { new ImportDecision<LocalTrack>(localTrack) }, false);
        }

        [Test]
        public void should_keep_the_saved_grab_title_when_a_library_file_is_reimported()
        {
            var saved = GivenSavedFile(GrabTitle);

            var results = Reimport();

            results.Should().ContainSingle().Which.Result.Should().Be(ImportResultType.Imported);

            var stored = AllStoredModels.Should().ContainSingle().Subject;
            stored.Id.Should().NotBe(saved.Id);
            stored.SceneName.Should().Be(GrabTitle);
        }
    }
}
