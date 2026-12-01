# Fixed: E-AC3 and other non-AAC MP4 audio read as AAC

Part of the [custom Lidarr image](https://github.com/chodeus/Lidarr/tree/custom) (`ghcr.io/chodeus/lidarr:custom`), which merges this branch into `develop`. Reviewed in [#103](https://github.com/chodeus/Lidarr/pull/103).

An `.m4a` holding E-AC3 (Dolby Atmos) was imported as AAC. TagLib describes MP4 audio as `MPEG-4 Audio (<sample entry>)`, and the AAC pattern matched every entry except `alac`. FLAC and Opus in MP4 read as AAC too. Fixes [#102](https://github.com/chodeus/Lidarr/issues/102).

- `ParseCodec` reads the sample entry itself: `mp4a`/`drms` → AAC, `alac` → ALAC, `fLaC` → FLAC, `Opus` → Opus, anything else → Unknown. Quality and the `{Codec}` naming token both go through it.
- An MP4 description is final: an Unknown one no longer falls back to the file name, where `.m4a` parses as AAC.
- An E-AC3 file now imports as Unknown when its track has no file yet, and Lidarr looks for an upgrade. No import check rejects Unknown; that is unchanged.
- The AudioTag tests rename the codec tag in `nin.m4a`. A real E-AC3 file and real 16/24-bit FLAC-in-MP4 files give the same descriptions with Openur.TagLibSharp 2.5.0.10, which reports bit depth 0 for MP4, so FLAC in MP4 is FLAC, never FLAC 24.

Summary by CodeRabbit:

- Improved audio codec recognition for MPEG-4 audio, including AAC, ALAC, FLAC, and Opus.
- Unsupported MPEG-4 audio codecs are now reported as unknown rather than being misidentified based on the filename.

Tests: `QualityParserFixture` reads FLAC and Opus in MP4, and keeps six MP4 tracks with no Lidarr quality (E-AC3, AC3, AC4, MPEG-H, Opus at 96 kbps) at Unknown instead of reading the name. `MediaInfoFormatterFixture` checks the `{Codec}` name for each sample entry, and `AudioTagMp4CodecFixture` reads renamed codec tags through TagLib. Develop's parser fails 14 cases; dropping the name-fallback check, the MP4 branch, or any one sample-entry mapping each fails a test.
