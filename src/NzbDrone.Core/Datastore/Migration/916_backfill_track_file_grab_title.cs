using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using Dapper;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(916)]
    public class backfill_track_file_grab_title : NzbDroneMigrationBase
    {
        private const int Grabbed = 1;
        private const int TrackFileImported = 3;

        protected override void MainDbUpgrade()
        {
            Execute.WithConnection(BackfillGrabTitles);
        }

        private void BackfillGrabTitles(IDbConnection conn, IDbTransaction tran)
        {
            var untitled = conn.Query<int>("SELECT \"Id\" FROM \"TrackFiles\" WHERE \"SceneName\" IS NULL", transaction: tran).ToHashSet();
            var imports = LatestImports(conn, tran, untitled);
            var grabs = GrabsByDownloadId(conn, tran);

            // Mirrors MostRecentGrab at import time: the latest grab no later than the import
            var updates = imports
                .Select(x => new
                {
                    Id = x.Key,
                    SceneName = grabs[x.Value.DownloadId].Where(g => g.Date <= x.Value.Date).MaxBy(g => g.Date)?.Title
                })
                .Where(x => x.SceneName != null)
                .ToList();

            conn.Execute("UPDATE \"TrackFiles\" SET \"SceneName\" = @SceneName WHERE \"Id\" = @Id", updates, transaction: tran);

            _logger.Info("Filled the grab title from download history for {0} of {1} track files without one", updates.Count, untitled.Count);
        }

        private Dictionary<int, HistoryEvent> LatestImports(IDbConnection conn, IDbTransaction tran, HashSet<int> fileIds)
        {
            var imports = new Dictionary<int, HistoryEvent>();
            var unreadable = 0;

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = $"SELECT \"Date\", \"DownloadId\", \"Data\" FROM \"History\" WHERE \"EventType\" = {TrackFileImported} AND \"DownloadId\" IS NOT NULL";

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                if (!TryReadImport(reader.GetString(2), out var fileId, out var fromDownloadClient))
                {
                    unreadable++;
                    continue;
                }

                var import = new HistoryEvent(reader.GetDateTime(0), reader.GetString(1), null);

                // No download client: the DownloadId is FindDownloadId's guess, and the import itself took no grab title
                if (fromDownloadClient && fileIds.Contains(fileId) &&
                    (!imports.TryGetValue(fileId, out var seen) || import.Date > seen.Date))
                {
                    imports[fileId] = import;
                }
            }

            if (unreadable > 0)
            {
                _logger.Warn("Skipped {0} track import history rows without a readable file id", unreadable);
            }

            return imports;
        }

        private static ILookup<string, HistoryEvent> GrabsByDownloadId(IDbConnection conn, IDbTransaction tran)
        {
            var grabs = new List<HistoryEvent>();

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = $"SELECT \"Date\", \"DownloadId\", \"SourceTitle\" FROM \"History\" WHERE \"EventType\" = {Grabbed} AND \"DownloadId\" IS NOT NULL";

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                grabs.Add(new HistoryEvent(reader.GetDateTime(0), reader.GetString(1), reader.GetString(2)));
            }

            return grabs.ToLookup(x => x.DownloadId);
        }

        private static bool TryReadImport(string data, out int fileId, out bool fromDownloadClient)
        {
            fileId = 0;
            fromDownloadClient = false;

            try
            {
                using var json = JsonDocument.Parse(data);
                var root = json.RootElement;

                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("fileId", out var id) ||
                    id.ValueKind != JsonValueKind.String ||
                    !int.TryParse(id.GetString(), out fileId))
                {
                    return false;
                }

                fromDownloadClient = root.TryGetProperty("downloadClient", out var client) && client.ValueKind == JsonValueKind.String;

                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private sealed record HistoryEvent(DateTime Date, string DownloadId, string Title);
    }
}
