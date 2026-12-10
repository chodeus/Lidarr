using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.History
{
    public static class HistoryServiceExtensions
    {
        public static EntityHistory MostRecentGrab(this IHistoryService historyService, string downloadId)
        {
            return downloadId.IsNullOrWhiteSpace() ? null : historyService.Find(downloadId, EntityHistoryEventType.Grabbed).MaxBy(x => x.Date);
        }

        public static IndexerFlags GetIndexerFlags(this EntityHistory history)
        {
            Enum.TryParse(history?.Data.GetValueOrDefault("indexerFlags"), true, out IndexerFlags flags);

            return flags;
        }
    }
}
