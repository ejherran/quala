// SPDX-License-Identifier: GPL-3.0-or-later
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Quala.Core;

// The local translator only uses memory. Cloud translations can outlive the
// session, protected by the user's API key. Neither key nor source text is saved.
internal sealed class TranslationCache
{
    const int Capacity = 1000;
    const int MaxLength = 2048;
    readonly Dictionary<string, string> entries = new();
    readonly Queue<string> order = new();

    internal static string Id(string phrase) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(phrase)));
    public string? Find(string phrase) => entries.GetValueOrDefault(Id(phrase));
    public void Add(string phrase, string text) => Store(Id(phrase), text);
    void Store(string id, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength || !entries.TryAdd(id, text)) return;
        order.Enqueue(id);
        if (order.Count > Capacity) entries.Remove(order.Dequeue());
    }
    public void Clear()
    {
        entries.Clear();
        order.Clear();
    }

    static AesGcm Cipher(string key)
    {
        byte[] secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(key), 32,
                                       info: "Quala/GoogleCloud/v2/en-es/cache/1"u8.ToArray());
        try { return new AesGcm(secret, 16); }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }
    static bool CacheError(Exception e) => e is IOException or UnauthorizedAccessException
        or CryptographicException or JsonException or PlatformNotSupportedException;

    public void Load(string path, string key)
    {
        Clear();
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length is < 28 or > 16_000_000) return;
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 28) return;
            byte[] plain = new byte[data.Length - 28];
            using var cipher = Cipher(key);
            cipher.Decrypt(data.AsSpan(0,12), data.AsSpan(28), data.AsSpan(12,16), plain);
            var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(plain);
            if (saved != null)
                foreach (var (id, text) in saved) Store(id, text);
        }
        catch (Exception e) when (CacheError(e)) { Clear(); }
    }

    public void Save(string path, string key)
    {
        try
        {
            byte[] plain = JsonSerializer.SerializeToUtf8Bytes(order.ToDictionary(id => id, id => entries[id]));
            byte[] data = new byte[plain.Length + 28];
            RandomNumberGenerator.Fill(data.AsSpan(0,12));
            using var cipher = Cipher(key);
            cipher.Encrypt(data.AsSpan(0,12), plain, data.AsSpan(28), data.AsSpan(12,16));
            File.WriteAllBytes(path + ".tmp", data);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception e) when (CacheError(e)) { /* In-memory cache still works. */ }
    }
}
