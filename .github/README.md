# Fix torrent search grabbing a single for an album

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#105](https://github.com/chodeus/Lidarr/pull/105).

Torrent search could map a release to an album of another type: an `[Album]` torrent was grabbed for a single with the same name, and the reverse. Fixes [#97](https://github.com/chodeus/Lidarr/issues/97).

- The parser reads the release type that Redacted puts after the year, `(2001) [Single]`, into `ParsedAlbumInfo.AlbumType`.
- `AlbumTypeSpecification` rejects a torrent whose type is Single against an Album, or the reverse. Single vs EP and EP vs Album still pass, since trackers and MusicBrainz can disagree there. Other protocols are not checked: a store indexer can pass on a store label that is wrong.
- When a search holds a single and an album with the same title and year, the release type picks between them before the year does.

Summary by CodeRabbit:

- Release titles now recognize Album, EP, and Single types, helping match releases to the corresponding album.
- When albums share a title and year, matching release type takes priority over year proximity.
- Torrent releases with known types that differ substantially from an album's type are filtered out. Matching or neighboring types are accepted; discographies, unknown types, and releases from other protocols are not rejected by this check.

Tests: every Gazelle type the parser maps, rejects and accepts per type pair, a second or unknown album, discography, other protocols, and the same-title tie-break.
