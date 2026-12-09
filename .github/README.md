# Map a release to the same-title album from its year

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#126](https://github.com/chodeus/Lidarr/pull/126).

An album search took a release of the artist's other album with the same title. A search for a 2025 album grabbed `Song Title (2024) [EP]`, the 2024 single's release, and a search for a 2006 remix single grabbed the 2001 single's CD. Only the searched album was compared, and the year check accepts up to 5 years off. From [#123](https://github.com/chodeus/Lidarr/issues/123).

- When a release has a year and the album it maps to wasn't released in that year, another album of the artist with the same title that was released in that year takes the release. A search that didn't ask for that album then refuses the release with "Album wasn't requested". An album with no date keeps the release, as its year is unknown.
- "The same title" means the same clean title, the way the album lookup already compares titles: case, spaces, punctuation and a few small words inside the title, such as "and" or "of", don't count. A title with no letters or digits, such as `÷`, must match exactly.
- "Released in that year" means the album's date, or the date of one of its releases that is monitored (any release when the album accepts any). So a single dated 2007 whose monitored release came out in 2008 keeps a 2008 release.
- This runs wherever a release is mapped by its title, such as searches, RSS, pending releases, tracked downloads and the parse API, after the exact and the inexact title lookups.
- A release type in the title, such as `[Single]` or `[Album]`, stops the move when the other album's type is further from it than the mapped album's. A type other than single, EP or album counts as furthest. So `Song Title (2019) [Album]` stays with the 2020 album rather than the 2019 single.
- Without a type in the title, a release doesn't move to a smaller type, such as from an album or EP to a single, nor from a single, EP or album to a broadcast or an album of type Other. An album's later pressing can carry the year of a same-title single.
- With several albums from that year, the one whose type is closest to the release type wins, then the lowest id. Without a type in the title, the lowest id wins.
- The year can't choose between two same-title albums from the same year, so this leaves them as they were. A release title that leaves out "(Extended Mix)" looks the same for both.

Tests: the year check on an album's date and on its monitored and other releases; the mapping in a search, without a search and from the inexact lookup; an undated searched album; no second release read for the mapped album when the lookup returns it again, and none for an album of a refused type; the type rules with and without a type in the title, the same-title rule, and the order among several albums; and the real album lookup, with both albums' releases read from the database. Each new condition was broken on purpose and caught by a test.
