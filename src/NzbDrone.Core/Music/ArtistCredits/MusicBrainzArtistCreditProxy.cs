using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using NLog;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Music.ArtistCredits
{
    public class MusicBrainzCredits
    {
        public List<AlbumArtistCreditName> Album { get; set; } = new List<AlbumArtistCreditName>();
        public List<TrackArtistCredit> Tracks { get; set; } = new List<TrackArtistCredit>();
    }

    public interface IMusicBrainzArtistCreditProxy
    {
        /// <summary>The release group's credit and the release's track credits; empty when MusicBrainz has neither, null when it can't be read now.</summary>
        MusicBrainzCredits GetCredit(string releaseGroupId, string releaseId);
    }

    // Lidarr's metadata server keeps one artist per album and per track, so credits come from MusicBrainz itself.
    public class MusicBrainzArtistCreditProxy : IMusicBrainzArtistCreditProxy
    {
        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;

        public MusicBrainzArtistCreditProxy(IHttpClient httpClient, Logger logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public MusicBrainzCredits GetCredit(string releaseGroupId, string releaseId)
        {
            try
            {
                return Fetch(releaseGroupId, releaseId);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                _logger.Debug(ex, "MusicBrainz answered release {0} or release group {1} with unreadable JSON", releaseId, releaseGroupId);
                return null;
            }
        }

        private MusicBrainzCredits Fetch(string releaseGroupId, string releaseId)
        {
            // The release lookup gives the release group's credit and each track's
            if (Guid.TryParse(releaseId, out var release))
            {
                var content = Read($"https://musicbrainz.org/ws/2/release/{release:D}?inc=artist-credits+recordings+release-groups&fmt=json", "release", releaseId);
                if (content == null)
                {
                    return null;
                }

                if (content.Length > 0)
                {
                    return ParseRelease(content);
                }
            }

            // Albums from other metadata sources carry ids MusicBrainz has never issued.
            if (!Guid.TryParse(releaseGroupId, out var id))
            {
                return new MusicBrainzCredits();
            }

            var group = Read($"https://musicbrainz.org/ws/2/release-group/{id:D}?inc=artist-credits&fmt=json", "release group", releaseGroupId);

            return group == null ? null : new MusicBrainzCredits { Album = group.Length == 0 ? new List<AlbumArtistCreditName>() : Parse(group) };
        }

        // The body; empty when MusicBrainz answers that there is no such entity; null when it can't be read now
        private string Read(string url, string entity, string entityId)
        {
            try
            {
                var response = Get(url);

                // A merged entity's old id redirects to its new one: follow that, and only on MusicBrainz itself.
                if (IsRedirect(response.StatusCode))
                {
                    var location = response.Headers.GetSingleValue("Location");
                    if (MusicBrainzUrl(location) is not { } target)
                    {
                        _logger.Warn("MusicBrainz redirected {0} {1} to {2}, which is not musicbrainz.org; not following it", entity, entityId, location);
                        return null;
                    }

                    response = Get(target);
                }

                // 400, 404 and 410 say there is no such entity: answers, so they can't hold up the queue on every run.
                switch (response.StatusCode)
                {
                    case HttpStatusCode.OK when !string.IsNullOrWhiteSpace(response.Content):
                        return response.Content;
                    case HttpStatusCode.BadRequest:
                    case HttpStatusCode.NotFound:
                    case HttpStatusCode.Gone:
                        return string.Empty;
                    default:
                        _logger.Debug("MusicBrainz returned {0} for {1} {2}", (int)response.StatusCode, entity, entityId);
                        return null;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to read the artist credit of {0} {1}", entity, entityId);
                return null;
            }
        }

        private HttpResponse Get(string url)
        {
            // MusicBrainz allows one request per second per client. No User-Agent header: Lidarr's dispatcher sets its own and rejects any other.
            var request = new HttpRequestBuilder(url)
                .WithRateLimit(1.1)
                .Build();
            request.SuppressHttpError = true;
            request.AllowAutoRedirect = false;
            request.RequestTimeout = TimeSpan.FromSeconds(15);

            return _httpClient.Get(request);
        }

        private static bool IsRedirect(HttpStatusCode status)
        {
            return status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
        }

        private static string MusicBrainzUrl(string location)
        {
            return Uri.TryCreate(location, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "musicbrainz.org" && uri.IsDefaultPort ? uri.AbsoluteUri : null;
        }

        public static List<AlbumArtistCreditName> Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);

            return Names(doc.RootElement);
        }

        public static MusicBrainzCredits ParseRelease(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var credits = new MusicBrainzCredits();

            if (root.TryGetProperty("release-group", out var group) && group.ValueKind == JsonValueKind.Object)
            {
                credits.Album = Names(group);
            }

            foreach (var tracks in Items(root, "media").Select(m => Items(m, "tracks")))
            {
                credits.Tracks.AddRange(tracks.Select(t => new TrackArtistCredit
                {
                    ForeignTrackId = Text(t, "id"),
                    ForeignRecordingId = t.TryGetProperty("recording", out var recording) && recording.ValueKind == JsonValueKind.Object ? Text(recording, "id") : string.Empty,
                    Credit = AlbumArtistCredit.Join(Names(t))
                }));
            }

            return credits;
        }

        private static List<JsonElement> Items(JsonElement element, string property)
        {
            return element.TryGetProperty(property, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray().ToList() : new List<JsonElement>();
        }

        private static List<AlbumArtistCreditName> Names(JsonElement element)
        {
            // An entity without a credit is an answer, not a failure: storing it stops the retries.
            if (!element.TryGetProperty("artist-credit", out var credits) || credits.ValueKind != JsonValueKind.Array)
            {
                return new List<AlbumArtistCreditName>();
            }

            return credits.EnumerateArray()
                .Select(c => new AlbumArtistCreditName
                {
                    Name = Text(c, "name"),
                    ForeignArtistId = c.TryGetProperty("artist", out var artist) ? Text(artist, "id") : string.Empty,
                    JoinPhrase = Text(c, "joinphrase")
                })
                .ToList();
        }

        private static string Text(JsonElement element, string property)
        {
            return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : string.Empty;
        }
    }
}
