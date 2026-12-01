# Fixed: a release year picks an album whose title matches only weakly

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#104](https://github.com/chodeus/Lidarr/pull/104).

The year-aware fuzzy album match let a release year choose an album whose title matched only weakly (fuzzy score 0.55–0.70), over an album with the exact title or over no match at all. Fixes [#96](https://github.com/chodeus/Lidarr/issues/96).

- `FindByStringAndYearInexact` uses its two year tie-breaks only when the top title is reliable: a fuzzy score of at least 0.70, or the album's clean title contains the searched one. Otherwise only titles scoring 0.70 or more can match.
- That fallback now compares each kept album with the kept album before it. Before, it compared with an album its filter had removed, so two nearly tied albums could shrink to one, which was then picked.
- On the library from #96: "Imagine" (2021) maps to *Imagine* (2008), not *Magico*. "Remembers the Past" (1992) and "A Hot Night in Paris {Live; 2019 Remaster}" (1999) map to nothing; neither album is in the library.

Summary by CodeRabbit:

- A release year no longer picks an album with a weak, non-containing title over the exact title.
- Weak or ambiguous title matches give no album instead of a wrong one.

Tests: `AlbumServiceYearMatchingFixture` adds six cases with made-up titles. The ported case, the exact-title case and both weak-title cases fail with the gate off; dropping the gate's score clause fails the misspelled same-year case; the old fallback index fails the close-titles case. Dropping the contains clause fails the existing remaster-by-year test.
