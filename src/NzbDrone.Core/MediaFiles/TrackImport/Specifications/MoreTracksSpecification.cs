using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Download;
using NzbDrone.Core.History;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.TrackImport.Specifications
{
    public class MoreTracksSpecification : IImportDecisionEngineSpecification<LocalAlbumRelease>
    {
        private readonly UpgradeDiskSpecification _upgradeDiskSpecification;
        private readonly ICustomFormatCalculationService _formatService;
        private readonly IHistoryService _historyService;
        private readonly Logger _logger;

        // Develop's constructor, kept for plugins built against it; without the services a smaller release is rejected, as in develop
        public MoreTracksSpecification(Logger logger)
            : this(null, null, null, logger)
        {
        }

        public MoreTracksSpecification(UpgradeDiskSpecification upgradeDiskSpecification, ICustomFormatCalculationService formatService, IHistoryService historyService, Logger logger)
        {
            _upgradeDiskSpecification = upgradeDiskSpecification;
            _formatService = formatService;
            _historyService = historyService;
            _logger = logger;
        }

        public Decision IsSatisfiedBy(LocalAlbumRelease item, DownloadClientItem downloadClientItem)
        {
            var existingRelease = item.AlbumRelease.Album.Value.AlbumReleases.Value.Single(x => x.Monitored);
            var existingTracks = existingRelease.Tracks.Value.Where(x => x.HasFile).ToList();
            var existingTrackCount = existingTracks.Count;
            if (item.AlbumRelease.Id != existingRelease.Id &&
                item.TrackCount < existingTrackCount)
            {
                if (IsAllowedSmallerReleaseUpgrade(item, existingTracks, downloadClientItem))
                {
                    _logger.Debug($"This release has fewer tracks ({item.TrackCount}) than existing {existingRelease} ({existingTrackCount}) but is an upgrade. Accepting {item}");
                    return Decision.Accept();
                }

                _logger.Debug($"This release has fewer tracks ({item.TrackCount}) than existing {existingRelease} ({existingTrackCount}). Skipping {item}");
                return Decision.Reject("Has fewer tracks than existing release");
            }

            _logger.Trace("Accepting release {0}", item);
            return Decision.Accept();
        }

        // UpgradeDiskSpecification's per-file test, passed by every new file, so a release grabbed as an upgrade can import
        private bool IsAllowedSmallerReleaseUpgrade(LocalAlbumRelease item, List<Track> existingTracks, DownloadClientItem downloadClientItem)
        {
            // Library files joined in by a rescan are the existing files, not an upgrade to them.
            var existingPaths = item.ExistingTracks?.Select(x => x.Path).ToHashSet() ?? new HashSet<string>();
            var incoming = item.LocalTracks.Where(x => !existingPaths.Contains(x.Path)).ToList();
            var existingFiles = existingTracks.Select(x => x.TrackFile?.Value).DistinctBy(x => x?.Id).ToList();
            var artist = incoming.FirstOrDefault()?.Artist;
            var profile = artist?.QualityProfile?.Value;

            if (_upgradeDiskSpecification == null || profile?.UpgradeAllowed != true || !profile.AllowSmallerReleaseUpgrades || incoming.Any(x => x.Quality == null) || existingFiles.Any(x => x?.Quality == null))
            {
                return false;
            }

            var grabFormats = GrabFormats(artist, downloadClientItem);
            var incomingFormats = grabFormats != null ? incoming.Select(_ => grabFormats).ToList() : _formatService.ParseCustomFormats(incoming);

            return incoming.Zip(incomingFormats, (track, formats) => (track.Quality, Formats: formats))
                           .DistinctBy(x => (x.Quality, profile.CalculateCustomFormatScore(x.Formats)))
                           .All(x => _upgradeDiskSpecification.IsUpgrade(artist, existingFiles, x.Quality, x.Formats));
        }

        // The grab's formats, re-read from its history entry; null without a grab, so each new file is scored by its name
        private List<CustomFormat> GrabFormats(Artist artist, DownloadClientItem downloadClientItem)
        {
            var downloadId = downloadClientItem?.DownloadId;
            var grab = downloadId.IsNotNullOrWhiteSpace()
                ? _historyService.Find(downloadId, EntityHistoryEventType.Grabbed).MaxBy(x => x.Date)
                : null;

            return grab == null ? null : _formatService.ParseCustomFormat(grab, artist);
        }
    }
}
