using System.Globalization;
using Avalonia.Controls;
using InfNoise.Core.Generators;

namespace InfNoise.App;

public sealed class IntegersPage : ListPage
{
    private readonly TextBox _min = Ui.Text("Min", "1"), _max = Ui.Text("Max", "100");
    private readonly CheckBox _unique = Ui.Check("Unique", "No repeats"), _sort = Ui.Check("Sort", "Sort results");

    public IntegersPage(Engine engine) : base(engine) => Layout("Integers", Ui.Column(12,
        Ui.Row(Ui.Field("Minimum", _min), Ui.Field("Maximum", _max)), Ui.Field("How many", Count), _unique, _sort,
        Ui.Note("Both ends are included. Numbers can be of any size, up to 4096 bits.")));

    protected override Func<RandomReader, List<string>> Prepare()
    {
        var (min, max, count, unique, sort) = (_min.Big("Minimum"), _max.Big("Maximum"), Count.Int("How many"), _unique.On(), _sort.On());
        return r => [.. Numbers.Integers(r, min, max, count, unique, sort).Select(v => v.ToString(CultureInfo.InvariantCulture))];
    }
}

public sealed class DecimalsPage : ListPage
{
    private readonly ComboBox _shape = Ui.Choice("Shape", ["Uniform", "Normal (bell curve)", "Exponential"]);
    private readonly TextBox _min = Ui.Text("Min", "0"), _max = Ui.Text("Max", "1"), _mean = Ui.Text("Mean", "0"), _sd = Ui.Text("Sd", "1"), _rate = Ui.Text("Rate", "1");
    private readonly NumericUpDown _places = Ui.Number("Places", 6, 0, 28);

    public DecimalsPage(Engine engine) : base(engine)
    {
        Control uniform = Ui.Row(Ui.Field("Minimum", _min), Ui.Field("Maximum", _max)), normal = Ui.Row(Ui.Field("Mean", _mean), Ui.Field("Standard deviation", _sd)),
            exponential = Ui.Field("Rate (1 ÷ mean)", _rate);
        uniform.ShowWhen(_shape, 0);
        normal.ShowWhen(_shape, 1);
        exponential.ShowWhen(_shape, 2);
        Layout("Decimals", Ui.Column(12, Ui.Field("Distribution", _shape), uniform, normal, exponential,
            Ui.Field("Decimal places", _places), Ui.Field("How many", Count)));
    }

    protected override Func<RandomReader, List<string>> Prepare()
    {
        int places = _places.Int("Decimal places"), count = Count.Int("How many");
        switch (_shape.SelectedIndex)
        {
            case 0: { var (min, max) = (_min.Decimal("Minimum"), _max.Decimal("Maximum")); return r => Numbers.Decimals(r, min, max, places, count); }
            case 1: { var (mean, sd) = (_mean.Double("Mean"), _sd.Double("Standard deviation")); return r => Numbers.Normal(r, mean, sd, places, count); }
            default: { double rate = _rate.Double("Rate"); return r => Numbers.Exponential(r, rate, places, count); }
        }
    }
}

public sealed class GamesPage : ListPage
{
    private readonly ComboBox _game = Ui.Choice("Game", ["Dice", "Coin flips", "Cards", "Lottery"]),
        _lottery = Ui.Choice("Lottery", [.. Lottery.Presets.Select(p => p.Name), "Custom"]);
    private readonly TextBox _dice = Ui.Text("Dice", "2d6");
    private readonly NumericUpDown _deal = Ui.Number("Deal", 5, 1, 54), _pick = Ui.Number("Pick", 6, 1, 1000), _pool = Ui.Number("Pool", 49, 1, 1000),
        _bonus = Ui.Number("Bonus", 0, 0, 1000), _bonusPool = Ui.Number("BonusPool", 10, 1, 1000);
    private readonly CheckBox _jokers = Ui.Check("Jokers", "Include two jokers");

    public GamesPage(Engine engine) : base(engine)
    {
        Control dice = Ui.Column(8, Ui.Field("Dice, such as d20, 2d6 or 3d6+2", _dice));
        Control cards = Ui.Column(12, Ui.Field("Cards to deal", _deal), _jokers, Ui.Note("A full deck is shuffled for every result."));
        Control custom = Ui.Column(4, Ui.Row(Ui.Field("Numbers to pick", _pick), Ui.Field("From 1 to", _pool)), Ui.Row(Ui.Field("Bonus numbers", _bonus), Ui.Field("From 1 to", _bonusPool)));
        Control lottery = Ui.Column(12, Ui.Field("Game rules", _lottery), custom, Ui.Note("Lotteries change their rules now and then. Check the format, or use Custom."));
        dice.ShowWhen(_game, 0);
        cards.ShowWhen(_game, 2);
        lottery.ShowWhen(_game, 3);
        custom.ShowWhen(_lottery, Lottery.Presets.Length);
        Layout("Games & lottery", Ui.Column(12, Ui.Field("Game", _game), dice, cards, lottery, Ui.Field("How many", Count)));
    }

    protected override Func<RandomReader, List<string>> Prepare()
    {
        int count = Count.Int("How many");
        switch (_game.SelectedIndex)
        {
            case 0: { string dice = _dice.Text ?? ""; return r => Games.Dice(r, dice, count); }
            case 1: return r => Games.Coins(r, count);
            case 2: { var (deal, jokers) = (_deal.Int("Cards to deal"), _jokers.On()); return r => Games.Cards(r, deal, jokers, count); }
            default:
                var game = _lottery.SelectedIndex < Lottery.Presets.Length ? Lottery.Presets[_lottery.SelectedIndex]
                    : new Lottery("custom", "Custom", _pick.Int("Numbers to pick"), _pool.Int("the pool"), _bonus.Int("Bonus numbers"), _bonusPool.Int("the bonus pool"));
                return r => Games.Draw(r, game, count);
        }
    }
}

public sealed class KeysPage : ListPage
{
    private readonly ComboBox _kind = Ui.Choice("Kind", ["Password", "PIN", "Hex bytes", "Base64 bytes", "Binary bytes", "UUID"]);
    private readonly NumericUpDown _length = Ui.Number("Length", 20, 1, 1024), _pin = Ui.Number("PinLength", 6, 1, 64), _bytes = Ui.Number("ByteLength", 32, 1, 1 << 20);
    private readonly CheckBox _lower = Ui.Check("Lower", "Lower case (a–z)", true), _upper = Ui.Check("Upper", "Upper case (A–Z)", true), _digits = Ui.Check("Digits", "Digits (0–9)", true),
        _symbols = Ui.Check("Symbols", "Symbols (!#$…)", true), _lookalikes = Ui.Check("Lookalikes", "Avoid look-alikes (I l 1 O 0)"), _each = Ui.Check("Each", "Include every chosen kind", true);
    private readonly TextBlock _strength = Ui.Note("", "Strength");

    public KeysPage(Engine engine) : base(engine)
    {
        Count.Value = 1;
        Control password = Ui.Column(4, Ui.Field("Length", _length), _lower, _upper, _digits, _symbols, _lookalikes, _each, _strength);
        Control pin = Ui.Field("Digits", _pin), bytes = Ui.Field("Bytes", _bytes);
        password.ShowWhen(_kind, 0);
        pin.ShowWhen(_kind, 1);
        bytes.ShowWhen(_kind, 2, 3, 4);
        void Update() => _strength.Text = $"Strength: {Rules().EntropyBits():F0} bits of entropy";
        foreach (var c in new[] { _lower, _upper, _digits, _symbols, _lookalikes, _each }) c.IsCheckedChanged += (_, _) => Update();
        _length.ValueChanged += (_, _) => Update();
        Update();
        Layout("Keys & passwords", Ui.Column(12, Ui.Field("Kind", _kind), password, pin, bytes, Ui.Field("How many", Count),
            Ui.Note("Nothing here is logged or saved unless you choose Save. Copied text stays on the clipboard.")));
    }

    private PasswordRules Rules() => new((int)(_length.Value ?? 0), _lower.On(), _upper.On(), _digits.On(), _symbols.On(), _lookalikes.On(), _each.On());

    protected override Func<RandomReader, List<string>> Prepare()
    {
        int count = Count.Int("How many");
        switch (_kind.SelectedIndex)
        {
            case 0: { var rules = Rules(); return r => Keys.Passwords(r, rules, count); }
            case 1: { int digits = _pin.Int("Digits"); return r => Keys.Pins(r, digits, count); }
            case 5: return r => Keys.Uuids(r, count);
            default: { var (n, format) = (_bytes.Int("Bytes"), (ByteFormat)(_kind.SelectedIndex - 2)); return r => Keys.Bytes(r, n, format, count); }
        }
    }
}

public sealed class PrimesPage : ListPage
{
    private readonly ComboBox _kind = Ui.Choice("Kind", ["Prime number", "Any integer of that length"]), _base = Ui.Choice("Base", ["Decimal", "Hexadecimal"]);
    private readonly NumericUpDown _bits = Ui.Number("Bits", 256, 1, Primes.MaxBits);

    public PrimesPage(Engine engine) : base(engine)
    {
        Count.Value = 1;
        Layout("Primes & big integers", Ui.Column(12, Ui.Field("Kind", _kind), Ui.Field("Length in bits (8–4096 for primes)", _bits), Ui.Field("Show as", _base), Ui.Field("How many", Count),
            Ui.Note("Primes pass 40 Miller–Rabin rounds. A 4096-bit prime can take from a few seconds to a minute.")));
    }

    protected override Func<RandomReader, List<string>> Prepare()
    {
        var (bits, count, prime, hex) = (_bits.Int("Length"), Count.Int("How many"), _kind.SelectedIndex == 0, _base.SelectedIndex == 1);
        return r => [.. Enumerable.Range(0, count).Select(_ => prime ? Primes.Prime(r, bits) : Primes.Integer(r, bits))
            .Select(v => hex ? v.ToString("x", CultureInfo.InvariantCulture).TrimStart('0') : v.ToString(CultureInfo.InvariantCulture))];
    }
}
