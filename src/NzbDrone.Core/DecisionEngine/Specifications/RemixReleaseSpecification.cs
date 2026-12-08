using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class RemixReleaseSpecification : IDecisionEngineSpecification
    {
        private static readonly Regex WordRegex = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
        private static readonly Regex BracketRegex = new Regex(@"[(\[](?<inside>[^()\[\]]*)[)\]]", RegexOptions.Compiled);
        private static readonly Regex RemixerSeparatorRegex = new Regex(@"[&_/,+]|\b(?:and|vs|feat|featuring|ft|with)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex YearRegex = new Regex(@"^(?:19|20)\d{2}$", RegexOptions.Compiled);
        private static readonly Regex PossessiveRegex = new Regex(@"['’ʼ]s\b", RegexOptions.Compiled);

        private static readonly HashSet<string> RemixWords = new HashSet<string>(StringComparer.Ordinal) { "remix", "remixes", "remixed", "rmx", "rework", "vip" };
        private static readonly HashSet<string> MixWords = new HashSet<string>(StringComparer.Ordinal) { "mix", "mixes", "edit", "dub", "bootleg" };
        private static readonly HashSet<string> CreditWords = new HashSet<string>(StringComparer.Ordinal) { "feat", "ft", "featuring", "with" };

        // Too common to match a remixer on, as are the remix and mix words
        private static readonly HashSet<string> VersionWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "extended", "original", "radio", "club", "version", "instrumental", "official", "private", "ep", "single", "bundle", "pack", "the", "by",
            "clean", "explicit", "album", "short", "vocal", "acapella", "cappella", "mono", "stereo", "dj"
        };

        private readonly IReleaseService _releaseService;
        private readonly ITrackService _trackService;
        private readonly Logger _logger;

        public RemixReleaseSpecification(IReleaseService releaseService, ITrackService trackService, Logger logger)
        {
            _releaseService = releaseService;
            _trackService = trackService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public Decision IsSatisfiedBy(RemoteAlbum subject, SearchCriteriaBase searchCriteria)
        {
            var parsed = subject.ParsedAlbumInfo;

            // A scene title can keep its brackets in AlbumTitle
            var remixes = BracketRegex.Matches(parsed.AlbumTitle).Select(m => m.Value)
                .Concat(parsed.AlbumQualifiers)
                .Where(IsRemix)
                .ToList();

            // Outside brackets a remixer can't be told from the title's own words, so any remix on the album will do
            var bare = remixes.Empty();

            if (bare && !IsRemix(parsed.AlbumTitle))
            {
                return Decision.Accept();
            }

            var remix = bare ? parsed.AlbumTitle : string.Join(" ", remixes);

            // A number belongs to the name around it; a year or a number alone names nobody
            var remixers = remixes.SelectMany(r => RemixerSeparatorRegex.Split(r))
                .SelectMany(name => SplitOnX(Words(name).ToList()))
                .Where(words => words.Any(IsNameWord))
                .Select(words => words.Where(word => IsNameWord(word) || IsNameNumber(word)).ToList())
                .ToList();

            foreach (var album in subject.Albums)
            {
                // A bare title that cleans to the album's own title names that album
                if ((bare && album.Title.CleanArtistName() == parsed.AlbumTitle.CleanArtistName()) || ListsRemix(new[] { album.Title }, remixers) || ListsRemix(ReleaseTitles(album).Prepend(album.Title), remixers))
                {
                    continue;
                }

                _logger.Debug("Rejecting release {0}: {1} isn't on {2}", subject.Release.Title, remix, album.Title);
                return Decision.Reject("{0} isn't on {1}", remix, album.Title);
            }

            return Decision.Accept();
        }

        // Every remixer in some title, as an EP spreads them over tracks; a remix that names nobody takes any remix
        private static bool ListsRemix(IEnumerable<string> titles, List<List<string>> remixers)
        {
            if (remixers.Empty())
            {
                return titles.Any(IsRemix);
            }

            var titleWords = titles.Select(t => Words(t).ToList()).ToList();

            return remixers.All(name => titleWords.Any(words => name.All(words.Contains)));
        }

        // "x" joins two names, as in "(Soulwax x MSTRKRFT Remix)"; with no name on one side it is part of one: "(X Ambassadors Remix)", "(Project X Remix)"
        private static IEnumerable<List<string>> SplitOnX(List<string> words)
        {
            var name = new List<string>();

            for (var i = 0; i < words.Count; i++)
            {
                if (words[i] == "x" && name.Any(IsNameWord) && words.Skip(i + 1).Any(IsNameWord))
                {
                    yield return name;
                    name = new List<string>();
                }
                else
                {
                    name.Add(words[i]);
                }
            }

            yield return name;
        }

        // A mix, edit, dub or bootleg word counts only inside brackets, right after a word that can name a remixer
        private static bool IsRemix(string title)
        {
            return Words(title).Any(RemixWords.Contains) || BracketRegex.Matches(title).Any(bracket => IsMixTag(Words(bracket.Groups["inside"].Value).ToList()));
        }

        // "(with Little Mix)" credits an artist: only a remix word makes a credit a remix
        private static bool IsMixTag(List<string> words)
        {
            return !CreditWords.Contains(words.FirstOrDefault() ?? string.Empty) && AfterName(words, MixWords.Contains);
        }

        // A number right after a name stays part of it
        private static bool AfterName(List<string> words, Func<string, bool> tag)
        {
            var named = false;

            foreach (var word in words)
            {
                if (named && tag(word))
                {
                    return true;
                }

                named = IsNameWord(word) || (named && word.All(char.IsDigit));
            }

            return false;
        }

        private static bool IsNameWord(string word)
        {
            return !RemixWords.Contains(word) && !MixWords.Contains(word) && !VersionWords.Contains(word) && !word.All(char.IsDigit);
        }

        private static bool IsNameNumber(string word)
        {
            return word.All(char.IsDigit) && !YearRegex.IsMatch(word);
        }

        // Every release, not only the monitored one: an import can switch to the release that holds the remix
        private IEnumerable<string> ReleaseTitles(Album album)
        {
            var releases = _releaseService.GetReleasesByAlbum(album.Id);
            var tracks = _trackService.GetTracksByReleases(releases.Select(r => r.Id).ToList());

            return releases.Select(r => r.Title).Concat(tracks.Select(t => t.Title));
        }

        // "Eric Prydz's" names Eric Prydz, so a track spelled either way matches
        private static IEnumerable<string> Words(string text)
        {
            return WordRegex.Matches(PossessiveRegex.Replace(text.RemoveAccent().ToLowerInvariant(), string.Empty)).Select(m => m.Value);
        }
    }
}
