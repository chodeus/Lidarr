using System;
using System.Linq;

namespace NzbDrone.Core.Music
{
    public class AlbumYearMatcher : IAlbumYearMatcher
    {
        public AlbumYearMatchResult Match(DateTime? albumReleaseDate, int? parsedYear)
        {
            if (!parsedYear.HasValue)
            {
                return AlbumYearMatchResult.NoYearProvided();
            }

            if (!HasDate(albumReleaseDate))
            {
                return AlbumYearMatchResult.Match(0, 0, YearMatchConfidence.Low);
            }

            var albumYear = albumReleaseDate.Value.Year;
            var yearDiff = Math.Abs(albumYear - parsedYear.Value);

            if (yearDiff == 0)
            {
                return AlbumYearMatchResult.Match(0, AlbumYearMatchingOptions.ExactYearBonus, YearMatchConfidence.High);
            }

            if (yearDiff <= AlbumYearMatchingOptions.ExactMatchYearTolerance)
            {
                return AlbumYearMatchResult.Match(yearDiff, AlbumYearMatchingOptions.CloseYearBonus, YearMatchConfidence.High);
            }

            if (yearDiff <= AlbumYearMatchingOptions.FuzzyMatchMaxYearDiff)
            {
                var penalty = -AlbumYearMatchingOptions.YearPenaltyPerYear * (yearDiff - AlbumYearMatchingOptions.ExactMatchYearTolerance);
                return AlbumYearMatchResult.Match(yearDiff, penalty, YearMatchConfidence.Medium);
            }

            if (yearDiff <= AlbumYearMatchingOptions.HardRejectYearDiff)
            {
                var penalty = -AlbumYearMatchingOptions.YearPenaltyPerYear * (yearDiff - AlbumYearMatchingOptions.ExactMatchYearTolerance);
                return AlbumYearMatchResult.Match(yearDiff, penalty, YearMatchConfidence.Low);
            }

            return AlbumYearMatchResult.Reject(yearDiff, $"Release year {parsedYear.Value} does not match album year {albumYear} {yearDiff}");
        }

        public AlbumYearMatchResult Match(Album album, int? parsedYear)
        {
            if (!parsedYear.HasValue)
            {
                return AlbumYearMatchResult.NoYearProvided();
            }

            var primaryDated = HasDate(album.ReleaseDate);
            var primaryResult = Match(album.ReleaseDate, parsedYear);
            if (primaryDated && primaryResult.IsMatch && primaryResult.YearDifference <= AlbumYearMatchingOptions.ExactMatchYearTolerance)
            {
                return primaryResult;
            }

            // Check album releases for remasters/editions with different years; read stored ones only when they decide the match
            if (album.AlbumReleases != null && (album.AlbumReleases.IsLoaded || !primaryResult.IsMatch))
            {
                var releases = album.AlbumReleases.Value;
                if (releases != null && releases.Any())
                {
                    // An undated release would match any year
                    foreach (var release in releases.Where(r => IsEligible(album, r) && HasDate(r.ReleaseDate)))
                    {
                        var releaseResult = Match(release.ReleaseDate, parsedYear);
                        if (releaseResult.IsMatch &&
                            releaseResult.YearDifference <= AlbumYearMatchingOptions.ExactMatchYearTolerance)
                        {
                            return releaseResult;
                        }
                    }
                }
            }

            if (!primaryDated)
            {
                return primaryResult;
            }

            // Be more lenient for compilations and live albums
            if (album.SecondaryTypes != null && album.SecondaryTypes.Any(t => t.Name == "Compilation" || t.Name == "Live"))
            {
                if (primaryResult.YearDifference <= AlbumYearMatchingOptions.HardRejectYearDiff)
                {
                    return AlbumYearMatchResult.Match(primaryResult.YearDifference ?? 0, -AlbumYearMatchingOptions.YearPenaltyPerYear, YearMatchConfidence.Low);
                }
            }

            return primaryResult;
        }

        // Reads a stored album's releases from the database when they aren't loaded yet
        public static bool IsReleasedInYear(Album album, int year)
        {
            if (album.ReleaseDate?.Year == year)
            {
                return true;
            }

            var releases = album.AlbumReleases?.Value;

            return releases != null && releases.Any(r => IsEligible(album, r) && r.ReleaseDate?.Year == year);
        }

        public double CalculateYearScore(DateTime? albumReleaseDate, int? expectedYear)
        {
            var result = Match(albumReleaseDate, expectedYear);
            return result.ScoreAdjustment;
        }

        // The metadata server sends 0001-01-01 for a release group with no date
        public static bool HasDate(DateTime? date)
        {
            return date.HasValue && date.Value.Year > 1;
        }

        private static bool IsEligible(Album album, AlbumRelease release)
        {
            return release.Monitored || album.AnyReleaseOk;
        }
    }
}
