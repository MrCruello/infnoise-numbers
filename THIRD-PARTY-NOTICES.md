# Third-party notices

| Component | Use | Licence |
|---|---|---|
| [infnoise](https://github.com/waywardgeek/infnoise) by Bill Cox and contributors | The device protocol, health check and Keccak use were ported from its C code | CC0 1.0 (`licenses/infnoise-CC0-1.0.txt`) |
| [GroovyMp3 / GroovyCodecs](https://github.com/jongoochgithub/GroovyCodecs) 0.1.3 by Jon Gooch, based on LAME and Jump3r | MP3 encoding, as an unmodified library | LGPL 3.0 (`licenses/LGPL-3.0.txt`, `licenses/GPL-3.0.txt`) |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.2.2 | The window | MIT (`licenses/Avalonia-MIT.txt`) |
| [.NET](https://github.com/dotnet/runtime) 10 runtime | Included in the `.exe` files | MIT |
| Inter font, SkiaSharp/Skia, HarfBuzz, ANGLE | Come with Avalonia | OFL 1.1, MIT/BSD, MIT, BSD |

To use your own build of the MP3 library, change the `GroovyMp3` reference in
`src/InfNoise.Core/InfNoise.Core.csproj` and run `publish.sh`.

FTDI's `ftd2xx.dll` is not included. It is installed by FTDI's Windows driver.
