// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;

namespace Quala.Desktop;

// Only appearance and window position belong to a profile. Options and frames are
// immutable, so a separate list is enough to isolate unsaved editor changes.
internal sealed class AppearanceProfiles
{
    sealed record Profile(string Name, OverlayOptions Options);
    readonly List<Profile> profiles;
    public int ActiveIndex { get; private set; }
    public string Active => profiles[ActiveIndex].Name;
    public string[] Names => profiles.Select(p => p.Name).ToArray();
    public bool CanDelete => profiles.Count > 1;
    public OverlayOptions Current
    {
        get => profiles[ActiveIndex].Options;
        set => profiles[ActiveIndex] = profiles[ActiveIndex] with { Options = value };
    }

    AppearanceProfiles(List<Profile> profiles, int index = 0)
    {
        this.profiles = profiles;
        ActiveIndex = index;
    }

    public AppearanceProfiles Copy() => new([.. profiles], ActiveIndex);
    public void Select(int index) => ActiveIndex = index;

    static bool Valid(string name) => name.Length is > 0 and <= 40 && !name.Any(char.IsControl);
    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public string? SetName(string? input, OverlayOptions? createFrom)
    {
        var name = input?.Trim() ?? "";
        if (!Valid(name)) return "Escribe un nombre de 1 a 40 caracteres.";
        int match = profiles.FindIndex(p => Same(p.Name, name));
        if (match >= 0 && (createFrom != null || match != ActiveIndex))
            return "Ya existe un perfil con ese nombre.";
        if (createFrom == null)
            profiles[ActiveIndex] = profiles[ActiveIndex] with { Name = name };
        else
        {
            profiles.Add(new(name, createFrom));
            ActiveIndex = profiles.Count - 1;
        }
        return null;
    }

    public void DeleteActive()
    {
        if (!CanDelete) return;
        profiles.RemoveAt(ActiveIndex);
        ActiveIndex = Math.Min(ActiveIndex, profiles.Count - 1);
    }

    public static AppearanceProfiles Load(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Profiles", out var array)
                && array.ValueKind == JsonValueKind.Array)
            {
                var entries = new List<Profile>();
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in array.EnumerateArray())
                {
                    try
                    {
                        if (item.Deserialize<Profile>() is not { Options: not null } profile) continue;
                        string name = profile.Name?.Trim() ?? "";
                        if (Valid(name) && names.Add(name)) entries.Add(new(name, profile.Options.Normalize()));
                    }
                    catch (JsonException) { } // One damaged entry should not hide the remaining profiles.
                }
                if (entries.Count > 0)
                {
                    var active = root.TryGetProperty(nameof(Active), out var key) && key.ValueKind == JsonValueKind.String
                        ? key.GetString() : null;
                    int index = entries.FindIndex(p => Same(p.Name, active ?? ""));
                    return new(entries, Math.Max(0, index));
                }
            }
            else if (root.Deserialize<OverlayOptions>() is { } legacy)
                return new([new("Predeterminado", legacy.Normalize())]);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new([new("Predeterminado", new())]);
    }

    public bool TrySave(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new { Active, Profiles = profiles }));
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
