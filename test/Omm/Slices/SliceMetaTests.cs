// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Slices;

using Xunit;

namespace Test.Slices;

public static class SliceMetaTests {
  private static readonly DateTime _valid_created = new (
    2026,
    12,
    7,
    5,
    43,
    14,
    DateTimeKind.Utc
  );
  private static readonly DateTime _valid_archived = new (
    2026,
    12,
    8,
    5,
    43,
    14,
    DateTimeKind.Utc
  );
  private static readonly byte[] _expected_divider = Encoding.UTF8.GetBytes (
    "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"
      + "append: divider\n"
  );
  private static readonly byte[] _expected_exclusive =
    Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"
    );
  private static readonly byte[] _expected_timestamp =
    Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"
        + "append: timestamp\n"
    );
  private static readonly byte[] _expected_none = Encoding.UTF8.GetBytes (
    "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"
      + "append: None\n"
  );
  private static readonly byte[] _expected_archived =
    Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: 2026-12-07T05:43:14Z\n"
        + "archived: 2026-12-08T05:43:14Z\n"
    );

  [Fact]
  public static void TryFormatTo_WritesStandardFieldsWithoutClosingFence () {
    SliceMeta meta = new (
      SliceId.New (),
      "alice",
      _valid_created,
      SliceAppend.Divider
    );
    Span<byte> buffer = stackalloc byte[256];

    int written = meta.TryFormatTo (buffer);

    Assert.Equal (_expected_divider.Length, written);
    Assert.Equal (_expected_divider, buffer[..written]);
  }

  [Fact]
  public static void TryFormatTo_FormatsExclusiveAndOptionalAppendFields () {
    SliceMeta exclusive = new (
      SliceId.New (),
      "alice",
      _valid_created,
      default
    );
    SliceMeta append = new (
      SliceId.New (),
      "alice",
      _valid_created,
      SliceAppend.Timestamp
    );
    ReadOnlySpan<byte> expected_exclusive = _expected_exclusive;
    ReadOnlySpan<byte> expected_append = _expected_timestamp;
    Span<byte> buffer = stackalloc byte[256];

    int exclusive_written = exclusive.TryFormatTo (buffer);

    Assert.Equal (expected_exclusive.Length, exclusive_written);
    Assert.Equal (expected_exclusive, buffer[..exclusive_written]);

    int append_written = append.TryFormatTo (buffer);

    Assert.Equal (expected_append.Length, append_written);
    Assert.Equal (expected_append, buffer[..append_written]);
  }

  [Fact]
  public static void TryFormatTo_WritesNoneAppendValue () {
    SliceMeta meta = new (
      SliceId.New (),
      "alice",
      _valid_created,
      SliceAppend.None
    );
    ReadOnlySpan<byte> expected = _expected_none;
    Span<byte> buffer = stackalloc byte[256];

    int written = meta.TryFormatTo (buffer);

    Assert.Equal (expected.Length, written);
    Assert.Equal (expected, buffer[..written]);
  }

  [Fact]
  public static void ArchivedTryFormatTo_WritesArchivedFields () {
    ArchivedSliceMeta meta = new (
      SliceId.New (),
      "alice",
      _valid_created,
      _valid_archived
    );
    ReadOnlySpan<byte> expected = _expected_archived;
    Span<byte> buffer = stackalloc byte[256];

    int written = meta.TryFormatTo (buffer);

    Assert.Equal (expected.Length, written);
    Assert.Equal (expected, buffer[..written]);
  }

  [Fact]
  public static void TryFormatTo_RejectsUndefinedTimestampsWithoutWriting () {
    SliceMeta meta = new (SliceId.New (), "alice", default, default);
    ArchivedSliceMeta archived = new (
      SliceId.New (),
      "alice",
      _valid_created,
      default
    );
    ArchivedSliceMeta missing_created = new (
      SliceId.New (),
      "alice",
      default,
      _valid_archived
    );
    Span<byte> buffer = stackalloc byte[256];

    buffer.Fill (0x5A);

    Assert.Equal (0, meta.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
    Assert.Equal (0, archived.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
    Assert.Equal (0, missing_created.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void TryFormatTo_WritesNothingWhenDestinationIsTooSmall () {
    string long_identity = new ('a', 100);
    SliceMeta meta = new (
      SliceId.New (),
      long_identity,
      _valid_created,
      default
    );
    Span<byte> buffer = stackalloc byte[256];

    int required = meta.TryFormatTo (buffer);

    Assert.True (required > 0);
    Assert.Equal ((byte)'\n', buffer[required - 1]);

    buffer.Fill (0x5A);

    int short_written = meta.TryFormatTo (buffer[..(required - 1)]);

    Assert.Equal (0, short_written);
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void ArchivedTryFormatTo_WritesNothingWhenTooSmall () {
    ArchivedSliceMeta meta = new (
      SliceId.New (),
      "alice",
      _valid_created,
      _valid_archived
    );
    Span<byte> buffer = stackalloc byte[32];

    buffer.Fill (0x5A);

    Assert.Equal (0, meta.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void TryFormatTo_RejectsUnknownAppendModeWithoutWriting () {
    SliceMeta meta = new (
      SliceId.New (),
      "alice",
      _valid_created,
      (SliceAppend)99
    );
    Span<byte> buffer = stackalloc byte[256];

    buffer.Fill (0x5A);

    Assert.Equal (0, meta.TryFormatTo (buffer));
    Assert.Equal ((byte)0x5A, buffer[0]);
  }

  [Fact]
  public static void MetaTypes_EqualityUsesIdentityAndTimestampExactly () {
    var id = SliceId.New ();
    SliceMeta meta = new (id, "alice", _valid_created, SliceAppend.Divider);
    SliceMeta same = new (id, "alice", _valid_created, SliceAppend.Divider);
    SliceMeta other = new (id, "ALICE", _valid_created, SliceAppend.Divider);
    ArchivedSliceMeta archived = new (
      id,
      "alice",
      _valid_created,
      _valid_archived
    );
    ArchivedSliceMeta same_archived = new (
      id,
      "alice",
      _valid_created,
      _valid_archived
    );
    ArchivedSliceMeta later_archived = new (
      id,
      "alice",
      _valid_created,
      _valid_archived.AddSeconds (1)
    );

    Assert.Equal (meta, same);
    Assert.Equal (meta.GetHashCode (), same.GetHashCode ());
    Assert.NotEqual (meta, other);
    Assert.Equal (archived, same_archived);
    Assert.Equal (archived.GetHashCode (), same_archived.GetHashCode ());
    Assert.NotEqual (archived, later_archived);
  }
}
