# Fix smaller-release upgrades refused at import after the grab took them

For the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop` once [#100](https://github.com/chodeus/Lidarr/issues/100)'s branch is ready. Reviewed in [#106](https://github.com/chodeus/Lidarr/pull/106).

The import refused a smaller release that the grab had taken as an upgrade: it scored the files on disk by the grab that brought them, while the grab scores their own custom formats. For [#99](https://github.com/chodeus/Lidarr/issues/99).

- `MoreTracksSpecification` now calls `UpgradeDiskSpecification.IsUpgrade`, the grab's per-file test without its missing-track pass. Every new file must pass it, with its own quality and the formats of its grab's history entry, or without a grab its own formats.
- `ParseCustomFormats(List<LocalTrack>)` reads a Size condition for the new files by the album's size, as `ParseCustomFormats(List<TrackFile>)` does for the files on disk.
- The help text names the cutoffs.
- Based on a merge of `feat/smaller-release-upgrades` and `feat/custom-format-upgrades`. It stays out of the image until #100 stores each import's grab title, since renamed files can hide their source.

Summary by CodeRabbit:

- Smaller releases are evaluated against files already on disk using quality, custom-format scores, and profile cutoffs. Eligible releases can be accepted as upgrades.
- Custom-format size rules assess local tracks using their combined album size, while individual track quality and format scores are considered during upgrade decisions.
- Updated help text clarifies how quality, custom-format scores, and cutoffs affect upgrade decisions.

Tests: grab and import on one input with the real format calculation, the per-file and missing-track cases, and a Size condition without a grab.
