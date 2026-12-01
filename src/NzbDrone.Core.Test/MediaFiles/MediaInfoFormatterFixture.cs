using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class MediaInfoFormatterFixture : CoreTest
    {
        [TestCase("MPEG-4 Audio (mp4a)", "AAC")]
        [TestCase("MPEG-4 Audio (drms)", "AAC")]
        [TestCase("MPEG-4 Audio (alac)", "ALAC")]
        [TestCase("MPEG-4 Audio (fLaC)", "FLAC")]
        [TestCase("MPEG-4 Audio (Opus)", "OPUS")]
        [TestCase("MPEG-4 Audio (ec-3)", "Unknown")]
        [TestCase("MPEG-4 Audio (ac-3)", "Unknown")]
        [TestCase("Flac Audio", "FLAC")]
        public void should_format_audio_codec(string audioFormat, string expected)
        {
            var mediaInfo = new MediaInfoModel { AudioFormat = audioFormat };

            MediaInfoFormatter.FormatAudioCodec(mediaInfo).Should().Be(expected);
        }
    }
}
