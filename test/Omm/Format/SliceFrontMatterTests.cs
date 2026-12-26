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
  private static readonly DateTime ValidCreatedTime = new (
    2026, 12, 7, 5, 43, 14, DateTimeKind.Utc
  );

  [Fact]
  public void ReadSlice_EmptyFileReturnsFrontMatterMissing () {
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
  public void ReadSlice_ReadsFrontMatterAcrossPageBoundaries () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string keyAcrossPages = new ('k', 5000);
    string valueAcrossPages = new ('v', 5000);
    string unicodeAcrossPages = new ('中', 2000);
    string standardKeySplit = BuildPadPrefixTo (4094)
      + "identity: alice\ncreated: " + ValidCreated + "\n---";
    ReadOnlySpan<string> texts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: " + valueAcrossPages + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + keyAcrossPages + ": value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: " + unicodeAcrossPages + "\n---",
      standardKeySplit,
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\ntail: " + new string ('x', 12000) + "\n---",
    ];

    foreach (string text in texts) {
      var id = context.SeedSlice (
        repository, "alice", Encoding.UTF8.GetBytes (text)
      );

      var read = repository.ReadSliceMeta (id);

      Assert.Equal (ReadSliceError.None, read.Error);
      Assert.Equal ("alice", read.Meta.Identity);
      Assert.Equal (ValidCreatedTime, read.Meta.Created);
    }
  }

  [Fact]
  public void ReadSlice_AcceptsClosingFenceAtEndOfPage () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string prefix = BuildValidPrefixOfLength (4093);
    byte[] atEof = Encoding.UTF8.GetBytes (prefix + "---");

    Assert.Equal (4096, atEof.Length);

    var id = context.SeedSlice (repository, "alice", atEof);

    var atEofRead = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, atEofRead.Error);
    Assert.Equal ("alice", atEofRead.Meta.Identity);

    byte[] withLf = Concat (atEof, [0x0A, 0xFF, 0x00]);
    context.WriteSliceBytes (id, withLf);

    var withLfRead = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, withLfRead.Error);
    Assert.Equal ("alice", withLfRead.Meta.Identity);

    byte[] withNonLf = Concat (atEof, Encoding.UTF8.GetBytes ("x body"));
    context.WriteSliceBytes (id, withNonLf);

    var withNonLfRead = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FrontMatterMalformed, withNonLfRead.Error);
    Assert.Equal (default, withNonLfRead.Meta);
    Assert.Equal (withNonLf, context.ReadSliceBytes (id));
  }

  [Fact]
  public void ReadSlice_LargeBodyAndUnknownValueAllocationsStayBounded () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var bodyCreated = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, bodyCreated.Error);
    var bodyId = bodyCreated.Meta.Id;
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---\n"
    );
    string bodyPath = context.GetSlicePath (bodyId);
    byte[] fill = new byte[64 * 1024];
    Array.Fill (fill, (byte)0xFF);

    using (FileStream stream = new (
      bodyPath, FileMode.Create, FileAccess.Write, FileShare.None
    )) {
      stream.Write (header, 0, header.Length);

      for (int index = 0; index < 512; index++) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMetaLarge (bodyId).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMetaLarge (bodyId).Error
    );

    long bodyBefore = GC.GetAllocatedBytesForCurrentThread ();
    var bodyResult = repository.ReadSliceMetaLarge (bodyId);
    long bodyAllocated =
      GC.GetAllocatedBytesForCurrentThread () - bodyBefore;

    Assert.Equal (ReadSliceError.None, bodyResult.Error);
    Assert.Equal ("alice", bodyResult.Meta.Identity);
    Assert.True (
      bodyAllocated < AllocationThreshold,
      $"large body allocation: {bodyAllocated}"
    );

    var unknownCreated = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, unknownCreated.Error);
    var unknownId = unknownCreated.Meta.Id;
    string unknownPath = context.GetSlicePath (unknownId);
    byte[] unknownHeader = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\nunknown: "
    );
    byte[] unknownFooter = Encoding.UTF8.GetBytes ("\n---");
    byte[] valueChunk = new byte[64 * 1024];
    Array.Fill (valueChunk, (byte)'x');

    using (FileStream stream = new (
      unknownPath, FileMode.Create, FileAccess.Write, FileShare.None
    )) {
      stream.Write (unknownHeader, 0, unknownHeader.Length);

      for (int index = 0; index < 16; index++) {
        stream.Write (valueChunk, 0, valueChunk.Length);
      }

      stream.Write (unknownFooter, 0, unknownFooter.Length);
    }

    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMetaLarge (unknownId).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMetaLarge (unknownId).Error
    );

    long unknownBefore = GC.GetAllocatedBytesForCurrentThread ();
    var unknownResult = repository.ReadSliceMetaLarge (unknownId);
    long unknownAllocated =
      GC.GetAllocatedBytesForCurrentThread () - unknownBefore;

    Assert.Equal (ReadSliceError.None, unknownResult.Error);
    Assert.Equal ("alice", unknownResult.Meta.Identity);
    Assert.True (
      unknownAllocated < AllocationThreshold,
      $"unknown value allocation: {unknownAllocated}"
    );
  }

  [Fact]
  public void ReadSlice_InvalidDelimitersFailWithoutReadingWholeFile () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMeta (id).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSliceMeta (id).Error
    );
    string path = context.GetSlicePath (id);
    byte[] fill = new byte[64 * 1024];
    Array.Fill (fill, (byte)'a');

    using (FileStream stream = new (
      path, FileMode.Create, FileAccess.Write, FileShare.None
    )) {
      stream.Write (Encoding.UTF8.GetBytes ("---x"), 0, 4);

      for (int index = 0; index < 128; index++) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    long openingBefore = GC.GetAllocatedBytesForCurrentThread ();
    var openingResult = repository.ReadSliceMetaLarge (id);
    long openingAllocated =
      GC.GetAllocatedBytesForCurrentThread () - openingBefore;

    Assert.Equal (ReadSliceError.FrontMatterMissing, openingResult.Error);
    Assert.True (
      openingAllocated < AllocationThreshold,
      $"invalid opening allocation: {openingAllocated}"
    );

    byte[] validHeader = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );

    using (FileStream stream = new (
      path, FileMode.Create, FileAccess.Write, FileShare.None
    )) {
      stream.Write (validHeader, 0, validHeader.Length);
      stream.Write (Encoding.UTF8.GetBytes ("x"), 0, 1);

      for (int index = 0; index < 128; index++) {
        stream.Write (fill, 0, fill.Length);
      }
    }

    long closingBefore = GC.GetAllocatedBytesForCurrentThread ();
    var closingResult = repository.ReadSliceMetaLarge (id);
    long closingAllocated =
      GC.GetAllocatedBytesForCurrentThread () - closingBefore;

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed, closingResult.Error
    );
    Assert.True (
      closingAllocated < AllocationThreshold,
      $"invalid closing allocation: {closingAllocated}"
    );
  }

  [Fact]
  public void ReadSlice_AcceptsPlainScalarKeysAndArchivePreservesLines () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string[] unknownLines = [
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
      + "\n" + string.Join ("\n", unknownLines) + "\n---";
    var id = context.SeedSlice (
      repository, "alice", Encoding.UTF8.GetBytes (header)
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal ("alice", read.Meta.Identity);

    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (id)
    );

    string archived = Encoding.UTF8.GetString (
      context.ReadSliceBytes (id)
    );
    string[] lines = archived.Split ('\n');

    Assert.Equal (4 + unknownLines.Length + 1, lines.Length);
    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith (
      "archived: ", lines[3], StringComparison.Ordinal
    );

    for (int index = 0; index < unknownLines.Length; index++) {
      Assert.Equal (unknownLines[index], lines[4 + index]);
    }

    Assert.Equal ("---", lines[^1]);
  }

  [Fact]
  public void ReadSlice_RejectsInvalidPlainScalarKeysWithoutModify () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] invalidLines = [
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

    foreach (string line in invalidLines) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + line + "\n---";
      byte[] bytes = Encoding.UTF8.GetBytes (text);

      context.WriteSliceBytes (id, bytes);

      var read = repository.ReadSliceMeta (id);

      Assert.Equal (ReadSliceError.FrontMatterMalformed, read.Error);
      Assert.Equal (default (SliceMeta), read.Meta);
      Assert.Equal (bytes, context.ReadSliceBytes (id));
    }
  }

  [Fact]
  public void ReadSlice_RejectsInvalidCalendarTimestamp () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] invalidTimestamps = [
      "2026-02-30T00:00:00Z",
      "2025-02-29T00:00:00Z",
      "0000-01-01T00:00:00Z",
    ];

    foreach (string timestamp in invalidTimestamps) {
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
          + "\narchived: " + invalidTimestamps[0] + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.TimestampInvalid,
      repository.ReadSliceMeta (id).Error
    );
  }

  [Fact]
  public void ReadSlice_UsesColonSeparatorAndParsedKeySemantics () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] validTexts = [
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity : alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\na:b: value\na: value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nbad key: one\nbad  key: two\n---",
    ];

    foreach (string text in validTexts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.None, repository.ReadSliceMeta (id).Error
      );
    }

    byte[] noSeparator = Encoding.UTF8.GetBytes (
      "---\nidentity:alice\ncreated: " + ValidCreated + "\n---"
    );
    context.WriteSliceBytes (id, noSeparator);

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed,
      repository.ReadSliceMeta (id).Error
    );
    Assert.Equal (noSeparator, context.ReadSliceBytes (id));

    string[] duplicateUnknownTexts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\na:b: value\na:b: value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nbad key: one\nbad key: two\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nUNKNOWN: two\n---",
    ];

    foreach (string text in duplicateUnknownTexts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.None, repository.ReadSliceMeta (id).Error
      );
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
    Assert.Equal (default (SliceMeta), read65.Meta);
  }

  [Fact]
  public void ReadSlice_DistinguishesAppendNoneFromAbsentField () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var exclusive = repository.CreateSlice ("alice");
    var appendNone = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, exclusive.Error);
    Assert.Equal (CreateSliceError.None, appendNone.Error);

    var exclusiveRead = repository.ReadSliceMeta (exclusive.Meta.Id);
    var appendNoneRead = repository.ReadSliceMeta (appendNone.Meta.Id);

    Assert.Equal (ReadSliceError.None, exclusiveRead.Error);
    Assert.Equal (ReadSliceError.None, appendNoneRead.Error);
    Assert.Equal (default, exclusiveRead.Meta.Append);
    Assert.Equal (SliceAppend.None, appendNoneRead.Meta.Append);

    string exclusiveText = Encoding.UTF8.GetString (
      context.ReadSliceBytes (exclusive.Meta.Id)
    );
    string appendText = Encoding.UTF8.GetString (
      context.ReadSliceBytes (appendNone.Meta.Id)
    );

    Assert.DoesNotContain (
      "append:", exclusiveText, StringComparison.Ordinal
    );
    Assert.Contains (
      "append: None\n", appendText, StringComparison.Ordinal
    );
  }

  [Fact]
  public void ReadSlice_LongUnknownKeyAcrossReadBlocksAllocatesBounded () {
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
  public void ReadSlice_LongStandardFieldValuesFailWithBoundedAllocation () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string longValue = new ('a', 70 * 1024);
    (string Text, ReadSliceError Error)[] cases = [
      (
        "---\nidentity: " + longValue + "\ncreated: " + ValidCreated
          + "\n---",
        ReadSliceError.IdentityInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + longValue + "\n---",
        ReadSliceError.TimestampInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\narchived: " + longValue + "\n---",
        ReadSliceError.TimestampInvalid
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\nappend: " + longValue + "\n---",
        ReadSliceError.AppendInvalid
      ),
    ];

    _ = repository.ReadSliceMeta (id);

    foreach (var item in cases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (item.Text));
      long before = GC.GetAllocatedBytesForCurrentThread ();
      var result = repository.ReadSliceMeta (id);
      long allocated =
        GC.GetAllocatedBytesForCurrentThread () - before;

      Assert.Equal (item.Error, result.Error);
      Assert.Equal (default (SliceMeta), result.Meta);
      Assert.True (
        allocated < AllocationThreshold,
        $"long standard value allocation: {allocated}"
      );
    }
  }

  [Fact]
  public void ReadSlice_AllocationDoesNotGrowWithBodySize () {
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
    byte[] smallBody = new byte[1024];
    byte[] largeBody = new byte[8 * 1024 * 1024];
    Array.Fill (largeBody, (byte)0x5A);
    File.WriteAllBytes (path, Concat (header, smallBody));
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMetaLarge (id).Error);
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMetaLarge (id).Error);

    long smallBefore = GC.GetAllocatedBytesForCurrentThread ();
    var smallResult = repository.ReadSliceMetaLarge (id);
    long smallAllocated =
      GC.GetAllocatedBytesForCurrentThread () - smallBefore;

    File.WriteAllBytes (path, Concat (header, largeBody));
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMetaLarge (id).Error);
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMetaLarge (id).Error);

    long largeBefore = GC.GetAllocatedBytesForCurrentThread ();
    var largeResult = repository.ReadSliceMetaLarge (id);
    long largeAllocated =
      GC.GetAllocatedBytesForCurrentThread () - largeBefore;

    Assert.Equal (ReadSliceError.None, smallResult.Error);
    Assert.Equal (ReadSliceError.None, largeResult.Error);
    Assert.True (
      smallAllocated < AllocationThreshold,
      $"small body allocation: {smallAllocated}"
    );
    Assert.True (
      largeAllocated < AllocationThreshold,
      $"large body allocation: {largeAllocated}"
    );
    Assert.True (
      largeAllocated - smallAllocated < 1024,
      $"small: {smallAllocated}, large: {largeAllocated}"
    );
  }

  [Fact]
  public void ReadSlice_RejectsArchivedWithAppendInEitherOrder () {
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
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    var layout = SliceFrontMatter.ReadFileLayout (handle);
    var fields = layout.Fields;
    uint bodyStart = layout.BodyStart;
    uint contentEnd = layout.ContentEnd;
    var error = layout.Error;

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", fields.Identity);
    Assert.Equal (ValidCreatedTime, fields.Created);
    Assert.Equal (default, fields.Append);
    Assert.Equal (default, fields.Archived);

    int identityStart = text.IndexOf ("identity:", StringComparison.Ordinal);
    int createdStart = text.IndexOf ("created:", StringComparison.Ordinal);
    int closingStart = text.IndexOf ("\n---", StringComparison.Ordinal) + 1;

    Assert.Equal ((uint)identityStart, layout.Lines.Identity.Start);
    Assert.Equal (
      (uint)(identityStart + "identity: alice\n".Length),
      layout.Lines.Identity.End
    );
    Assert.Equal ((uint)createdStart, layout.Lines.Created.Start);
    Assert.Equal (
      (uint)(createdStart + "created: ".Length + ValidCreated.Length + 1),
      layout.Lines.Created.End
    );
    Assert.True (layout.Lines.Append.IsEmpty);
    Assert.True (layout.Lines.Archived.IsEmpty);
    Assert.Equal ((uint)closingStart, contentEnd);
    Assert.Equal (
      "\nbody",
      Encoding.UTF8.GetString (
        bytes, (int)bodyStart, bytes.Length - (int)bodyStart
      )
    );
  }

  [Fact]
  public void ReadFileLayout_RejectsFilesAboveTwoMegabyteThresholdExceptLarge () {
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
        path, FileMode.Create, FileAccess.Write
      );

      stream.Write (header, 0, header.Length);
      stream.SetLength (length);
    }

    WriteFileOfLength (threshold);

    using var atHandle = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    var atThreshold = SliceFrontMatter.ReadFileLayout (atHandle);

    Assert.Equal (ReadSliceError.None, atThreshold.Error);

    WriteFileOfLength (threshold + 1);

    using var aboveHandle = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    var aboveThreshold = SliceFrontMatter.ReadFileLayout (aboveHandle);

    Assert.Equal (ReadSliceError.FileTooLarge, aboveThreshold.Error);
    using var largeHandle = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );

    Assert.Equal (
      ReadSliceError.None,
      SliceFrontMatter.ReadLargeFileLayout (largeHandle).Error
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FileTooLarge, read.Error);
    Assert.Equal (default (SliceMeta), read.Meta);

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

    using (FileStream stream = new (
      path, FileMode.Create, FileAccess.Write
    )) {
      stream.SetLength ((long)uint.MaxValue + 1);
    }

    using var handle = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    var layout = SliceFrontMatter.ReadFileLayout (handle);

    Assert.Equal (ReadSliceError.FileTooLarge, layout.Error);

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FileTooLarge, read.Error);
  }

  private static string BuildPadPrefixTo (int targetLength) {
    const string opening = "---\n";
    const string key = "pad: ";
    int remaining = targetLength - opening.Length - key.Length - 1;

    if (remaining <= 0) {
      throw new ArgumentOutOfRangeException (nameof (targetLength));
    }

    return opening + key + new string ('p', remaining) + "\n";
  }

  private static string BuildValidPrefixOfLength (int targetLength) {
    const string standard = "---\nidentity: alice\ncreated: "
      + ValidCreated + "\n";
    const string key = "pad: ";
    int remaining = targetLength - standard.Length - key.Length - 1;

    if (remaining <= 0) {
      throw new ArgumentOutOfRangeException (nameof (targetLength));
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
