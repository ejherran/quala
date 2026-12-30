// SPDX-License-Identifier: GPL-3.0-or-later
using Xunit;

namespace Quala.Tests;

// These tests deliberately pause thread-pool workers inside model factories
// and counter transactions. Running independent pauses together can starve
// the continuations that release them on small runners. Keep the concurrent
// operations and timeouts inside each test intact.
[CollectionDefinition(DisableParallelization = true)]
public sealed class BlockingWorkerTests;
