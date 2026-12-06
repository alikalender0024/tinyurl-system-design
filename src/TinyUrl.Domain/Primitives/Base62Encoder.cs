namespace TinyUrl.Domain.Primitives;

public static class Base62Encoder
{
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const int Base = 62;
    private const int MaxBase62Length = 11; // long.MaxValue (2^63 - 1) Base62'de en fazla 11 karakter tutar

    public static string Encode(long id)
    {
        if (id < 0)
            throw new ArgumentOutOfRangeException(nameof(id), "ID değeri negatif olamaz.");

        if (id == 0)
            return Alphabet[0].ToString();

        // Heap üzerinde Stack<char> tahsis etmek (allocation) yerine stack bellekte 11 karakterlik alan ayırıyoruz
        Span<char> buffer = stackalloc char[MaxBase62Length];
        int index = MaxBase62Length;

        while (id > 0)
        {
            buffer[--index] = Alphabet[(int)(id % Base)];
            id /= Base;
        }

        return new string(buffer[index..]);
    }

    public static long Decode(ReadOnlySpan<char> code)
    {
        if (code.IsEmpty)
            throw new ArgumentException("Kısa kod boş olamaz.", nameof(code));

        long id = 0;
        foreach (char c in code)
        {
            int charValue = Alphabet.IndexOf(c);
            if (charValue == -1)
                throw new ArgumentException($"Geçersiz Base62 karakteri: '{c}'", nameof(code));

            checked
            {
                id = (id * Base) + charValue;
            }
        }

        return id;
    }
}