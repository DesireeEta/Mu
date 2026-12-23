# μ for Android

[Download Android 1.0 Beta 1](https://github.com/DesireeEta/Mu/releases/download/android-v1.0-beta.1/Mu-Android-1.0-test.apk) · [Compare with Windows](../README.md#platform-differences)

This APK is a test build. Its version name is `1.0`. Both targets use the same five language files and app icon. The Android app uses Java, an offline WebView, a native FFmpeg decoder, AudioTrack and a foreground media service. It targets API 35 with a minimum of API 28, requires a current Android System WebView and includes arm64-v8a and x86_64 libraries.

## Using the player

- Use **+** to select tracks, playlists or a music folder. For automatic cover and lyric matching, import the folder so Android grants access to adjacent files. Import the music folder before an M3U or M3U8 playlist. Paths can also match a unique imported file name.
- Use **Settings → Scan** to watch folders. The app checks on startup, when returning to the library and on provider changes. Providers may delay notifications. While visible, the app also periodically checks configured folders. A manual full scan can prune missing scanned tracks from a successfully enumerated folder. **Remove missing tracks** separately checks manual entries on local Android storage. It skips unverified providers and lost permissions.
- Tap a track to play, hold and drag to reorder the library or favorites and use the checklist for batch actions. The bottom player opens the cover, spectrum, volume and playback controls. Tap the cover to switch to lyrics.
- The media notification and system media controls provide background playback. Use the library menu to quit. No network, microphone, or broad file access permission is used.
- The app starts in English. Settings, favorites, queues and positions are stored locally. Android file grants and saved state are separate from Windows.

## Volume and equalizer

The speaker icon sits to the right of the seek bar on both the cover and lyrics screens. Tap it to open the volume slider, then tap the speaker in the pop-up to mute or unmute. Tap outside the panel to close it.

**Settings → Sync with system media volume** is off by default. When enabled, the slider starts at the current Android media level. The hardware volume buttons and the slider then control the same media stream. This also affects other media apps. Turning sync off restores the previous μ volume and mute state.

**Settings → Equalizer** is off by default. The ten center frequencies are 31, 62, 125, 250 and 500 Hz, then 1, 2, 4, 8 and 16 kHz. Move any slider to enable live preview. Each band adjusts from −12 to +12 dB. Choose **Reset to flat** to set every band to 0 dB, or turn the equalizer off to keep your curve for later. **Save** keeps the changes and **Cancel** restores the saved sound.

## Build on Windows

Use PowerShell 7, JDK 11, Android SDK platform 35, build-tools 34.0.0, NDK 23.1 or a compatible newer NDK, and Windows tar. Set `ANDROID_HOME`, `ANDROID_NDK_HOME` and `JAVA_HOME` or pass `-Sdk`, `-Ndk` and `-Jdk` explicitly.

```powershell
./android/build.ps1
node android/tests/model.cjs
node android/tests/layout.cjs
New-Item -ItemType Directory -Force .build/android/eq-test | Out-Null
& "$env:JAVA_HOME/bin/javac.exe" -d .build/android/eq-test android/java/TenBand.java android/tests/TenBandTest.java
& "$env:JAVA_HOME/bin/java.exe" -cp .build/android/eq-test io.github.desireeeta.mu.TenBandTest
```

The first build retrieves pinned archives and checks SHA-256. The APK appears at the project root as `Mu-Android-1.0-test.apk`. Its local test key is under `.build/android/`. Keep that key to install later test updates. Use a dedicated release key for distribution. The layout suite uses Node 24 and a temporary headless Edge profile with simulated media state. Set `EDGE` to override the browser path.

## Device checks

The separate `-DeviceTest` build uses six two-second synthetic tones. Generate those fixtures with a local FFmpeg executable before building the probe. The normal APK excludes the test provider, fixtures and instrumentation.

```powershell
foreach ($ext in 'mp3','flac','wav','aiff','m4a','wma') {
    ffmpeg -f lavfi -i "sine=frequency=440:duration=2" -y ".build/android/deps/tone.$ext"
}
./android/build.ps1 -DeviceTest
adb install -r .build/android/probe.apk
adb shell am instrument -w io.github.desireeeta.mu.checks/io.github.desireeeta.mu.Probe
```

The default probe only reads Android media volume. The optional instrumentation argument `-e media lower-restore` tests a one-step reduction while paused and attempts to restore the previous level. Only use it when a temporary system-wide volume change is acceptable.

If the phone delays bringing the instrumented activity to the foreground, open **μ Test** on the device. The probe runs with app volume muted, checks the audio output clock, spectrum, LRC seek, pause, transport commands, notification, background playback and restoration, then exits. Remove only the test copy with `adb uninstall io.github.desireeeta.mu.checks`. The main app ID is `io.github.desireeeta.mu`. A separate host harness in `tests/audio.c` exercises the shared decoder with the same two-second samples.

## Audio libraries

The APK loads four FFmpeg 8.0.1 shared libraries for each ABI, `libavformat.so`, `libavcodec.so`, `libavutil.so` and `libswresample.so`. These come unchanged from the [Bytedeco Maven artifacts](https://repo.maven.apache.org/maven2/org/bytedeco/ffmpeg/8.0.1-1.5.13/) for `android-arm64` and `android-x86_64`. The libraries report LGPL version 3 or later. The user guide includes the LGPLv3 and GPLv3 license texts.

The [FFmpeg source bundle](https://github.com/DesireeEta/Mu/releases/download/android-v1.0-beta.1/Mu-Android-FFmpeg-8.0.1-source.zip) contains the [FFmpeg 8.0.1 source archive](https://ffmpeg.org/releases/ffmpeg-8.0.1.tar.xz), [JavaCPP Presets 1.5.13](https://github.com/bytedeco/javacpp-presets/tree/1.5.13/ffmpeg) build scripts, patches and notices. The preset's `ffmpeg/cppbuild.sh` lists its external dependencies, source locations and version numbers. The [Android beta tag](https://github.com/DesireeEta/Mu/tree/android-v1.0-beta.1/android) includes the application source and JNI bridge.

To rebuild with modified libraries, unpack both archives and follow the preset's Android build instructions for the required architecture. Use the standard shared-library configuration for FFmpeg 8.0.1. In a local copy of [build.ps1](build.ps1), copy your matching shared libraries into `$lib` after the JAR extraction and before the Clang command. Update the headers in `$inc` if needed. Run the build again to relink [decode.c](native/decode.c), package the replacement libraries and sign your APK with your own key. Test on a separate device or profile to avoid replacing an existing installation.
