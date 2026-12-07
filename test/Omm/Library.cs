// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using Omm;

using Xunit;

namespace Test;

public sealed class LibraryTests {
  [Fact]
  public void Name_MatchesAssemblyName () => Assert.Equal ("Omm", Library.Name);
}
