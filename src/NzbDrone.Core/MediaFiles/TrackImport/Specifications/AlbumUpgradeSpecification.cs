using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.TrackImport.Specifications
{
    public class AlbumUpgradeSpecification : IImportDecisionEngineSpecification<LocalAlbumRelease>
    {
        private readonly ICustomFormatCalculationService _formatService;
        private readonly Logger _logger;

        // Develop's constructor, kept for plugins built against it; without the format service a release switch is checked on quality only, as in develop
        public AlbumUpgradeSpecification(Logger logger)
            : this(null, logger)
        {
        }

        public AlbumUpgradeSpecification(ICustomFormatCalculationService formatService, Logger logger)
        {
            _formatService = formatService;
            _logger = logger;
        }

        public Decision IsSatisfiedBy(LocalAlbumRelease item, DownloadClientItem downloadClientItem)
        {
            // check if we are changing release
            var currentRelease = item.AlbumRelease.Album.Value.AlbumReleases.Value.Single(x => x.Monitored);
            var newRelease = item.AlbumRelease;

            // if we are, check we are upgrading
            if (newRelease.Id != currentRelease.Id)
            {
                var artist = item.AlbumRelease.Album.Value.Artist.Value;
                var qualityComparer = new QualityModelComparer(artist.QualityProfile);

                // min quality of all new tracks
                var newMinQuality = item.LocalTracks.Select(x => x.Quality).OrderBy(x => x, qualityComparer).First();
                _logger.Debug("Min quality of new files: {0}", newMinQuality);

                // get minimum quality of existing release
                var currentFiles = CustomFormatDowngrade.ReleaseFiles(currentRelease);
                if (currentFiles.Any())
                {
                    var existingMinQuality = currentFiles.Select(x => x.Quality).OrderBy(x => x, qualityComparer).First();
                    _logger.Debug("Min quality of existing files: {0}", existingMinQuality);
                    if (qualityComparer.Compare(existingMinQuality, newMinQuality) > 0)
                    {
                        _logger.Debug("This album isn't a quality upgrade for all tracks. Skipping {0}", item);
                        return Decision.Reject("Not an upgrade for existing album file(s)");
                    }

                    return CheckCustomFormats(item, currentFiles, artist, qualityComparer);
                }
            }

            return Decision.Accept();
        }

        // CustomFormatDowngrade.Check has no quality test: each new file meets only the current files of its tier
        private Decision CheckCustomFormats(LocalAlbumRelease item, List<TrackFile> currentFiles, Artist artist, QualityModelComparer qualityComparer)
        {
            if (_formatService == null)
            {
                return Decision.Accept();
            }

            List<(QualityModel Quality, List<CustomFormat> CustomFormats)> currentQualities = null;

            foreach (var newFile in item.LocalTracks.Where(x => !currentFiles.Any(f => CustomFormatDowngrade.IsOwnFile(x, f))))
            {
                currentQualities ??= _formatService.ParseAlbumQualities(currentFiles, artist);

                foreach (var current in currentQualities.Where(x => qualityComparer.Compare(newFile.Quality.Quality, x.Quality.Quality) == 0))
                {
                    var decision = CustomFormatDowngrade.Check(artist.QualityProfile.Value, newFile, current.CustomFormats, _logger);

                    if (!decision.Accepted)
                    {
                        return decision;
                    }
                }
            }

            return Decision.Accept();
        }
    }
}
