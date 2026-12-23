# Verification

Run from a Windows PowerShell prompt in the source directory.

```powershell
.\Build.ps1
.\Test.ps1
.\Test.ps1 -ScreenshotFolder .\build\preview-01
```

The basic suite exercises dates and folder boundaries, profile keys, preset retention and both WPF languages. The optional preview renders sample rows without reading the listed clips. Use a fresh preview folder. The test will not overwrite images.

For local integration, supply a trusted FFmpeg folder, an existing writable scratch folder, and two small test clips that you may process. Use an MP4 with one AAC track and a silent MOV with no extra tracks. Both should have 8-bit 4:2:0 SDR video. Choose clips of at least two seconds so cancellation is observable. Keep free disk space for several copies.

```powershell
.\Test.ps1 -ToolFolder D:\Tools\ffmpeg\bin -Scratch D:\Tests\Scratch -WithAudio D:\Tests\sample.mp4 -Silent D:\Tests\silent.mov
```

Each run gets a unique directory. The suite copies the fixtures, adds a deliberately invalid file, tests CPU HEVC and automatic H.264, verifies source bytes, simulates missing exports and damaged or locked history, and exercises three parallel lanes and cancellation. It drives the scan and start buttons in an off-screen WPF window. The scratch folder and reports remain for inspection. No fixtures are in the repository.

To change the icon, edit the vector mark in `src/Main.xaml`, move the previous `src/App.ico` to a safe location, then run `powershell.exe -STA -File .\MakeIcon.ps1`. The generator creates a new icon only.
