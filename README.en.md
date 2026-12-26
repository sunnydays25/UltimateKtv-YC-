# UltimateKtv

[繁體中文](README.md) | **English**

UltimateKtv is a karaoke (KTV) song-request and playback system for Windows. It runs a touch-friendly control console on one screen and full-screen video on a second screen (TV), lets guests request songs from their phones by scanning a QR code, and can turn almost any YouTube music video into a karaoke track by removing the lead vocal in real time.

> **Attribution & Self-Hosted Packaging**: This repository (**UltimateKtv-YC-**) is a fork of **[JordanChiang/UltimateKtv](https://github.com/JordanChiang/UltimateKtv)** adding AI karaoke features (karaoke `.ass` lyrics alignment, live pitch guide & scoring, duet role selection, pure stage themes, practice mode, and remote lyric sync nudge). Starting in **v2.3.0**, it is **100% self-contained**: `SongMgrSrc/` (vendored under **[GPL-2.0](SongMgrSrc/LICENSE)**), `deps-libmpv`, and `deps-ai-models` (`ggml-small-q5_1.bin`) are hosted inside this repository and its GitHub Releases with zero runtime/CI reliance on external upstream repositories. Main app code remains under the [MIT License](LICENSE) (`Copyright (c) 2026 JordanChiang`).

It works with song libraries in the CrazyKTV format (Access `CrazySong.mdb` or SQLite `CrazySong.db`).

> The full user guide (settings, `settings.json` options, marquee templates, release packaging) is in the [Traditional Chinese README](README.md). This page covers the overview, installation and building.

## Features

- **Dual-screen playback**: song selection on the console, video on the TV (second screen); the console can show a live preview. Single-screen mode is also supported.
- **Many ways to find songs**: by singer (with singer photos), favorites, song number, language (multi-select), new songs, rankings, and search (Zhuyin / stroke count / alphanumeric / number / keyboard). Songs can be removed from a favorites list directly.
- **Waiting list**: insert to top, move down, delete; skip, pause, replay, repeat one. Songs already in the waiting list are marked in every song list (including the phone web page).
- **Vocal / instrumental**: switch with one tap, cycle through multiple audio tracks, remember the current channel as the instrumental track, or lock a channel for all songs.
- **Volume and key**: remembers each song's last volume, volume lock, key up/down, male/female key, fixed key.
- **Remote requests from phones**: scan the QR code to search, request and control playback from a phone browser; optionally shows who requested each song. The web page follows the phone's language.
- **Real-time vocal removal for YouTube**: search YouTube, download to the library (high quality first), and the song is queued automatically when the download finishes. Vocals are removed during playback, so original MVs, live versions and rare songs without a karaoke version can all be sung.
- **Random play**: when the waiting list is empty, songs are picked from rankings, new songs or favorites.
- **Marquee and lyrics**: playback info and request notices on the TV screen. Lyrics come from a subtitle file next to the video (`.ass` > `.ssa` > `.srt`, with `.ass` styling and karaoke effects), the video's default embedded subtitle track, or an `.lrc` file.
- **Recording**: mixes the microphone with the playback into an MP3 (320 kbps).
- **Two playback engines**: libmpv (default) or DirectShow, both with hardware decoding.
- **Visual effects**: flowing ambient background, glass panels and small animations; can be turned off in `themesettings.json`.
- **Themes and languages**: customizable color themes (preview them live with `StyleSimulator.exe`); the interface is available in many languages (files in `Languages/`, and you can add your own).
- **Automatic updates**: checks GitHub Releases and downloads only the components that changed (verified by SHA256). Your song library is never overwritten.
- **AI karaoke enhancements**:
  - Automatic `.ass` dual-line word-by-word karaoke lyrics via LRCLIB lookup (with Simplified/Traditional fallback) and local Whisper AI transcription/alignment (`AiSidecar`).
  - Optional HT-Demucs ONNX vocal separation with memory-safety fallback to real-time stereo center-channel vocal removal.
  - Duet / named-singer color-coded lyrics and remote Web UI role selector.
  - Live capsule pitch guide, current sung note badge, 3D arcade combo effects, and end-of-song grade card with 16-block phrase heatmap and weakest-phrase hint.
  - Smooth 1080p gradient stage backdrops (`dark` / `starry` / `concert`, no hard bands) for YouTube pure stage background mode, plus remote `±0.5s` lyric sync nudge (`sub-delay`).
  - **One-Click AI Model Download Wizard (v2.2.0)**: accessible from **Settings → AI Models**, detects RAM/GPU with hardware advice, downloads `ggml-small-q5_1.bin` over HTTPS with SHA256 verification and atomic swap, and supports optional user-supplied `htdemucs.onnx` HTTPS URLs (`KTV_HTDEMUCS_URL`).
  - **Practice Mode (`03 練唱`, v2.2.0)**: non-modal MicNook-inspired practice window with phrase looping, pitch-preserving playback speed (`0.5x`–`1.5x`, plus Web Remote `0.75x / 1.0x / 1.25x` quick bar), phrase mic recording with instant "Me vs Original" replay, and per-song local notes (`*.practice.json`).

## Screenshots

### Console
![Console](Docs/Host.jpg)

### Phone web page
<img src="Docs/web.jpg" alt="Phone web page" width="320">

### StyleSimulator theme preview
![StyleSimulator](Docs/StyleSimulator1.jpg)

## Installation (One-Zip All-in-One)

1. Install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64 runtime for the x64 build, x86 runtime for the x86 build).
2. Download **one single archive**: `UltimateKtv_2.3.0.0.zip` (or latest `UltimateKtv_<version>.zip`) from [Releases](https://github.com/sunnydays25/UltimateKtv-YC-/releases) and extract it to a folder.
3. Run `UltimateKtv.exe` (64-bit) or `UltimateKtv_x86.exe` (32-bit) and start singing!

What is inside the single all-in-one zip (`UltimateKtv_<version>.zip`):

- **Main App (x64 + x86)** (`UltimateKtv.exe`, `UltimateKtv_x86.exe`), `Updater`, and `StyleSimulator`.
- **SongMgr (`CrazyKTV_SongMgr.exe`, `SQLite.Interop.dll`, `SongMgr/`)** — built directly from in-repo `SongMgrSrc/` (GPL-2.0), launchable directly from **Settings → Song Manager**. When `CrazySong.db` exists in the program folder it is used instead of `CrazySong.mdb`. (Note: renaming/deleting YouTube songs inside SongMgr does not clean up AI derivative files such as `.ass`, `.pitch`, `.ai.json`, or `.inst.m4a`; manage YouTube items inside UltimateKtv.)
- **`AiSidecar`** (x64, excluding `DirectML.Debug.*` and `*.pdb`) **AND the offline Whisper model (`AiSidecar/Models/ggml-small-q5_1.bin`)** — ready for offline karaoke lyric alignment out of the box! Also published separately as `UltimateKtv_AiSidecar_<version>.zip` and `UltimateKtv_AiModels_<version>.zip` for delta updates.
- **`libmpv-2.dll`** (x64 / x86), **LAV Filters** (`Codec/`, `Codec_x86/`), and **`yt-dlp` / `ffmpeg`** (`Tools/`).

Requirements & Optional Components:

- Windows 10 / 11. Neither `CrazySong.mdb` nor `CrazySong.db` needs the Microsoft Access Database Engine.
- **Self-hosted dependencies**: `deps-libmpv` and `deps-ai-models` are hosted on this repository's Releases (`Settings → AI Models` defaults to `sunnydays25/UltimateKtv-YC-` with Hugging Face `ggerganov/whisper.cpp` noted as an upstream mirror).
- **`htdemucs.onnx` (HT-Demucs vocal separation)** remains **optional** (recommended for PCs with **8 GB+ RAM / GPU**) and is not bundled in the zip. When absent or when free RAM is below the safety threshold, playback gracefully falls back to real-time stereo vocal removal and original audio analysis.
- **Known limitations**: automated AI unit tests in CI run on x64 (an x86 build check runs alongside on `feat/ai-ktv`); `htdemucs.onnx` requires a user-supplied file or custom HTTPS URL in the model wizard.

To change the interface language, open the settings window and pick one under **UI Language**.

## Building from source

| Item | Details |
| :--- | :--- |
| Framework | .NET 8 (`net8.0-windows`), WPF |
| Platforms | x86 / x64 (no Any CPU) |
| IDE | Visual Studio 2022 (or the `dotnet` CLI) |
| Tests | xUnit (`Tests/UltimateKtv.Tests`) |

```bash
# Build the whole solution: Updater, StyleSimulator and Tests compile some of the main project's source files
dotnet build UltimateKtv.sln -p:Platform=x64

# Unit tests (skip network YouTube tests and hardware/audio-device tests)
dotnet test Tests/UltimateKtv.Tests/UltimateKtv.Tests.csproj -p:Platform=x64 --filter "Category!=Network&Category!=Hardware"

# AI unit tests
dotnet test Tests/UltimateKtv.AiTests/UltimateKtv.AiTests.csproj -c Release
```

x64 produces `UltimateKtv.exe` and uses `Codec\`; x86 produces `UltimateKtv_x86.exe` and uses `Codec_x86\`. `libmpv-2.dll` is too large for GitHub and is downloaded during the build by `Tools/Get-Libmpv.ps1`.

Main dependencies: MaterialDesignThemes, Kestrel (built-in web server), JetDatabaseWriter (Access, pure managed) / System.Data.SQLite, YoutubeExplode, NAudio, Newtonsoft.Json, QRCoder; playback uses libmpv or DirectShow with LAV Filters; YouTube downloads use yt-dlp and FFmpeg.

## Contributing

Bug reports, feature requests and pull requests are welcome on [GitHub Issues](https://github.com/sunnydays25/UltimateKtv-YC-/issues). Source comments and UI strings are in Traditional Chinese; domain terms follow [GLOSSARY.md](GLOSSARY.md). New UI strings go into `Languages/zh-TW.json` at minimum.

## License

- **UltimateKtv main application & AI features**: released under the [MIT License](LICENSE) (`Copyright (c) 2026 JordanChiang`).
- **SongMgr (`SongMgrSrc/`)**: vendored from [JordanChiang/SongMgr](https://github.com/JordanChiang/SongMgr) and built in CI under the **[GPL-2.0 License](SongMgrSrc/LICENSE)** (separate license file at `SongMgrSrc/LICENSE`).
- **Other third-party components**: `Codec/`, `Codec_x86/`, `Tools/`, NuGet packages, self-hosted `deps-libmpv`, and `ggml-small-q5_1.bin` remain under their respective licenses; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for details (for example, LAV Filters is licensed under GPL-2.0; see `Codec/COPYING`).
