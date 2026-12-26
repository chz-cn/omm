// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm.Slices;

using Xunit;

namespace Test.Slices;

public static class SliceMetaTests {
  private static readonly DateTime ValidCreated = new (
    2026, 12, 7, 5, 43, 14, DateTimeKind.Utc
  );
  private static readonly DateTime ValidArchived = new (
    2026, 12, 8, 5, 43, 14, DateTimeKind.Utc
  );

  [Fact]
  public static void TryFormatTo_WritesStandardFieldsWithoutClosingFence () {
    SliceMeta meta = new (
      SliceId.New (), "alice", ValidCreated, SliceAppend.Divider
    );
    ReadOnlySpan<byte> expected =
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\nappend: divider\n"u8;
    Span<byte> buffer = stackalloc byte[256];

    int written = meta.TryFormatTo (buffer);

    Assert.Equal (expected.Length, written);
    Assert.Equal (expected, buffer[..written]);
  }

  [Fact]
  public static void TryFormatTo_FormatsExclusiveAndOptionalAppendFields () {
    SliceMeta exclusive = new (SliceId.New (), "alice", ValidCreated, default);
    SliceMeta append = new (
      SliceId.New (), "alice", ValidCreated, SliceAppend.Timestamp
    );
    ReadOnlySpan<byte> expectedExclusive =
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"u8;
    ReadOnlySpan<byte> expectedAppend =
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\nappend: timestamp\n"u8;
    Span<byte> buffer = stackalloc byte[256];

    int exclusiveWritten = exclusive.TryFormatTo (buffer);

    Assert.Equal (expectedExclusive.Length, exclusiveWritten);
    Assert.Equal (expectedExclusive, buffer[..exclusiveWritten]);

    int appendWritten = append.TryFormatTo (buffer);

    Assert.Equal (expectedAppend.Length, appendWritten);
    Assert.Equal (expectedAppend, buffer[..appendWritten]);
  }

  [Fact]
  public static void ArchivedTryFormatTo_WritesArchivedFields () {
    ArchivedSliceMeta meta = new (
      SliceId.New (), "alice", ValidCreated, ValidArchived
    );
    ReadOnlySpan<byte> expected =
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\narchived: 2026-12-08T05:43:14Z\n"u8;
    Span<byte> buffer = stackalloc byte[256];

    int written = meta.TryFormatTo (buffer);

    Assert.Equal (expected.Length, written);
    Assert.Equal (expected, buffer[..written]);
  }

  [Fact]
  public static void TryFormatTo_WritesNothingWhenDestinationIsTooSmall () {
    string longIdentity = new ('a', 100);
    SliceMeta meta = new (SliceId.New (), longIdentity, ValidCreated, default);
    Span<byte> buffer = stackalloc byte[256];

    int required = meta.TryFormatTo (buffer);

    Assert.True (required > 0);
    Assert.Equal ((byte)'\n', buffer[required - 1]);

    buffer.Fill (0x5A);

    int shortWritten = meta.TryFormatTo (buffer[..(required - 1)]);

    Assert.Equal (0, shortWritten);
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void ArchivedTryFormatTo_WritesNothingWhenTooSmall () {
    ArchivedSliceMeta meta = new (
      SliceId.New (), "alice", ValidCreated, ValidArchived
    );
    Span<byte> buffer = stackalloc byte[32];

    buffer.Fill (0x5A);

    Assert.Equal (0, meta.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void TryFormatTo_RejectsUnknownAppendModeWithoutWriting () {
    SliceMeta meta = new (
      SliceId.New (), "alice", ValidCreated, (SliceAppend)99
    );
    Span<byte> buffer = stackalloc byte[256];

    buffer.Fill (0x5A);

    Assert.Equal (0, meta.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void MetaTypes_EqualityUsesIdentityAndTimestampExactly () {
    SliceId id = SliceId.New ();
    SliceMeta meta = new (id, "alice", ValidCreated, SliceAppend.Divider);
    SliceMeta same = new (id, "alice", ValidCreated, SliceAppend.Divider);
    SliceMeta other = new (id, "ALICE", ValidCreated, SliceAppend.Divider);
    ArchivedSliceMeta archived = new (
      id, "alice", ValidCreated, ValidArchived
    );
    ArchivedSliceMeta sameArchived = new (
      id, "alice", ValidCreated, ValidArchived
    );
    ArchivedSliceMeta laterArchived = new (
      id, "alice", ValidCreated, ValidArchived.AddSeconds (1)
    );

    Assert.Equal (meta, same);
    Assert.Equal (meta.GetHashCode (), same.GetHashCode ());
    Assert.NotEqual (meta, other);
    Assert.Equal (archived, sameArchived);
    Assert.Equal (archived.GetHashCode (), sameArchived.GetHashCode ());
    Assert.NotEqual (archived, laterArchived);
  }
}
