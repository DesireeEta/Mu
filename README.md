# μ

μ is a local music player for Windows and Android. Browse music by folder, build playlists and follow synced lyrics alongside a live audio spectrum.

## Downloads

| Platform | Download | Requirements |
| --- | --- | --- |
| Windows 1.0 · Stable | [Windows x64 ZIP](https://github.com/DesireeEta/Mu/releases/download/v1.0/Mu-Windows-x64-1.0.zip) | Windows x64 and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| Android 1.0 · Beta 1 | [Android APK](https://github.com/DesireeEta/Mu/releases/download/android-v1.0-beta.1/Mu-Android-1.0-test.apk) | Android 9 or later, ARM64 or x86-64, with an up-to-date Android System WebView |

**Windows** — On the Microsoft download page, choose **Windows x64** under **.NET Desktop Runtime**. Extract the entire ZIP and run `μ.exe`. Keep `TagLibSharp.dll` beside it.

**Android** — Install the test APK and tap **+** to choose music. Pick a folder to give μ access to nearby covers and lyric files. This beta uses a test signing key. A future build signed with a different key will require a fresh install. [Android guide and build instructions](android/README.md)

## Features on both platforms

- Search by title, artist, album or file name. Scan selected folders and remove missing entries on demand.
- Keep favorites and custom playlists separate from the library. Reorder tracks and manage multiple selections without deleting audio files.
- Play in order, shuffle, repeat one track or loop a list. Resume from your saved position.
- Follow embedded lyrics or external LRC, SRT, VTT and TXT files. Select a timed line to seek or scroll ahead without interrupting playback.
- Choose from five themes, customize colors and use temporary artwork when a track has no embedded cover.
- Switch between English (default), Simplified Chinese, French, Japanese and German in **Settings → Language**.

## Platform differences

| Feature | Windows 1.0 | Android 1.0 Beta 1 |
| --- | --- | --- |
| Navigation | Desktop window, drag and drop, right-click menus and keyboard shortcuts | Portrait layout, mini player, touch controls and full-screen lyrics |
| Background playback | System tray controls | Media notification and lock-screen controls |
| Volume | Independent player volume and mute | Tap the speaker beside the timeline for a pop-up slider. Optional system media volume sync |
| Equalizer | No built-in EQ | Ten bands from 31 Hz to 16 kHz, ±12 dB per band, live preview and reset |
| Audio formats | MP3, FLAC, WAV, M4A (AAC), WMA and AIFF, subject to Windows codecs | The same six formats plus AAC, Ogg and Opus via FFmpeg |
| Playlists | Import local paths from M3U or M3U8 | Import music folders first. Match M3U or M3U8 entries by path or unique file name |

Both editions export M3U8 playlists containing paths. Music files, playlists, settings and playback history stay on each device. After moving music, paths may need updating.

## Source and dependencies

- [Windows source](src/) uses C# and WPF. Build with the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). The ZIP includes [NAudio 2.2.1](https://github.com/naudio/NAudio) and [TagLibSharp 2.3.0](https://github.com/mono/taglib-sharp). [Third-party licenses](src/第三方许可.txt)
- [Android source](android/) uses Java, WebView and AudioTrack. The APK includes [FFmpeg 8.0.1](https://ffmpeg.org/) shared libraries. [Audio library sources and rebuilding](android/README.md#audio-libraries)
- Both builds use the [language files](src/Locales/) and [app icon](src/Assets/app.ico). The [Windows release](https://github.com/DesireeEta/Mu/releases/tag/v1.0) and [Android beta](https://github.com/DesireeEta/Mu/releases/tag/android-v1.0-beta.1) have separate tags and downloads.
