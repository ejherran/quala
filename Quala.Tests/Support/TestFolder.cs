// SPDX-License-Identifier: GPL-3.0-or-later

namespace Quala.Tests;

sealed class TestFolder : IDisposable
{
    readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("quala-test-");
    public string Path => temp.FullName;
    public void Dispose() => temp.Delete(recursive: true);
}
