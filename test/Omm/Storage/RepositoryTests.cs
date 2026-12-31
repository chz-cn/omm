// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test.Storage;

public sealed class RepositoryTests {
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

  private static SliceId _fixed_id {
    get {
      var id = SliceId.TryParse (Encoding.UTF8.GetBytes (FixedUuid));

      Assert.True (id.IsValid);
      return id;
    }
  }

  [Fact]
  public void PublicValueTypes_CanBeConstructedAndFormattedByCallers () {
    using var context = new SliceTestContext ();
    var id = SliceId.New ();
    SliceMeta meta = new (id, "alice", _valid_created_time, SliceAppend.None);
    SliceMeta same = new (id, "alice", _valid_created_time, SliceAppend.None);
    SliceMeta case_variant = new (
      id,
      "ALICE",
      _valid_created_time,
      SliceAppend.None
    );
    ArchivedSliceMeta archived = new (
      id,
      "alice",
      _valid_created_time,
      _valid_created_time
    );
    ArchivedSliceMeta archived_variant = new (
      id,
      "ALICE",
      _valid_created_time,
      _valid_created_time.AddSeconds (1)
    );
    CreateSliceResult result = new (meta, null);
    CreateSliceResult error_result = new (CreateSliceError.IoFailure);

    Assert.Equal (meta, same);
    Assert.Equal (meta.GetHashCode (), same.GetHashCode ());
    Assert.NotEqual (meta, case_variant);
    Assert.NotEqual (archived, archived_variant);
    Assert.Equal (meta, result.Meta);
    Assert.Null (result.Path);
    Assert.Equal (CreateSliceError.None, result.Error);
    Assert.Equal (CreateSliceError.IoFailure, error_result.Error);
    Span<byte> append_text = stackalloc byte[SliceAppendText.MaxLength];
    int append_length = SliceAppendText.TryFormatTo (
      SliceAppend.Timestamp,
      append_text
    );

    Assert.Equal ("timestamp"u8.Length, append_length);
    Assert.Equal (
      SliceAppend.Timestamp,
      SliceAppendText.TryParse (append_text[..append_length])
    );
    var timestamp_value = new DateTime (
      2026,
      12,
      7,
      5,
      43,
      14,
      DateTimeKind.Utc
    );
    var timestamp = Timestamp.TryParse (
      Encoding.UTF8.GetBytes (FormatTimestamp (timestamp_value))
    );

    Assert.Equal (2026, timestamp.Year);

    var (repository, open_error) = Repository.TryOpen (context.RepositoryPath);

    Assert.Equal (OpenRepositoryError.None, open_error);
    Assert.Equal (Path.GetFullPath (context.RepositoryPath), repository.Root);
  }

  private static string FormatTimestamp (DateTime value) {
    Span<byte> bytes = stackalloc byte[Timestamp.Size];
    int length = Timestamp.TryFormatTo (value, bytes);

    return Encoding.UTF8.GetString (bytes[..length]);
  }

  [Fact]
  public void TryOpen_CreatesRootLockAndTempDirectories () {
    using var context = new SliceTestContext ();
    string target = Path.Combine (context.Path, "new-repo");

    var (repository, error) = Repository.TryOpen (target);

    Assert.Equal (OpenRepositoryError.None, error);
    Assert.Equal (Path.GetFullPath (target), repository.Root);
    Assert.True (Directory.Exists (target));
    Assert.True (Directory.Exists (Path.Combine (target, "lock")));
    Assert.True (Directory.Exists (Path.Combine (target, "tmp")));
    Assert.Equal (2, Directory.GetFileSystemEntries (target).Length);
  }

  [Fact]
  public void TryOpen_AcceptsExistingPathAndRejectsBlankPath () {
    using var context = new SliceTestContext ();
    var (existing, existing_error) = Repository.TryOpen (
      context.RepositoryPath
    );

    Assert.Equal (OpenRepositoryError.None, existing_error);
    Assert.Equal (Path.GetFullPath (context.RepositoryPath), existing.Root);
    Assert.Equal (
      OpenRepositoryError.InvalidPath,
      Repository.TryOpen ("  ").Error
    );
  }

  [Fact]
  public void SliceMeta_DefaultGetHashCodeDoesNotThrow () {
    SliceMeta meta = default;

    Assert.Equal (default, meta);
    Assert.Equal (meta.GetHashCode (), default (SliceMeta).GetHashCode ());
  }

  [Fact]
  public void SliceMetaAndArchivedSliceMeta_KeepFieldsSeparate () {
    var id = SliceId.New ();
    SliceMeta exclusive = new (id, "alice", _valid_created_time, default);
    SliceMeta append_only = new (
      id,
      "alice",
      _valid_created_time,
      SliceAppend.Divider
    );
    ArchivedSliceMeta archived_only = new (
      id,
      "alice",
      _valid_created_time,
      _valid_created_time.AddSeconds (1)
    );

    Assert.Equal (default, exclusive.Append);
    Assert.Equal (SliceAppend.Divider, append_only.Append);
    Assert.Equal (id, archived_only.Id);
    Assert.Equal ("alice", archived_only.Identity);
    Assert.Equal (_valid_created_time, archived_only.Created);
    Assert.Equal (_valid_created_time.AddSeconds (1), archived_only.Archived);
  }

  [Fact]
  public void TryOpen_CreatesMissingRepository () {
    using var context = new SliceTestContext ();
    string target = Path.Combine (context.Path, "missing");

    var (repository, error) = Repository.TryOpen (target);

    Assert.Equal (OpenRepositoryError.None, error);
    Assert.Equal (Path.GetFullPath (target), repository.Root);
    Assert.True (Directory.Exists (target));
  }

  [Fact]
  public void CreateSliceExclusive_ReturnsPathAndHeaderEndsAtFence () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var result = repository.CreateSlice ("alice");
    var id = result.Meta.Id;

    Assert.Equal (CreateSliceError.None, result.Error);
    Assert.Equal (context.GetSlicePath (id), result.Path);
    Assert.True (id.IsValid);
    Assert.Matches (
      "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$",
      id.ToString ()
    );
    Assert.Equal ("alice", result.Meta.Identity);
    Assert.Equal (default, result.Meta.Append);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      FormatTimestamp (result.Meta.Created)
    );

    byte[] bytes = context.ReadSliceBytes (id);
    string text = Encoding.UTF8.GetString (bytes);

    Assert.Equal (
      "---\nidentity: alice\ncreated: "
        + FormatTimestamp (result.Meta.Created) + "\n---",
      text
    );
    Assert.False (text.EndsWith ('\n'));
    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
  }

  [Fact]
  public void CreateSlice_LeavesLockDirectoryEmptyAndTempClean () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var result = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, result.Error);
    Assert.Empty (
      Directory.GetFileSystemEntries (context.GetLockDirectory ())
    );
    Assert.Empty (
      Directory.GetFileSystemEntries (context.GetTempDirectory ())
    );
  }

  [Fact]
  public void CreateSliceAppend_ExplicitAppendWritesAppendFieldAndNoPath () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    SliceAppend[] appends = [
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
    ];

    foreach (var append in appends) {
      var result = repository.CreateSliceAppend ("alice", append);

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Null (result.Path);
      Assert.Equal (append, result.Meta.Append);

      string expected_append = append switch {
        SliceAppend.None => "None",
        SliceAppend.Divider => "divider",
        SliceAppend.Timestamp => "timestamp",
        _ => throw new InvalidOperationException (),
      };
      string text = Encoding.UTF8.GetString (
        context.ReadSliceBytes (result.Meta.Id)
      );

      Assert.Equal (
        "---\nidentity: alice\ncreated: "
          + FormatTimestamp (result.Meta.Created)
          + "\nappend: " + expected_append + "\n---",
        text
      );
    }
  }

  [Fact]
  public void CreateSlice_RejectsInvalidAppendValue () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var invalid_append = repository.CreateSliceAppend (
      "alice",
      (SliceAppend)99
    );

    Assert.Equal (CreateSliceError.AppendInvalid, invalid_append.Error);
    Assert.Null (invalid_append.Path);
    Assert.Equal (0, context.CountSliceFiles ());
  }

  [Fact]
  public void CreateSliceAppend_RejectsUndefinedAppendValue () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var result = repository.CreateSliceAppend ("alice", default);

    Assert.Equal (CreateSliceError.AppendInvalid, result.Error);
    Assert.Null (result.Path);
    Assert.Equal (0, context.CountSliceFiles ());
    Assert.Empty (
      Directory.GetFileSystemEntries (context.GetLockDirectory ())
    );
    Assert.Empty (
      Directory.GetFileSystemEntries (context.GetTempDirectory ())
    );
  }

  [Fact]
  public void CreateSlice_RejectsMissingAndUndefinedIdentity () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();

    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSlice ("alice").Error
    );

    context.AddIdentity ("alice");

    Assert.Equal (
      CreateSliceError.IdentityNotDefined,
      repository.CreateSlice ("bob").Error
    );
  }

  [Fact]
  public void CreateSlice_RejectsInvalidIdentityNames () {
    using var context = new SliceTestContext ();
    string[] invalid_names = [
      "Alice",
      "bad_name",
      "bad..name",
      "bad name",
      "bad!name",
      "..",
      ".",
    ];

    foreach (string name in invalid_names) {
      context.AddIdentity (name);
    }

    var repository = context.Open ();

    foreach (string name in invalid_names) {
      var result = repository.CreateSlice (name);

      Assert.Equal (CreateSliceError.IdentityInvalid, result.Error);
      Assert.Null (result.Path);
    }
  }

  [Fact]
  public void CreateSlice_AcceptsValidIdentityNames () {
    using var context = new SliceTestContext ();
    string[] valid_names = ["alice", "a-b", "a.b", "-", "a1.b2-c3"];

    foreach (string name in valid_names) {
      context.AddIdentity (name);
    }

    var repository = context.Open ();

    foreach (string name in valid_names) {
      var result = repository.CreateSlice (name);

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.NotNull (result.Path);
    }
  }

  [Fact]
  public void ReadSliceMeta_RejectsInvalidUuidWithoutReadingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] bytes = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    var id = context.SeedSlice (repository, "alice", bytes);

    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSliceMeta (SliceId.TryParse ("not-a-uuid"u8)).Error
    );
    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSliceMeta (SliceId.TryParse ("bad\n"u8)).Error
    );
    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSliceMeta (new SliceId (0, 0)).Error
    );
    var newline_id = SliceId.TryParse (
      Encoding.UTF8.GetBytes (FixedUuid + "\n")
    );

    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSliceMeta (newline_id).Error
    );
    Assert.Equal (bytes, context.ReadSliceBytes (id));
  }

  [Fact]
  public void ReadSliceMeta_RejectsMissingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSliceMeta (_fixed_id).Error
    );
  }

  [Fact]
  public void ReadSliceMetaLarge_RejectsInvalidUuidAndMissingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSliceMetaLarge (SliceId.TryParse ("bad"u8)).Error
    );
    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSliceMetaLarge (_fixed_id).Error
    );
  }

  [Fact]
  public void ReadSliceMeta_AllowsUnknownFieldsBlankLinesAndSpaces () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    const string text = "---\n"
      + "  unknown-one  :   keep me   \n"
      + "identity  :   alice   \n"
      + "\n"
      + "   \n"
      + "created: " + ValidCreated + "\n"
      + "unknown.two: value:with:colon\n"
      + "---";
    var id = context.SeedSlice (
      repository,
      "alice",
      Encoding.UTF8.GetBytes (text)
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal ("alice", read.Meta.Identity);
    Assert.Equal (_valid_created_time, read.Meta.Created);
    Assert.Equal (default, read.Meta.Append);
  }

  [Fact]
  public void ReadSliceMeta_ReadsMetadataWithoutDecodingInvalidLargeBody () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    using MemoryStream buffer = new ();

    buffer.Write (header, 0, header.Length);
    buffer.WriteByte ((byte)'\n');
    buffer.Write ([0xFF, 0xFE, 0x00], 0, 3);

    byte[] chunk = new byte[4096];

    for (int index = 0; index < 64; index += 1) {
      buffer.Write (chunk, 0, chunk.Length);
    }

    var id = context.SeedSlice (repository, "alice", buffer.ToArray ());

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal ("alice", read.Meta.Identity);
  }

  [Fact]
  public void ReadSliceMeta_ReadsFrontMatterLargerThanReadPage () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string text = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\nunknown: " + new string ('x', 10000) + "\n---";
    var id = context.SeedSlice (
      repository,
      "alice",
      Encoding.UTF8.GetBytes (text)
    );

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, read.Error);
    Assert.Equal ("alice", read.Meta.Identity);
  }

  [Fact]
  public void ReadSliceMeta_AcceptsClosingFenceAtEofAndWithLf () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    var id = context.SeedSlice (repository, "alice", header);

    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);

    byte[] with_lf = Concat (header, [0x0A, 0xFF, 0x00]);
    context.WriteSliceBytes (id, with_lf);

    Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
  }

  [Fact]
  public void ReadSliceMeta_RejectsMissingFencesAndCrlf () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] missing_cases = [
      "body only",
      " ---\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "--- \nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---x\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---",
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n",
    ];

    foreach (string text in missing_cases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMissing,
        repository.ReadSliceMeta (id).Error
      );
    }

    string[] crlf_cases = [
      "---\r\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\r\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated + "\r\n---",
    ];

    foreach (string text in crlf_cases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMalformed,
        repository.ReadSliceMeta (id).Error
      );
    }
  }

  [Fact]
  public void ReadSliceMeta_RejectsInvalidUtf8AndMalformedLines () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] invalid_utf8 = Concat (
      Encoding.UTF8.GetBytes (
        "---\nidentity: alice\ncreated: " + ValidCreated + "\nunknown: "
      ),
      [0xFF],
      Encoding.UTF8.GetBytes ("\n---")
    );

    context.WriteSliceBytes (id, invalid_utf8);

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed,
      repository.ReadSliceMeta (id).Error
    );

    string[] malformed_lines = [
      "broken",
      "---x",
      "--- ",
      "- bad: value",
      "[bad]: value",
      ": value",
      "\"bad\": value",
      "{bad}: value",
    ];

    foreach (string line in malformed_lines) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + line + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMalformed,
        repository.ReadSliceMeta (id).Error
      );
    }
  }

  [Fact]
  public void ReadSliceMeta_RejectsDuplicateFields () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] texts = [
      "---\nidentity: alice\nidentity: alice\ncreated: "
        + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\ncreated: " + ValidCreated + "\n---",
    ];

    foreach (string text in texts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.DuplicateField,
        repository.ReadSliceMeta (id).Error
      );
    }

    string[] unknown_duplicates = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nunknown: two\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nUNKNOWN: two\n---",
    ];

    foreach (string text in unknown_duplicates) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (ReadSliceError.None, repository.ReadSliceMeta (id).Error);
    }
  }

  [Fact]
  public void ReadSliceMeta_MatchesNamesAndAppendValuesCaseSensitively () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;

    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\nappend: divider\n---"
      )
    );

    var canonical = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, canonical.Error);
    Assert.Equal ("alice", canonical.Meta.Identity);
    Assert.Equal (_valid_created_time, canonical.Meta.Created);
    Assert.Equal (SliceAppend.Divider, canonical.Meta.Append);

    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nIDENTITY: alice\nCreated: " + ValidCreated
          + "\naPpEnD: divider\n---"
      )
    );

    var upper_keys = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.FrontMatterMissing, upper_keys.Error);
    Assert.Equal (default, upper_keys.Meta);

    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nidentity: alice\ncreated: " + ValidCreated
          + "\nappend: DIVIDER\n---"
      )
    );

    var upper_value = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.AppendInvalid, upper_value.Error);
    Assert.Equal (default, upper_value.Meta);
  }

  [Fact]
  public void CreateSlice_MatchesIdentityDirectoryCaseSensitively () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("Alice");
    var repository = context.Open ();

    var result = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.IdentityNotDefined, result.Error);
    Assert.Null (result.Path);
    Assert.Equal (0, context.CountSliceFiles ());

    context.AddIdentity ("bob");

    var exact = repository.CreateSlice ("bob");

    Assert.Equal (CreateSliceError.None, exact.Error);
    Assert.NotNull (exact.Path);
  }

  [Fact]
  public void ReadSliceMeta_RejectsMissingRequiredFieldsAndBadTimestamps () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string[] missing_required = [
      "---\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\n---",
      "---\nidentity:\ncreated: " + ValidCreated + "\n---",
    ];

    foreach (string text in missing_required) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMissing,
        repository.ReadSliceMeta (id).Error
      );
    }

    string[] bad_timestamps = [
      "---\nidentity: alice\ncreated: 2026-12-07 05:43:14\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived: 2026-12-07T05:43:14+08:00\n---",
    ];

    foreach (string text in bad_timestamps) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.TimestampInvalid,
        repository.ReadSliceMeta (id).Error
      );
    }
  }

  [Fact]
  public void ReadSliceMeta_ValidatesAppendAndArchivedFields () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    (string Value, SliceAppend Append)[] valid = [
      ("None", SliceAppend.None),
      ("divider", SliceAppend.Divider),
      ("timestamp", SliceAppend.Timestamp),
    ];

    foreach (var (value, append) in valid) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: " + value + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      var read = repository.ReadSliceMeta (id);

      Assert.Equal (ReadSliceError.None, read.Error);
      Assert.Equal (append, read.Meta.Append);
    }

    string[] invalid_append_values = [
      "none",
      "NONE",
      "DIVIDER",
      "TIMESTAMP",
      "exclusive",
      "shared",
      "",
    ];

    foreach (string value in invalid_append_values) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: " + value + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.AppendInvalid,
        repository.ReadSliceMeta (id).Error
      );
    }

    const string archived = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\narchived: 2026-12-08T05:43:14Z\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (archived));

    var archived_result = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.None, archived_result.Error);
    Assert.True (archived_result.IsArchived);
    Assert.Equal ("alice", archived_result.ArchivedMeta.Identity);
    Assert.Equal (_valid_created_time, archived_result.ArchivedMeta.Created);
    Assert.Equal (
      new DateTime (2026, 12, 8, 5, 43, 14, DateTimeKind.Utc),
      archived_result.ArchivedMeta.Archived
    );

    string[] archived_invalid = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived:\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived: 2026-12-08T05:43:14Z\nappend: None\n---",
    ];
    ReadSliceError[] expected = [
      ReadSliceError.ArchivedEmpty,
      ReadSliceError.ArchivedAppendPresent,
    ];

    for (int index = 0; index < archived_invalid.Length; index += 1) {
      context.WriteSliceBytes (
        id,
        Encoding.UTF8.GetBytes (archived_invalid[index])
      );

      Assert.Equal (expected[index], repository.ReadSliceMeta (id).Error);
    }
  }

  [Fact]
  public void ReadSliceMeta_ValidatesIdentityAgainstDirectories () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    const string header = "---\nidentity: alice\ncreated: "
      + ValidCreated + "\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (header));
    Directory.Delete (
      Path.Combine (context.RepositoryPath, "identities"),
      true
    );

    Assert.Equal (
      ReadSliceError.IdentitiesMissing,
      repository.ReadSliceMeta (id).Error
    );

    context.AddIdentity ("alice");
    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nidentity: bob\ncreated: " + ValidCreated + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.IdentityNotDefined,
      repository.ReadSliceMeta (id).Error
    );

    context.AddIdentity ("bad..name");
    context.WriteSliceBytes (
      id,
      Encoding.UTF8.GetBytes (
        "---\nidentity: bad..name\ncreated: " + ValidCreated + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.IdentityInvalid,
      repository.ReadSliceMeta (id).Error
    );
  }

  [Fact]
  public void SliceOperations_DoNotReadOmmMapOrIdentityFiles () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    File.WriteAllText (
      Path.Combine (context.RepositoryPath, "omm.map"),
      "broken"
    );
    File.WriteAllText (
      Path.Combine (context.RepositoryPath, "identities", "alice", "card.md"),
      "not parsed"
    );

    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSliceMeta (created.Meta.Id).Error
    );
  }

  [Fact]
  public void DefaultRepository_ReportsUninitializedPathErrors () {
    Repository repository = default;
    var parsed = SliceId.TryParse (Encoding.UTF8.GetBytes (FixedUuid));

    Assert.Null (repository.Root);
    Assert.Null (repository.ToString ());
    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSliceMeta (parsed).Error
    );
    Assert.Equal (
      AppendSliceError.LockDirectoryNotFound,
      repository.Append (parsed, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.LockDirectoryNotFound,
      repository.Archive (parsed)
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSlice ("alice").Error
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSliceAppend ("alice", SliceAppend.None).Error
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSliceAppend ("alice").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryNotFound,
      Link.ReadMap (repository.Root!).Error
    );
    Assert.Equal (
      ReadMapError.RepositoryNotFound,
      Link.GetMapInfo (repository.Root!, "project").Error
    );
  }

  [Fact]
  public void DeletedRepositoryRoot_ReportsMissingPathErrors () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    var parsed = SliceId.TryParse (Encoding.UTF8.GetBytes (id.ToString ()));

    Directory.Delete (context.RepositoryPath, true);

    Assert.Equal (context.RepositoryPath, repository.Root);
    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSliceMeta (parsed).Error
    );
    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSliceMeta (_fixed_id).Error
    );
    Assert.Equal (
      AppendSliceError.LockDirectoryNotFound,
      repository.Append (parsed, "alice", [0x41])
    );
    Assert.Equal (
      AppendSliceError.LockDirectoryNotFound,
      repository.Append (_fixed_id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.LockDirectoryNotFound,
      repository.Archive (parsed)
    );
    Assert.Equal (
      ArchiveSliceError.LockDirectoryNotFound,
      repository.Archive (_fixed_id)
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSlice ("alice").Error
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSliceAppend ("alice", SliceAppend.None).Error
    );
    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSliceAppend ("alice").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryNotFound,
      Link.ReadMap (context.RepositoryPath).Error
    );
    Assert.Equal (
      ReadMapError.RepositoryNotFound,
      Link.GetMapInfo (context.RepositoryPath, "project").Error
    );
  }

  [Fact]
  public void RepositoryPathValidation_MapsInvalidPathsToPathErrors () {
    using var context = new SliceTestContext ();
    string[] invalid_paths = [
      " ",
      "bad\0path",
      new string ('a', 40000),
    ];

    if (OperatingSystem.IsWindows ()) {
      invalid_paths = [
        .. invalid_paths,
        "C:\\bad|path",
        "C:\\bad<path",
        "C:\\bad:name\\repo",
      ];
    }

    foreach (string path in invalid_paths) {
      Assert.Equal (
        OpenRepositoryError.InvalidPath,
        Repository.TryOpen (path).Error
      );
    }
  }

  private static byte[] Concat (params byte[][] parts) {
    using MemoryStream buffer = new ();

    foreach (byte[] part in parts) {
      buffer.Write (part, 0, part.Length);
    }

    return buffer.ToArray ();
  }
}
