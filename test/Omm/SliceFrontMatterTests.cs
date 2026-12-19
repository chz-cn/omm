// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using Omm.Slices;

using Xunit;

namespace Test;

public sealed class SliceFrontMatterTests {
  private const string ValidCreated = "2026-12-07T05:43:14Z";
  private const int AllocationThreshold = 64 * 1024;

  [Fact]
  public void ReadSlice_EmptyFileReturnsFrontMatterMissing () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);

    SliceId id = created.Meta.Id;
    context.WriteSliceBytes (id, []);

    var (meta, error) = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.FrontMatterMissing, error);
    Assert.Equal (default (SliceMeta), meta);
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
    string[] texts = [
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
      SliceId id = context.SeedSlice (
        repository, "alice", Encoding.UTF8.GetBytes (text)
      );

      var (meta, error) = repository.ReadSlice (id);

      Assert.Equal (ReadSliceError.None, error);
      Assert.Equal ("alice", meta.Identity);
      Assert.Equal (ValidCreated, meta.Created);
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

    SliceId id = context.SeedSlice (repository, "alice", atEof);

    var atEofRead = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, atEofRead.Error);
    Assert.Equal ("alice", atEofRead.Meta.Identity);

    byte[] withLf = Concat (atEof, [0x0A, 0xFF, 0x00]);
    context.WriteSliceBytes (id, withLf);

    var withLfRead = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, withLfRead.Error);
    Assert.Equal ("alice", withLfRead.Meta.Identity);

    byte[] withNonLf = Concat (atEof, Encoding.UTF8.GetBytes ("x body"));
    context.WriteSliceBytes (id, withNonLf);

    var withNonLfRead = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.FrontMatterMalformed, withNonLfRead.Error);
    Assert.Equal (default (SliceMeta), withNonLfRead.Meta);
    Assert.Equal (withNonLf, context.ReadSliceBytes (id));
  }

  [Fact]
  public void ReadSlice_LargeBodyAndUnknownValueAllocationsStayBounded () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var bodyCreated = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, bodyCreated.Error);
    SliceId bodyId = bodyCreated.Meta.Id;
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
      ReadSliceError.None, repository.ReadSlice (bodyId).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSlice (bodyId).Error
    );

    long bodyBefore = GC.GetAllocatedBytesForCurrentThread ();
    var bodyResult = repository.ReadSlice (bodyId);
    long bodyAllocated =
      GC.GetAllocatedBytesForCurrentThread () - bodyBefore;

    Assert.Equal (ReadSliceError.None, bodyResult.Error);
    Assert.Equal ("alice", bodyResult.Meta.Identity);
    Assert.True (
      bodyAllocated < AllocationThreshold,
      $"large body allocation: {bodyAllocated}"
    );

    var unknownCreated = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, unknownCreated.Error);
    SliceId unknownId = unknownCreated.Meta.Id;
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
      ReadSliceError.None, repository.ReadSlice (unknownId).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSlice (unknownId).Error
    );

    long unknownBefore = GC.GetAllocatedBytesForCurrentThread ();
    var unknownResult = repository.ReadSlice (unknownId);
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
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    Assert.Equal (
      ReadSliceError.None, repository.ReadSlice (id).Error
    );
    Assert.Equal (
      ReadSliceError.None, repository.ReadSlice (id).Error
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
    var openingResult = repository.ReadSlice (id);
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
    var closingResult = repository.ReadSlice (id);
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
    SliceId id = context.SeedSlice (
      repository, "alice", Encoding.UTF8.GetBytes (header)
    );

    var read = repository.ReadSlice (id);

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
      "archived: ", lines[3], StringComparison.OrdinalIgnoreCase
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
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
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

      var (meta, error) = repository.ReadSlice (id);

      Assert.Equal (ReadSliceError.FrontMatterMalformed, error);
      Assert.Equal (default (SliceMeta), meta);
      Assert.Equal (bytes, context.ReadSliceBytes (id));
    }
  }

  [Fact]
  public void ReadSlice_UsesColonSeparatorAndParsedKeySemantics () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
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
        ReadSliceError.None, repository.ReadSlice (id).Error
      );
    }

    byte[] noSeparator = Encoding.UTF8.GetBytes (
      "---\nidentity:alice\ncreated: " + ValidCreated + "\n---"
    );
    context.WriteSliceBytes (id, noSeparator);

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed,
      repository.ReadSlice (id).Error
    );
    Assert.Equal (noSeparator, context.ReadSliceBytes (id));

    string[] duplicateTexts = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\na:b: value\na:b: value\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nbad key: one\nbad key: two\n---",
    ];

    foreach (string text in duplicateTexts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.DuplicateField, repository.ReadSlice (id).Error
      );
    }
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
