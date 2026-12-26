// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Format;
using Omm.Slices;

using Xunit;

namespace Test.Storage;

public sealed class RepositoryWriteTests {
  private const string FixedUuid = "550e8400-e29b-41d4-a716-446655440000";
  private const string ValidCreated = "2026-12-07T05:43:14Z";
  private const int AllocationThreshold = 256 * 1024;
  private static readonly DateTime ValidCreatedTime = new (
    2026, 12, 7, 5, 43, 14, DateTimeKind.Utc
  );

  [Fact]
  public void Append_AllTiersWritePrefixAndSuffixAroundRawBytes () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    context.AddIdentity ("bob");
    var repository = context.Open ();
    byte[] content = [0xFF, (byte)' ', (byte)'A', (byte)'\n', (byte)' '];
    byte[] secondContent = [0x00, (byte)' ', 0xFE, (byte)'B'];

    foreach (var append in new[] {
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
    }) {
      var created = repository.CreateSliceAppend ("alice", append);

      Assert.Equal (CreateSliceError.None, created.Error);

      string writer = append is SliceAppend.None ? "alice" : "bob";
      byte[] oldBytes = context.ReadSliceBytes (created.Meta.Id);

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, writer, content)
      );
      byte[] firstBytes = context.ReadSliceBytes (created.Meta.Id);
      AssertAppendBytes (oldBytes, content, append, firstBytes);
      AssertNoLockOrTempFiles (context, created.Meta.Id);

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, "alice", secondContent)
      );
      byte[] secondBytes = context.ReadSliceBytes (created.Meta.Id);
      AssertAppendBytes (firstBytes, secondContent, append, secondBytes);
      AssertNoLockOrTempFiles (context, created.Meta.Id);
    }
  }

  [Fact]
  public void Append_RejectsExclusiveArchivedAndUndefinedWriters () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var exclusive = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, exclusive.Error);
    var exclusiveId = exclusive.Meta.Id;
    byte[] beforeExclusive = context.ReadSliceBytes (exclusiveId);

    Assert.Equal (
      AppendSliceError.NotAppendMode,
      repository.Append (exclusiveId, "alice", [0x41])
    );
    Assert.Equal (beforeExclusive, context.ReadSliceBytes (exclusiveId));

    var appended = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, appended.Error);

    Assert.Equal (
      AppendSliceError.WriterNotDefined,
      repository.Append (appended.Meta.Id, "nobody", [0x41])
    );
    Assert.Equal (
      AppendSliceError.WriterInvalid,
      repository.Append (appended.Meta.Id, null, [0x41])
    );
    Assert.Equal (
      AppendSliceError.WriterInvalid,
      repository.Append (appended.Meta.Id, "Bad..Name", [0x41])
    );

    Assert.Equal (
      ArchiveSliceError.None,
      repository.Archive (appended.Meta.Id)
    );
    byte[] archivedBytes = context.ReadSliceBytes (appended.Meta.Id);

    Assert.Equal (
      AppendSliceError.SliceArchived,
      repository.Append (appended.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (archivedBytes, context.ReadSliceBytes (appended.Meta.Id));
  }

  [Fact]
  public void Append_RevalidatesFrontMatterAndInvalidUuidDoesNotModify () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);
    byte[] original = context.ReadSliceBytes (created.Meta.Id);

    Assert.Equal (
      AppendSliceError.InvalidUuid,
      repository.Append (
        SliceId.TryParse (Encoding.UTF8.GetBytes (FixedUuid + "\n")),
        "alice",
        [0x41]
      )
    );
    Assert.Equal (
      AppendSliceError.InvalidUuid,
      repository.Append (SliceId.TryParse ("bad"u8), "alice", [0x41])
    );
    Assert.Equal (
      AppendSliceError.InvalidUuid,
      repository.Append (new SliceId (0, 0), "alice", [0x41])
    );
    Assert.Equal (original, context.ReadSliceBytes (created.Meta.Id));

    const string badHeader = "---\r\nidentity: alice\r\ncreated: "
      + ValidCreated + "\r\nappend: None\r\n---";
    context.WriteSliceBytes (
      created.Meta.Id, Encoding.UTF8.GetBytes (badHeader)
    );
    byte[] malformed = context.ReadSliceBytes (created.Meta.Id);

    Assert.Equal (
      AppendSliceError.FrontMatterMalformed,
      repository.Append (created.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (malformed, context.ReadSliceBytes (created.Meta.Id));

    const string invalidAppend = "---\nidentity: alice\ncreated: "
      + ValidCreated + "\nappend: shared\n---";
    context.WriteSliceBytes (
      created.Meta.Id, Encoding.UTF8.GetBytes (invalidAppend)
    );
    byte[] invalidAppendBytes = context.ReadSliceBytes (created.Meta.Id);

    Assert.Equal (
      AppendSliceError.AppendInvalid,
      repository.Append (created.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (
      invalidAppendBytes, context.ReadSliceBytes (created.Meta.Id)
    );
  }

  [Fact]
  public void AppendAndArchive_MapFrontMatterErrorsToWriteErrors () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    (string Text, AppendSliceError AppendError, ArchiveSliceError ArchiveError)[] cases = [
      (
        "body only",
        AppendSliceError.FrontMatterMissing,
        ArchiveSliceError.FrontMatterMissing
      ),
      (
        "---\r\nidentity: alice\r\ncreated: " + ValidCreated + "\r\n---",
        AppendSliceError.FrontMatterMalformed,
        ArchiveSliceError.FrontMatterMalformed
      ),
      (
        "---\nidentity: bad..name\ncreated: " + ValidCreated + "\n---",
        AppendSliceError.IdentityInvalid,
        ArchiveSliceError.IdentityInvalid
      ),
      (
        "---\nidentity: bob\ncreated: " + ValidCreated + "\n---",
        AppendSliceError.IdentityNotDefined,
        ArchiveSliceError.IdentityNotDefined
      ),
      (
        "---\nidentity: alice\ncreated: 2026-12-07 05:43:14\n---",
        AppendSliceError.TimestampInvalid,
        ArchiveSliceError.TimestampInvalid
      ),
      (
        "---\nidentity: alice\nidentity: alice\ncreated: "
          + ValidCreated + "\n---",
        AppendSliceError.DuplicateField,
        ArchiveSliceError.DuplicateField
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\narchived:\n---",
        AppendSliceError.ArchivedEmpty,
        ArchiveSliceError.ArchivedEmpty
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\narchived: 2026-12-08T05:43:14Z\nappend: None\n---",
        AppendSliceError.ArchivedAppendPresent,
        ArchiveSliceError.ArchivedAppendPresent
      ),
      (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\nappend: shared\n---",
        AppendSliceError.AppendInvalid,
        ArchiveSliceError.AppendInvalid
      ),
    ];

    foreach (var item in cases) {
      byte[] bytes = Encoding.UTF8.GetBytes (item.Text);

      context.WriteSliceBytes (id, bytes);

      Assert.Equal (
        item.AppendError, repository.Append (id, "alice", [0x41])
      );
      Assert.Equal (bytes, context.ReadSliceBytes (id));

      Assert.Equal (item.ArchiveError, repository.Archive (id));
      Assert.Equal (bytes, context.ReadSliceBytes (id));
    }
  }

  [Fact]
  public void AppendAndArchive_MissingIdentitiesDirectoryReturnsIdentitiesMissing () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] before = context.ReadSliceBytes (id);

    Directory.Delete (
      Path.Combine (context.RepositoryPath, "identities"), true
    );

    Assert.Equal (
      AppendSliceError.IdentitiesMissing,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (before, context.ReadSliceBytes (id));
    Assert.Equal (
      ArchiveSliceError.IdentitiesMissing,
      repository.Archive (id)
    );
    Assert.Equal (before, context.ReadSliceBytes (id));
  }

  [Fact]
  public void Archive_RewritesHeaderPreservesUnknownFieldsAndRawBody () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    const string header = "---\n"
      + "custom-first :  raw value  \n"
      + "identity: alice\n"
      + "unknown.one: keep?   \n"
      + "created: " + ValidCreated + "\n"
      + "append: divider\n"
      + "unknown-two: second:part\n"
      + "---";
    byte[] body = Concat (
      [0x0A],
      [0xFF, 0x00],
      Encoding.UTF8.GetBytes ("raw  \n---")
    );
    var id = context.SeedSlice (
      repository,
      "alice",
      Concat (Encoding.UTF8.GetBytes (header), body)
    );

    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (id)
    );

    byte[] archived = context.ReadSliceBytes (id);
    int headerEnd = FindHeaderEnd (archived);
    string archivedHeader = Encoding.UTF8.GetString (
      archived, 0, headerEnd
    );
    string[] lines = archivedHeader.Split ('\n');

    Assert.Equal (8, lines.Length);
    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith (
      "archived: ", lines[3], StringComparison.Ordinal
    );
    Assert.Matches (
      "^archived: [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      lines[3]
    );
    Assert.DoesNotContain (lines, IsAppendLine);
    Assert.Equal ("custom-first :  raw value  ", lines[4]);
    Assert.Equal ("unknown.one: keep?   ", lines[5]);
    Assert.Equal ("unknown-two: second:part", lines[6]);
    Assert.Equal ("---", lines[7]);
    Assert.Equal (body, archived[headerEnd..]);

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.True (read.IsArchived);
    Assert.Equal (ValidCreatedTime, read.ArchivedMeta.Created);
    AssertNoLockOrTempFiles (context, id);

    Assert.Equal (
      ArchiveSliceError.SliceAlreadyArchived,
      repository.Archive (id)
    );
    Assert.Equal (archived, context.ReadSliceBytes (id));
    Assert.Equal (
      AppendSliceError.SliceArchived,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (archived, context.ReadSliceBytes (id));

    static bool IsAppendLine (string line)
      => line.StartsWith ("append:", StringComparison.Ordinal);
  }

  [Fact]
  public void Archive_WorksForExclusiveAndPreservesBody () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string header = "---\nidentity: alice\ncreated: "
      + FormatTimestamp (created.Meta.Created) + "\n---";
    byte[] body = Concat (
      [0x0A, 0xFF],
      Encoding.UTF8.GetBytes ("exclusive raw\n")
    );
    context.WriteSliceBytes (
      id, Concat (Encoding.UTF8.GetBytes (header), body)
    );

    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (id)
    );

    byte[] archived = context.ReadSliceBytes (id);
    int headerEnd = FindHeaderEnd (archived);
    string archivedHeader = Encoding.UTF8.GetString (
      archived, 0, headerEnd
    );

    Assert.Contains (
      "archived: ", archivedHeader, StringComparison.Ordinal
    );
    Assert.DoesNotContain (
      "append:", archivedHeader, StringComparison.Ordinal
    );
    Assert.Equal (body, archived[headerEnd..]);
  }

  [Fact]
  public void Archive_RejectsInvalidAppendAndInvalidUuidWithoutModify () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] malformed = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: shared\n---\nbody"
    );
    context.WriteSliceBytes (id, malformed);

    Assert.Equal (
      ArchiveSliceError.AppendInvalid,
      repository.Archive (id)
    );
    Assert.Equal (malformed, context.ReadSliceBytes (id));

    Assert.Equal (
      ArchiveSliceError.InvalidUuid,
      repository.Archive (
        SliceId.TryParse (Encoding.UTF8.GetBytes (FixedUuid + "\n"))
      )
    );
    Assert.Equal (
      ArchiveSliceError.InvalidUuid,
      repository.Archive (SliceId.TryParse ("bad\n"u8))
    );
    Assert.Equal (
      ArchiveSliceError.InvalidUuid,
      repository.Archive (new SliceId (0, 0))
    );
    Assert.Equal (
      ArchiveSliceError.SliceNotFound,
      repository.Archive (SliceId.New ())
    );
    Assert.Equal (malformed, context.ReadSliceBytes (id));
  }

  [Fact]
  public void HeldLock_BlocksAppendAndArchiveUntilReleased () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    Assert.Equal (
      AppendSliceError.NotAppendMode,
      repository.Append (created.Meta.Id, "alice", [0x41])
    );

    var appended = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, appended.Error);
    var id = appended.Meta.Id;
    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", [0x41])
    );
    byte[] beforeLock = context.ReadSliceBytes (id);
    string lockPath = context.GetLockPath (id);

    using (var held = File.OpenHandle (
      lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None
    )) {
      Assert.Equal (
        AppendSliceError.LockTimeout,
        repository.Append (id, "alice", [0x42])
      );
      Assert.Equal (beforeLock, context.ReadSliceBytes (id));
      Assert.True (File.Exists (lockPath));

      Assert.Equal (
        ArchiveSliceError.LockTimeout,
        repository.Archive (id)
      );
      Assert.Equal (beforeLock, context.ReadSliceBytes (id));
      Assert.True (File.Exists (lockPath));
    }

    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", [0x43])
    );
    Assert.True (File.Exists (lockPath));
    AssertNoLockOrTempFiles (context, id);

    byte[] beforeArchive = context.ReadSliceBytes (id);

    using (var held = File.OpenHandle (
      lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None
    )) {
      Assert.Equal (
        ArchiveSliceError.LockTimeout,
        repository.Archive (id)
      );
      Assert.True (File.Exists (lockPath));
      Assert.Equal (beforeArchive, context.ReadSliceBytes (id));
    }

    Assert.Equal (
      ArchiveSliceError.None,
      repository.Archive (id)
    );
    Assert.True (File.Exists (lockPath));
    AssertNoLockOrTempFiles (context, id);
  }

  [Fact]
  public void AppendAndArchive_StreamLargeFileWithBoundedAllocation () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var warm = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, warm.Error);
    Assert.Equal (
      AppendSliceError.None,
      repository.Append (warm.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (warm.Meta.Id)
    );

    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);
    string header = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\nappend: None\nunknown: " + new string ('x', 1024 * 1024)
      + "\n---\n";
    byte[] headerBytes = Encoding.UTF8.GetBytes (header);
    byte[] bodyChunk = new byte[64 * 1024];
    Array.Fill (bodyChunk, (byte)0xFF);

    using (FileStream stream = new (
      path, FileMode.Create, FileAccess.Write, FileShare.None
    )) {
      stream.Write (headerBytes, 0, headerBytes.Length);

      for (int index = 0; index < 512; index++) {
        stream.Write (bodyChunk, 0, bodyChunk.Length);
      }
    }

    long beforeAppend = new FileInfo (path).Length;
    byte[] content = [0x43];
    long allocatedBefore = GC.GetAllocatedBytesForCurrentThread ();

    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", content)
    );

    long appendAllocated =
      GC.GetAllocatedBytesForCurrentThread () - allocatedBefore;

    Assert.True (
      appendAllocated < AllocationThreshold,
      $"append allocation: {appendAllocated}"
    );
    Assert.Equal (
      beforeAppend + 2 + content.Length,
      new FileInfo (path).Length
    );
    AssertNoLockOrTempFiles (context, id);

    allocatedBefore = GC.GetAllocatedBytesForCurrentThread ();

    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (id)
    );

    long archiveAllocated =
      GC.GetAllocatedBytesForCurrentThread () - allocatedBefore;

    Assert.True (
      archiveAllocated < AllocationThreshold,
      $"archive allocation: {archiveAllocated}"
    );

    var archivedRead = repository.ReadSliceMetaLarge (id);

    Assert.Equal (ReadSliceError.None, archivedRead.Error);
    Assert.True (archivedRead.IsArchived);
    Assert.Equal ("alice", archivedRead.ArchivedMeta.Identity);
    Assert.Equal (ValidCreatedTime, archivedRead.ArchivedMeta.Created);
    AssertNoLockOrTempFiles (context, id);

    using (FileStream stream = new (
      path, FileMode.Open, FileAccess.Read, FileShare.Read
    )) {
      byte[] prefix = new byte[256];
      int read = stream.Read (prefix, 0, prefix.Length);
      string text = Encoding.UTF8.GetString (prefix, 0, read);

      Assert.Contains ("unknown: ", text, StringComparison.Ordinal);
      stream.Seek (-3, SeekOrigin.End);
      byte[] tail = new byte[3];

      Assert.Equal (3, stream.Read (tail, 0, tail.Length));
      Assert.Equal (new byte[] { 0x0A, 0x0A, 0x43 }, tail);
    }
  }

  [Fact]
  public void Archive_PreservesBlankAndUnknownLinesByteForByte () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    const string header = "---\n"
      + "\n"
      + "custom:  raw  \n"
      + "created: " + ValidCreated + "\n"
      + "\n"
      + "append: divider\n"
      + "  indented: keep\n"
      + "identity: alice\n"
      + "   \n"
      + "last: tail:part\n"
      + "---";
    byte[] body = Concat (
      [0x0A, 0xFF, 0x00],
      Encoding.UTF8.GetBytes ("body\n")
    );
    var id = context.SeedSlice (
      repository, "alice", Concat (Encoding.UTF8.GetBytes (header), body)
    );

    Assert.Equal (
      ArchiveSliceError.None, repository.Archive (id)
    );

    byte[] archived = context.ReadSliceBytes (id);
    int headerEnd = FindHeaderEnd (archived);
    string archivedHeader = Encoding.UTF8.GetString (
      archived, 0, headerEnd
    );
    string[] lines = archivedHeader.Split ('\n');

    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith (
      "archived: ", lines[3], StringComparison.Ordinal
    );
    Assert.Matches (
      "^archived: [0-9]{4}-[0-9]{2}-[0-9]{2}T"
        + "[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      lines[3]
    );
    Assert.Equal ("---", lines[^1]);
    Assert.DoesNotContain (
      "append:", archivedHeader, StringComparison.Ordinal
    );

    string standardPrefix = "---\n"
      + "identity: alice\n"
      + "created: " + ValidCreated + "\n"
      + lines[3] + "\n";
    int standardLength = Encoding.UTF8.GetByteCount (standardPrefix);
    byte[] expectedPreserved = Encoding.UTF8.GetBytes (
      "\ncustom:  raw  \n\n  indented: keep\n   \nlast: tail:part\n"
    );
    int closingStart = headerEnd - 3;

    Assert.Equal (
      expectedPreserved, archived[standardLength..closingStart]
    );
    Assert.Equal (
      Concat (Encoding.UTF8.GetBytes ("---"), body),
      archived[closingStart..]
    );
  }

  private static string FormatTimestamp (DateTime value) {
    Span<byte> bytes = stackalloc byte[Timestamp.Size];
    int length = Timestamp.TryFormatTo (value, bytes);

    return Encoding.UTF8.GetString (bytes[..length]);
  }

  private static void AssertAppendBytes (
    byte[] previous,
    byte[] content,
    SliceAppend append,
    byte[] actual
  ) {
    byte[] prefix = Encoding.UTF8.GetBytes ("\n\n");
    int prefixEnd = previous.Length + prefix.Length;
    int contentEnd = prefixEnd + content.Length;

    Assert.True (actual.Length >= contentEnd);
    Assert.Equal (previous, actual[..previous.Length]);
    Assert.Equal (
      prefix, actual[previous.Length..prefixEnd]
    );
    Assert.Equal (content, actual[prefixEnd..contentEnd]);

    string suffix = Encoding.UTF8.GetString (actual[contentEnd..]);

    switch (append) {
      case SliceAppend.None:
        Assert.Equal ("", suffix);
        break;
      case SliceAppend.Divider:
        Assert.Equal ("\n\n---", suffix);
        break;
      case SliceAppend.Timestamp:
        Assert.Matches (
          "^\n\n> [0-9]{4}-[0-9]{2}-[0-9]{2}T"
            + "[0-9]{2}:[0-9]{2}:[0-9]{2}Z\n\n---$",
          suffix
        );
        break;
    }
  }

  private static int FindHeaderEnd (byte[] bytes) {
    int firstNewline = bytes.AsSpan ().IndexOf ((byte)'\n');

    if (firstNewline < 0) {
      throw new InvalidOperationException ("header has no opening line");
    }

    int position = firstNewline + 1;

    while (position <= bytes.Length) {
      int newline = bytes.AsSpan (position).IndexOf ((byte)'\n');
      int end = newline < 0 ? bytes.Length : position + newline;

      if (end - position == 3
        && bytes[position] == (byte)'-'
        && bytes[position + 1] == (byte)'-'
        && bytes[position + 2] == (byte)'-') {
        return position + 3;
      }

      if (newline < 0) {
        break;
      }

      position = end + 1;
    }

    throw new InvalidOperationException ("header has no closing fence");
  }

  private static byte[] Concat (params byte[][] parts) {
    using MemoryStream buffer = new ();

    foreach (byte[] part in parts) {
      buffer.Write (part, 0, part.Length);
    }

    return buffer.ToArray ();
  }

  private static void AssertNoLockOrTempFiles (
    SliceTestContext context, SliceId id) {
    string path = context.GetSlicePath (id);
    string directory = Path.GetDirectoryName (path)
      ?? throw new InvalidOperationException ("Path has no directory.");

    foreach (string file in Directory.GetFiles (directory)) {
      Assert.False (
        file.EndsWith (".lock", StringComparison.Ordinal),
        $"leftover lock: {file}"
      );
      Assert.False (
        file.EndsWith (".tmp", StringComparison.Ordinal),
        $"leftover temp: {file}"
      );
    }
  }
}
