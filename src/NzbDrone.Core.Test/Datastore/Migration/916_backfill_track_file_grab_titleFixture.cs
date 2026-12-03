using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using FluentAssertions;
using Moq;
using NLog;
using NLog.Config;
using NLog.Targets;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Datastore.Converters;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class backfill_track_file_grab_titleFixture : MigrationTest<backfill_track_file_grab_title>
    {
        private static readonly DateTime Imported = new DateTime(2024, 5, 1, 12, 0, 0, DateTimeKind.Utc);

        private void GivenTrackFile(backfill_track_file_grab_title c, int id, string sceneName = null)
        {
            c.Insert.IntoTable("TrackFiles").Row(new
            {
                Id = id,
                AlbumId = 1,
                Path = $"/music/Artist/Album/{id:00} Track.flac".AsOsAgnostic(),
                Size = 100,
                DateAdded = Imported,
                Modified = Imported,
                Quality = new QualityModel(Quality.FLAC).ToJson(),
                SceneName = sceneName
            });
        }

        private void GivenGrab(backfill_track_file_grab_title c, string downloadId, DateTime date, string title)
        {
            GivenHistory(c, 1, downloadId, date, title, ToStoredData(new Dictionary<string, string> { ["Indexer"] = "Indexer" }));
        }

        private void GivenImport(backfill_track_file_grab_title c, int fileId, string downloadId, DateTime date, string downloadClient = "Client")
        {
            // Keys as EntityHistoryService.Handle(TrackImportedEvent) writes them
            var data = new Dictionary<string, string>
            {
                ["FileId"] = fileId.ToString(),
                ["DroppedPath"] = $"/downloads/Album/{fileId:00} Track.flac".AsOsAgnostic(),
                ["ImportedPath"] = $"/music/Artist/Album/{fileId:00} Track.flac".AsOsAgnostic(),
                ["DownloadClient"] = downloadClient,
                ["ReleaseGroup"] = null,
                ["Size"] = "100",
                ["IndexerFlags"] = "0"
            };

            GivenImport(c, ToStoredData(data), downloadId, date);
        }

        private void GivenImport(backfill_track_file_grab_title c, string data, string downloadId, DateTime date)
        {
            GivenHistory(c, 3, downloadId, date, "01 Track", data);
        }

        private void GivenHistory(backfill_track_file_grab_title c, int eventType, string downloadId, DateTime date, string sourceTitle, string data)
        {
            c.Insert.IntoTable("History").Row(new
            {
                EventType = eventType,
                DownloadId = downloadId,
                Date = date,
                SourceTitle = sourceTitle,
                Quality = new QualityModel(Quality.FLAC).ToJson(),
                Data = data,
                ArtistId = 1,
                AlbumId = 1,
                TrackId = 0
            });
        }

        private static string ToStoredData(Dictionary<string, string> data)
        {
            var parameter = new Mock<IDbDataParameter>().SetupProperty(x => x.Value);
            new EmbeddedDocumentConverter<Dictionary<string, string>>().SetValue(parameter.Object, data);

            return (string)parameter.Object.Value;
        }

        private static Dictionary<int, string> SceneNames(IDirectDataMapper db)
        {
            return db.Query<TrackFile916>("SELECT \"Id\", \"SceneName\" FROM \"TrackFiles\"").ToDictionary(x => x.Id, x => x.SceneName);
        }

        [Test]
        public void should_fill_title_from_the_grab_of_the_files_download()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Artist - Album [FLAC]");
                GivenImport(c, 1, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Artist - Album [FLAC]" });
        }

        [Test]
        public void should_keep_a_saved_title()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1, "Saved Title");
                GivenTrackFile(c, 2);
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Artist - Album [FLAC]");
                GivenImport(c, 1, "dl1", Imported);
                GivenImport(c, 2, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Saved Title", [2] = "Artist - Album [FLAC]" });
        }

        [Test]
        public void should_leave_file_whose_import_has_no_download_id_and_skip_grabs_without_one()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenTrackFile(c, 2);
                GivenGrab(c, null, Imported.AddHours(-1), "Artist - Album [MP3]");
                GivenGrab(c, "dl2", Imported.AddHours(-1), "Artist - Album [FLAC]");
                GivenImport(c, 1, null, Imported);
                GivenImport(c, 2, "dl2", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = null, [2] = "Artist - Album [FLAC]" });
        }

        [Test]
        public void should_leave_file_whose_import_had_no_download_client()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenTrackFile(c, 2);
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Artist - Album [FLAC]");
                GivenImport(c, 1, "dl1", Imported, downloadClient: null);
                GivenImport(c, 2, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = null, [2] = "Artist - Album [FLAC]" });
        }

        [Test]
        public void should_leave_file_whose_download_has_no_grab()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenGrab(c, "other", Imported.AddHours(-1), "Other - Album [FLAC]");
                GivenImport(c, 1, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = null });
        }

        [Test]
        public void should_take_latest_grab_no_later_than_the_import()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenGrab(c, "dl1", Imported.AddDays(-2), "First Grab");
                GivenGrab(c, "dl1", Imported, "Second Grab");
                GivenGrab(c, "dl1", Imported.AddSeconds(1), "Grab After Import");
                GivenImport(c, 1, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Second Grab" });
        }

        [Test]
        public void should_take_grab_before_the_latest_import_row_of_the_file()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenTrackFile(c, 2);
                GivenGrab(c, "dl1", Imported.AddDays(-2), "First Grab");
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Second Grab");
                GivenImport(c, 1, "dl1", Imported.AddDays(-1));
                GivenImport(c, 1, "dl1", Imported);
                GivenImport(c, 2, "dl1", Imported);
                GivenImport(c, 2, "dl1", Imported.AddDays(-1));
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Second Grab", [2] = "Second Grab" });
        }

        [Test]
        public void should_log_how_many_files_without_a_title_it_filled()
        {
            var target = new MemoryTarget { Layout = "${level}|${message}" };
            var rule = new LoggingRule(nameof(backfill_track_file_grab_title), LogLevel.Info, target);
            LogManager.Configuration.LoggingRules.Add(rule);
            LogManager.ReconfigExistingLoggers();

            try
            {
                WithMigrationTestDb(c =>
                {
                    GivenTrackFile(c, 1);
                    GivenTrackFile(c, 2);
                    GivenTrackFile(c, 3, "Saved Title");
                    GivenGrab(c, "dl1", Imported.AddHours(-1), "Album One");
                    GivenImport(c, 1, "dl1", Imported);
                    GivenImport(c, 2, "dl2", Imported);
                });
            }
            finally
            {
                LogManager.Configuration.LoggingRules.Remove(rule);
                LogManager.ReconfigExistingLoggers();
            }

            target.Logs.Should().Contain("Info|Filled the grab title from download history for 1 of 2 track files without one");
        }

        [Test]
        public void should_fill_each_file_only_from_its_own_import()
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenTrackFile(c, 2);
                GivenTrackFile(c, 3);
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Album One");
                GivenGrab(c, "dl2", Imported.AddHours(-1), "Album Two");
                GivenImport(c, 1, "dl1", Imported);
                GivenImport(c, 2, "dl2", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Album One", [2] = "Album Two", [3] = null });
        }

        [Test]
        public void should_fill_each_file_its_own_title_across_update_batches()
        {
            var db = WithMigrationTestDb(c =>
            {
                for (var id = 1; id <= 801; id++)
                {
                    GivenTrackFile(c, id);
                    GivenGrab(c, $"dl{id}", Imported.AddHours(-1), $"Album {id}");
                    GivenImport(c, id, $"dl{id}", Imported);
                }
            });

            SceneNames(db).Should().HaveCount(801).And.OnlyContain(x => x.Value == $"Album {x.Key}");
        }

        [TestCase("not json")]
        [TestCase("")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"fileId\": null}")]
        [TestCase("{\"fileId\": 2}")]
        [TestCase("{\"fileId\": \"two\"}")]
        public void should_skip_import_row_without_readable_file_id_and_fill_the_rest(string data)
        {
            var db = WithMigrationTestDb(c =>
            {
                GivenTrackFile(c, 1);
                GivenTrackFile(c, 2);
                GivenGrab(c, "dl1", Imported.AddHours(-1), "Album One");
                GivenGrab(c, "dl2", Imported.AddHours(-1), "Album Two");
                GivenImport(c, data, "dl2", Imported);
                GivenImport(c, 1, "dl1", Imported);
            });

            SceneNames(db).Should().Equal(new Dictionary<int, string> { [1] = "Album One", [2] = null });
            ExceptionVerification.ExpectedWarns(1);
        }
    }

    public class TrackFile916
    {
        public int Id { get; set; }
        public string SceneName { get; set; }
    }
}
