using System.Collections.Generic;
using System.Data;
using System.Linq;
using Dapper;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(918)]
    public class move_hidden_files_to_monitored_release : NzbDroneMigrationBase
    {
        private const string TrackColumns = "SELECT \"Tracks\".\"Id\", \"Tracks\".\"TrackFileId\", \"Tracks\".\"ForeignRecordingId\", \"AlbumReleases\".\"AlbumId\" FROM \"Tracks\" JOIN \"AlbumReleases\" ON \"AlbumReleases\".\"Id\" = \"Tracks\".\"AlbumReleaseId\"";

        protected override void MainDbUpgrade()
        {
            Execute.WithConnection(MoveHiddenFiles);
        }

        // Mirrors TrackService.MoveFilesToRelease for the files earlier imports left on the release they switched away from
        private void MoveHiddenFiles(IDbConnection conn, IDbTransaction tran)
        {
            var empty = conn.Query<TrackLink>($"{TrackColumns} WHERE \"AlbumReleases\".\"Monitored\" AND \"Tracks\".\"TrackFileId\" = 0 ORDER BY \"Tracks\".\"Id\"", transaction: tran)
                .GroupBy(t => (t.AlbumId, t.ForeignRecordingId))
                .ToDictionary(g => g.Key, g => new Queue<TrackLink>(g));

            var hidden = conn.Query<TrackLink>($"{TrackColumns} JOIN \"TrackFiles\" ON \"TrackFiles\".\"Id\" = \"Tracks\".\"TrackFileId\" WHERE NOT \"AlbumReleases\".\"Monitored\" ORDER BY \"Tracks\".\"Id\"", transaction: tran)
                .Where(t => !string.IsNullOrEmpty(t.ForeignRecordingId))
                .ToList();

            var changed = new List<TrackLink>();

            foreach (var track in hidden)
            {
                if (!empty.TryGetValue((track.AlbumId, track.ForeignRecordingId), out var targets) || !targets.TryDequeue(out var target))
                {
                    continue;
                }

                changed.Add(new TrackLink { Id = target.Id, TrackFileId = track.TrackFileId });
                changed.Add(new TrackLink { Id = track.Id, TrackFileId = 0 });
            }

            conn.Execute("UPDATE \"Tracks\" SET \"TrackFileId\" = @TrackFileId WHERE \"Id\" = @Id", changed, transaction: tran);

            _logger.Info("Moved {0} of {1} files on unmonitored releases onto the monitored release's track of their recording", changed.Count / 2, hidden.Count);
        }

        private class TrackLink
        {
            public int Id { get; set; }
            public int TrackFileId { get; set; }
            public string ForeignRecordingId { get; set; }
            public int AlbumId { get; set; }
        }
    }
}
