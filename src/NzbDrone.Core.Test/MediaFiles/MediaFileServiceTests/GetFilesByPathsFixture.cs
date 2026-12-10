using System.Collections.Generic;
using System.Linq;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.MediaFileServiceTests
{
    [TestFixture]
    public class GetFilesByPathsFixture : DbTest<MediaFileService, TrackFile>
    {
        private const string GrabTitle = "Artist - Album (2020) [FLAC] [WEB]";
        private static readonly string DiskPath = @"C:\Test\Music\Artíst\Álbum\01 - Tráck.flac".AsOsAgnostic();

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<IMediaFileRepository>(Mocker.Resolve<MediaFileRepository>());
        }

        private TrackFile GivenSavedFile(string path, string sceneName = null)
        {
            return Db.Insert(new TrackFile { Path = path, SceneName = sceneName, Quality = new QualityModel(Quality.FLAC) });
        }

        [Test]
        public void should_return_the_saved_file_under_its_disk_path_and_nothing_for_a_new_path()
        {
            var saved = GivenSavedFile(DiskPath, GrabTitle);
            var newPath = @"C:\Test\Music\Artist\Album\02 - Track.flac".AsOsAgnostic();

            var files = Subject.GetFilesByPaths(new List<string> { DiskPath, newPath });

            files[DiskPath].Should().ContainSingle().Which.SceneName.Should().Be(GrabTitle);
            files[DiskPath].Single().Id.Should().Be(saved.Id);
            files[newPath].Should().BeEmpty();
        }

        [TestCase(NormalizationForm.FormC, NormalizationForm.FormD)]
        [TestCase(NormalizationForm.FormD, NormalizationForm.FormC)]
        public void should_find_a_saved_path_in_another_unicode_form_under_the_disk_path(NormalizationForm savedForm, NormalizationForm diskForm)
        {
            var saved = GivenSavedFile(DiskPath.Normalize(savedForm), GrabTitle);
            var disk = DiskPath.Normalize(diskForm);
            disk.Should().NotBe(saved.Path);

            Subject.GetFilesByPaths(new List<string> { disk })[disk].Should().ContainSingle().Which.Id.Should().Be(saved.Id);
        }

        [Test]
        public void should_find_a_saved_path_that_is_not_clean_under_the_disk_path()
        {
            var saved = GivenSavedFile(@"C:\Test\Music\Artist\\Album\01 - Track.flac".AsOsAgnostic(), GrabTitle);
            var disk = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();

            Subject.GetFilesByPaths(new List<string> { disk })[disk].Should().ContainSingle().Which.Id.Should().Be(saved.Id);
        }

        [Test]
        public void should_not_find_a_saved_path_that_differs_only_in_case()
        {
            PosixOnly();

            GivenSavedFile(@"C:\Test\Music\Artist\ALBUM\01 - Track.flac".AsOsAgnostic(), GrabTitle);
            var disk = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();

            Subject.GetFilesByPaths(new List<string> { disk })[disk].Should().BeEmpty();
        }

        [Test]
        public void should_find_every_saved_path_that_differs_only_in_case_on_windows()
        {
            WindowsOnly();

            var upper = GivenSavedFile(@"C:\Test\Music\Artist\ALBUM\01 - Track.flac".AsOsAgnostic(), GrabTitle);
            var lower = GivenSavedFile(@"C:\Test\Music\Artist\album\01 - Track.flac".AsOsAgnostic());
            var disk = @"C:\Test\Music\Artist\Album\01 - Track.flac".AsOsAgnostic();

            Subject.GetFilesByPaths(new List<string> { disk })[disk].Select(x => x.Id).Should().Equal(upper.Id, lower.Id);
        }

        [Test]
        public void should_return_every_file_once_across_two_batches_when_a_path_is_requested_twice()
        {
            var saved = Enumerable.Range(1, 501)
                .Select(i => new TrackFile { Path = $@"C:\Test\Music\Artist\Album\{i:D4} - Track.flac".AsOsAgnostic(), Quality = new QualityModel(Quality.FLAC) })
                .ToList();
            Db.InsertMany(saved);

            var files = Subject.GetFilesByPaths(saved.Select(x => x.Path).Append(saved[0].Path).ToList());

            files[saved[0].Path].Should().ContainSingle();
            files.SelectMany(x => x).Should().HaveCount(501);
        }

        [Test]
        public void should_put_the_oldest_saved_row_of_a_file_first()
        {
            var repository = new Mock<IMediaFileRepository>();
            repository.Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                      .Returns(new List<TrackFile>
                      {
                          new TrackFile { Id = 7, Path = DiskPath.Normalize(NormalizationForm.FormC) },
                          new TrackFile { Id = 3, Path = DiskPath.Normalize(NormalizationForm.FormD), SceneName = GrabTitle }
                      });

            var files = new MediaFileService(repository.Object, Mock.Of<IEventAggregator>(), TestLogger).GetFilesByPaths(new List<string> { DiskPath });

            files[DiskPath].Select(x => x.Id).Should().Equal(3, 7);
        }

        [Test]
        public void should_put_the_mapped_row_of_a_file_before_an_older_unmapped_one()
        {
            var repository = new Mock<IMediaFileRepository>();
            repository.Setup(s => s.GetFilesByPaths(It.IsAny<List<string>>()))
                      .Returns(new List<TrackFile>
                      {
                          new TrackFile { Id = 3, AlbumId = 0, Path = DiskPath.Normalize(NormalizationForm.FormD) },
                          new TrackFile { Id = 7, AlbumId = 5, Path = DiskPath.Normalize(NormalizationForm.FormC), SceneName = GrabTitle }
                      });

            var files = new MediaFileService(repository.Object, Mock.Of<IEventAggregator>(), TestLogger).GetFilesByPaths(new List<string> { DiskPath });

            files[DiskPath].Select(x => x.Id).Should().Equal(7, 3);
        }

        [Test]
        public void should_not_read_saved_files_for_no_paths()
        {
            var repository = new Mock<IMediaFileRepository>();

            var files = new MediaFileService(repository.Object, Mock.Of<IEventAggregator>(), TestLogger).GetFilesByPaths(new List<string>());

            files.Should().BeEmpty();
            repository.Verify(s => s.GetFilesByPaths(It.IsAny<List<string>>()), Times.Never());
        }
    }
}
