# μ 1.0

μ is a local music player for Windows. Drag in tracks, folders, or playlists to start listening. Click the album cover to follow synced lyrics and watch a live audio spectrum.

## Features

- **Music library** — Search by title, artist, album, or file name. Scan folders for new music, browse by folder, and remove missing entries on demand.
- **Playlists and favorites** — Drag tracks to reorder them, add or remove several tracks at once, and keep favorites separate from your library. Removing a track leaves the audio file on disk.
- **Lyrics** — Click a synced line to jump to it, or scroll ahead without changing playback. Choose how soon the lyrics return to the current line.
- **Playback** — Play in order, shuffle, or repeat a track or list. Control playback from the system tray and resume from your saved position.
- **Appearance** — Choose from five themes, customize colors, and display temporary artwork for tracks without embedded covers.

## System and format support

| Category | Support |
| --- | --- |
| System | Windows x64 with the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Select **Windows x64** under **.NET Desktop Runtime**. |
| Interface and help | English (default), Simplified Chinese, French, Japanese, and German. Change the language in **Settings → Language**. |
| Audio | MP3, FLAC, WAV, M4A (AAC), WMA, and AIFF. Playback depends on the codecs available in Windows. |
| Playlists | Import M3U and M3U8 playlists with local file paths. Export to M3U8. |
| Lyrics and subtitles | Embedded lyrics and external LRC, SRT, VTT, and TXT files |

OGG, Opus, APE, and CUE track splitting are not supported.

## Dependencies

The Windows release includes [NAudio 2.2.1](https://github.com/naudio/NAudio) and [TagLibSharp 2.3.0](https://github.com/mono/taglib-sharp). You don't need to install them separately. See [third-party licenses](src/第三方许可.txt).

To build μ from source, install the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
