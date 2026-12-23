# Contributing

Build on Windows x64 with .NET Framework 4.8 and Windows PowerShell 5.1. Keep the code compatible with the included C# 5 compiler. No NuGet restore is needed.

- Run `./Build.ps1` and `./Test.ps1` before proposing a change. Exercise the media suite for scanner, export, resume or process changes. See the [test guide](docs/testing.md).
- Keep export and source folders separate. Never delete, overwrite or move inputs. Exercise stop and retry on disposable samples.
- Keep both UI languages current. Use generated file names in examples. Do not commit real videos, settings, receipts, private paths, logs or third-party binaries.
- For driver problems, include the adapter family, encoder name, application version and FFmpeg version. Redact local paths. Please share a minimal reproduction with material you have permission to share.
