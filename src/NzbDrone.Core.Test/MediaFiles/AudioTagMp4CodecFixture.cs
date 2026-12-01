using System;
using System.IO;
using System.Linq;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class AudioTagMp4CodecFixture : CoreTest
    {
        private string CopyWithSampleEntry(string sampleEntry)
        {
            var bytes = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "Media", "nin.m4a"));
            var mp4a = Encoding.ASCII.GetBytes("mp4a");
            var offsets = Enumerable.Range(0, bytes.Length - mp4a.Length + 1)
                .Where(i => bytes.AsSpan(i, mp4a.Length).SequenceEqual(mp4a))
                .ToList();

            offsets.Should().ContainSingle();
            Encoding.ASCII.GetBytes(sampleEntry).CopyTo(bytes, offsets[0]);

            var path = GetTempFilePath() + ".m4a";
            File.WriteAllBytes(path, bytes);

            return path;
        }

        [Test]
        public void should_read_aac_from_an_mp4a_sample_entry()
        {
            var tag = new AudioTag(CopyWithSampleEntry("mp4a"));

            tag.Quality.Quality.Should().Be(Quality.AAC_VBR);
            tag.MediaInfo.AudioFormat.Should().Be("MPEG-4 Audio (mp4a)");
        }

        [Test]
        public void should_read_flac_from_a_flac_sample_entry()
        {
            var tag = new AudioTag(CopyWithSampleEntry("fLaC"));

            tag.Quality.Quality.Should().Be(Quality.FLAC);
            tag.MediaInfo.AudioFormat.Should().Be("MPEG-4 Audio (fLaC)");
        }

        [TestCase("ec-3")]
        [TestCase("ac-3")]
        public void should_read_an_unsupported_sample_entry_as_unknown(string sampleEntry)
        {
            var tag = new AudioTag(CopyWithSampleEntry(sampleEntry));

            tag.Quality.Quality.Should().Be(Quality.Unknown);
            tag.Quality.QualityDetectionSource.Should().Be(QualityDetectionSource.TagLib);
            tag.MediaInfo.AudioFormat.Should().Be($"MPEG-4 Audio ({sampleEntry})");
        }
    }
}
