// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm;

using Xunit;

namespace Test;

public sealed class SessionStoreTests {
  [Fact]
  public void GetPath_BucketsByFirstTwoCharacters () {
    var store = new SessionStore (
      Path.Combine (Path.GetTempPath (), "omm-store-test"));

    var id = SessionId.Parse ("ecfcab42-fc00-47e5-b2a1-6a35d0111f14");

    string path = store.GetPath (id);

    Assert.Equal (
      "fcab42-fc00-47e5-b2a1-6a35d0111f14.md",
      Path.GetFileName (path));
    Assert.Equal ("ec", Path.GetFileName (Path.GetDirectoryName (path)));
  }

  [Fact]
  public void GetIdFromPath_RoundTrips () {
    var store = new SessionStore (
      Path.Combine (Path.GetTempPath (), "omm-store-test"));

    var id = SessionId.New ();

    Assert.Equal (id, SessionStore.GetIdFromPath (store.GetPath (id)));
  }

  [Fact]
  public void GetIdFromPath_RejectsNonUuidName () => _ = Assert.Throws<InvalidOperationException> (
      () => SessionStore.GetIdFromPath (
        Path.Combine ("root", "ab", "not-a-uuid.md")));

  [Fact]
  public void EnumeratePaths_IsEmptyForFreshRoot () {
    using MemoryRoot root = new ();

    Assert.Empty (root.Store ().EnumeratePaths ());
  }

  [Fact]
  public void EnumeratePaths_FindsSessions () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    _ = writer.Create ("甲", "p");
    _ = writer.Create ("乙", "p");

    Assert.Equal (2, Count (store));
  }

  private static int Count (SessionStore store) {
    int total = 0;

    foreach (string _ in store.EnumeratePaths ()) {
      total++;
    }

    return total;
  }
}

