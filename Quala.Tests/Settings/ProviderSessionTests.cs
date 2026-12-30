// SPDX-License-Identifier: GPL-3.0-or-later
using Quala.Core;
using Xunit;

namespace Quala.Tests;

// These contracts run without creating an Avalonia application or contacting providers.
public sealed class ProviderSessionTests : IDisposable
{
    readonly TestFolder folder = new();
    string PathName => Path.Combine(folder.Path, "settings.json");
    public void Dispose() => folder.Dispose();

    sealed class SessionOnly : ICredentialStore
    {
        public string Protect(string value) => "";
        public string Unprotect(string secret) => "";
    }

    ProviderSession Open() => new(new PreferenceFile(PathName), new SessionOnly(), _ => null);

    static ProviderDraft Google(string key, int daily = 12) => new()
    {
        Selected = Engine.GoogleCloud, Consents = new HashSet<Engine> { Engine.GoogleCloud },
        GoogleKey = key, MonthlyLimit = 100, Email = "",
        Ai = AiTranslation.Engines.ToDictionary(e => e, _ => ("", daily))
    };

    [Fact]
    public void RemovingAnUnreadableTokenDoesNotActivateTheServer()
    {
        new Preferences(Engine: Engine.LmStudio, LmStudio: new(1234, "example", "unreadable", true)).Save(PathName);
        var session = Open();
        Assert.Null(session.Selected);
        Assert.False(session.CanActivate(Engine.LmStudio));
        session.RemoveCredential(Engine.LmStudio);
        Assert.Equal(Engine.Local, session.Target.Mode);
        Assert.Equal(Engine.Local, Preferences.Load(PathName).Engine);
        Assert.Equal("example", session.Current.Server(Engine.LmStudio).Model);
        Assert.True(session.CanActivate(Engine.LmStudio));
    }

    [Fact]
    public void FailedCommitRetainsTheSessionKeyTargetAndDiskChanges()
    {
        var session = Open();
        Assert.Null(session.Save(Google("session-only")));
        var original = session.Target;
        Assert.Equal(Engine.GoogleCloud, original.Mode);
        Assert.DoesNotContain("session-only", File.ReadAllText(PathName));
        var external = Preferences.Load(PathName) with { Key = 11 };
        external.Save(PathName);
        Assert.Throws<IOException>(() => session.Save(Google("replacement")));
        Assert.Same(original, session.Target);
        Assert.Equal("session-only", session.EditorKey(Engine.GoogleCloud));
        Assert.Equal(11, Preferences.Load(PathName).Key);
        Assert.False(Open().CanActivate(Engine.GoogleCloud));
    }

    [Fact]
    public void InvalidInactiveLimitDoesNotAuthorizeOrSaveAnotherProvider()
    {
        var session = Open();
        var error = session.Save(Google("temporary", daily: 0));
        Assert.Equal(ProviderField.Limit, error?.Field);
        Assert.Equal(Engine.Local, session.Selected);
        Assert.False(session.Switch(Engine.GoogleCloud));
        Assert.False(session.HasCredential(Engine.GoogleCloud));
        Assert.False(File.Exists(PathName));
    }

    [Fact]
    public void QuickSwitchCannotBypassProviderAvailability()
    {
        new Preferences(Engine: Engine.MyMemory, AcceptedTerms: Engine.MyMemory.Revision()).Save(PathName);
        var session = new ProviderSession(new PreferenceFile(PathName), new SessionOnly(),
            mode => mode == Engine.MyMemory ? "Unavailable" : null);
        Assert.False(session.Switch(Engine.MyMemory));
        Assert.Equal(Engine.Local, session.Target.Mode);
        session.SaveGeneral(9, true);
        Assert.Equal(Engine.MyMemory, Preferences.Load(PathName).Engine);
        Assert.True(Preferences.Load(PathName).CheckUpdatesOnStartup);
        Assert.True(session.Current.CheckUpdatesOnStartup);
        Assert.Equal(9, session.Current.Key);
    }
}
