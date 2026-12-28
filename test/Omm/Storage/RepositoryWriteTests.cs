// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Slices;

using Xunit;

namespace Test.Storage;

public sealed class RepositoryWriteTests {
  private const string FixedUuid = "550e8400-e29b-41d4-a716-446655440000";
  private const string ValidCreated = "2026-12-07T05:43:14Z";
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
  public void Append_AllAppendModesWritePrefixAndSuffixAroundRawBytes () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] content = [0xFF, (byte)' ', (byte)'A', (byte)'\n', (byte)' '];
    byte[] second_content = [0x00, (byte)' ', 0xFE, (byte)'B'];

    SliceAppend[] appends = [
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
    ];

    foreach (var append in appends) {
      var created = repository.CreateSliceAppend ("alice", append);

      Assert.Equal (CreateSliceError.None, created.Error);
      byte[] old_bytes = context.ReadSliceBytes (created.Meta.Id);

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, "alice", content)
      );
      byte[] first_bytes = context.ReadSliceBytes (created.Meta.Id);
      AssertAppendBytes (old_bytes, content, append, first_bytes);
      AssertNoTempFiles (context);
      Assert.True (File.Exists (context.GetLockPath (created.Meta.Id)));

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, "alice", second_content)
      );
      byte[] second_bytes = context.ReadSliceBytes (created.Meta.Id);
      AssertAppendBytes (first_bytes, second_content, append, second_bytes);
      AssertNoTempFiles (context);
    }
  }

  [Fact]
  public void Append_RejectsExclusiveArchivedAndInvalidIdentities () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    context.AddIdentity ("bob");
    var repository = context.Open ();
    var exclusive = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, exclusive.Error);
    var exclusive_id = exclusive.Meta.Id;
    byte[] before_exclusive = context.ReadSliceBytes (exclusive_id);

    Assert.Equal (
      AppendSliceError.NotAppendMode,
      repository.Append (exclusive_id, "alice", [0x41])
    );
    Assert.Equal (before_exclusive, context.ReadSliceBytes (exclusive_id));

    var appended = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, appended.Error);
    byte[] appended_bytes = context.ReadSliceBytes (appended.Meta.Id);

    Assert.Equal (
      AppendSliceError.IdentityNotDefined,
      repository.Append (appended.Meta.Id, "nobody", [0x41])
    );
    Assert.Equal (
      AppendSliceError.IdentityInvalid,
      repository.Append (appended.Meta.Id, "", [0x41])
    );
    Assert.Equal (
      AppendSliceError.IdentityInvalid,
      repository.Append (appended.Meta.Id, "Bad..Name", [0x41])
    );
    Assert.Equal (
      AppendSliceError.IdentityMismatch,
      repository.Append (appended.Meta.Id, "bob", [0x41])
    );
    Assert.Equal (appended_bytes, context.ReadSliceBytes (appended.Meta.Id));

    Assert.Equal (
      ArchiveSliceError.None,
      repository.Archive (appended.Meta.Id)
    );
    byte[] archived_bytes = context.ReadSliceBytes (appended.Meta.Id);

    Assert.Equal (
      AppendSliceError.SliceArchived,
      repository.Append (appended.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (archived_bytes, context.ReadSliceBytes (appended.Meta.Id));
    AssertNoTempFiles (context);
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

    const string bad_header = "---\r\nidentity: alice\r\ncreated: "
      + ValidCreated + "\r\nappend: None\r\n---";
    context.WriteSliceBytes (
      created.Meta.Id,
      Encoding.UTF8.GetBytes (bad_header)
    );
    byte[] malformed = context.ReadSliceBytes (created.Meta.Id);

    Assert.Equal (
      AppendSliceError.FrontMatterMalformed,
      repository.Append (created.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (malformed, context.ReadSliceBytes (created.Meta.Id));

    const string invalid_append = "---\nidentity: alice\ncreated: "
      + ValidCreated + "\nappend: shared\n---";
    context.WriteSliceBytes (
      created.Meta.Id,
      Encoding.UTF8.GetBytes (invalid_append)
    );
    byte[] invalid_append_bytes = context.ReadSliceBytes (created.Meta.Id);

    Assert.Equal (
      AppendSliceError.AppendInvalid,
      repository.Append (created.Meta.Id, "alice", [0x41])
    );
    Assert.Equal (
      invalid_append_bytes,
      context.ReadSliceBytes (created.Meta.Id)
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
    (
      string Text,
      AppendSliceError AppendError,
      ArchiveSliceError ArchiveError
    )[] cases = [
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
        AppendSliceError.IdentityMismatch,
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

    foreach (var (text, append_error, archive_error) in cases) {
      byte[] bytes = Encoding.UTF8.GetBytes (text);

      context.WriteSliceBytes (id, bytes);

      Assert.Equal (append_error, repository.Append (id, "alice", [0x41]));
      Assert.Equal (bytes, context.ReadSliceBytes (id));

      Assert.Equal (archive_error, repository.Archive (id));
      Assert.Equal (bytes, context.ReadSliceBytes (id));
    }
  }

  [Fact]
  public void AppendAndArchive_MissingIdentitiesReturnsIdentitiesMissing () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] before = context.ReadSliceBytes (id);

    Directory.Delete (
      Path.Combine (context.RepositoryPath, "identities"),
      true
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

    Assert.Equal (ArchiveSliceError.None, repository.Archive (id));

    byte[] archived = context.ReadSliceBytes (id);
    int header_end = FindHeaderEnd (archived);
    string archived_header = Encoding.UTF8.GetString (archived, 0, header_end);
    string[] lines = archived_header.Split ('\n');

    Assert.Equal (8, lines.Length);
    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith ("archived: ", lines[3], StringComparison.Ordinal);
    Assert.Matches (
      "^archived: [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      lines[3]
    );
    Assert.DoesNotContain (lines, IsAppendLine);
    Assert.Equal ("custom-first :  raw value  ", lines[4]);
    Assert.Equal ("unknown.one: keep?   ", lines[5]);
    Assert.Equal ("unknown-two: second:part", lines[6]);
    Assert.Equal ("---", lines[7]);
    Assert.Equal (body, archived[header_end..]);

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.True (read.IsArchived);
    Assert.Equal (_valid_created_time, read.ArchivedMeta.Created);
    AssertNoTempFiles (context);
    Assert.True (File.Exists (context.GetLockPath (id)));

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
      id,
      Concat (Encoding.UTF8.GetBytes (header), body)
    );

    Assert.Equal (ArchiveSliceError.None, repository.Archive (id));

    byte[] archived = context.ReadSliceBytes (id);
    int header_end = FindHeaderEnd (archived);
    string archived_header = Encoding.UTF8.GetString (archived, 0, header_end);

    Assert.Contains ("archived: ", archived_header, StringComparison.Ordinal);
    Assert.DoesNotContain (
      "append:",
      archived_header,
      StringComparison.Ordinal
    );
    Assert.Equal (body, archived[header_end..]);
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

    Assert.Equal (ArchiveSliceError.AppendInvalid, repository.Archive (id));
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
    byte[] before_lock = context.ReadSliceBytes (id);
    string lock_path = context.GetLockPath (id);

    using (
      var held = File.OpenHandle (
        lock_path,
        FileMode.OpenOrCreate,
        FileAccess.ReadWrite,
        FileShare.None
      )
    ) {
      Assert.Equal (
        AppendSliceError.LockTimeout,
        repository.Append (id, "alice", [0x42])
      );
      Assert.Equal (before_lock, context.ReadSliceBytes (id));
      Assert.True (File.Exists (lock_path));

      Assert.Equal (ArchiveSliceError.LockTimeout, repository.Archive (id));
      Assert.Equal (before_lock, context.ReadSliceBytes (id));
      Assert.True (File.Exists (lock_path));
    }

    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", [0x43])
    );
    Assert.True (File.Exists (lock_path));
    AssertNoTempFiles (context);

    byte[] before_archive = context.ReadSliceBytes (id);

    using (
      var held = File.OpenHandle (
        lock_path,
        FileMode.OpenOrCreate,
        FileAccess.ReadWrite,
        FileShare.None
      )
    ) {
      Assert.Equal (ArchiveSliceError.LockTimeout, repository.Archive (id));
      Assert.True (File.Exists (lock_path));
      Assert.Equal (before_archive, context.ReadSliceBytes (id));
    }

    Assert.Equal (ArchiveSliceError.None, repository.Archive (id));
    Assert.True (File.Exists (lock_path));
    AssertNoTempFiles (context);
  }

  [Fact]
  public void AppendAndArchive_LargeFileReturnsFileTooLarge () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);
    const string header = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\nappend: None\n---\n";
    byte[] header_bytes = Encoding.UTF8.GetBytes (header);

    using (
      FileStream stream = new (
        path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (header_bytes, 0, header_bytes.Length);
      stream.SetLength ((2L * 1024 * 1024) + 1);
    }

    byte[] original = context.ReadSliceBytes (id);
    byte[] content = [0x43];

    Assert.Equal (
      AppendSliceError.FileTooLarge,
      repository.Append (id, "alice", content)
    );
    Assert.Equal (ArchiveSliceError.FileTooLarge, repository.Archive (id));
    Assert.Equal (original, context.ReadSliceBytes (id));
    AssertNoTempFiles (context);
    Assert.True (File.Exists (context.GetLockPath (id)));

    Assert.Equal (
      ReadSliceError.FileTooLarge,
      repository.ReadSliceMeta (id).Error
    );

    var large = repository.ReadSliceMetaLarge (id);

    Assert.Equal (ReadSliceError.None, large.Error);
    Assert.False (large.IsArchived);
    Assert.Equal ("alice", large.Meta.Identity);
    Assert.Equal (_valid_created_time, large.Meta.Created);
    Assert.Equal (SliceAppend.None, large.Meta.Append);
  }

  [Fact]
  public void Append_AtTwoMegabyteLimitSucceedsThenArchiveIsTooLarge () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);
    const string header = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\nappend: None\n---\n";
    byte[] header_bytes = Encoding.UTF8.GetBytes (header);
    const long limit = 2L * 1024 * 1024;

    using (
      FileStream stream = new (
        path,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )
    ) {
      stream.Write (header_bytes, 0, header_bytes.Length);
      stream.SetLength (limit);
    }

    byte[] content = [0x43];

    Assert.Equal (limit, new FileInfo (path).Length);
    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", content)
    );
    Assert.Equal (
      limit + "\n\n".Length + content.Length,
      new FileInfo (path).Length
    );
    Assert.Equal (ArchiveSliceError.FileTooLarge, repository.Archive (id));
    Assert.Equal (
      ReadSliceError.FileTooLarge,
      repository.ReadSliceMeta (id).Error
    );

    var large = repository.ReadSliceMetaLarge (id);

    Assert.Equal (ReadSliceError.None, large.Error);
    Assert.Equal ("alice", large.Meta.Identity);
    Assert.Equal (SliceAppend.None, large.Meta.Append);
    AssertNoTempFiles (context);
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
      repository,
      "alice",
      Concat (Encoding.UTF8.GetBytes (header), body)
    );

    Assert.Equal (ArchiveSliceError.None, repository.Archive (id));

    byte[] archived = context.ReadSliceBytes (id);
    int header_end = FindHeaderEnd (archived);
    string archived_header = Encoding.UTF8.GetString (archived, 0, header_end);
    string[] lines = archived_header.Split ('\n');

    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: alice", lines[1]);
    Assert.Equal ("created: " + ValidCreated, lines[2]);
    Assert.StartsWith ("archived: ", lines[3], StringComparison.Ordinal);
    Assert.Matches (
      "^archived: [0-9]{4}-[0-9]{2}-[0-9]{2}T"
        + "[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      lines[3]
    );
    Assert.Equal ("---", lines[^1]);
    Assert.DoesNotContain (
      "append:",
      archived_header,
      StringComparison.Ordinal
    );

    string standard_prefix = "---\n"
      + "identity: alice\n"
      + "created: " + ValidCreated + "\n"
      + lines[3] + "\n";
    int standard_length = Encoding.UTF8.GetByteCount (standard_prefix);
    byte[] expected_preserved = Encoding.UTF8.GetBytes (
      "\ncustom:  raw  \n\n  indented: keep\n   \nlast: tail:part\n"
    );
    int closing_start = header_end - 3;

    Assert.Equal (
      expected_preserved,
      archived[standard_length..closing_start]
    );
    Assert.Equal (
      Concat (Encoding.UTF8.GetBytes ("---"), body),
      archived[closing_start..]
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
    int prefix_end = previous.Length + prefix.Length;
    int content_end = prefix_end + content.Length;

    Assert.True (actual.Length >= content_end);
    Assert.Equal (previous, actual[..previous.Length]);
    Assert.Equal (prefix, actual[previous.Length..prefix_end]);
    Assert.Equal (content, actual[prefix_end..content_end]);

    string suffix = Encoding.UTF8.GetString (actual[content_end..]);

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
      default:
        Assert.Fail ($"unexpected append: {append}");
        break;
    }
  }

  private static int FindHeaderEnd (byte[] bytes) {
    int first_newline = bytes.AsSpan ().IndexOf ((byte)'\n');

    if (first_newline < 0) {
      throw new InvalidOperationException ("header has no opening line");
    }

    int position = first_newline + 1;

    while (position <= bytes.Length) {
      int newline = bytes.AsSpan (position).IndexOf ((byte)'\n');
      int end = (newline < 0) switch {
        true => bytes.Length,
        false => position + newline,
      };

      bool is_closing_fence = end - position == 3
        && bytes[position] == (byte)'-'
        && bytes[position + 1] == (byte)'-'
        && bytes[position + 2] == (byte)'-';

      if (is_closing_fence) {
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

  private static void AssertNoTempFiles (SliceTestContext context) {
    string temp_directory = context.GetTempDirectory ();

    if (!Directory.Exists (temp_directory)) {
      return;
    }

    Assert.Empty (Directory.GetFileSystemEntries (temp_directory));
  }
}
