// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Format;
using Omm.Slices;

using Xunit;

namespace Test.Format;

public sealed class SliceFrontMatterTests {
  private const string ValidCreated = "2026-12-07T05:43:14Z";
  private const int AllocationThreshold = 80 * 1024;
  private static readonly DateTime _valid_created_time = new (
    2026,
    12,
    7,
    5,
    43,
    14,
    DateTimeKind.Utc
  );

  [Fact]
  public void ReadSliceMeta_EmptyFileReturnsFrontMatterMissing () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);

    var id = created.Meta.Id;
    context.WriteSliceBytes (id, []);

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FrontMatterMissing, read.Error);
    Assert.Equal (default, read.Meta);
  }

  [Fact]
  public void ReadSliceMeta_ReadsFrontMatterAcrossPageBoundaries () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string key_across_pages = new ('k', 5000);
    string value_across_pages = new ('v', 5000);
    string unicode_across_pages = new ('中', 2000);
    string standard_key_split = BuildPadPrefixTo (4094)
      + "identity: alice\ncreated: " + ValidCreated + "\n---";
    ReadOnlySpan<string> texts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: " + value_across_pages + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + key_across_pages + ": value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: " + unicode_across_pages + "\n---",
      standard_key_split,
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\ntail: " + new string ('x', 12000) + "\n---",
    ];

    foreach (string text in texts) {
      var id = context.SeedSlice (
        repository,
        "alice",
        Encoding.UTF8.GetBytes (text)
      );

      var read = repository.ReadSliceMeta (id);

      Assert.Equal (ReadSliceError.None, read.Error);
      Assert.Equal ("alice", read.Meta.Identity);
      Assert.Equal (_valid_created_time, read.Meta.Created);
    }
  }

  [Fact]
  public void ReadSliceMeta_AcceptsClosingFenceAtEndOfPage () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string prefix = BuildValidPrefixOfLength (4093);
    byte[] at_eof = Encoding.UTF8.GetBytes (prefix + "---");

    Assert.Equal (4096, at_eof.Length);

    var id = context.SeedSlice (repository, "alice", at_eof);

    var at_eof_read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, at_eof_read.Error);
    Assert.Equal ("alice", at_eof_read.Meta.Identity);

    byte[] with_lf = Concat (at_eof, [0x0A, 0xFF, 0x00]);
    context.WriteSliceBytes (id, with_lf);

    var with_lf_read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, with_lf_read.Error);
    Assert.Equal ("alice", with_lf_read.Meta.Identity);

    byte[] with_non_lf = Concat (at_eof, Encoding.UTF8.GetBytes ("x body"));
    context.WriteSliceBytes (id, with_non_lf);

    var with_non_lf_read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FrontMatterMalformed, with_non_lf_read.Error);
    Assert.Equal (default, with_non_lf_read.Meta);
    Assert.Equal (with_non_lf, context.ReadSliceBytes (id));
  }

  [Fact]
  public void ReadSliceMeta_LargeBodyAndUnknownValueAllocationsStayBounded () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var body_created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, body_created.Error);
    var body_id = body_created.Meta.Id;
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---\n"
    );
    string body_path = context.GetSlicePath (body_id);
    byte[] fill = new byte[64 * 1024];
    Array.Fill (fill, (byte)0xFF);

    using (
      FileStream stream = new (
        body_path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (header, 0, header.Length);

      for (int index = 0; index < 512; index += 1) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (body_id).Error
    );
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (body_id).Error
    );

    long body_before = GC.GetAllocatedBytesForCurrentThread ();
    var body_result = repository.ReadSliceMetaLarge (body_id);
    long body_allocated =
      GC.GetAllocatedBytesForCurrentThread () - body_before;

    Assert.Equal (ReadSliceError.None, body_result.Error);
    Assert.Equal ("alice", body_result.Meta.Identity);
    Assert.True (
      body_allocated < AllocationThreshold,
      $"large body allocation: {body_allocated}"
    );

    var unknown_created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, unknown_created.Error);
    var unknown_id = unknown_created.Meta.Id;
    string unknown_path = context.GetSlicePath (unknown_id);
    byte[] unknown_header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\nunknown: "
    );
    byte[] unknown_footer = Encoding.UTF8.GetBytes ("\n---");
    byte[] value_chunk = new byte[64 * 1024];
    Array.Fill (value_chunk, (byte)'x');

    using (
      FileStream stream = new (
        unknown_path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (unknown_header, 0, unknown_header.Length);

      for (int index = 0; index < 16; index += 1) {
        stream.Write (value_chunk, 0, value_chunk.Length);
      }

      stream.Write (unknown_footer, 0, unknown_footer.Length);
    }

    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (unknown_id).Error
    );
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (unknown_id).Error
    );

    long unknown_before = GC.GetAllocatedBytesForCurrentThread ();
    var unknown_result = repository.ReadSliceMetaLarge (unknown_id);
    long unknown_allocated =
      GC.GetAllocatedBytesForCurrentThread () - unknown_before;

    Assert.Equal (ReadSliceError.None, unknown_result.Error);
    Assert.Equal ("alice", unknown_result.Meta.Identity);
    Assert.True (
      unknown_allocated < AllocationThreshold,
      $"unknown value allocation: {unknown_allocated}"
    );
  }

  [Fact]
  public void ReadSliceMeta_InvalidDelimitersFailWithoutReadingWholeFile () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;

    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    string path = context.GetSlicePath (id);
    byte[] fill = new byte[64 * 1024];
    Array.Fill (fill, (byte)'a');

    using (
      FileStream stream = new (
        path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (Encoding.UTF8.GetBytes ("---x"), 0, 4);

      for (int index = 0; index < 128; index += 1) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    long opening_before = GC.GetAllocatedBytesForCurrentThread ();
    var opening_result = repository.ReadSliceMetaLarge (id);
    long opening_allocated =
      GC.GetAllocatedBytesForCurrentThread () - opening_before;

    Assert.Equal (ReadSliceError.FrontMatterMissing, opening_result.Error);
    Assert.True (
      opening_allocated < AllocationThreshold,
      $"invalid opening allocation: {opening_allocated}"
    );

    byte[] valid_header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );

    using (
      FileStream stream = new (
        path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (valid_header, 0, valid_header.Length);
      stream.Write (Encoding.UTF8.GetBytes ("x"), 0, 1);

      for (int index = 0; index < 128; index += 1) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    long closing_before = GC.GetAllocatedBytesForCurrentThread ();
    var closing_result = repository.ReadSliceMetaLarge (id);
    long closing_allocated =
      GC.GetAllocatedBytesForCurrentThread () - closing_before;

    Assert.Equal (ReadSliceError.FrontMatterMalformed, closing_result.Error);
    Assert.True (
      closing_allocated < AllocationThreshold,
      $"invalid closing allocation: {closing_allocated}"
    );
  }

  [Fact]
  public void ReadSliceMeta_AcceptsPlainScalarKeysAndArchivePreservesLines () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string[] unknown_lines = [
      "-: value0",
      "?: value0b",
      ":: value0c",
      "-foo: value1",
      "?foo: value2",
      ":foo: value3",
      "url#fragment: value4",
      "foo#bar: value5",
      "a:b: value6",
      "foo:: value6b",
      "what?: value7",
      "bad key: value8",
    ];
    string header = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\n" + string.Join ("\n", unknown_lines) + "\n---";
    var id = context.SeedSlice (
      repository,
      "alice",
      Encoding.UTF8.GetBytes (header)
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal ("alice", read.Meta.Identity);

    Assert.Equal (ArchiveSliceError.None, repository.Archive (id));

    string archived = Encoding.UTF8.GetString (context.ReadSliceBytes (id));
    string[] lines = archived.Split ('\n');

    Assert.Equal (4 + unknown_lines.Length + 1, lines.Length);
    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith ("archived: ", lines[3], StringComparison.Ordinal);

    for (int index = 0; index < unknown_lines.Length; index += 1) {
      Assert.Equal (unknown_lines[index], lines[4 + index]);
    }

    Assert.Equal ("---", lines[^1]);
  }

  [Fact]
  public void ReadSliceMeta_RejectsInvalidPlainScalarKeysWithoutModify () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] invalid_lines = [
      "- bad: value",
      "? bad: value",
      ": value",
      "#bad: value",
      "&bad: value",
      "*bad: value",
      "!bad: value",
      "|bad: value",
      ">bad: value",
      "%bad: value",
      "@bad: value",
      "`bad: value",
      "a,b: value",
      "a[b: value",
      "a]b: value",
      "a{b: value",
      "a}b: value",
      "a #b: value",
    ];

    foreach (string line in invalid_lines) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + line + "\n---";
      byte[] bytes = Encoding.UTF8.GetBytes (text);

      context.WriteSliceBytes (id, bytes);

      var read = repository.ReadSliceMeta (id);

      Assert.Equal (ReadSliceError.FrontMatterMalformed, read.Error);
      Assert.Equal (default, read.Meta);
      Assert.Equal (bytes, context.ReadSliceBytes (id));
    }
  }

  [Fact]
  public void ReadSliceMeta_RejectsInvalidCalendarTimestamp () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] invalid_timestamps = [
      "2026-02-30T00:00:00Z",
      "2025-02-29T00:00:00Z",
      "0000-01-01T00:00:00Z",
    ];

    foreach (string timestamp in invalid_timestamps) {
      context.WriteSliceBytes (
        id,
        Encoding.UTF8.GetBytes (
          "---\nidentity: alice\ncreated: " + timestamp + "\n---"
        )
      );

      Assert.Equal (
        ReadSliceError.TimestampInvalid,
        repository.ReadSliceMeta (id).Error
      );
    }

    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\narchived: " + invalid_timestamps[0] + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.TimestampInvalid,
      repository.ReadSliceMeta (id).Error
    );
  }

  [Fact]
  public void ReadSliceMeta_UsesColonSeparatorAndParsedKeySemantics () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] valid_texts = [
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity : alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\na:b: value\na: value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nbad key: one\nbad  key: two\n---",
    ];

    foreach (string text in valid_texts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    }

    byte[] no_separator = Encoding.UTF8.GetBytes (
      "---\nidentity:alice\ncreated: " + ValidCreated + "\n---"
    );
    context.WriteSliceBytes (id, no_separator);

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed,
      repository.ReadSliceMeta (id).Error
    );
    Assert.Equal (no_separator, context.ReadSliceBytes (id));

    string[] duplicate_unknown_texts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\na:b: value\na:b: value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nbad key: one\nbad key: two\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nUNKNOWN: two\n---",
    ];

    foreach (string text in duplicate_unknown_texts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    }
  }

  [Fact]
  public void IdentityLengthBoundary_AppliesToCreateAndRead () {
    using var context = new SliceTestContext ();
    string identity64 = new ('a', 64);
    string identity65 = new ('a', 65);
    context.AddIdentity (identity64);
    context.AddIdentity (identity65);
    var repository = context.Open ();
    var created64 = repository.CreateSlice (identity64);

    Assert.Equal (CreateSliceError.None, created64.Error);
    Assert.Equal (identity64, created64.Meta.Identity);

    var created65 = repository.CreateSlice (identity65);

    Assert.Equal (CreateSliceError.IdentityInvalid, created65.Error);

    var id = created64.Meta.Id;
    string header64 = "---\nidentity: " + identity64 + "\ncreated: "
      + ValidCreated + "\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (header64));
    var read64 = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read64.Error);
    Assert.Equal (identity64, read64.Meta.Identity);

    string header65 = "---\nidentity: " + identity65 + "\ncreated: "
      + ValidCreated + "\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (header65));
    var read65 = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.IdentityInvalid, read65.Error);
    Assert.Equal (default, read65.Meta);
  }

  [Fact]
  public void ReadSliceMeta_AcceptsIdentityWithDigits () {
    using var context = new SliceTestContext ();
    const string identity = "deepseek-v4.1-flash-1214";
    context.AddIdentity (identity);
    var repository = context.Open ();
    var created = repository.CreateSlice (identity);

    Assert.Equal (CreateSliceError.None, created.Error);
    Assert.Equal (identity, created.Meta.Identity);

    var read = repository.ReadSliceMeta (created.Meta.Id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal (identity, read.Meta.Identity);
  }

  [Fact]
  public void ReadSliceMeta_DistinguishesAppendNoneFromAbsentField () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var exclusive = repository.CreateSlice ("alice");
    var append_none = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, exclusive.Error);
    Assert.Equal (CreateSliceError.None, append_none.Error);

    var exclusive_read = repository.ReadSliceMeta (exclusive.Meta.Id);
    var append_none_read = repository.ReadSliceMeta (append_none.Meta.Id);

    Assert.Equal (ReadSliceError.None, exclusive_read.Error);
    Assert.Equal (ReadSliceError.None, append_none_read.Error);
    Assert.Equal (default, exclusive_read.Meta.Append);
    Assert.Equal (SliceAppend.None, append_none_read.Meta.Append);

    string exclusive_text = Encoding.UTF8.GetString (
      context.ReadSliceBytes (exclusive.Meta.Id)
    );
    string append_text = Encoding.UTF8.GetString (
      context.ReadSliceBytes (append_none.Meta.Id)
    );

    Assert.DoesNotContain (
      "append:",
      exclusive_text,
      StringComparison.Ordinal
    );
    Assert.Contains ("append: None\n", append_text, StringComparison.Ordinal);
  }

  [Fact]
  public void ReadSliceMeta_LongUnknownKeyAcrossReadBlocksAllocatesBounded () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string key = new ('k', 70 * 1024);
    byte[] bytes = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + key + ": value\n---"
    );

    context.WriteSliceBytes (id, bytes);
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);

    long before = GC.GetAllocatedBytesForCurrentThread ();
    var result = repository.ReadSliceMeta (id);
    long allocated =
      GC.GetAllocatedBytesForCurrentThread () - before;

    Assert.Equal (ReadSliceError.None, result.Error);
    Assert.Equal ("alice", result.Meta.Identity);
    Assert.True (
      allocated < AllocationThreshold,
      $"long key allocation: {allocated}"
    );
  }

  [Fact]
  public void ReadSliceMeta_LongFieldValuesFailWithBoundedAllocation () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string long_value = new ('a', 70 * 1024);
    (string Text, ReadSliceError Error)[] cases = [
      (
        "---\nidentity: " + long_value + "\ncreated: " + ValidCreated
          + "\n---",
        ReadSliceError.IdentityInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + long_value + "\n---",
        ReadSliceError.TimestampInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\narchived: " + long_value + "\n---",
        ReadSliceError.TimestampInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\nappend: " + long_value + "\n---",
        ReadSliceError.AppendInvalid
      ),
    ];

    _ = repository.ReadSliceMeta (id);

    foreach (var (text, expected_error) in cases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));
      long before = GC.GetAllocatedBytesForCurrentThread ();
      var result = repository.ReadSliceMeta (id);
      long allocated =
        GC.GetAllocatedBytesForCurrentThread () - before;

      Assert.Equal (expected_error, result.Error);
      Assert.Equal (default, result.Meta);
      Assert.True (
        allocated < AllocationThreshold,
        $"long standard value allocation: {allocated}"
      );
    }
  }

  [Fact]
  public void ReadSliceMeta_AllocationDoesNotGrowWithBodySize () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---\n"
    );
    string path = context.GetSlicePath (id);
    byte[] small_body = new byte[1024];
    byte[] large_body = new byte[8 * 1024 * 1024];
    Array.Fill (large_body, (byte)0x5A);
    File.WriteAllBytes (path, Concat (header, small_body));
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (id).Error
    );
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (id).Error
    );

    long small_before = GC.GetAllocatedBytesForCurrentThread ();
    var small_result = repository.ReadSliceMetaLarge (id);
    long small_allocated =
      GC.GetAllocatedBytesForCurrentThread () - small_before;

    File.WriteAllBytes (path, Concat (header, large_body));
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (id).Error
    );
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMetaLarge (id).Error
    );

    long large_before = GC.GetAllocatedBytesForCurrentThread ();
    var large_result = repository.ReadSliceMetaLarge (id);
    long large_allocated =
      GC.GetAllocatedBytesForCurrentThread () - large_before;

    Assert.Equal (ReadSliceError.None, small_result.Error);
    Assert.Equal (ReadSliceError.None, large_result.Error);
    Assert.True (
      small_allocated < AllocationThreshold,
      $"small body allocation: {small_allocated}"
    );
    Assert.True (
      large_allocated < AllocationThreshold,
      $"large body allocation: {large_allocated}"
    );
    Assert.True (
      large_allocated - small_allocated < 1024,
      $"small: {small_allocated}, large: {large_allocated}"
    );
  }

  [Fact]
  public void ReadSliceMeta_RejectsArchivedWithAppendInEitherOrder () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] texts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived: 2026-12-08T05:43:14Z\nappend: None\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: None\narchived: 2026-12-08T05:43:14Z\n---",
    ];

    foreach (string text in texts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.ArchivedAppendPresent,
        repository.ReadSliceMeta (id).Error
      );
    }
  }

  [Fact]
  public void ReadFileLayout_ReportsOffsetsAndStandardLineRanges () {
    using var context = new SliceTestContext ();
    string path = Path.Combine (context.Path, "layout.md");
    const string text = "---\n\nunknown: value\nidentity: alice\ncreated: "
      + ValidCreated + "\n---\nbody";
    byte[] bytes = Encoding.UTF8.GetBytes (text);

    File.WriteAllBytes (path, bytes);

    using var handle = File.OpenHandle (
      path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.ReadWrite
    );
    var layout = SliceFrontMatter.ReadFileLayout (handle);
    var fields = layout.Fields;
    uint body_start = layout.BodyStart;
    uint content_end = layout.ContentEnd;
    var error = layout.Error;

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", fields.Identity);
    Assert.Equal (_valid_created_time, fields.Created);
    Assert.Equal (default, fields.Append);
    Assert.Equal (default, fields.Archived);

    int identity_start = text.IndexOf ("identity:", StringComparison.Ordinal);
    int created_start = text.IndexOf ("created:", StringComparison.Ordinal);
    int closing_start = text.IndexOf ("\n---", StringComparison.Ordinal) + 1;

    Assert.Equal ((uint)identity_start, layout.Lines.Identity.Start);
    Assert.Equal (
      (uint)(identity_start + "identity: alice\n".Length),
      layout.Lines.Identity.End
    );
    Assert.Equal ((uint)created_start, layout.Lines.Created.Start);
    Assert.Equal (
      (uint)(created_start + "created: ".Length + ValidCreated.Length + 1),
      layout.Lines.Created.End
    );
    Assert.True (layout.Lines.Append.IsEmpty);
    Assert.True (layout.Lines.Archived.IsEmpty);
    Assert.Equal ((uint)closing_start, content_end);
    Assert.Equal (
      "\nbody",
      Encoding.UTF8.GetString (
        bytes,
        (int)body_start,
        bytes.Length - (int)body_start
      )
    );
  }

  [Fact]
  public void ReadFileLayout_RejectsAboveTwoMegabyteExceptLarge () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);

    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---\nbody"
    );
    const long threshold = 2L * 1024 * 1024;

    void WriteFileOfLength (long length) {
      using var stream = new FileStream (
        path,
        FileMode.Create,
        FileAccess.Write
      );

      stream.Write (header, 0, header.Length);
      stream.SetLength (length);
    }

    WriteFileOfLength (threshold);

    using var at_handle = File.OpenHandle (
      path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.ReadWrite
    );
    var at_threshold = SliceFrontMatter.ReadFileLayout (at_handle);

    Assert.Equal (ReadSliceError.None, at_threshold.Error);

    WriteFileOfLength (threshold + 1);

    using var above_handle = File.OpenHandle (
      path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.ReadWrite
    );
    var above_threshold = SliceFrontMatter.ReadFileLayout (above_handle);

    Assert.Equal (ReadSliceError.FileTooLarge, above_threshold.Error);
    using var large_handle = File.OpenHandle (
      path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.ReadWrite
    );

    Assert.Equal (
      ReadSliceError.None,
      SliceFrontMatter.ReadLargeFileLayout (large_handle).Error
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FileTooLarge, read.Error);
    Assert.Equal (default, read.Meta);

    var large = repository.ReadSliceMetaLarge (id);

    Assert.Equal (ReadSliceError.None, large.Error);
    Assert.Equal ("alice", large.Meta.Identity);
  }

  [Fact]
  public void ReadFileLayout_RejectsFilesBeyondUIntOffsetRange () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);

    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);

    using (
      FileStream stream = new (
        path,
        FileMode.Create,
        FileAccess.Write
      )
    ) {
      stream.SetLength ((long)uint.MaxValue + 1);
    }

    using var handle = File.OpenHandle (
      path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.ReadWrite
    );
    var layout = SliceFrontMatter.ReadFileLayout (handle);

    Assert.Equal (ReadSliceError.FileTooLarge, layout.Error);
    Assert.Equal (
      ReadSliceError.FileTooLarge,
      repository.ReadSliceMeta (id).Error
    );
    Assert.Equal (
      ReadSliceError.FileTooLarge,
      repository.ReadSliceMetaLarge (id).Error
    );
  }

  private static string BuildPadPrefixTo (int target_length) {
    const string opening = "---\n";
    const string key = "pad: ";
    int remaining = target_length - opening.Length - key.Length - 1;

    if (remaining <= 0) {
      throw new ArgumentOutOfRangeException (nameof (target_length));
    }

    return opening + key + new string ('p', remaining) + "\n";
  }

  private static string BuildValidPrefixOfLength (int target_length) {
    const string standard = "---\nidentity: alice\ncreated: "
      + ValidCreated + "\n";
    const string key = "pad: ";
    int remaining = target_length - standard.Length - key.Length - 1;

    if (remaining <= 0) {
      throw new ArgumentOutOfRangeException (nameof (target_length));
    }

    return standard + key + new string ('p', remaining) + "\n";
  }

  private static byte[] Concat (params byte[][] parts) {
    using MemoryStream buffer = new ();

    foreach (byte[] part in parts) {
      buffer.Write (part, 0, part.Length);
    }

    return buffer.ToArray ();
  }
}
