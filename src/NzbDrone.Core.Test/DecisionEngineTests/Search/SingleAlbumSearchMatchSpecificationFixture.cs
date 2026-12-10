using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine.Specifications.Search;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.DecisionEngineTests.Search
{
    [TestFixture]
    public class SingleAlbumSearchMatchSpecificationFixture : CoreTest<SingleAlbumSearchMatchSpecification>
    {
        private static RemoteAlbum GivenRelease(string albumTitle, string qualifiers)
        {
            var parsed = new ParsedAlbumInfo { AlbumTitle = albumTitle, AlbumQualifiers = qualifiers.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList() };

            return new RemoteAlbum { ParsedAlbumInfo = parsed };
        }

        [TestCase("Leave a Trace", "Leave a Trace (Goldroom remix)", "(Goldroom Remix)", true)]
        [TestCase("Leave a Trace", "Leave a Trace", "(Goldroom Remix)", true)]
        [TestCase("Leave a Trace", "Leave a Trace (Goldroom remix)", "", false)]
        [TestCase("Leave a Trace", "Leave a Trace (Goldroom remix)", "(Four Tet Remix)", false)]
        [TestCase("When We Were Young", "When We Were Young (The Logical Song)", "(The Logical Song)|(Seth Hills Remix)", true)]
        [TestCase("When We Were Young", "When We Were Young (The Logical Song) (Seth Hills remix)", "(The Logical Song)|(Seth Hills Remix)", true)]
        public void should_match_the_searched_title_with_or_without_the_qualifiers(string albumTitle, string searchedTitle, string qualifiers, bool accepted)
        {
            var criteria = new AlbumSearchCriteria { AlbumTitle = searchedTitle };

            Subject.IsSatisfiedBy(GivenRelease(albumTitle, qualifiers), criteria).Accepted.Should().Be(accepted);
        }
    }
}
