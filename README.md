# GBRetroView

<p align="center"><img src="docs/screenshot.png" alt="GBRetroView playing a video on a retro handheld-style screen" width="320"></p>

Plays any local video, or mirrors any window, on a 1989 handheld-style screen: four green shades, a 160-pixel-wide dot matrix with an LCD pixel grid, and audio shaped like the original hardware (4-bit, 8 kHz, tiny speaker).

The whole app is a single **~2 MB** exe. It is written in C# with Native AOT and raw Win32 calls: no runtime to install, no third-party packages.

## Use

- Drop a video path on the exe, run `GBRetroView.exe video.mp4`, or right-click the console for **Open video…** / **Capture window**.
- **Double-click the screen** to fade the case away and leave a resizable video frame. Double-click again to bring it back.
- **Drag** the case to move it. **Mouse wheel** resizes it.
- **Volume wheel** on the right edge: drag it, or scroll over it.
- **Power slider** on top: click it to quit. The LED glows red while the display is active.

## Build

Needs the .NET 9 SDK and Visual Studio's C++ build tools (Native AOT links with the MSVC linker).

```powershell
dotnet publish -c Release
```

The exe lands in `bin\Release\net9.0\win-x64\publish\`. `GBRetroView.exe --test` runs a quick self-check.

## Notes

- Video decoding uses Windows Media Foundation, so it plays whatever codecs your Windows has (MP4/H.264 yes, MKV/WebM maybe not).
- Window audio uses WASAPI process loopback (Windows 10 2004 or newer). The source app keeps playing its own sound too.
- The previous WinForms/OpenCV version (88 MB) lives on the `WinForms` branch.

## Disclaimer

This is a hobby project with a design loosely inspired by classic handheld consoles. It is not affiliated with, endorsed by, or sponsored by Intendo. "retro handheld" and "Intendo" are trademarks of their respective owner, used here only to describe the look being imitated. No console firmware, ROMs or other copyrighted game material is included.

## License

[MIT](LICENSE)
