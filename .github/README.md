# Year and type helpers for same-title album mapping

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#127](https://github.com/chodeus/Lidarr/pull/127).

Building blocks for mapping a release to the artist's same-title album from its year ([#123](https://github.com/chodeus/Lidarr/issues/123)). Nothing calls `IsReleasedInYear` on this branch, and the type specification accepts and rejects the same releases as before, so behaviour is unchanged. No interface or constructor that develop has changes.

- `AlbumYearMatcher.IsReleasedInYear` (static) says whether an album came out in a year: the year of its date, or of one of its releases that is monitored (any release when the album accepts any). It reads a stored album's releases from the database when they aren't loaded yet.
- The Single, EP and Album ranks move from `AlbumTypeSpecification` into `AlbumTypeRank`, which gives a type's rank and the steps between two types. The specification now uses it.

Tests: the year check on an album's date and on its monitored and other releases, with a stored album's releases read from the database. The existing release type tests cover the ranks.
