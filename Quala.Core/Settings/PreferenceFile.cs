// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Quala.Core;

public enum PreferenceState { Missing, Loaded, RepairedShortcut, Damaged, Unavailable }

// Keep the last persistent choice separate from the effective provider for this
// session. A temporary local fallback must not change what General saves.
public sealed class PreferenceFile
{
    readonly string path;
    readonly ICredentialStore? emailVault;
    public Preferences Saved { get; private set; }
    public PreferenceState State { get; private set; }

    public PreferenceFile(string? path = null, ICredentialStore? emailVault = null)
    {
        this.path = path ?? Path.Combine(Preferences.Folder, "settings.json");
        this.emailVault = emailVault;
        (Saved, State) = Read();
    }

    (Preferences, PreferenceState) Read()
    {
        string json;
        try { json = File.ReadAllText(path); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (new(), PreferenceState.Missing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (new(), PreferenceState.Unavailable);
        }
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root) return (new(), PreferenceState.Damaged);
            var state = PreferenceState.Loaded;
            if (root.TryGetPropertyValue(nameof(Preferences.Key), out var key) &&
                (key is not JsonValue value || !value.TryGetValue<int>(out var n) || n is < 2 or > 11))
            {
                root[nameof(Preferences.Key)] = new Preferences().Key;
                state = PreferenceState.RepairedShortcut;
            }
            if (root.Deserialize<Preferences>() is { Secret: not null, MonthlyLimit: > 0, MyMemoryEmail: not null } saved)
            {
                if (emailVault != null && saved.MyMemoryEmail.Length > 0)
                {
                    var email = emailVault.Unprotect(saved.MyMemoryEmail);
                    if (email.Length == 0) return (new(), PreferenceState.Damaged);
                    saved = saved with { MyMemoryEmail = email };
                }
                return (Enum.IsDefined(saved.Engine) ? saved : saved with { Engine = Engine.Local }, state);
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { }
        return (new(), PreferenceState.Damaged);
    }

    public void Save(Preferences updated)
    {
        // A sharing violation is not a missing file. Never overwrite settings
        // we could not read, even if the directory still allows replacement.
        var (disk, current) = Read();
        if (current == PreferenceState.Unavailable || State == PreferenceState.Unavailable)
            throw new IOException("No se pudieron leer los ajustes.");
        // Do not replace a file restored by the user with defaults from a
        // failed startup. Only tolerate damage to the shortcut itself.
        if (current is PreferenceState.Loaded or PreferenceState.RepairedShortcut)
        {
            var expected = Saved with { OtherAcceptedTerms = disk.OtherAcceptedTerms };
            if (current == PreferenceState.RepairedShortcut) expected = expected with { Key = disk.Key };
            if (State is PreferenceState.Missing or PreferenceState.Damaged || disk != expected ||
                !(disk.OtherAcceptedTerms ?? []).SequenceEqual(Saved.OtherAcceptedTerms ?? []))
                throw new IOException("Los ajustes cambiaron fuera de Quala.");
        }
        if (current == PreferenceState.Missing && State != PreferenceState.Missing)
            throw new IOException("Se eliminó el archivo de ajustes.");
        var serialized = updated;
        if (emailVault != null && updated.MyMemoryEmail.Length > 0)
        {
            string secret;
            try { secret = emailVault.Protect(updated.MyMemoryEmail); }
            catch (System.Security.Cryptography.CryptographicException ex)
            {
                throw new IOException("No se pudo proteger el correo.", ex);
            }
            if (secret.Length == 0) throw new IOException("No se pudo proteger el correo.");
            serialized = updated with { MyMemoryEmail = secret };
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, serialized);
            stream.Flush(flushToDisk: true);
        }
        if (current == PreferenceState.Damaged)
            File.Replace(temporary, path, path + ".damaged-" + Guid.NewGuid().ToString("N"));
        else
            File.Move(temporary, path, overwrite: true);
        Saved = updated;
        State = PreferenceState.Loaded;
    }
}
