Random numbers, passwords, Diceware passphrases, keys, primes, white noise (WAV/FLAC/MP3) and printable one-time-pad booklets from an
Infinite Noise TRNG USB stick, for 64-bit Windows.

The self-test has passed on a real stick. Sticks and PCs vary, so run it on yours before relying on the output.

**New in 1.1.0**

- Diceware passphrases in English, French, German, Spanish, Italian, Portuguese and Catalan, or from your own list.
- An optional [web interface](https://github.com/MrCruello/infnoise-numbers/blob/main/docs/web-interface.md) for
  use behind your own reverse proxy, also as a Windows service. It is off by default and has no sign-in of its own.
  It has been tested as a service with simulated data, not yet with a real stick.

**To start**

1. Download `InfNoiseNumbers-…-win-x64.zip` below and unzip it. .NET does not need installing.
2. Plug in the stick and open `InfNoiseNumbers.exe`. For scripts, use `infnoise-cli.exe`.
3. In the **Device** tab, choose **Run self-test**.

No stick? Turn on demo mode in the **Device** tab. Its results are simulated and marked as such.

The programs are not code-signed, so Windows SmartScreen may warn about them. To check your download, run
this in PowerShell and compare the result with `SHA256SUMS.txt`:

```powershell
Get-FileHash InfNoiseNumbers-*-win-x64.zip
```

If the app says `ftd2xx.dll` is missing, install FTDI's
[D2XX driver](https://ftdichip.com/drivers/d2xx-drivers/).
