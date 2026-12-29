namespace InfNoise.Core.Entropy;

/// <summary>
/// Port of upstream healthcheck.c. Learns how predictable each bit is from the previous
/// 14 bits, and compares the measured entropy with the log2(K) the circuit should give.
/// </summary>
public sealed class HealthCheck
{
    public const double Accuracy = 1.03;
    public const int PredictionBits = 14;
    public const double DesignK = 1.84;
    public const uint MinData = 80000;
    public const uint MaxSequence = 20;
    private const uint MaxCount = 1u << 14;
    private const uint Mask = (1u << PredictionBits) - 1;

    private readonly uint[] _onesEven = new uint[1 << PredictionBits], _zerosEven = new uint[1 << PredictionBits];
    private readonly uint[] _onesOdd = new uint[1 << PredictionBits], _zerosOdd = new uint[1 << PredictionBits];
    private uint _prevBits, _bitsSampled, _bitsOfEntropy, _seqZeros, _seqOnes, _totalOnes, _totalZeros, _evenMisfires, _oddMisfires;
    private double _probability = 1.0;
    private bool _prevBit, _prevEven, _prevOdd;

    public double ExpectedEntropyPerBit { get; } = Math.Log(DesignK) / Math.Log(2.0);
    public ulong TotalBits { get; private set; }

    /// <summary>Bits of entropy measured since <see cref="ClearEntropyLevel"/>.</summary>
    public uint EntropyLevel { get; private set; }

    internal (uint Entropy, uint Sampled) Counters => (_bitsOfEntropy, _bitsSampled);
    public double EntropyPerBit => _bitsSampled == 0 ? 0 : (double)_bitsOfEntropy / _bitsSampled;
    public double EstimatedK => Math.Pow(2.0, EntropyPerBit);
    public double OnesFraction => _totalOnes + _totalZeros == 0 ? 0 : (double)_totalOnes / (_totalOnes + _totalZeros);
    public double EvenMisfireRate => _bitsSampled == 0 ? 0 : (double)_evenMisfires / _bitsSampled;
    public double OddMisfireRate => _bitsSampled == 0 ? 0 : (double)_oddMisfires / _bitsSampled;

    public bool OkToUseData =>
        TotalBits >= MinData
        && EntropyPerBit * Accuracy >= ExpectedEntropyPerBit
        && EntropyPerBit / Accuracy <= ExpectedEntropyPerBit;

    public void ClearEntropyLevel() => EntropyLevel = 0;

    public bool EntropyOnTarget(uint entropy, uint numBits) =>
        (uint)(numBits * ExpectedEntropyPerBit) < entropy * Accuracy;

    /// <summary>Feeds one bit. Returns false if more than 20 equal bits arrive in a row.</summary>
    public bool AddBit(bool evenBit, bool oddBit, bool even)
    {
        bool bit;
        if (even)
        {
            bit = evenBit;
            if (evenBit != _prevEven) _evenMisfires++;
        }
        else
        {
            bit = oddBit;
            if (oddBit != _prevOdd) _oddMisfires++;
        }
        _prevEven = evenBit;
        _prevOdd = oddBit;
        TotalBits++;
        _prevBits = (_prevBits << 1) & Mask;
        if (_prevBit) _prevBits |= 1;
        _prevBit = bit;

        if (_bitsSampled > 100)
        {
            if (bit)
            {
                _totalOnes++;
                _seqZeros = 0;
                if (++_seqOnes > MaxSequence) { _seqOnes = 0; return false; }
            }
            else
            {
                _totalZeros++;
                _seqOnes = 0;
                if (++_seqZeros > MaxSequence) { _seqZeros = 0; return false; }
            }
        }

        uint[] onesTable = even ? _onesEven : _onesOdd, zerosTable = even ? _zerosEven : _zerosOdd;
        uint ones = onesTable[_prevBits], zeros = zerosTable[_prevBits], total = ones + zeros;
        uint seen = bit ? ones : zeros;
        if (seen != 0) _probability *= (double)seen / total;
        while (_probability <= 0.5)
        {
            _probability *= 2.0;
            _bitsOfEntropy++;
            if (OkToUseData) EntropyLevel++;
        }
        _bitsSampled++;
        if (++(bit ? onesTable : zerosTable)[_prevBits] == MaxCount) ScaleTables();

        if (_bitsSampled == MinData)
        {
            _bitsOfEntropy >>= 1;
            _bitsSampled >>= 1;
            _evenMisfires >>= 1;
            _oddMisfires >>= 1;
        }
        if (Math.Max(_totalZeros, _totalOnes) == MinData)
        {
            _totalZeros >>= 1;
            _totalOnes >>= 1;
        }
        return true;
    }

    private void ScaleTables()
    {
        for (int i = 0; i <= Mask; i++)
        {
            _onesEven[i] >>= 1; _zerosEven[i] >>= 1;
            _onesOdd[i] >>= 1; _zerosOdd[i] >>= 1;
        }
    }
}
