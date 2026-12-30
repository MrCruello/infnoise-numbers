using System.Globalization;
using System.Numerics;
using System.Text;
using InfNoise.Core;
using InfNoise.Core.Audio;
using InfNoise.Core.Device;
using InfNoise.Core.Entropy;
using InfNoise.Core.Generators;
using InfNoise.Core.Otp;

namespace InfNoise.Cli;

internal static class Program
{
    private const string Help = """
        infnoise-cli: random numbers from an Infinite Noise TRNG stick

        Usage: infnoise-cli <command> [options]

          int       --min 1 --max 100 [--unique] [--sort]
          decimal   --min 0 --max 1 --places 6
                    --shape normal --mean 0 --sd 1  |  --shape exponential --rate 1
          dice      --roll 3d6+2
          coin
          cards     --deal 5 [--jokers]
          lottery   --game 649|euromillions|eurojackpot|powerball|megamillions|loto-fr
                    or --pick 6 --pool 49 [--bonus 1 --bonus-pool 10]
          bytes     --length 32 --encoding hex|base64|binary   (with --out x.bin: raw bytes)
          password  --length 20 [--no-lower] [--no-upper] [--no-digits] [--no-symbols]
                    [--avoid-lookalikes] [--any-mix]
          pin       --length 6
          uuid
          prime     --bits 256 [--integer] [--hex]
          noise     --length 00:01:00 --out noise.wav|.flac|.mp3 [--rate 44100] [--stereo]
                    [--volume 50] [--shape uniform|gaussian] [--kbps 192] [--fast]
          otp       --out pad.pdf|pad.txt [--pages 50] [--charset letters|digits|hex]
                    [--groups 5] [--lines 10] [--paper a4|letter] [--booklet|--single]
                    [--reply-pair] [--one-sided] [--no-work-rows] [--no-reference]
          devices   List connected sticks
          selftest  Check the stick, timing and output

        Options for every generator:
          --count N              How many results (not for noise, otp)
          --format text|csv|json
          --out FILE             Write to a file instead of the screen
          --serial S             Choose a stick by serial number, or by position: "#0"
          --demo                 Simulated data, clearly marked. Not random enough for real use.

        otp always writes two matching copies, -OUT (sender) and -IN (receiver).
        noise --fast stretches the stick's entropy: quicker, but not true random.
        """;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h" or "/?" || args.Contains("--help"))
        {
            Console.WriteLine(Help);
            return args.Length == 0 ? 2 : 0;
        }
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            return Run(args[0], new Options(args.Skip(1)), cancel.Token);
        }
        catch (SettingException e) { Console.Error.WriteLine("Error: " + e.Message); return 2; }
        catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
        catch (Exception e) when (e is NoiseException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Error: " + e.Message);
            return 1;
        }
    }

    private static int Run(string command, Options o, CancellationToken ct)
    {
        bool demo = o.Flag("demo");
        string? serial = o.Text("serial"), path = o.Text("out");

        // Options are read, and unknown ones refused, before the stick is opened.
        NoiseSession Open()
        {
            o.RejectUnused();
            if (demo) Console.Error.WriteLine("WARNING: " + ResultWriter.DemoNote + ".");
            var session = demo ? NoiseSession.OpenDemo() : NoiseSession.OpenStick(serial, ct: ct);
            if (session.TimingRelaxed) Console.Error.WriteLine("Note: USB transfers on this PC exceed 5 ms, so the time limit was relaxed. The health check still applies.");
            return session;
        }

        switch (command)
        {
            case "devices":
                o.RejectUnused();
                var sticks = UsbStick.List(new NativeD2xx());
                if (sticks.Count == 0) throw new NoiseException("No Infinite Noise stick was found.");
                foreach (var stick in sticks) Console.WriteLine(stick);
                return 0;

            case "selftest":
            {
                using var session = Open();
                var result = SelfTest.Run(session, new Report<string>(Console.Error.WriteLine), ct);
                Console.Write(result.Report);
                if (path is not null) File.WriteAllText(path, result.Report);
                return result.Passed ? 0 : 1;
            }

            case "noise":
            {
                if (path is null) throw new SettingException("--out is required, ending in .wav, .flac or .mp3.");
                var kind = Path.GetExtension(path).ToLowerInvariant() switch { ".mp3" => NoiseFormat.Mp3, ".flac" => NoiseFormat.Flac, ".wav" => NoiseFormat.Wav, _ => throw new SettingException("--out must end in .wav, .flac or .mp3.") };
                var settings = new NoiseSettings(o.Time("length"), o.Int("rate", 44100), o.Flag("stereo") ? 2 : 1, o.Double("volume", 50) / 100,
                    o.Choice("shape", NoiseShape.Uniform), kind, kind == NoiseFormat.Mp3 ? o.Int("kbps", 192) : 192);
                bool fast = o.Flag("fast");
                settings.Validate();
                using var session = Open();
                path = ResultWriter.OutputPath(path, demo);
                if (!fast && !demo) Console.Error.WriteLine($"Estimated time: {WhiteNoise.Estimate(settings, session.EntropyBitsPerSecond):h\\:mm\\:ss}. Press Ctrl+C to cancel.");
                if (fast) Console.Error.WriteLine("Fast mode: hardware-seeded, not true random.");
                WhiteNoise.Write(fast ? session.Fast : session.True, settings, path, Percent(), ct);
                Console.Error.WriteLine();
                Console.WriteLine(path);
                return 0;
            }

            case "otp":
            {
                if (path is null) throw new SettingException("--out is required, ending in .pdf or .txt.");
                bool single = o.Flag("single");
                if (o.Flag("booklet") && single) throw new SettingException("Choose --booklet or --single, not both.");
                var settings = new PadSettings(o.Int("pages", 50), o.Choice("charset", PadCharset.Letters), o.Int("groups", 5), o.Int("lines", 10),
                    o.Choice("paper", PadPaper.A4), !single, !o.Flag("no-work-rows"), !o.Flag("no-reference"), o.Flag("reply-pair"), o.Flag("one-sided"));
                if (o.Int("copies", 2) != 2) throw new SettingException("A pad always has two copies: one for each person.");
                settings.Validate();
                using var session = Open();
                foreach (string file in PadFiles.Write(session.True, settings, path, null, ct)) Console.WriteLine(file);
                Console.Error.WriteLine("Keep these files secret. Synced folders, backups and printer memory can keep copies, and deleting a file from an SSD may not erase it.");
                return 0;
            }
        }

        int count = o.Int("count", 1);
        var format = o.Choice("format", TextFormat.Text);
        Func<RandomReader, List<string>> generate = Generator(command, o, count);
        bool raw = command == "bytes" && path is not null && Path.GetExtension(path).Equals(".bin", StringComparison.OrdinalIgnoreCase);
        int rawLength = raw ? o.Int("length", 32) : 0;
        using (var session = Open())
        {
            var reader = new RandomReader(session.True, ct);
            if (path is not null) path = ResultWriter.OutputPath(path, demo);
            if (raw)
            {
                if (count < 1 || rawLength < 1 || (long)rawLength * count > 1 << 30) throw new SettingException("Raw output must be between 1 byte and 1 GB.");
                using var file = File.Create(path!);
                var block = new byte[4096];
                for (long left = (long)rawLength * count; left > 0; left -= block.Length)
                {
                    var part = block.AsSpan(0, (int)Math.Min(left, block.Length));
                    reader.Fill(part);
                    file.Write(part);
                }
                Console.WriteLine(path);
                return 0;
            }
            string text = ResultWriter.Format(generate(reader), format, demo);
            if (path is null) Console.Write(text);
            else { File.WriteAllText(path, text, new UTF8Encoding(false)); Console.WriteLine(path); }
        }
        return 0;
    }

    private static Func<RandomReader, List<string>> Generator(string command, Options o, int count)
    {
        switch (command)
        {
            case "int":
            {
                BigInteger min = o.Big("min", 1), max = o.Big("max", 100);
                bool unique = o.Flag("unique"), sort = o.Flag("sort");
                return r => [.. Numbers.Integers(r, min, max, count, unique, sort).Select(v => v.ToString(CultureInfo.InvariantCulture))];
            }
            case "decimal":
            {
                int places = o.Int("places", 6);
                switch (o.Text("shape", "uniform").ToLowerInvariant())
                {
                    case "uniform": { decimal min = o.Decimal("min", 0), max = o.Decimal("max", 1); return r => Numbers.Decimals(r, min, max, places, count); }
                    case "normal": { double mean = o.Double("mean", 0), sd = o.Double("sd", 1); return r => Numbers.Normal(r, mean, sd, places, count); }
                    case "exponential": { double rate = o.Double("rate", 1); return r => Numbers.Exponential(r, rate, places, count); }
                    default: throw new SettingException("--shape must be uniform, normal or exponential.");
                }
            }
            case "dice": { string roll = o.Text("roll", "d6"); return r => Games.Dice(r, roll, count); }
            case "coin": return r => Games.Coins(r, count);
            case "cards": { int deal = o.Int("deal", 5); bool jokers = o.Flag("jokers"); return r => Games.Cards(r, deal, jokers, count); }
            case "lottery":
            {
                Lottery game;
                if (o.Text("game") is string id)
                    game = Lottery.Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                        ?? throw new SettingException($"--game must be one of: {string.Join(", ", Lottery.Presets.Select(p => p.Id))}.");
                else game = new("custom", "Custom", o.Int("pick", 6), o.Int("pool", 49), o.Int("bonus", 0), o.Int("bonus-pool", 10));
                return r => Games.Draw(r, game, count);
            }
            case "bytes": { int length = o.Int("length", 32); var encoding = o.Choice("encoding", ByteFormat.Hex); return r => Keys.Bytes(r, length, encoding, count); }
            case "password":
            {
                var rules = new PasswordRules(o.Int("length", 20), !o.Flag("no-lower"), !o.Flag("no-upper"), !o.Flag("no-digits"), !o.Flag("no-symbols"),
                    o.Flag("avoid-lookalikes"), !o.Flag("any-mix"));
                return r => Keys.Passwords(r, rules, count);
            }
            case "pin": { int length = o.Int("length", 6); return r => Keys.Pins(r, length, count); }
            case "uuid": return r => Keys.Uuids(r, count);
            case "prime":
            {
                int bits = o.Int("bits", 256);
                bool integer = o.Flag("integer"), hex = o.Flag("hex");
                Numbers.CheckCount(count);
                return r => [.. Enumerable.Range(0, count).Select(_ => integer ? Primes.Integer(r, bits) : Primes.Prime(r, bits))
                    .Select(v => hex ? v.ToString("x", CultureInfo.InvariantCulture).TrimStart('0') : v.ToString(CultureInfo.InvariantCulture))];
            }
            default: throw new SettingException($"Unknown command \"{command}\". Run infnoise-cli --help.");
        }
    }

    private static Report<double> Percent()
    {
        int last = -1;
        return new Report<double>(p =>
        {
            int now = (int)(p * 100);
            if (now != last) Console.Error.Write($"\r{last = now}%");
        });
    }

    private sealed class Report<T>(Action<T> action) : IProgress<T> { void IProgress<T>.Report(T value) => action(value); }
}
