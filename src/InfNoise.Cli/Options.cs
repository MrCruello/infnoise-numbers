using System.Globalization;
using System.Numerics;
using InfNoise.Core.Generators;

namespace InfNoise.Cli;

/// <summary>Parses "--name value" and "--flag" arguments, and reports any that no command used.</summary>
internal sealed class Options
{
    private static readonly HashSet<string> Flags = ["demo", "unique", "sort", "jokers", "avoid-lookalikes", "any-mix", "no-lower", "no-upper",
        "no-digits", "no-symbols", "integer", "hex", "fast", "stereo", "booklet", "single", "no-work-rows", "no-reference", "reply-pair", "one-sided", "help"];
    private readonly Dictionary<string, string> _values = [];
    private readonly HashSet<string> _used = [];

    public Options(IEnumerable<string> args)
    {
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            if (!e.Current.StartsWith("--")) throw new SettingException($"Unexpected argument \"{e.Current}\".");
            string name = e.Current[2..], value = "";
            int eq = name.IndexOf('=');
            if (eq >= 0) (name, value) = (name[..eq], name[(eq + 1)..]);
            else if (!Flags.Contains(name)) value = e.MoveNext() ? e.Current : throw new SettingException($"--{name} needs a value.");
            if (!_values.TryAdd(name, value)) throw new SettingException($"--{name} was given twice.");
        }
    }

    public bool Flag(string name) { _used.Add(name); return _values.ContainsKey(name); }
    public string? Text(string name) { _used.Add(name); return _values.GetValueOrDefault(name); }
    public string Text(string name, string fallback) => Text(name) ?? fallback;

    public int Int(string name, int fallback) => Parse(name, fallback, s => int.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), "a whole number");
    public BigInteger Big(string name, BigInteger fallback) => Parse(name, fallback, s => BigInteger.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), "a whole number");
    public decimal Decimal(string name, decimal fallback) => Parse(name, fallback, s => decimal.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture), "a number such as 1.5");
    public double Double(string name, double fallback) => Parse(name, fallback, s => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture), "a number such as 1.5");
    public TimeSpan Time(string name) => Parse(name, null, s => (TimeSpan?)TimeSpan.ParseExact(s, [@"h\:m\:s", @"h\:m\:s\.FFF", @"hh\:mm\:ss"], CultureInfo.InvariantCulture), "a time as h:m:s, such as 00:01:30")
        ?? throw new SettingException($"--{name} is required, as h:m:s.");

    public T Choice<T>(string name, T fallback) where T : struct, Enum
    {
        if (Text(name) is not string s) return fallback;
        string? match = Enum.GetNames<T>().FirstOrDefault(n => n.Equals(s, StringComparison.OrdinalIgnoreCase));
        return match is null ? throw new SettingException($"--{name} must be one of: {string.Join(", ", Enum.GetNames<T>()).ToLowerInvariant()}.") : Enum.Parse<T>(match);
    }

    private T Parse<T>(string name, T fallback, Func<string, T> parse, string expected)
    {
        if (Text(name) is not string s) return fallback;
        try { return parse(s); }
        catch (Exception e) when (e is FormatException or OverflowException) { throw new SettingException($"--{name} must be {expected}."); }
    }

    public void RejectUnused()
    {
        if (_values.Keys.FirstOrDefault(k => !_used.Contains(k)) is string extra) throw new SettingException($"--{extra} is not an option of this command.");
    }
}
