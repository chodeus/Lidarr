using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.TrackImport
{
    public interface ILocalTrackCustomFormatCalculationService
    {
        void UpdateCustomFormats(List<LocalTrack> localTracks, bool newDownload);
    }

    public class LocalTrackCustomFormatCalculationService : ILocalTrackCustomFormatCalculationService
    {
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly Logger _logger;

        public LocalTrackCustomFormatCalculationService(IBuildFileNames fileNameBuilder, ICustomFormatCalculationService formatCalculator, Logger logger)
        {
            _fileNameBuilder = fileNameBuilder;
            _formatCalculator = formatCalculator;
            _logger = logger;
        }

        // Size is the album's, as a grab has: an album's new files and its library files each count as one album
        public void UpdateCustomFormats(List<LocalTrack> localTracks, bool newDownload)
        {
            foreach (var files in localTracks.Where(x => x.Artist != null).GroupBy(x => new { AlbumId = x.Album?.Id, Library = x.IsLibraryFile(newDownload) }))
            {
                var albumSize = files.Sum(x => x.Size);

                foreach (var localTrack in files)
                {
                    UpdateCustomFormats(localTrack, albumSize);
                }
            }
        }

        private void UpdateCustomFormats(LocalTrack localTrack, long albumSize)
        {
            var fileName = BuildFileName(localTrack);
            var profile = localTrack.Artist.QualityProfile?.Value;

            localTrack.FileNameUsedForCustomFormatCalculation = fileName;
            localTrack.CustomFormats = _formatCalculator.ParseCustomFormat(localTrack, fileName, albumSize);
            localTrack.CustomFormatScore = profile?.CalculateCustomFormatScore(localTrack.CustomFormats) ?? 0;
            localTrack.OriginalFileNameCustomFormats = _formatCalculator.ParseCustomFormat(localTrack, Path.GetFileName(localTrack.Path), albumSize);
            localTrack.OriginalFileNameCustomFormatScore = profile?.CalculateCustomFormatScore(localTrack.OriginalFileNameCustomFormats) ?? 0;
        }

        // Score a file by its own name when it has no new one: unmatched, or its name can't be built (the import reports that error)
        private string BuildFileName(LocalTrack localTrack)
        {
            if (localTrack.Album == null || localTrack.Release == null || !localTrack.Tracks.Any())
            {
                return Path.GetFileName(localTrack.Path);
            }

            try
            {
                localTrack.LinkTracks();

                return _fileNameBuilder.BuildTrackFileName(localTrack.Tracks, localTrack.Artist, localTrack.Album, localTrack.ToTrackFile(), Path.GetExtension(localTrack.Path));
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Couldn't build the new name of {0}, so its formats are scored by its own name", localTrack.Path);

                return Path.GetFileName(localTrack.Path);
            }
        }
    }
}
