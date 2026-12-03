using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.CustomFormats
{
    public static class AlbumFileFormats
    {
        // An album's files read by the album's size, as its grab was; files with the same quality and score count once
        public static List<(QualityModel Quality, List<CustomFormat> CustomFormats)> ParseAlbumQualities(this ICustomFormatCalculationService formatService, List<TrackFile> albumFiles, Artist artist)
        {
            var qualityProfile = artist.QualityProfile.Value;

            return albumFiles.Zip(formatService.ParseCustomFormats(albumFiles, artist), (f, customFormats) => (f.Quality, CustomFormats: customFormats))
                             .DistinctBy(f => (f.Quality, qualityProfile.CalculateCustomFormatScore(f.CustomFormats)))
                             .ToList();
        }
    }
}
