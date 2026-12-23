# OneBatch · 一锅出

[简体中文](README.md) · [Testing](docs/testing.md) · [Contributing](CONTRIBUTING.md)

Convert entire folders of videos to MP4 on Windows. Resume unfinished batches, verify each export and see totals by folder. **Source files stay untouched.**

**[Download for Windows x64](https://github.com/oldianman1/OneBatch/releases/download/v1.0.0/OneBatch-1.0.0-win-x64.zip)** · [Release notes and checksums](https://github.com/oldianman1/OneBatch/releases/tag/v1.0.0) · [Report an issue](https://github.com/oldianman1/OneBatch/issues)

You will need [FFmpeg and ffprobe](https://ffmpeg.org/download.html). If you already have both, select your existing copy in the app.

![OneBatch with demo data](docs/en.png)

## Start

1. Extract the application package and open `OneBatch.exe` on 64-bit Windows 10 or 11 with .NET Framework 4.8. For a source archive, build first.
2. If prompted, choose a trusted Windows build from the [FFmpeg download page](https://ffmpeg.org/download.html). Extract it and select `ffmpeg.exe` beside `ffprobe.exe`. Use a recent version with libx264, libx265 and AAC. The app also checks `tools\bin`, `tools`, its own folder and PATH. It does not install or download dependencies.
3. Choose separate, non-nested input and output folders on local or removable storage. For example, use `D:\Media\Travel` and `D:\Exports`.
4. Start with a few clips at High quality, Original size, Automatic encoder and two workers. Click **Start batch**. Use **By folder** to check totals. Click **Open output** to inspect files and reports.

## Workflow

- Folders are scanned on startup, when settings change and before processing. Use Rescan after adding files. No background watcher runs.
- All dates searches MP4, MOV, M4V, MKV, AVI and WebM recursively. Today and Yesterday use the nearest date folder such as `2026-06-08` or `6.8`, falling back to local modification date. Use four-digit years for archives. Hidden files, system entries and reparse points are skipped.
- Save a named preset with H.264 or HEVC, quality, short-edge limit, AAC sample rate, encoder and worker count. Saving to the same name updates it.
- Automatic tests actual encodes in order with Intel QSV, NVIDIA NVENC, AMD AMF and CPU. If the preferred hardware cannot initialize, CPU is tried. When at least three workers are assigned and hardware is available, one worker runs on CPU. Check the actual encoder in the report. Higher parallelism can reduce throughput.
- **Stop** keeps verified files. Rescan with the same output root and preset, then start again. Unfinished files restart from the beginning. Estimates use progress per file and may fluctuate.
- Input is limited to one 8-bit 4:2:0 SDR video track and optional mono or stereo audio. HDR, additional tracks, cover art and subtitles can cause a rejection. Odd dimensions round down to even. Verify your files fit before starting. Avoid concurrent runs on the same inputs or aliases of the same folder.
- Before finalizing a file, OneBatch checks tracks, codec, dimensions, audio, duration, frame counts when available, and a full decode. Lossy encoding can affect appearance and sound. Spot-check the results. Output can retain source metadata, including timestamps.

## Local data

Each batch has a unique folder with exports, `folders.csv`, `files.csv`, `history.jsonl` and, when needed, `scan-warnings.txt`. Hover over a failed row for details. Unreadable history may lead to duplicate exports. Resume checks the original path, source and export sizes and modification times, and requested encoding settings. It does not hash file contents. A new output root, missing export or changed format requeues work. Renaming a preset or changing concurrency does not.

Settings live at `%LOCALAPPDATA%\OneBatch\settings.json`. Keep settings, reports and history private as they can contain local paths.

## Build

Run these commands in Windows PowerShell from the source root.

```powershell
.\Build.ps1
.\Test.ps1
.\build\OneBatch.exe
```

Uses the Windows .NET Framework C# compiler and WPF. No NuGet restore is needed. See [testing](docs/testing.md) for real media tests.

## License

The [MIT license](LICENSE) permits personal and commercial use, modification and redistribution of OneBatch. Keep the copyright and permission notices in copies or substantial portions of the software. Public downloads exclude FFmpeg. Separate terms apply to external programs. See [third-party notices](THIRD_PARTY_NOTICES.md).
