using System.Linq;
using NLog;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class AlbumInLongerTitleSpecification : IDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public AlbumInLongerTitleSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public Decision IsSatisfiedBy(RemoteAlbum subject, SearchCriteriaBase searchCriteria)
        {
            if (subject.ParsedAlbumInfo?.AlbumInLongerTitle != true)
            {
                return Decision.Accept();
            }

            var albums = string.Join(", ", subject.Albums.Select(a => a.Title));

            _logger.Debug("Rejecting release {0}: it names {1} only inside a longer title", subject.Release.Title, albums);
            return Decision.Reject("Names {0} only inside a longer title", albums);
        }
    }
}
