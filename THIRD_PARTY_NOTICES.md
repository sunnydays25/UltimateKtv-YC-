# Third-Party Notices

This project (**UltimateKtv-YC-**) is a fork of **[JordanChiang/UltimateKtv](https://github.com/JordanChiang/UltimateKtv)** and incorporates modifications and AI karaoke features. The original source code and repository license remain under the [MIT License](LICENSE) (`Copyright (c) 2026 JordanChiang`).

Third-party libraries, runtimes, tools, and bundled binaries remain subject to their respective licenses listed below.

## Upstream Projects

| Project | Source | License / Notes |
| :--- | :--- | :--- |
| **UltimateKtv** | https://github.com/JordanChiang/UltimateKtv | MIT License — Copyright (c) 2026 JordanChiang (see [LICENSE](LICENSE)) |
| **SongMgr** (`SongMgrSrc/`, built & bundled in Releases) | https://github.com/JordanChiang/SongMgr | **GPL-2.0** — Vendored source-only in [`SongMgrSrc/`](SongMgrSrc/) with original license preserved at [`SongMgrSrc/LICENSE`](SongMgrSrc/LICENSE). Built directly from this repository during CI/Release so there is no external runtime dependency. Note: `UltimateKtv` itself remains under the [MIT License](LICENSE). |

## NuGet Dependencies

### Main Application (`UltimateKtv.csproj`)

| Package | License | Project / Notes |
| :--- | :--- | :--- |
| `MaterialDesignColors` / `MaterialDesignThemes` | MIT | https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit |
| `Microsoft.AspNetCore.Server.Kestrel` | MIT | https://github.com/dotnet/aspnetcore |
| `NAudio` | MIT | https://github.com/naudio/NAudio |
| `Newtonsoft.Json` | MIT | https://github.com/JamesNK/Newtonsoft.Json |
| `QRCoder` | MIT | https://github.com/codebude/QRCoder |
| `JetDatabaseWriter` | MIT (with portions ported from Apache Jackcess under Apache-2.0) | https://github.com/symbiogenesis/JetDatabaseWriter |
| `System.Data.SQLite` | Public Domain (SQLite core) / Ms-PL / Apache-2.0 (see NuGet package license) | https://system.data.sqlite.org/ |
| `SQLitePCLRaw.lib.e_sqlite3` | Apache-2.0 / Public Domain (SQLite) | https://github.com/ericsink/SQLitePCL.raw |
| `YoutubeExplode` | MIT | https://github.com/Tyrrrz/YoutubeExplode |

### AI Sidecar (`AiSidecar/UltimateKtv.AiSidecar.csproj`)

| Package | License | Project / Notes |
| :--- | :--- | :--- |
| `Newtonsoft.Json` | MIT | https://github.com/JamesNK/Newtonsoft.Json |
| `Whisper.net` / `Whisper.net.Runtime` | MIT | https://github.com/sandrohanea/whisper.net (bindings to `whisper.cpp`, MIT: https://github.com/ggml-org/whisper.cpp) |
| `Microsoft.ML.OnnxRuntime.DirectML` | MIT (includes DirectML redistributable components; see Microsoft DirectML terms) | https://github.com/microsoft/onnxruntime |

### Other Projects (`StyleSimulator`, `Tests`)

| Package | License | Project / Notes |
| :--- | :--- | :--- |
| `System.Text.Json` | MIT | https://github.com/dotnet/runtime |
| `Microsoft.NET.Test.Sdk` | MIT | https://github.com/microsoft/vstest |
| `xunit` / `xunit.runner.visualstudio` | Apache-2.0 | https://github.com/xunit/xunit |

## External Binaries & Media Engines

| Component | Location | License / Notes |
| :--- | :--- | :--- |
| **LAV Filters** (`LAVSplitter.ax`, `LAVVideo.ax`, `LAVAudio.ax`, `avcodec-lav-*`, etc.) | `Codec/`, `Codec_x86/` | GPL-2.0 (see `Codec/COPYING` and `Codec/README.txt`) |
| **DirectShowLib-2005** (`DirectShowLib-2005.dll`) | `Codec/`, `Codec_x86/` | LGPL-2.1 (https://sourceforge.net/projects/directshownet/) |
| **libmpv** (`libmpv-2.dll`, downloaded during build/CI via `Tools/Get-Libmpv.ps1`) | `Codec/`, `Codec_x86/` (Release packages) | LGPL-2.1+ / GPL-2.0+ depending on build configuration (from `shinchiro` Windows builds; self-hosted on this repository's [`deps-libmpv`](https://github.com/sunnydays25/UltimateKtv-YC-/releases/tag/deps-libmpv) pre-release for self-contained CI and builds) |
| **CrazyKTV_MediaKit**, **AudioMixerDS**, **SoundTouchDS**, **vsfilter**, **EVRPresenter**, **IntelQuickSyncDecoder**, **libbluray**, **wavdest** | `Codec/`, `Codec_x86/` | Third-party DirectShow filters carried over from upstream `JordanChiang/UltimateKtv`; see their respective upstream projects and embedded notices (e.g., SoundTouch: LGPL-2.1; libbluray: LGPL-2.1; VSFilter: GPL-2.0). |
| **FFmpeg** (`ffmpeg.exe`, `ffplay.exe`, `ffprobe.exe`) | `Tools/` | LGPL-2.1+ / GPL-2.0+ (depending on build flags; https://ffmpeg.org/) |
| **yt-dlp** (`yt-dlp.exe`, `yt-dlp_x86.exe`) | `Tools/` | The Unlicense (https://github.com/yt-dlp/yt-dlp) |

## AI Models & External Services

Model weights are **not** stored inside Git source control:

- **Whisper GGML model (`ggml-small-q5_1.bin`)**: Derived from OpenAI Whisper (MIT License), quantized for `whisper.cpp` (MIT). Upstream source: [`ggerganov/whisper.cpp` on Hugging Face](https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin). Starting in **v2.3.0**, this model is mirrored on this repository's [`deps-ai-models`](https://github.com/sunnydays25/UltimateKtv-YC-/releases/tag/deps-ai-models) pre-release, shipped as the `UltimateKtv_AiModels_<version>.zip` incremental update component, and **bundled inside the all-in-one `UltimateKtv_<version>.zip` release archive** (`AiSidecar/Models/ggml-small-q5_1.bin`) for offline out-of-the-box transcription.
- **HT-Demucs ONNX model (`htdemucs.onnx`)**: Optional vocal-separation model (Meta Demucs, MIT License). Not bundled; intended for PCs with 8 GB+ RAM / GPU. Users may supply their own converted ONNX file in `AiSidecar/Models/` or set `KTV_HTDEMUCS_URL`.
- **LRCLIB API**: External community lyrics lookup service (https://lrclib.net/) queried only at runtime for optional lyrics matching.

## Original Project Assets

- **Stage Theme Backdrops (`Images/StageThemes/dark.png`, `starry.png`, `concert.png`)**: Original project-generated 1920x1080 gradient artwork created for UltimateKtv-YC- pure stage background mode, distributed under the repository's [MIT License](LICENSE).
