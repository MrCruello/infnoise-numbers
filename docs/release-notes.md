Random numbers, passwords, keys, primes, white noise (WAV/FLAC/MP3) and printable one-time-pad booklets from an
Infinite Noise TRNG USB stick, for 64-bit Windows.

> **Beta: not yet confirmed on a real stick.** The tests use a simulated stick, and compare the health check
> and Keccak with the upstream C code. Run the self-test before relying on the output.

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
