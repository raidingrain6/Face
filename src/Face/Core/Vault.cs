using System.Security.Cryptography;
using System.Text.Json;

namespace Face;

sealed class SavedFace
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Me";
    public DateTime Added { get; set; } = DateTime.Now;
    public List<float[]> Codes { get; set; } = [];     // numbers only, never a picture
}

enum Did { OpenedWithFace, OpenedWithPin, WrongPin, Stranger, Recovered }
sealed record Event(DateTime At, string App, Did What);

sealed class Data
{
    public List<LockedApp> Apps { get; set; } = [];
    public List<SavedFace> Faces { get; set; } = [];
    public Pin? Pin { get; set; }
    public List<Event> Events { get; set; } = [];
    public int LockAfterMinutes { get; set; } = 5;      // -1: only when the app is closed
    public bool Strict { get; set; }
    public bool ComeBack { get; set; } = true;          // restart if someone force-closes Face
    public string? CameraId { get; set; }
}

/// <summary>Everything Face remembers, in one file that only your Windows account can decrypt.</summary>
sealed class Vault
{
    readonly string _file;
    readonly Lock _one = new();
    public string Folder { get; }
    public Data Data { get; private set; } = new();
    public event Action? Changed;

    public Vault(string folder)
    {
        Folder = folder; Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "face.dat");
        if (!File.Exists(_file)) return;
        try { Data = JsonSerializer.Deserialize<Data>(ProtectedData.Unprotect(File.ReadAllBytes(_file), Extra, DataProtectionScope.CurrentUser)) ?? new(); }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            Log.Write("the settings file could not be read, starting fresh", e);
            File.Move(_file, _file + ".broken", true);
        }
    }

    static readonly byte[] Extra = "raidingrain6/Face"u8.ToArray();
    public bool Ready => Data.Pin != null;

    public void Save()
    {
        lock (_one)
        {
            var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(Data), Extra, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_file + ".new", bytes);           // write next to it, then swap: a power cut can't leave half a file
            File.Move(_file + ".new", _file, true);
        }
        Changed?.Invoke();
    }

    public bool TryPin(string pin)
    {
        if (Data.Pin == null) return false;
        bool ok = Data.Pin.Try(pin, DateTime.UtcNow);
        Save(); return ok;
    }

    public void Note(string app, Did what)
    {
        var last = Data.Events.Count > 0 ? Data.Events[0] : null;
        if (what == Did.Stranger && last?.What == what && last.App == app && DateTime.Now - last.At < TimeSpan.FromMinutes(1)) return;
        Data.Events.Insert(0, new Event(DateTime.Now, app, what));
        if (Data.Events.Count > 300) Data.Events.RemoveRange(300, Data.Events.Count - 300);
        Save();
    }

    public IReadOnlyCollection<float[]> FaceCodes => [.. Data.Faces.SelectMany(f => f.Codes)];
}
