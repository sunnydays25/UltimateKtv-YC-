# SongMgrSrc (Vendored CrazyKTV SongMgr)

This directory contains a clean source-only vendor of **CrazyKTV SongMgr** (加歌程式), used to build `CrazyKTV_SongMgr.exe` directly inside `UltimateKtv-YC-` CI without depending on any external release repository.

## Upstream Source & License

- **Upstream repository:** `https://github.com/JordanChiang/SongMgr`
- **Upstream commit SHA:** `2d0dfc8c81e8f6667dd5eabc10dcb1f6ccb6acba`
- **Upstream version:** `2.11.9` (`AssemblyFileVersion` in `CrazyKTV_SongMgr/Properties/AssemblyInfo.cs`)
- **Commit date:** `2026-12-10 20:07:46 +0800`
- **License:** **GNU General Public License v2.0 (GPL-2.0)** — preserved verbatim in [`LICENSE`](LICENSE).
  - `UltimateKtv` itself remains under the MIT License; `CrazyKTV_SongMgr` is built as a standalone executable (`CrazyKTV_SongMgr.exe`) and kept under GPL-2.0.

## Local Modifications (vs. Upstream)

1. **Excluded duplicate/non-source assets** to keep the repository lean:
   - Excluded `.git/`, `.github/`, `.claude/`, `tools/`, `SongMgr.Tests/`, `GLOSSARY.md`, `SongMgr.sln`, `.editorconfig`, `.gitattributes`, `.gitignore`, upstream `README.md`.
   - Excluded `CrazyKTV_SongMgr/Codec_x86/` (26.4 MB — already provided by root `Codec_x86/`; `CrazyKTV_MediaKit.dll` and `DirectShowLib-2005.dll` SHA256 hashes verified identical to root `Codec_x86/`).
   - Excluded `CrazyKTV_SongMgr/Tools/` (102.9 MB — `ffmpeg.exe`, `ffplay.exe`, `ffprobe.exe` already provided by root `Tools/`).
   - Excluded stray unreferenced `CrazyKTV_SongMgr/CrazyKTV_MediaKit-a8fabbb9.dll` (190 KB).
2. **Repointed build references** in `CrazyKTV_SongMgr/SongMgr.csproj`:
   - `<CodecDir>` changed from `Codec_x86` to `..\..\Codec_x86`.
   - `<HintPath>` for `CrazyKTV_MediaKit` and `DirectShowLib-2005` changed to `..\..\Codec_x86\...` (with `Private=false`, matching upstream single-file behavior).
   - Removed the 3 dangling `<None Update="Tools\...">` entries (root `Tools/` is shipped alongside the published output).
3. **Neutralized standalone self-update URLs** in `CrazyKTV_SongMgr/AppUpdater.cs`:
   - Set `LatestReleaseApi = ""` and made `GetLatestRelease()` return `null` so SongMgr never pulls an external overwrite from upstream GitHub.
   - Repointed `ReleasesPage` fallback to `https://github.com/sunnydays25/UltimateKtv-YC-/releases/latest`.
   - Note: `Cashbox.cs` and `SongMaintenance.cs` retain CrazyKTV's public chart JSON URLs (`CrazyKTV/WebUpdater`), which are optional song-chart lookup features only (not executable updates).
4. **Defaulted database to SQLite (`CrazySong.db`)** while keeping full Access (`.mdb`) compatibility when manually selected:
   - `CrazyKTV_SongMgr/SettingsFile.cs` (line 213): `CrazyktvDatabaseFile` default changed from `CrazySong.mdb` to `CrazySong.db`.
   - `CrazyKTV_SongMgr/Program.cs` (line 76): `CrazyktvSongMgrDatabaseFile` initial default changed from `SongMgr\CrazySongMgr.mdb` to `SongMgr\CrazySongMgr.db` (still dynamically paired via `Db.SongMgrDatabaseFor`).
   - `CrazyKTV_SongMgr/MainForm.cs`: when SQLite mode starts without `SongMgr\CrazySongMgr.db` and `SongMgr\CrazySongMgr.mdb` is present, automatically exports `SongMgr\CrazySongMgr.db` atomically via the built-in `AccessExporter` (falls back gracefully to the existing error dialog if export fails).

## Build / Publish Command (CI)

- **Project:** `SongMgrSrc/CrazyKTV_SongMgr/SongMgr.csproj`
- **TargetFramework:** `net8.0-windows7.0`
- **PublishProfile:** `SongMgrSrc/CrazyKTV_SongMgr/Properties/PublishProfiles/FolderProfile.pubxml`
  - `Configuration=Release`, `Platform=x86`, `RuntimeIdentifier=win-x86`
  - `SelfContained=false`, `PublishSingleFile=true`, `PublishReadyToRun=false`
  - `IncludeNativeLibrariesForSelfExtract=false` (keeps `SQLite.Interop.dll` beside exe to avoid AV false positives)
  - `PublishDir=Publish` (relative to csproj -> `SongMgrSrc/CrazyKTV_SongMgr/Publish`)

```powershell
dotnet publish SongMgrSrc/CrazyKTV_SongMgr/SongMgr.csproj -p:PublishProfile=FolderProfile --nologo -v minimal
```

Expected outputs in `SongMgrSrc/CrazyKTV_SongMgr/Publish/`:
- `CrazyKTV_SongMgr.exe` (x86 single-file executable)
- `SQLite.Interop.dll` (x86 native SQLite library)
- `SongMgr/CrazySongMgr.mdb`
- `SongMgr/CrazySongEmpty.mdb`
- `SongMgr/Custom.lang`

Copy these into the combined `publish/` root alongside `UltimateKtv`'s existing `Codec_x86/` and `Tools/` folders (or pass `-p:PublishDir=<staging>` — avoid publishing directly into `publish/` in case of leftover metadata files).
