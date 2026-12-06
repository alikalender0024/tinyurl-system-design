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

        Span<char> buffer = stackalloc char[MaxBase62Length];
        int index = MaxBase62Length;

        while (id > 0)
        {
            buffer[--index] = Alphabet[(int)(id % Base)];
            id /= Base;
        }

        return new string(buffer[index..]);
    }

    public static bool TryDecode(ReadOnlySpan<char> code, out long id)
    {
        id = 0;

        if (code.IsEmpty || code.Length > MaxBase62Length)
            return false;

        long result = 0;
        foreach (char c in code)
        {
            int charValue = Alphabet.IndexOf(c);
            if (charValue == -1)
                return false;

            // Taşma (Overflow) kontrolü: (result * 62) + charValue > long.MaxValue ise false dön
            if (result > (long.MaxValue - charValue) / Base)
                return false;

            result = (result * Base) + charValue;
        }

        id = result;
        return true;
    }

    public static long Decode(ReadOnlySpan<char> code)
    {
        if (!TryDecode(code, out long id))
            throw new ArgumentException("Geçersiz veya taşma sınırını aşan Base62 kodu.", nameof(code));

        return id;
    }
}