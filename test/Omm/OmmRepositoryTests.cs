// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Format;
using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test;

public sealed class OmmRepositoryTests {
  private const string FixedUuid
    = "550e8400-e29b-41d4-a716-446655440000";
  private const string ValidCreated = "2026-12-07T05:43:14Z";

  private static SliceId FixedId {
    get {
      Assert.True (SliceId.TryParse (FixedUuid, out SliceId id));
      return id;
    }
  }

  [Fact]
  public void PublicValueTypes_CanBeConstructedAndFormattedByCallers () {
    using var context = new SliceTestContext ();
    SliceId id = SliceId.New ();
    SliceMeta meta = new (
      id, "alice", ValidCreated, SliceAppend.None, null
    );
    SliceMeta same = new (
      id, "alice", ValidCreated, SliceAppend.None, null
    );
    SliceMeta caseVariant = new (
      id, "ALICE", ValidCreated, SliceAppend.None, null
    );
    SliceMeta archived = new (
      id, "alice", ValidCreated, null, ValidCreated
    );
    SliceMeta archivedVariant = new (
      id, "ALICE", ValidCreated, null, "2026-12-07t05:43:14z"
    );
    CreateSliceResult result = new (meta, null, CreateSliceError.None);
    CreateSliceResult errorResult = new (CreateSliceError.IoFailure);

    Assert.Equal (meta, same);
    Assert.Equal (meta, caseVariant);
    Assert.Equal (meta.GetHashCode (), caseVariant.GetHashCode ());
    Assert.Equal (archived, archivedVariant);
    Assert.Equal (archived.GetHashCode (), archivedVariant.GetHashCode ());
    Assert.Equal (meta, result.Meta);
    Assert.Null (result.Path);
    Assert.Equal (CreateSliceError.None, result.Error);
    Assert.Equal (CreateSliceError.IoFailure, errorResult.Error);
    Assert.Equal (SliceAppend.Timestamp, ParseAppend (
      SliceAppendText.Format (SliceAppend.Timestamp)
    ));
    Assert.True (
      Timestamp.TryParse (
        Timestamp.Format (new DateTime (
          2026, 12, 7, 5, 43, 14, DateTimeKind.Utc
        )),
        out DateTime timestamp
      )
    );
    Assert.Equal (2026, timestamp.Year);
    Repository repository = new (context.RepositoryPath);

    Assert.Equal (context.RepositoryPath, repository.Root);
    Assert.True (repository.IsOpened);
  }

  private static SliceAppend ParseAppend (string text) {
    Assert.True (SliceAppendText.TryParse (text, out SliceAppend append));

    return append;
  }

  [Fact]
  public void CreateRepository_CreatesOnlyDirectory () {
    using var context = new SliceTestContext ();
    string target = Path.Combine (context.Path, "new-repo");

    var (repository, error) = Repository.Create (target);

    Assert.Equal (CreateRepositoryError.None, error);
    Assert.Equal (Path.GetFullPath (target), repository.Root);
    Assert.True (Directory.Exists (target));
    Assert.Empty (Directory.GetFileSystemEntries (target));
  }

  [Fact]
  public void CreateRepository_RejectsExistingPathAndBlankPath () {
    using var context = new SliceTestContext ();

    Assert.Equal (
      CreateRepositoryError.PathAlreadyExists,
      Repository.Create (context.RepositoryPath).Error
    );
    Assert.Equal (
      CreateRepositoryError.PathInvalid,
      Repository.Create ("  ").Error
    );
  }

  [Fact]
  public void TryOpen_RejectsMissingRepository () {
    using var context = new SliceTestContext ();

    Assert.Equal (
      OpenRepositoryError.RepositoryNotFound,
      Repository.TryOpen (
        Path.Combine (context.Path, "missing"), out _
      )
    );
  }

  [Fact]
  public void CreateSliceExclusive_ReturnsPathAndHeaderEndsAtFence () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var result = repository.CreateSliceExclusive ("alice");
    SliceId id = result.Meta.Id;

    Assert.Equal (CreateSliceError.None, result.Error);
    Assert.Equal (context.GetSlicePath (id), result.Path);
    Assert.True (id.IsValid);
    Assert.Matches (
      "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$",
      id.Format ()
    );
    Assert.Equal ("alice", result.Meta.Identity);
    Assert.Null (result.Meta.Append);
    Assert.False (result.Meta.IsArchived);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      result.Meta.Created
    );

    byte[] bytes = context.ReadSliceBytes (id);
    string text = Encoding.UTF8.GetString (bytes);

    Assert.Equal (
      "---\nidentity: alice\ncreated: " + result.Meta.Created + "\n---",
      text
    );
    Assert.False (text.EndsWith ('\n'));
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSlice (id).Error
    );
  }

  [Fact]
  public void CreateSlice_ExplicitAppendTiersWriteAppendFieldAndNoPath () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    foreach (SliceAppend append in new[] {
      SliceAppend.None,
      SliceAppend.Divider,
      SliceAppend.Timestamp,
    }) {
      var result = repository.CreateSlice ("alice", append);

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Null (result.Path);
      Assert.Equal (append, result.Meta.Append);
      Assert.False (result.Meta.IsArchived);

      string expectedAppend = append switch {
        SliceAppend.None => "None",
        SliceAppend.Divider => "divider",
        SliceAppend.Timestamp => "timestamp",
        _ => "",
      };
      string text = Encoding.UTF8.GetString (
        context.ReadSliceBytes (result.Meta.Id)
      );

      Assert.Equal (
        "---\nidentity: alice\ncreated: " + result.Meta.Created
          + "\nappend: " + expectedAppend + "\n---",
        text
      );
    }
  }

  [Fact]
  public void CreateSlice_RejectsInvalidAppendValue () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    var invalidAppend = repository.CreateSlice (
      "alice", (SliceAppend)99
    );

    Assert.Equal (CreateSliceError.AppendInvalid, invalidAppend.Error);
    Assert.Null (invalidAppend.Path);
    Assert.Equal (0, context.CountSliceFiles ());
  }

  [Fact]
  public void CreateSlice_RejectsMissingAndUndefinedIdentity () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();

    Assert.Equal (
      CreateSliceError.IdentitiesMissing,
      repository.CreateSliceExclusive ("alice").Error
    );

    context.AddIdentity ("alice");

    Assert.Equal (
      CreateSliceError.IdentityNotDefined,
      repository.CreateSliceExclusive ("bob").Error
    );
  }

  [Fact]
  public void CreateSlice_RejectsInvalidIdentityNames () {
    using var context = new SliceTestContext ();
    string[] invalidNames = [
      "Alice",
      "bad_name",
      "bad..name",
      "bad name",
      "bad!name",
      "..",
      ".",
    ];

    foreach (string name in invalidNames) {
      context.AddIdentity (name);
    }

    var repository = context.Open ();

    foreach (string name in invalidNames) {
      var result = repository.CreateSliceExclusive (name);

      Assert.Equal (CreateSliceError.IdentityInvalid, result.Error);
      Assert.Null (result.Path);
    }
  }

  [Fact]
  public void CreateSlice_AcceptsValidIdentityNames () {
    using var context = new SliceTestContext ();
    string[] validNames = ["alice", "a-b", "a.b", "-"];

    foreach (string name in validNames) {
      context.AddIdentity (name);
    }

    var repository = context.Open ();

    foreach (string name in validNames) {
      var result = repository.CreateSliceExclusive (name);

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.NotNull (result.Path);
    }
  }

  [Fact]
  public void ReadSlice_RejectsInvalidUuidWithoutReadingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] bytes = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    SliceId id = context.SeedSlice (repository, "alice", bytes);

    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSlice ("not-a-uuid").Error
    );
    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSlice ("bad\n").Error
    );
    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSlice (new SliceId (0, 0)).Error
    );
    Assert.Equal (
      ReadSliceError.InvalidUuid,
      repository.ReadSlice (
        Encoding.UTF8.GetBytes (FixedUuid + "\n")
      ).Error
    );
    Assert.Equal (bytes, context.ReadSliceBytes (id));
  }

  [Fact]
  public void ReadSlice_RejectsMissingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    Assert.Equal (
      ReadSliceError.SliceNotFound,
      repository.ReadSlice (FixedId).Error
    );
  }

  [Fact]
  public void ReadSlice_AllowsUnknownFieldsBlankLinesAndSpaces () {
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
    SliceId id = context.SeedSlice (
      repository, "alice", Encoding.UTF8.GetBytes (text)
    );

    var (meta, error) = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", meta.Identity);
    Assert.Equal (ValidCreated, meta.Created);
    Assert.Null (meta.Append);
    Assert.False (meta.IsArchived);
  }

  [Fact]
  public void ReadSlice_ReadsMetadataWithoutDecodingInvalidLargeBody () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    using MemoryStream buffer = new ();

    buffer.Write (header, 0, header.Length);
    buffer.WriteByte ((byte)'\n');
    buffer.Write (new byte[] { 0xFF, 0xFE, 0x00 }, 0, 3);

    byte[] chunk = new byte[4096];

    for (int index = 0; index < 64; index++) {
      buffer.Write (chunk, 0, chunk.Length);
    }

    SliceId id = context.SeedSlice (
      repository, "alice", buffer.ToArray ()
    );

    var (meta, error) = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", meta.Identity);
  }

  [Fact]
  public void ReadSlice_ReadsFrontMatterLargerThanReadPage () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string text = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\nunknown: " + new string ('x', 10000) + "\n---";
    SliceId id = context.SeedSlice (
      repository, "alice", Encoding.UTF8.GetBytes (text)
    );

    var (meta, error) = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", meta.Identity);
  }

  [Fact]
  public void ReadSlice_AcceptsClosingFenceAtEofAndWithLf () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] header = Encoding.UTF8.GetBytes (
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n---"
    );
    SliceId id = context.SeedSlice (repository, "alice", header);

    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSlice (id).Error
    );

    byte[] withLf = Concat (header, [0x0A, 0xFF, 0x00]);
    context.WriteSliceBytes (id, withLf);

    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSlice (id).Error
    );
  }

  [Fact]
  public void ReadSlice_RejectsMissingFencesAndCrlf () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    string[] missingCases = [
      "body only",
      " ---\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "--- \nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---x\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---",
      "---\nidentity: alice\ncreated: " + ValidCreated + "\n",
    ];

    foreach (string text in missingCases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMissing,
        repository.ReadSlice (id).Error
      );
    }

    string[] crlfCases = [
      "---\r\nidentity: alice\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\r\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated + "\r\n---",
    ];

    foreach (string text in crlfCases) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMalformed,
        repository.ReadSlice (id).Error
      );
    }
  }

  [Fact]
  public void ReadSlice_RejectsInvalidUtf8AndMalformedLines () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    byte[] invalidUtf8 = Concat (
      Encoding.UTF8.GetBytes (
        "---\nidentity: alice\ncreated: " + ValidCreated + "\nunknown: "
      ),
      [0xFF],
      Encoding.UTF8.GetBytes ("\n---")
    );

    context.WriteSliceBytes (id, invalidUtf8);

    Assert.Equal (
      ReadSliceError.FrontMatterMalformed,
      repository.ReadSlice (id).Error
    );

    string[] malformedLines = [
      "broken",
      "---x",
      "--- ",
      "- bad: value",
      "[bad]: value",
      ": value",
      "\"bad\": value",
      "{bad}: value",
    ];

    foreach (string line in malformedLines) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\n" + line + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMalformed,
        repository.ReadSlice (id).Error
      );
    }
  }

  [Fact]
  public void ReadSlice_RejectsDuplicateFields () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    string[] texts = [
      "---\nidentity: alice\nidentity: alice\ncreated: "
        + ValidCreated + "\n---",
      "---\nidentity: alice\nIDENTITY: alice\ncreated: "
        + ValidCreated + "\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\ncreated: " + ValidCreated + "\n---",
    ];

    foreach (string text in texts) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.DuplicateField,
        repository.ReadSlice (id).Error
      );
    }

    string[] unknownDuplicates = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nunknown: two\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nunknown: one\nUNKNOWN: two\n---",
    ];

    foreach (string text in unknownDuplicates) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.None, repository.ReadSlice (id).Error
      );
    }
  }

  [Fact]
  public void ReadSlice_MatchesFieldNamesAndAppendValuesCaseInsensitively () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    byte[] bytes = Encoding.UTF8.GetBytes (
      "---\nIDENTITY: alice\nCreated: " + ValidCreated
        + "\naPpEnD: DIVIDER\n---"
    );
    SliceId id = context.SeedSlice (repository, "alice", bytes);

    var (meta, error) = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, error);
    Assert.Equal ("alice", meta.Identity);
    Assert.Equal (ValidCreated, meta.Created);
    Assert.Equal (SliceAppend.Divider, meta.Append);
  }

  [Fact]
  public void CreateSlice_MatchesIdentityDirectoryCaseInsensitively () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("Alice");
    var repository = context.Open ();

    var result = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, result.Error);
  }

  [Fact]
  public void ReadSlice_RejectsMissingRequiredFieldsAndBadTimestamps () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    string[] missingRequired = [
      "---\ncreated: " + ValidCreated + "\n---",
      "---\nidentity: alice\n---",
      "---\nidentity:\ncreated: " + ValidCreated + "\n---",
    ];

    foreach (string text in missingRequired) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.FrontMatterMissing,
        repository.ReadSlice (id).Error
      );
    }

    string[] badTimestamps = [
      "---\nidentity: alice\ncreated: 2026-12-07 05:43:14\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived: 2026-12-07T05:43:14+08:00\n---",
    ];

    foreach (string text in badTimestamps) {
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.TimestampInvalid,
        repository.ReadSlice (id).Error
      );
    }
  }

  [Fact]
  public void ReadSlice_ValidatesAppendAndArchivedFields () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    (string Value, SliceAppend? Append)[] valid = [
      ("None", SliceAppend.None),
      ("none", SliceAppend.None),
      ("NONE", SliceAppend.None),
      ("divider", SliceAppend.Divider),
      ("DIVIDER", SliceAppend.Divider),
      ("timestamp", SliceAppend.Timestamp),
      ("TIMESTAMP", SliceAppend.Timestamp),
    ];

    foreach (var item in valid) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: " + item.Value + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      var (meta, error) = repository.ReadSlice (id);

      Assert.Equal (ReadSliceError.None, error);
      Assert.Equal (item.Append, meta.Append);
    }

    string[] invalidAppendValues = [
      "exclusive",
      "shared",
      "",
    ];

    foreach (string value in invalidAppendValues) {
      string text = "---\nidentity: alice\ncreated: " + ValidCreated
        + "\nappend: " + value + "\n---";
      context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (text));

      Assert.Equal (
        ReadSliceError.AppendInvalid,
        repository.ReadSlice (id).Error
      );
    }

    const string archived = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\narchived: 2026-12-08T05:43:14Z\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (archived));

    var archivedResult = repository.ReadSlice (id);

    Assert.Equal (ReadSliceError.None, archivedResult.Error);
    Assert.True (archivedResult.Meta.IsArchived);
    Assert.Null (archivedResult.Meta.Append);

    string[] archivedInvalid = [
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived:\n---",
      "---\nidentity: alice\ncreated: " + ValidCreated
        + "\narchived: 2026-12-08T05:43:14Z\nappend: None\n---",
    ];
    ReadSliceError[] expected = [
      ReadSliceError.ArchivedEmpty,
      ReadSliceError.ArchivedAppendPresent,
    ];

    for (int index = 0; index < archivedInvalid.Length; index++) {
      context.WriteSliceBytes (
        id, Encoding.UTF8.GetBytes (archivedInvalid[index])
      );

      Assert.Equal (
        expected[index], repository.ReadSlice (id).Error
      );
    }
  }

  [Fact]
  public void ReadSlice_ValidatesIdentityAgainstDirectories () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    SliceId id = created.Meta.Id;
    string header = "---\nidentity: alice\ncreated: " + ValidCreated
      + "\n---";
    context.WriteSliceBytes (id, Encoding.UTF8.GetBytes (header));
    Directory.Delete (
      Path.Combine (context.RepositoryPath, "identities"), true
    );

    Assert.Equal (
      ReadSliceError.IdentitiesMissing,
      repository.ReadSlice (id).Error
    );

    context.AddIdentity ("alice");
    context.WriteSliceBytes (
      id, Encoding.UTF8.GetBytes (
        "---\nidentity: bob\ncreated: " + ValidCreated + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.IdentityNotDefined,
      repository.ReadSlice (id).Error
    );

    context.AddIdentity ("bad..name");
    context.WriteSliceBytes (
      id, Encoding.UTF8.GetBytes (
        "---\nidentity: bad..name\ncreated: " + ValidCreated + "\n---"
      )
    );

    Assert.Equal (
      ReadSliceError.IdentityInvalid,
      repository.ReadSlice (id).Error
    );
  }

  [Fact]
  public void SliceOperations_DoNotReadOmmMapOrIdentityFiles () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    File.WriteAllText (
      Path.Combine (context.RepositoryPath, "omm.map"), "broken"
    );
    File.WriteAllText (
      Path.Combine (
        context.RepositoryPath, "identities", "alice", "card.md"
      ),
      "not parsed"
    );

    var created = repository.CreateSliceExclusive ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    Assert.Equal (
      ReadSliceError.None,
      repository.ReadSlice (created.Meta.Id).Error
    );
  }

  [Fact]
  public void RepositoryPathValidation_MapsInvalidPathsToPathErrors () {
    using var context = new SliceTestContext ();
    string[] invalidPaths = [
      " ",
      "bad\0path",
      new string ('a', 40000),
    ];

    if (OperatingSystem.IsWindows ()) {
      invalidPaths = [
        .. invalidPaths,
        "C:\\bad|path",
        "C:\\bad<path",
        "C:\\bad:name\\repo",
      ];
    }

    foreach (string path in invalidPaths) {
      Assert.Equal (
        CreateRepositoryError.PathInvalid,
        Repository.Create (path).Error
      );
      Assert.Equal (
        OpenRepositoryError.InvalidPath,
        Repository.TryOpen (path, out _)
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
