// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;

namespace Quala.Desktop;

// Publish a profile change only once its file is saved. A drag is the
// exception: retain its position in memory if the file becomes unavailable.
internal sealed class ProfileSession(string path)
{
    public AppearanceProfiles Saved { get; private set; } = AppearanceProfiles.Load(path);

    public bool Save(AppearanceProfiles edited)
    {
        if (!edited.TrySave(path)) return false;
        Saved = edited;
        return true;
    }

    public bool RememberPosition(AppearanceProfiles origin, PixelPoint point)
    {
        if (origin != Saved) return true;
        Saved.Current = Saved.Current with { Position = new(point.X, point.Y) };
        return Saved.TrySave(path);
    }
}
