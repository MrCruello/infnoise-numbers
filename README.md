# Infinite Noise Numbers

A Windows app that turns an [Infinite Noise TRNG](https://github.com/waywardgeek/infnoise) USB stick into
random numbers, keys, white noise and one-time pads. There is a window (`InfNoiseNumbers.exe`), a
command-line tool (`infnoise-cli.exe`) and an optional [web interface](docs/web-interface.md).

![Integers tab](docs/integers.png)

> **Status:** the self-test has passed on a real stick on Windows, both in the app and through the Windows
> service. The automated tests use a simulated stick,
> and compare the health check and Keccak with the upstream C code. Run the self-test on your own stick first.

## What it makes

| Tab | Results |
|---|---|
| Integers | Any range up to 4096 bits, optionally without repeats |
| Decimals | Uniform, normal or exponential, with chosen decimal places |
| Games | Dice (`3d6+2`), coins, cards, lottery draws |
| Keys | Passwords, Diceware passphrases, PINs, hex/Base64/binary bytes, UUIDs |
| Primes | Primes and integers up to 4096 bits |
| White noise | WAV, FLAC or MP3 of a chosen length |
| One-time pad | Matching OUT and IN booklets, as PDF or text |

## Getting started

1. Download the zip from [Releases](https://github.com/MrCruello/infnoise-numbers/releases) and unzip it. .NET
   does not need installing. To build the programs yourself, install the .NET 10 SDK and run `publish.sh`
   (in Git Bash on Windows).
2. Plug in the stick. Windows Update normally installs the FTDI driver. If the app says `ftd2xx.dll` is
   missing, get the [D2XX driver from FTDI](https://ftdichip.com/drivers/d2xx-drivers/).
3. Open the **Device** tab and choose **Run self-test**.

The `.exe` files are not code-signed, so Windows SmartScreen may warn about them the first time.

Without a stick, the app refuses to generate anything unless you turn on **demo mode**. Demo results are
simulated and are marked as such in the window, in file names, in text files and on every pad page.

## White noise

A stick yields about 259,000 bits of entropy per second, so true random audio takes longer to make than to
play: about 2 min 45 s for a minute of 44.1 kHz mono, and twice that for stereo. The app shows an estimate
first. **Fast** mode stretches the entropy with Keccak. It sounds the same, but it is hardware-seeded rather
than true random. WAV and FLAC keep the exact samples; MP3 is lossy. Random noise hardly compresses, so FLAC files are nearly as large as WAV, but
they carry a checksum and have no 4 GB limit.

## Diceware passphrases

![Diceware passphrase](docs/diceware.png)

The stick replaces the dice: every word is drawn evenly from a list, and repeats are allowed. Six words give
about 78 bits of entropy.

| Language | Code | Words | List |
|---|---|---|---|
| English | `en` | 7,776 | EFF large list |
| French | `fr` | 7,776 | Made by Tango for Tails and Tor |
| German | `de` | 7,776 | `diceware` project |
| Portuguese (Brazil) | `pt-br` | 7,776 | `diceware` project |
| Spanish | `es` | 8,192 | `diceware` project |
| Italian | `it` | 8,192 | `diceware` project |
| Catalan | `ca` | 8,192 | `diceware` project |

For another language, use **Your own list** (`--wordlist`): a UTF-8 text file with one word per line, with or
without dice numbers. Lists with repeated words or under 1,000 words are refused. So are separators that could
make two different draws look the same, because the shown strength would then be too high.

"Diceware" is a trademark of Arnold G. Reinhold, who invented the method. This app is not connected with him.

## One-time pads

![One-time pad tab](docs/one-time-pad.png)

Every pad comes as two files with the same pages: `-1-OUT` for the sender and `-1-IN` for the receiver. The
reply option adds a second pair (`-2-…`) for the other direction. To print a booklet, print double-sided,
flip on the short edge, then fold and staple the stack.

A one-time pad is only as good as its handling:

- Use each page once, then destroy it. Reuse breaks the secrecy.
- Hand the partner copy over in person.
- Keep the files off synced folders and backups. Printers can store copies, and deleting a file from an SSD
  may not erase it.
- A pad hides the text only. It does not show whether a message was altered.

Pads always use true entropy; Fast mode is not offered. The app makes pads and does not encrypt messages.

## Command line

```
infnoise-cli int --min 1 --max 49 --count 6 --unique --sort
infnoise-cli password --length 24 --count 5
infnoise-cli diceware --lang fr --words 7 --separator hyphen
infnoise-cli prime --bits 2048 --hex
infnoise-cli noise --length 00:01:00 --out noise.wav
infnoise-cli otp --pages 50 --charset letters --out pad.pdf
infnoise-cli selftest
infnoise-cli serve --port 8080 --public-url https://rng.example.com
```

Run `infnoise-cli --help` for every option. Exit codes: 0 success, 1 device or file error (or a failed
self-test), 2 bad options, 130 cancelled.

## Web interface

The app can serve a web page on a port you choose, for use behind your own reverse proxy. It is off by default,
listens on the PC itself only and **has no sign-in**, so the proxy must provide one. It can run from the window,
from the command line or as a Windows service. See [the guide](docs/web-interface.md), which has examples for
Caddy and nginx.

## How it works

1. The stick is clocked through FTDI's D2XX driver in synchronous bit-bang mode, 512 bits at a time.
2. Each block goes through a port of the upstream health check. Generation stops on a fault; there is no
   fallback to another generator.
3. Blocks are whitened with Keccak-1600, and no more bits come out than the entropy measured.
4. Generators redraw out-of-range values, so there is no modulo bias.

Differences from upstream:

- Warm-up gives up after a fixed number of blocks instead of possibly looping forever.
- The USB latency timer is set to 1 ms (2 ms if refused).
- Blocks slower than 5 ms are rejected, as on Linux. Upstream's Windows driver has that check disabled. If a
  PC mostly can't meet 5 ms, the app raises the limit to 40 ms and shows that it did.
- The first block after a pause is discarded.

Primes above 512 bits are found by searching upwards from a random start, as OpenSSL does. All primes are
probable primes that pass 40 Miller–Rabin rounds.

This is a hobby project that has had no independent security review.

## Development

```
dotnet test tests/InfNoise.Tests
```

`tests/reference` holds the C program that produced the upstream reference values. Set `INFNOISE_SCREENSHOTS`
to a folder to have the tests save a picture of each tab.

## Licence

This project's own code is under the [MIT licence](LICENSE). The components it includes keep their own
licences, among them the LGPL 3.0 MP3 encoder. They are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
