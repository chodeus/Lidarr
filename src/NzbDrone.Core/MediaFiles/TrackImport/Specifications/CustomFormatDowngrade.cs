using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;

namespace NzbDrone.Core.MediaFiles.TrackImport.Specifications
{
    public static class CustomFormatDowngrade
    {
        public static List<TrackFile> ReleaseFiles(AlbumRelease release)
        {
            return release.Tracks.Value.Where(x => x.HasFile)
                                       .Select(x => x.TrackFile.Value)
                                       .Where(x => x != null)
                                       .DistinctBy(x => x.Id)
                                       .ToList();
        }

        // A file at a saved file's own path is that file re-decided (a rescan, a manual import from the artist folder), not its replacement
        public static bool IsOwnFile(LocalTrack localTrack, TrackFile trackFile)
        {
            return localTrack.Path.PathEquals(trackFile.Path);
        }

        public static List<LocalTrack> NewFiles(List<LocalTrack> localTracks, List<TrackFile> currentFiles)
        {
            return localTracks.Where(x => !currentFiles.Any(f => IsOwnFile(x, f))).ToList();
        }

        // For a new file at the same quality as the file it replaces (Sonarr's import check): a lower score is refused, an equal one imports
        public static Decision Check(QualityProfile qualityProfile, LocalTrack newFile, List<CustomFormat> currentFormats, Logger logger)
        {
            var currentScore = qualityProfile.CalculateCustomFormatScore(currentFormats);

            if (newFile.CustomFormatScore >= currentScore)
            {
                return Decision.Accept();
            }

            logger.Debug("New item's custom formats [{0}] ({1}) do not improve on [{2}] ({3}), skipping",
                newFile.CustomFormats.ConcatToString(),
                newFile.CustomFormatScore,
                currentFormats.ConcatToString(),
                currentScore);

            if (newFile.OriginalFileNameCustomFormatScore > currentScore)
            {
                return Decision.Reject("Not a Custom Format upgrade for existing track file(s). AfterRename: [{0}] ({1}) do not improve on Existing: [{2}] ({3}) even though BeforeRename: [{4}] ({5}) did.",
                    newFile.CustomFormats.ConcatToString(),
                    newFile.CustomFormatScore,
                    currentFormats.ConcatToString(),
                    currentScore,
                    newFile.OriginalFileNameCustomFormats.ConcatToString(),
                    newFile.OriginalFileNameCustomFormatScore);
            }

            return Decision.Reject("Not a Custom Format upgrade for existing track file(s). New: [{0}] ({1}) do not improve on Existing: [{2}] ({3})",
                newFile.CustomFormats.ConcatToString(),
                newFile.CustomFormatScore,
                currentFormats.ConcatToString(),
                currentScore);
        }
    }
}
