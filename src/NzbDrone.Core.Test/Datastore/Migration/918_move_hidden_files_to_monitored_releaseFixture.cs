using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class move_hidden_files_to_monitored_releaseFixture : MigrationTest<move_hidden_files_to_monitored_release>
    {
        private static void GivenRelease(move_hidden_files_to_monitored_release c, int id, int albumId, bool monitored)
        {
            c.Insert.IntoTable("AlbumReleases").Row(new
            {
                Id = id,
                ForeignReleaseId = id.ToString(),
                AlbumId = albumId,
                Title = "Title",
                Status = "Status",
                Duration = 0,
                Monitored = monitored,
                OldForeignReleaseIds = "[]"
            });
        }

        private static void GivenTrack(move_hidden_files_to_monitored_release c, int id, int releaseId, string recording, int fileId)
        {
            c.Insert.IntoTable("Tracks").Row(new
            {
                Id = id,
                ForeignTrackId = id.ToString(),
                Explicit = false,
                TrackFileId = fileId,
                Duration = 100,
                MediumNumber = 1,
                AbsoluteTrackNumber = id,
                ForeignRecordingId = recording,
                AlbumReleaseId = releaseId,
                ArtistMetadataId = 0,
                OldForeignTrackIds = "[]",
                OldForeignRecordingIds = "[]"
            });
        }

        private static void GivenTrackFile(move_hidden_files_to_monitored_release c, int id)
        {
            c.Insert.IntoTable("TrackFiles").Row(new
            {
                Id = id,
                AlbumId = 1,
                Path = $"/music/Artist/Album/{id:00} Track.flac".AsOsAgnostic(),
                Size = 100,
                DateAdded = DateTime.UtcNow,
                Modified = DateTime.UtcNow,
                Quality = new QualityModel(Quality.FLAC).ToJson()
            });
        }

        [Test]
        public void should_move_hidden_files_onto_the_monitored_releases_empty_track_of_their_recording()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenRelease(c, 1, 1, true);
                GivenRelease(c, 2, 1, false);
                GivenRelease(c, 3, 2, true);

                GivenTrack(c, 1, 1, "rec-a", 0);
                GivenTrack(c, 2, 1, "rec-b", 2);
                GivenTrack(c, 3, 2, "rec-a", 3);
                GivenTrack(c, 4, 2, "rec-b", 4);
                GivenTrack(c, 5, 2, "rec-c", 5);
                GivenTrack(c, 6, 2, "rec-a", 6);
                GivenTrack(c, 7, 2, "rec-d", 99);
                GivenTrack(c, 8, 3, "rec-c", 0);
                GivenTrack(c, 9, 1, "rec-d", 0);

                foreach (var id in new[] { 2, 3, 4, 5, 6 })
                {
                    GivenTrackFile(c, id);
                }
            });

            var links = db.Query<TrackLink918>("SELECT \"Id\", \"TrackFileId\" FROM \"Tracks\"").ToDictionary(t => t.Id, t => t.TrackFileId);

            // 3 moves to 1; 6 has no empty track left; 4 duplicates 2; 5's recording is on another album; 7's file is gone
            links.Should().Equal(new Dictionary<int, int> { [1] = 3, [2] = 2, [3] = 0, [4] = 4, [5] = 5, [6] = 6, [7] = 99, [8] = 0, [9] = 0 });
        }
    }

    public class TrackLink918
    {
        public int Id { get; set; }
        public int TrackFileId { get; set; }
    }
}
