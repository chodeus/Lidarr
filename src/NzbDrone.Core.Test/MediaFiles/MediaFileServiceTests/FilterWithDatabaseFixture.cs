using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.MediaFileServiceTests
{
    [TestFixture]
    public class FilterWithDatabaseFixture : DbTest<MediaFileService, TrackFile>
    {
        private readonly DateTime _lastWrite = new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private MockFileSystem _fileSystem;
        private TrackFile _saved;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IMediaFileRepository>(Mocker.Resolve<MediaFileRepository>());
            _fileSystem = new MockFileSystem();

            _saved = new TrackFile
            {
                Path = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic(),
                Size = 100,
                Modified = _lastWrite,
                Quality = new QualityModel(Quality.FLAC)
            };
            Db.Insert(_saved);
        }

        private IFileInfo GivenDiskFile(string path)
        {
            _fileSystem.AddFile(path, new MockFileData(new byte[100]) { LastWriteTime = _lastWrite });

            return _fileSystem.FileInfo.FromFileName(path);
        }

        [Test]
        public void known_filter_should_drop_the_unchanged_saved_file_and_keep_a_new_one()
        {
            var unchanged = GivenDiskFile(_saved.Path);
            var added = GivenDiskFile(@"C:\Test\Music\Artist\Album\02 - Track.flac".AsOsAgnostic());

            Subject.FilterUnchangedFiles(new List<IFileInfo> { unchanged, added }, FilterFilesType.Known).Should().Equal(added);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void matched_filter_should_drop_the_unchanged_saved_file_only_when_it_has_tracks(bool hasTrack)
        {
            if (hasTrack)
            {
                Db.Insert(Builder<Track>.CreateNew().With(t => t.Id = 0).With(t => t.TrackFileId = _saved.Id).Build());
            }

            var unchanged = GivenDiskFile(_saved.Path);

            Subject.FilterUnchangedFiles(new List<IFileInfo> { unchanged }, FilterFilesType.Matched).Should().HaveCount(hasTrack ? 0 : 1);
        }
    }
}
