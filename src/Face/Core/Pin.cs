using System.Security.Cryptography;

namespace Face;

/// <summary>The PIN, stored as a slow salted hash (PBKDF2). Wrong guesses make you wait longer and longer, also after a restart.</summary>
sealed class Pin
{
    public const int MinLength = 4, MaxLength = 12, Free = 5;
    public byte[] Salt { get; set; } = [];
    public byte[] Hash { get; set; } = [];
    public int Rounds { get; set; }
    public int Wrong { get; set; }
    public DateTime WaitUntil { get; set; }            // UTC

    public static string? Problem(string pin) =>
        pin.Length < MinLength ? $"Use at least {MinLength} digits." :
        pin.Length > MaxLength || !pin.All(char.IsAsciiDigit) ? "Use digits only." :
        pin.Distinct().Count() == 1 || "01234567890".Contains(pin) || "09876543210".Contains(pin) ? "That one is too easy to guess." : null;

    public static Pin Create(string pin, int rounds = 600_000)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return new Pin { Salt = salt, Rounds = rounds, Hash = Slow(pin, salt, rounds) };
    }

    public TimeSpan Wait(DateTime utc) => WaitUntil > utc ? WaitUntil - utc : TimeSpan.Zero;

    /// <summary>The caller must save afterwards, so the count of wrong tries survives a restart.</summary>
    public bool Try(string pin, DateTime utc)
    {
        if (Hash.Length == 0 || Wait(utc) > TimeSpan.Zero) return false;
        if (CryptographicOperations.FixedTimeEquals(Slow(pin, Salt, Rounds), Hash)) { Wrong = 0; WaitUntil = default; return true; }
        if (++Wrong >= Free) WaitUntil = utc + TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Wrong - Free)));
        return false;
    }

    static byte[] Slow(string pin, byte[] salt, int rounds) => Rfc2898DeriveBytes.Pbkdf2(pin, salt, rounds, HashAlgorithmName.SHA256, 32);
}
