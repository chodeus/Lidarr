using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dapper;
using NzbDrone.Common;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Music;

namespace NzbDrone.Core.MediaFiles
{
    public interface IMediaFileRepository : IBasicRepository<TrackFile>
    {
        List<TrackFile> GetFilesByArtist(int artistId);
        List<TrackFile> GetFilesByAlbum(int albumId);
        List<TrackFile> GetFilesByRelease(int releaseId);
        List<TrackFile> GetUnmappedFiles();
        List<TrackFile> GetFilesWithBasePath(string path);
        List<TrackFile> GetFileWithPath(List<string> paths);
        TrackFile GetFileWithPath(string path);
        List<TrackFile> GetFilesByPaths(List<string> paths);
        void DeleteFilesByAlbum(int albumId);
        void UnlinkFilesByAlbum(int albumId);
    }

    public class MediaFileRepository : BasicRepository<TrackFile>, IMediaFileRepository
    {
        // SQLite takes one parameter per path: stays under its 999 limit before 3.32
        private const int BatchSize = 500;

        public MediaFileRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        // always join with all the other good stuff
        // needed more often than not so better to load it all now
        protected override SqlBuilder Builder() => new SqlBuilder(_database.DatabaseType)
            .LeftJoin<TrackFile, Track>((t, x) => t.Id == x.TrackFileId)
            .LeftJoin<TrackFile, Album>((t, a) => t.AlbumId == a.Id)
            .LeftJoin<Album, Artist>((album, artist) => album.ArtistMetadataId == artist.ArtistMetadataId)
            .LeftJoin<Artist, ArtistMetadata>((a, m) => a.ArtistMetadataId == m.Id);

        protected override List<TrackFile> Query(SqlBuilder builder) => Query(_database, builder).ToList();

        public static IEnumerable<TrackFile> Query(IDatabase database, SqlBuilder builder)
        {
            var fileDictionary = new Dictionary<int, TrackFile>();

            _ = database.QueryJoined<TrackFile, Track, Album, Artist, ArtistMetadata>(builder, (file, track, album, artist, metadata) => Map(fileDictionary, file, track, album, artist, metadata));

            return fileDictionary.Values;
        }

        private static TrackFile Map(Dictionary<int, TrackFile> dict, TrackFile file, Track track, Album album, Artist artist, ArtistMetadata metadata)
        {
            if (!dict.TryGetValue(file.Id, out var entry))
            {
                if (artist != null)
                {
                    artist.Metadata = metadata;
                }

                entry = file;
                entry.Tracks = new List<Track>();
                entry.Album = album;
                entry.Artist = artist;
                dict.Add(entry.Id, entry);
            }

            if (track != null)
            {
                entry.Tracks.Value.Add(track);
            }

            return entry;
        }

        public List<TrackFile> GetFilesByArtist(int artistId)
        {
            return Query(Builder().LeftJoin<Track, AlbumRelease>((t, r) => t.AlbumReleaseId == r.Id)
                         .Where<AlbumRelease>(r => r.Monitored == true)
                         .Where<Artist>(a => a.Id == artistId));
        }

        public List<TrackFile> GetFilesByAlbum(int albumId)
        {
            return Query(Builder().LeftJoin<Track, AlbumRelease>((t, r) => t.AlbumReleaseId == r.Id)
                         .Where<AlbumRelease>(r => r.Monitored == true)
                         .Where<TrackFile>(f => f.AlbumId == albumId));
        }

        public List<TrackFile> GetUnmappedFiles()
        {
            // x.Id == null is converted to SQL, so warning incorrect
#pragma warning disable CS0472
            return _database.Query<TrackFile>(new SqlBuilder(_database.DatabaseType).Select(typeof(TrackFile))
                                              .LeftJoin<TrackFile, Track>((f, t) => f.Id == t.TrackFileId)
                                              .Where<Track>(t => t.Id == null)).ToList();
#pragma warning restore CS0472
        }

        public void DeleteFilesByAlbum(int albumId)
        {
            Delete(x => x.AlbumId == albumId);
        }

        public void UnlinkFilesByAlbum(int albumId)
        {
            var files = Query(x => x.AlbumId == albumId);
            files.ForEach(x => x.AlbumId = 0);
            SetFields(files, f => f.AlbumId);
        }

        public List<TrackFile> GetFilesByRelease(int releaseId)
        {
            return Query(Builder().Where<Track>(x => x.AlbumReleaseId == releaseId));
        }

        public List<TrackFile> GetFilesWithBasePath(string path)
        {
            // ensure path ends with a single trailing path separator to avoid matching partial paths
            var safePath = path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return _database.Query<TrackFile>(new SqlBuilder(_database.DatabaseType).Where<TrackFile>(x => x.Path.StartsWith(safePath))).ToList();
        }

        public TrackFile GetFileWithPath(string path)
        {
            return Query(x => x.Path == path).SingleOrDefault();
        }

        public List<TrackFile> GetFileWithPath(List<string> paths)
        {
            var found = new List<TrackFile>();

            // Windows matches paths ignoring case, which an IN list cannot: it reads every saved path
            if (!OsInfo.IsWindows)
            {
                var candidates = Batches(paths.SelectMany(Spellings))
                    .SelectMany(batch => QueryWithTracks(new SqlBuilder(_database.DatabaseType).Where<TrackFile>(x => batch.Contains(x.Path))));
                var matches = MatchPaths(candidates, paths);
                var matched = matches.Select(x => x.Requested).ToHashSet();
                found = matches.Select(x => x.File).ToList();

                // PathEquals also matches spellings an IN list cannot name (mixed Unicode forms, unclean saved paths): a path with no row reads every saved path
                if (paths.All(matched.Contains))
                {
                    return found;
                }
            }

            var read = found.Select(x => x.Id).ToHashSet();

            return found.Concat(GetFilesById(MatchingIds(paths).Where(id => !read.Contains(id)))).ToList();
        }

        public List<TrackFile> GetFilesByPaths(List<string> paths)
        {
            return GetFilesById(MatchingIds(paths));
        }

        // Reads only Id and Path of every row, so it finds a file's rows in every spelling PathEquals accepts
        private List<int> MatchingIds(List<string> paths)
        {
            const string sql = "SELECT \"Id\" AS \"Key\", \"Path\" AS \"Value\" FROM \"TrackFiles\"";
            var requested = paths.ToHashSet(PathEqualityComparer.Instance);
            SqlBuilderExtensions.LogQuery(sql, null);

            using (var conn = _database.OpenConnection())
            {
                return conn.Query<KeyValuePair<int, string>>(sql, buffered: false)
                    .Where(x => requested.Contains(x.Value))
                    .Select(x => x.Key)
                    .ToList();
            }
        }

        private List<TrackFile> GetFilesById(IEnumerable<int> ids)
        {
            return Batches(ids)
                .SelectMany(batch => QueryWithTracks(new SqlBuilder(_database.DatabaseType).Where<TrackFile>(x => batch.Contains(x.Id))))
                .ToList();
        }

        private static List<(TrackFile File, string Requested)> MatchPaths(IEnumerable<TrackFile> files, List<string> paths)
        {
            return files.Join(paths, x => x.Path, x => x, (file, path) => (file, path), PathEqualityComparer.Instance).ToList();
        }

        private static IEnumerable<List<T>> Batches<T>(IEnumerable<T> items)
        {
            return items.Distinct().Chunk(BatchSize).Select(chunk => chunk.ToList());
        }

        // PathEquals compares Unicode-normalized paths, so a saved path may be in either form
        private static IEnumerable<string> Spellings(string path)
        {
            return new[] { path, path.Normalize(NormalizationForm.FormC), path.Normalize(NormalizationForm.FormD) };
        }

        private List<TrackFile> QueryWithTracks(SqlBuilder builder)
        {
            // use more limited join for speed
            var dict = new Dictionary<int, TrackFile>();
            _ = _database.QueryJoined<TrackFile, Track>(builder.LeftJoin<TrackFile, Track>((f, t) => f.Id == t.TrackFileId), (file, track) => MapTrack(dict, file, track)).ToList();

            return dict.Values.ToList();
        }

        private TrackFile MapTrack(Dictionary<int, TrackFile> dict, TrackFile file, Track track)
        {
            if (!dict.TryGetValue(file.Id, out var entry))
            {
                entry = file;
                entry.Tracks = new List<Track>();
                dict.Add(entry.Id, entry);
            }

            if (track != null)
            {
                entry.Tracks.Value.Add(track);
            }

            return entry;
        }
    }
}
