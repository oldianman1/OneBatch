# External programs

OneBatch starts the FFmpeg and ffprobe executables as separate local processes. The public source and app packages do not contain those executables. The MIT license in this project applies to OneBatch.

[FFmpeg](https://ffmpeg.org/) is a project of the FFmpeg developers. Obtain a build for Windows via the [official download page](https://ffmpeg.org/download.html). Use a trusted distribution and verify the binaries before running them. Check your build with `ffmpeg -version` and `ffmpeg -L`. Optional components affect the applicable license. Read [FFmpeg's licensing information](https://ffmpeg.org/legal.html) before distributing any FFmpeg binaries, and check the obligations for your specific build, including corresponding source and third-party libraries.

The application uses Microsoft Windows and .NET Framework components already present on the host. Neither runtime is included.
