using System;
using System.Collections.Generic;
using NLog;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class AlbumTypeSpecification : IDecisionEngineSpecification
    {
        // Trackers and MusicBrainz can disagree on Single vs EP and EP vs Album, so only Single vs Album rejects
        private const int MaxRankDifference = 1;

        private static readonly Dictionary<string, int> AlbumTypeRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { PrimaryAlbumType.Single.Name, 0 },
            { PrimaryAlbumType.EP.Name, 1 },
            { PrimaryAlbumType.Album.Name, 2 }
        };

        private readonly Logger _logger;

        public AlbumTypeSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public Decision IsSatisfiedBy(RemoteAlbum subject, SearchCriteriaBase searchCriteria)
        {
            var releaseType = subject.ParsedAlbumInfo.AlbumType;

            // Only torrent titles are checked: a store indexer can pass on a store label that calls a single an album
            if (subject.Release.DownloadProtocol != nameof(TorrentDownloadProtocol) ||
                subject.ParsedAlbumInfo.Discography ||
                !AlbumTypeRanks.TryGetValue(releaseType ?? string.Empty, out var releaseRank))
            {
                return Decision.Accept();
            }

            foreach (var album in subject.Albums)
            {
                if (!AlbumTypeRanks.TryGetValue(album.AlbumType ?? string.Empty, out var albumRank))
                {
                    continue;
                }

                if (Math.Abs(releaseRank - albumRank) > MaxRankDifference)
                {
                    _logger.Debug("Rejecting release {0}: release type {1} doesn't match album type {2}", subject.Release.Title, releaseType, album.AlbumType);
                    return Decision.Reject("Release type {0} doesn't match album type {1}", releaseType, album.AlbumType);
                }
            }

            return Decision.Accept();
        }
    }
}
