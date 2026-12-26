using System;
using System.IO;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> Packs whole numbers that are mostly small into few bytes: an arithmetic coder that learns, for every kind of yes or no it writes, how likely the yes is.
/// Movement leaves rows of small numbers with now and then a larger one, and a few hundred of them is all there is to learn from, so each likelihood
/// moves fast at first and settles after a while. </summary>
internal sealed class NumberPacker
{
    /// <summary> The likelihoods of one kind of number: how many bits it takes, given how large the ones before it were, then its first bit and its sign. </summary>
    internal sealed class Model
    {
        public const int Sizes = 24, Before = 10;
        public readonly Chance[] Size = new Chance[Sizes * Before];
        public readonly Chance[] Top = new Chance[Sizes * 4];
        public readonly Chance[] Sign = new Chance[3];

        public Model()
        {
            Array.Fill(Size, Chance.Even);
            Array.Fill(Top, Chance.Even);
            Array.Fill(Sign, Chance.Even);
        }

        /// <summary> How large the last two numbers were, the last counting double, as a step from 0 to 9. </summary>
        public static int After(int last, int beforeLast)
        {
            var large = 2 * (long)Math.Abs((long)last) + Math.Abs((long)beforeLast);
            return Math.Min(large == 0 ? 0 : BitOperations.Log2((ulong)large) + 1, Before - 1);
        }

        public static int SignAfter(int last) => last == 0 ? 0 : last > 0 ? 1 : 2;
    }

    /// <summary> How likely a no is, of 65536, and how often it was asked. </summary>
    internal struct Chance
    {
        public ushort No;
        public byte Asked;

        public static Chance Even => new() { No = 32768 };

        public void Learn(bool yes)
        {
            // The first answers count for much: 1/2, 1/3, 1/4 and so on, down to 1 in 40.
            var part = Asked + 2;
            if (Asked < 38)
                Asked++;
            var to = yes ? 512 : 65024;
            No = (ushort)(No + (to - No) / part);
        }
    }

    private readonly MemoryStream output = new();
    private ulong low;
    private uint range = uint.MaxValue;
    private byte held;
    private long holding = 1;

    public void Bit(ref Chance chance, bool yes)
    {
        var no = (range >> 16) * chance.No;
        if (yes)
        {
            low += no;
            range -= no;
        }
        else
        {
            range = no;
        }

        chance.Learn(yes);
        while (range < 1u << 24)
        {
            range <<= 8;
            Shift();
        }
    }

    /// <summary> Bits as they are, for numbers nothing is known about; at most 32. </summary>
    public void Plain(uint value, int bits)
    {
        for (var i = bits - 1; i >= 0; i--)
        {
            range >>= 1;
            if ((value >> i & 1) != 0)
                low += range;
            while (range < 1u << 24)
            {
                range <<= 8;
                Shift();
            }
        }
    }

    public void Number(Model model, int value, int last, int beforeLast)
    {
        var size = value == 0 ? 0 : BitOperations.Log2((uint)Math.Abs((long)value)) + 1;
        if (size >= Model.Sizes)
            throw new ArgumentOutOfRangeException(nameof(value));

        var at = Model.After(last, beforeLast) * Model.Sizes;
        for (var i = 0; i < size; i++)
            Bit(ref model.Size[at + i], true);
        if (size < Model.Sizes - 1)
            Bit(ref model.Size[at + size], false);
        if (size == 0)
            return;

        Bit(ref model.Sign[Model.SignAfter(last)], value < 0);
        var rest = (uint)Math.Abs(value);
        var kind = 0;
        for (var i = size - 2; i >= 0; i--)
        {
            var bit = (rest >> i & 1) != 0;
            // The first two bits after the top one lean one way, the others do not.
            if (size - 2 - i < 2)
            {
                Bit(ref model.Top[size * 4 + kind], bit);
                kind = size - 2 - i == 0 ? bit ? 2 : 1 : kind;
            }
            else
            {
                Plain(bit ? 1u : 0u, 1);
            }
        }
    }

    /// <summary> The likelihoods for rows of numbers that follow each other, one for each way to guess the next. </summary>
    public static Model[] RowModels() => [new(), new(), new()];

    /// <summary> One row out of several that lie woven together (every <paramref name="each"/>th number from <paramref name="from"/> on), as what is left after a guess:
    /// nothing guessed, the same as the last, or going on as the last two went. Whichever leaves least is taken for the row. </summary>
    public void Row(Model[] models, ReadOnlySpan<int> numbers, int from, int each, int count)
    {
        var (way, least) = (0, double.MaxValue);
        for (var w = 0; w < 3; w++)
        {
            var (one, two) = (0, 0);
            var bits = 0d;
            for (var i = 0; i < count; i++)
            {
                var number = numbers[i * each + from];
                bits += Math.Log2(1 + Math.Abs((double)number - Guess(w, i, one, two)));
                (two, one) = (one, number);
            }

            if (bits < least)
                (way, least) = (w, bits);
        }

        Plain((uint)way, 2);
        var (last, before, left, leftBefore) = (0, 0, 0, 0);
        for (var i = 0; i < count; i++)
        {
            var number = numbers[i * each + from];
            var rest = number - Guess(way, i, last, before);
            Number(models[way], rest, left, leftBefore);
            (before, last, leftBefore, left) = (last, number, left, rest);
        }
    }

    public static int Guess(int way, int i, int last, int before) => way == 0 || i == 0 ? 0 : way == 1 || i == 1 ? last : 2 * last - before;

    public byte[] Done()
    {
        // As few bytes as still say where in the last range the number is: any will do, so the one with most zeros at its end, which need not be written.
        for (var bits = 32; bits > 0; bits--)
        {
            var mask = (1UL << bits) - 1;
            var round = low + mask & ~mask;
            if (round < low + range)
            {
                low = round;
                break;
            }
        }

        for (var i = 0; i < 5; i++)
            Shift();
        var bytes = output.ToArray();
        // The first byte is always 0, and zeros past the end are what a reader takes them for.
        var end = bytes.Length;
        while (end > 1 && bytes[end - 1] == 0)
            end--;
        return bytes[1..end];
    }

    private void Shift()
    {
        if (low < 0xFF000000UL || low > uint.MaxValue)
        {
            var carry = (byte)(low >> 32);
            for (; holding > 0; holding--)
            {
                output.WriteByte((byte)(held + carry));
                held = 0xFF;
            }

            held = (byte)(low >> 24);
        }

        holding++;
        low = (low & 0x00FFFFFF) << 8;
    }
}

/// <summary> Reads what <see cref="NumberPacker"/> packed, asked for in the same order. Past the end there are only zeros; who reads on far past it is reading
/// something that was never packed, and gets an <see cref="InvalidDataException"/>. </summary>
internal ref struct NumberUnpacker
{
    private readonly ReadOnlySpan<byte> bytes;
    private int at;
    private uint range, code;

    public NumberUnpacker(ReadOnlySpan<byte> bytes)
    {
        this.bytes = bytes;
        range = uint.MaxValue;
        for (var i = 0; i < 4; i++)
            code = code << 8 | Next();
    }

    private uint Next()
    {
        if (at > bytes.Length + 8)
            throw new InvalidDataException("the movement ends too early");
        var next = at < bytes.Length ? bytes[at] : 0u;
        at++;
        return next;
    }

    private void Fill()
    {
        while (range < 1u << 24)
        {
            range <<= 8;
            code = code << 8 | Next();
        }
    }

    public bool Bit(ref NumberPacker.Chance chance)
    {
        var no = (range >> 16) * chance.No;
        var yes = code >= no;
        if (yes)
        {
            code -= no;
            range -= no;
        }
        else
        {
            range = no;
        }

        chance.Learn(yes);
        Fill();
        return yes;
    }

    public uint Plain(int bits)
    {
        var value = 0u;
        for (var i = 0; i < bits; i++)
        {
            range >>= 1;
            var yes = code >= range;
            if (yes)
                code -= range;
            value = value << 1 | (yes ? 1u : 0u);
            Fill();
        }

        return value;
    }

    public int Number(NumberPacker.Model model, int last, int beforeLast)
    {
        var at = NumberPacker.Model.After(last, beforeLast) * NumberPacker.Model.Sizes;
        var size = 0;
        while (size < NumberPacker.Model.Sizes - 1 && Bit(ref model.Size[at + size]))
            size++;
        if (size == 0)
            return 0;

        var negative = Bit(ref model.Sign[NumberPacker.Model.SignAfter(last)]);
        var value = 1;
        var kind = 0;
        for (var i = size - 2; i >= 0; i--)
        {
            bool bit;
            if (size - 2 - i < 2)
            {
                bit = Bit(ref model.Top[size * 4 + kind]);
                kind = size - 2 - i == 0 ? bit ? 2 : 1 : kind;
            }
            else
            {
                bit = Plain(1) != 0;
            }

            value = value << 1 | (bit ? 1 : 0);
        }

        return negative ? -value : value;
    }

    public void Row(NumberPacker.Model[] models, Span<int> numbers, int from, int each, int count)
    {
        var way = (int)Plain(2);
        if (way > 2)
            throw new InvalidDataException("a row of numbers of no known kind");
        var (last, before, left, leftBefore) = (0, 0, 0, 0);
        for (var i = 0; i < count; i++)
        {
            var rest = Number(models[way], left, leftBefore);
            // Bounded, so that nothing made up can run over into the other sign.
            var number = Math.Clamp(rest + NumberPacker.Guess(way, i, last, before), -(1 << 24), 1 << 24);
            numbers[i * each + from] = number;
            (before, last, leftBefore, left) = (last, number, left, rest);
        }
    }
}
