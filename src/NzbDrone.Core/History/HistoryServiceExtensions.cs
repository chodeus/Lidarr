using System.Linq;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.History
{
    public static class HistoryServiceExtensions
    {
        public static EntityHistory MostRecentGrab(this IHistoryService historyService, string downloadId)
        {
            return downloadId.IsNullOrWhiteSpace() ? null : historyService.Find(downloadId, EntityHistoryEventType.Grabbed).MaxBy(x => x.Date);
        }
    }
}
