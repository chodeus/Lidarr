using System;
using System.Collections.Generic;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.TrackImport.Identification;
using NzbDrone.Core.Music;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Parser.Model
{
    public class LocalTrack
    {
        public LocalTrack()
        {
            Tracks = new List<Track>();
        }

        public string Path { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }
        public ParsedTrackInfo FileTrackInfo { get; set; }
        public ParsedAlbumInfo FolderAlbumInfo { get; set; }
        public ParsedAlbumInfo DownloadClientAlbumInfo { get; set; }
        public List<string> AcoustIdResults { get; set; }
        public Artist Artist { get; set; }
        public Album Album { get; set; }
        public AlbumRelease Release { get; set; }
        public List<Track> Tracks { get; set; }
        public Distance Distance { get; set; }
        public QualityModel Quality { get; set; }
        public IndexerFlags IndexerFlags { get; set; }
        public bool ExistingFile { get; set; }
        public bool AdditionalFile { get; set; }
        public bool SceneSource { get; set; }
        public string ReleaseGroup { get; set; }
        public string SceneName { get; set; }
        public List<CustomFormat> CustomFormats { get; set; } = new List<CustomFormat>();
        public int CustomFormatScore { get; set; }
        public List<CustomFormat> OriginalFileNameCustomFormats { get; set; } = new List<CustomFormat>();
        public int OriginalFileNameCustomFormatScore { get; set; }
        public string FileNameUsedForCustomFormatCalculation { get; set; }

        // Under its artist's folder: already in the library, never a download's file
        public bool InArtistFolder => Artist != null && Artist.Path.IsNotNullOrWhiteSpace() && Artist.Path.IsParentPath(Path);

        // A scan keeps every file in place; manual import keeps those in the artist folder
        public bool IsLibraryFile(bool newDownload) => !newDownload || InArtistFolder;

        public override string ToString()
        {
            return Path;
        }

        // Naming reads each track's artist, album and release: set them so it loads none
        public void LinkTracks()
        {
            Album.Artist = Artist;

            foreach (var track in Tracks)
            {
                track.Artist = Artist;
                track.AlbumRelease = Release;
                track.Album = Album;
            }
        }

        public TrackFile ToTrackFile()
        {
            return new TrackFile
            {
                Path = Path.CleanFilePath(),
                Size = Size,
                Modified = Modified,
                DateAdded = DateTime.UtcNow,
                ReleaseGroup = ReleaseGroup,
                Quality = Quality,
                MediaInfo = FileTrackInfo?.MediaInfo,
                AlbumId = Album.Id,
                Artist = Artist,
                Album = Album,
                Tracks = Tracks,
                IndexerFlags = IndexerFlags,
                SceneName = SceneName,
                OriginalFilePath = GetOriginalFilePath()
            };
        }

        private string GetOriginalFilePath()
        {
            if (FolderAlbumInfo != null)
            {
                var folderPath = Path.GetAncestorPath(FolderAlbumInfo.ReleaseTitle);

                if (folderPath != null)
                {
                    return folderPath.GetParentPath().GetRelativePath(Path);
                }
            }

            var grandparentPath = Path.GetParentPath().GetParentPath();

            return grandparentPath != null ? grandparentPath.GetRelativePath(Path) : System.IO.Path.GetFileName(Path);
        }
    }
}
