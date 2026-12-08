# Fix remix releases grabbed for the original

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#124](https://github.com/chodeus/Lidarr/pull/124) and [#125](https://github.com/chodeus/Lidarr/pull/125).

The parser dropped a bracketed qualifier from the album title, so a remix release such as "Satisfaction (Netsky Remix)" was grabbed for the original "Satisfaction". From [#119](https://github.com/chodeus/Lidarr/issues/119).

Mapping ([#124](https://github.com/chodeus/Lidarr/pull/124)):

- A release titled "Satisfaction (Netsky Remix)" now maps to the artist's album "Satisfaction (Netsky Remix)" when there is one, and to "Satisfaction" only when there isn't.
- The parser keeps the bracket groups right after the album title (`AlbumQualifiers`). The lookup tries the first 3 parenthesised groups before any square one, longest first and, between equal lengths, the later groups first. So "Titanium (feat. Sia) (X Remix)" finds "Titanium (X Remix)".
- When a ":" follows the groups, as in "Red (Taylor's Version): … Chapter", the lookup leaves them out, because the title goes on after them.
- The search list is matched by clean title, as the library already is: albums mostly spell "(X remix)" in lower case.
- A single-album search accepts a release whose title, with some or none of its groups, is the searched album.
- Removing a pending item no longer removes same-title releases that map to another album, such as a remix's original.

Remix check ([#125](https://github.com/chodeus/Lidarr/pull/125)):

- A release whose title names a remix is refused when the album it maps to doesn't list that remix: no album, release or track title, on any of the album's releases, names the remixer.
- Remix words are remix, remixes, remixed, rmx, rework and VIP. "Mix", "edit", "dub" and "bootleg" count only right after a name, as in "(Netsky Mix)", so "(Extended Mix)", "(DJ Mix)" and "(Bootleg)" are not remixes.
- Each named remixer has to appear somewhere on the album, in a title or on a track, because an EP spreads its remixes over its tracks. A number stays part of a name, as in "(808 State Remix)"; a year doesn't. "x" splits two names, as in "(Soulwax x MSTRKRFT Remix)", but stays part of "(X Ambassadors Remix)" and "(Project X Remix)". A possessive is dropped, so "(Eric Prydz's Remix)" names Eric Prydz. "(Remixes)" names nobody, so any remix track is enough.
- Scene titles that keep the bracket in the album title, such as "Trials.(Jon.Casey.Remix)", are read the same way, as is a remix group with a ":" after it, as in "Album Title (Some Remixer Remix): Chapter", or in square brackets, as in "Album Title [Some Remixer Remix]".
- A remix word outside any bracket, as in "Album_Title_Some_Remixer_Remix", can't be told apart from the title's own words, so there any remix on the album is enough.
- A credit such as "(with David Guetta & Little Mix)" is not a remix: in a bracket that opens with feat, ft, featuring or with, only a remix word counts.

Summary by CodeRabbit:

- Release titles can include qualifiers such as "Remix" or "Deluxe" to help identify the intended album. Album matching considers combinations of up to three qualifiers, as well as the plain title.
- Search results with alternate qualified album titles can now match the searched album.
- Removing a queued release now preserves same-title releases that are mapped to a different album.
- Release matching now checks remix labels against album titles and track information. Releases with a named remixer or remix qualifier are filtered out when the matching album or a track does not reflect the remix. Non-remix qualifiers and releases whose album title identifies the remix continue to be accepted.

Tests: the groups the parser keeps and the ones it doesn't, mapping through the real album lookup, the search check, pending removal against stored rows, and the remix check through the real release and track lookups, with the real parser for scene, underscored, bare and credited titles.
