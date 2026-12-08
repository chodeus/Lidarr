using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class RemixReleaseSpecification : IDecisionEngineSpecification
    {
        // "Bootleg" alone can mean an unofficial recording; after a name it is a remix
        private const string BootlegWord = "bootleg";

        private static readonly Regex WordRegex = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
        private static readonly Regex BracketRegex = new Regex(@"[(\[](?<inside>[^()\[\]]*)[)\]]", RegexOptions.Compiled);
        private static readonly Regex RemixerSeparatorRegex = new Regex(@"[&_/,+]|\b(?:and|x|vs|feat|ft)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HashSet<string> RemixWords = new HashSet<string>(StringComparer.Ordinal) { "remix", "remixes", "remixed", "rmx", "rework", "vip" };
        private static readonly HashSet<string> MixWords = new HashSet<string>(StringComparer.Ordinal) { "mix", "mixes", "edit", "dub", BootlegWord };

        // Too common to match a remixer on, as are the remix and mix words
        private static readonly HashSet<string> VersionWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "extended", "original", "radio", "club", "version", "instrumental", "official", "private", "ep", "single", "bundle", "pack", "the", "by",
            "clean", "explicit", "album", "short", "vocal", "acapella", "cappella", "mono", "stereo"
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
                .Where(IsRemixTag)
                .ToList();

            if (remixes.Empty())
            {
                return Decision.Accept();
            }

            var remix = string.Join(" ", remixes);
            var remixers = remixes.SelectMany(r => RemixerSeparatorRegex.Split(r))
                .Select(name => Words(name).Where(IsNameWord).ToList())
                .Where(name => name.Any())
                .ToList();

            foreach (var album in subject.Albums)
            {
                if (ListsRemix(new[] { album.Title }, remixers) || ListsRemix(TrackTitles(album).Prepend(album.Title), remixers))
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

        private static bool IsRemixTag(string qualifier)
        {
            var words = Words(qualifier).ToList();

            return words.Any(RemixWords.Contains) || AfterName(words, word => word == BootlegWord);
        }

        // A mix, edit, dub or bootleg word counts only inside brackets, right after a word that can name a remixer
        private static bool IsRemix(string title)
        {
            return Words(title).Any(RemixWords.Contains) || BracketRegex.Matches(title).Any(bracket => AfterName(Words(bracket.Groups["inside"].Value).ToList(), MixWords.Contains));
        }

        private static bool AfterName(List<string> words, Func<string, bool> tag)
        {
            return words.Zip(words.Skip(1)).Any(pair => IsNameWord(pair.First) && tag(pair.Second));
        }

        private static bool IsNameWord(string word)
        {
            return !RemixWords.Contains(word) && !MixWords.Contains(word) && !VersionWords.Contains(word) && !word.All(char.IsDigit);
        }

        // Every release, not only the monitored one: an import can switch to the release that holds the remix
        private IEnumerable<string> TrackTitles(Album album)
        {
            var releaseIds = _releaseService.GetReleasesByAlbum(album.Id).Select(r => r.Id).ToList();

            return _trackService.GetTracksByReleases(releaseIds).Select(t => t.Title);
        }

        private static IEnumerable<string> Words(string text)
        {
            return WordRegex.Matches(text.RemoveAccent().ToLowerInvariant()).Select(m => m.Value);
        }
    }
}
