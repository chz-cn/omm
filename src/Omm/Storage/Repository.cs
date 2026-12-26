// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;

using Microsoft.Win32.SafeHandles;

using Omm.Configuration;
using Omm.Format;
using Omm.Paths;
using Omm.Slices;

using Dict = System.Collections.Frozen.FrozenDictionary<string, string>;

namespace Omm.Storage;

public readonly struct Repository (string root) {
  private const string SourceDirectoryName = "src";
  private const string IdentitiesDirectoryName = "identities";
  private const int MaxIdentityLength = 64;
  private const int IoBufferSize = 64 * 1024;

  public string Root { get; } = root;

  public static (Repository Repository, OpenRepositoryError Error)
    TryOpen (string? path) {
    string? full = PathRules.TryGetFullPath (path);

    if (full is null) {
      return (default, OpenRepositoryError.InvalidPath);
    }

    try {
      _ = Directory.CreateDirectory (full);
    }
    catch (PathTooLongException) {
      return (default, OpenRepositoryError.InvalidPath);
    }
    catch (ArgumentException) {
      return (default, OpenRepositoryError.InvalidPath);
    }
    catch (NotSupportedException) {
      return (default, OpenRepositoryError.InvalidPath);
    }
    catch (IOException) {
      return (default, OpenRepositoryError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (default, OpenRepositoryError.IoFailure);
    }
    catch (SecurityException) {
      return (default, OpenRepositoryError.IoFailure);
    }

    return (new Repository (full), OpenRepositoryError.None);
  }

  public CreateSliceResult CreateSlice (string? identity)
    => this.CreateSliceWithConfig (identity, SliceId.New ());

  public CreateSliceResult CreateSlice (string? identity, SliceAppend append)
    => this.CreateSliceExplicit (identity, append, SliceId.New ());

  public CreateSliceResult CreateSliceExclusive (string? identity)
    => this.CreateSliceExplicit (identity, null, SliceId.New ());

  public ReadSliceResult ReadSlice (ReadOnlySpan<byte> uuid) {
    if (!Directory.Exists (this.Root)) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    var id = SliceId.TryParse (uuid);

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: false);
  }

  public ReadSliceResult ReadSlice (SliceId id) {
    if (!Directory.Exists (this.Root)) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: false);
  }

  public ReadSliceResult ReadSliceLarge (ReadOnlySpan<byte> uuid) {
    if (!Directory.Exists (this.Root)) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    var id = SliceId.TryParse (uuid);

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: true);
  }

  public ReadSliceResult ReadSliceLarge (SliceId id) {
    if (!Directory.Exists (this.Root)) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: true);
  }

  public AppendSliceError Append (
    ReadOnlySpan<byte> uuid, string? writer, ReadOnlySpan<byte> content) {
    if (!Directory.Exists (this.Root)) {
      return AppendSliceError.RepositoryNotFound;
    }

    var id = SliceId.TryParse (uuid);

    if (!id.IsValid) {
      return AppendSliceError.InvalidUuid;
    }

    return this.AppendCore (id, writer, content);
  }

  public AppendSliceError Append (
    SliceId id, string? writer, ReadOnlySpan<byte> content) {
    if (!Directory.Exists (this.Root)) {
      return AppendSliceError.RepositoryNotFound;
    }

    if (!id.IsValid) {
      return AppendSliceError.InvalidUuid;
    }

    return this.AppendCore (id, writer, content);
  }

  public ArchiveSliceError Archive (ReadOnlySpan<byte> uuid) {
    if (!Directory.Exists (this.Root)) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    var id = SliceId.TryParse (uuid);

    if (!id.IsValid) {
      return ArchiveSliceError.InvalidUuid;
    }

    return this.ArchiveCore (id);
  }

  public ArchiveSliceError Archive (SliceId id) {
    if (!Directory.Exists (this.Root)) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    if (!id.IsValid) {
      return ArchiveSliceError.InvalidUuid;
    }

    return this.ArchiveCore (id);
  }

  public (Dict Entries, ReadMapError Error)
    ReadMap ()
    => Link.ReadMap (this.Root);

  public (string MapInfo, ReadMapError Error) GetMapInfo (
    string? repositoryId)
    => Link.GetMapInfo (this.Root, repositoryId);

  public static (string Link, GenerateLinkError Error) GenerateLink (
    string? repository_id, SliceId id)
    => Link.Generate (repository_id, id);

  public override string ToString () => this.Root;

  private CreateSliceResult CreateSliceWithConfig (
    string? identity, SliceId id) {
    var preconditionError = this.CheckCreatePreconditions (id);

    if (preconditionError is not CreateSliceError.None) {
      return new CreateSliceResult (preconditionError);
    }

    if (identity is null) {
      return new CreateSliceResult (CreateSliceError.IdentityInvalid);
    }

    var writerError = this.ValidateCreateWriter (identity);

    if (writerError is not CreateSliceError.None) {
      return new CreateSliceResult (writerError);
    }

    var (append, configError) =
      ConfigFile.TryLoadDefaultAppend ();

    if (configError is not CreateSliceError.None) {
      return new CreateSliceResult (configError);
    }

    return this.CreateSliceCore (
      id,
      identity,
      append == default ? null : append
    );
  }

  private CreateSliceResult CreateSliceExplicit (
    string? identity, SliceAppend? append, SliceId id) {
    var preconditionError = this.CheckCreatePreconditions (id);

    if (preconditionError is not CreateSliceError.None) {
      return new CreateSliceResult (preconditionError);
    }

    if (append is SliceAppend value && !IsDefinedAppend (value)) {
      return new CreateSliceResult (CreateSliceError.AppendInvalid);
    }

    if (identity is null) {
      return new CreateSliceResult (CreateSliceError.IdentityInvalid);
    }

    var writerError = this.ValidateCreateWriter (identity);

    if (writerError is not CreateSliceError.None) {
      return new CreateSliceResult (writerError);
    }

    return this.CreateSliceCore (id, identity, append);
  }

  private CreateSliceResult CreateSliceCore (
    SliceId id, string identity, SliceAppend? append) {
    string path = this.GetSlicePath (id);
    string? directory = Path.GetDirectoryName (path);

    try {
      if (directory is not null) {
        _ = Directory.CreateDirectory (directory);
      }
    }
    catch (PathTooLongException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }
    catch (IOException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }
    catch (SecurityException) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }

    string lockPath = path + ".lock";
    var lockResult = Atomic.Acquire (lockPath);

    if (lockResult is LockResult.Busy) {
      return new CreateSliceResult (CreateSliceError.LockTimeout);
    }

    if (lockResult is LockResult.IoFailure) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }

    try {
      var created = Timestamp.Now ();
      var meta = append is SliceAppend value
        ? new SliceMeta (id, identity, created, value)
        : new SliceMeta (id, identity, created);
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var writeResult = Atomic.Write (
        path,
        false,
        AtomicWriteKind.Create,
        meta,
        default,
        default,
        ReadOnlySpan<byte>.Empty,
        default,
        buffer
      );

      if (writeResult is AtomicWriteResult.AlreadyExists) {
        return new CreateSliceResult (CreateSliceError.SliceAlreadyExists);
      }

      if (writeResult is AtomicWriteResult.IoFailure) {
        return new CreateSliceResult (CreateSliceError.IoFailure);
      }

      string? exposedPath = append is null ? path : null;

      return new CreateSliceResult (meta, exposedPath);
    }
    finally {
      Atomic.Release (lockPath);
    }
  }

  private ReadSliceResult ReadSliceCore (SliceId id, bool largeFile) {
    string path = this.GetSlicePath (id);
    var (handle, openError) = OpenSliceFile (path);

    if (handle is null) {
      return new ReadSliceResult (openError);
    }

    using var owned = handle;
    var layout = largeFile
      ? SliceFrontMatter.ReadLargeFileLayout (handle)
      : SliceFrontMatter.ReadFileLayout (handle);

    if (layout.Error is not ReadSliceError.None) {
      return new ReadSliceResult (layout.Error);
    }

    return this.ValidateFrontMatter (layout.Fields, id);
  }

  private AppendSliceError AppendCore (
    SliceId id, string? writer, ReadOnlySpan<byte> content) {
    var writerError = this.ValidateWriterForAppend (writer);

    if (writerError is not AppendSliceError.None) {
      return writerError;
    }

    string path = this.GetSlicePath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is null || !Directory.Exists (directory)) {
      return AppendSliceError.SliceNotFound;
    }

    string lockPath = path + ".lock";
    var lockResult = Atomic.Acquire (lockPath);

    if (lockResult is LockResult.Busy) {
      return AppendSliceError.LockTimeout;
    }

    if (lockResult is LockResult.IoFailure) {
      return AppendSliceError.IoFailure;
    }

    try {
      var (handle, openError) = OpenSliceFile (path);

      if (handle is null) {
        return MapAppendValidationError (openError);
      }

      using var owned = handle;
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var layout =
        SliceFrontMatter.ReadLargeFileLayout (handle, buffer);
      var fields = layout.Fields;
      var parseError = layout.Error;

      if (parseError is ReadSliceError.SliceNotFound) {
        return AppendSliceError.SliceNotFound;
      }

      if (parseError is not ReadSliceError.None) {
        return MapAppendValidationError (parseError);
      }

      var validation = this.ValidateFrontMatter (fields, id);

      if (validation.Error is not ReadSliceError.None) {
        return MapAppendValidationError (validation.Error);
      }

      if (validation.IsArchived) {
        return AppendSliceError.SliceArchived;
      }

      var meta = validation.Meta;

      if (meta.Append is not SliceAppend append) {
        return AppendSliceError.NotAppendMode;
      }

      var timestamp = append is SliceAppend.Timestamp
        ? Timestamp.Now ()
        : default;

      var writeResult = Atomic.Write (
        path,
        true,
        AtomicWriteKind.Append,
        meta,
        default,
        timestamp,
        content,
        default,
        buffer
      );

      if (writeResult is AtomicWriteResult.IoFailure) {
        return AppendSliceError.IoFailure;
      }

      return AppendSliceError.None;
    }
    finally {
      Atomic.Release (lockPath);
    }
  }

  private ArchiveSliceError ArchiveCore (SliceId id) {
    string path = this.GetSlicePath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is null || !Directory.Exists (directory)) {
      return ArchiveSliceError.SliceNotFound;
    }

    string lockPath = path + ".lock";
    var lockResult = Atomic.Acquire (lockPath);

    if (lockResult is LockResult.Busy) {
      return ArchiveSliceError.LockTimeout;
    }

    if (lockResult is LockResult.IoFailure) {
      return ArchiveSliceError.IoFailure;
    }

    try {
      var (handle, openError) = OpenSliceFile (path);

      if (handle is null) {
        return MapArchiveValidationError (openError);
      }

      using var owned = handle;
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var layout = SliceFrontMatter.ReadLargeFileLayout (handle, buffer);
      var parseError = layout.Error;

      if (parseError is ReadSliceError.SliceNotFound) {
        return ArchiveSliceError.SliceNotFound;
      }

      if (parseError is not ReadSliceError.None) {
        return MapArchiveValidationError (parseError);
      }

      var validation = this.ValidateFrontMatter (layout.Fields, id);

      if (validation.Error is not ReadSliceError.None) {
        return MapArchiveValidationError (validation.Error);
      }

      if (validation.IsArchived) {
        return ArchiveSliceError.SliceAlreadyArchived;
      }

      var meta = validation.Meta;
      ArchivedSliceMeta archivedMeta = new (
        id,
        meta.Identity,
        meta.Created,
        Timestamp.Now ()
      );
      var writeResult = Atomic.Write (
        path,
        true,
        AtomicWriteKind.Archive,
        default,
        archivedMeta,
        default,
        ReadOnlySpan<byte>.Empty,
        layout,
        buffer
      );

      if (writeResult is AtomicWriteResult.IoFailure) {
        return ArchiveSliceError.IoFailure;
      }

      return ArchiveSliceError.None;
    }
    finally {
      Atomic.Release (lockPath);
    }
  }

  private CreateSliceError CheckCreatePreconditions (SliceId id) {
    if (!Directory.Exists (this.Root)) {
      return CreateSliceError.RepositoryNotFound;
    }

    if (!id.IsValid) {
      return CreateSliceError.InvalidUuid;
    }

    return CreateSliceError.None;
  }

  private CreateSliceError ValidateCreateWriter (string identity) {
    if (!IsValidIdentity (identity)) {
      return CreateSliceError.IdentityInvalid;
    }

    return LookupWriter (this.Root, identity) switch {
      WriterLookupResult.Defined => CreateSliceError.None,
      WriterLookupResult.IdentitiesMissing =>
        CreateSliceError.IdentitiesMissing,
      WriterLookupResult.NotDefined => CreateSliceError.IdentityNotDefined,
      WriterLookupResult.IoFailure => CreateSliceError.IoFailure,
      _ => CreateSliceError.IoFailure,
    };
  }

  private AppendSliceError ValidateWriterForAppend (string? writer) {
    if (writer is null || !IsValidIdentity (writer)) {
      return AppendSliceError.WriterInvalid;
    }

    return LookupWriter (this.Root, writer) switch {
      WriterLookupResult.Defined => AppendSliceError.None,
      WriterLookupResult.IdentitiesMissing =>
        AppendSliceError.IdentitiesMissing,
      WriterLookupResult.NotDefined => AppendSliceError.WriterNotDefined,
      WriterLookupResult.IoFailure => AppendSliceError.IoFailure,
      _ => AppendSliceError.IoFailure,
    };
  }

  private ReadSliceResult ValidateFrontMatter (
    SliceFrontMatterFields fields, SliceId id) {
    if (string.IsNullOrEmpty (fields.Identity)) {
      return new ReadSliceResult (ReadSliceError.FrontMatterMissing);
    }

    bool hasArchived = fields.Archived != default;
    bool hasAppend = fields.Append != default;

    if (hasArchived && hasAppend) {
      return new ReadSliceResult (ReadSliceError.ArchivedAppendPresent);
    }

    if (hasAppend && !IsDefinedAppend (fields.Append)) {
      return new ReadSliceResult (ReadSliceError.AppendInvalid);
    }

    if (!IsValidIdentity (fields.Identity)) {
      return new ReadSliceResult (ReadSliceError.IdentityInvalid);
    }

    var lookupError = LookupWriter (this.Root, fields.Identity)
      switch {
        WriterLookupResult.Defined => ReadSliceError.None,
        WriterLookupResult.IdentitiesMissing =>
          ReadSliceError.IdentitiesMissing,
        WriterLookupResult.NotDefined =>
          ReadSliceError.IdentityNotDefined,
        WriterLookupResult.IoFailure => ReadSliceError.IoFailure,
        _ => ReadSliceError.IoFailure,
      };

    if (lookupError is not ReadSliceError.None) {
      return new ReadSliceResult (lookupError);
    }

    if (hasArchived) {
      return new ReadSliceResult (new ArchivedSliceMeta (
        id, fields.Identity, fields.Created, fields.Archived
      ));
    }

    if (hasAppend) {
      return new ReadSliceResult (new SliceMeta (
        id, fields.Identity, fields.Created, fields.Append
      ));
    }

    return new ReadSliceResult (
      new SliceMeta (id, fields.Identity, fields.Created)
    );
  }

  private static bool IsDefinedAppend (SliceAppend append)
    => append is SliceAppend.None
      or SliceAppend.Divider
      or SliceAppend.Timestamp;

  public static bool IsValidIdentity (string? identity) {
    if (string.IsNullOrEmpty (identity)
      || identity.Length > MaxIdentityLength
      || string.Equals (identity, ".", StringComparison.Ordinal)
      || identity.Contains ("..", StringComparison.Ordinal)) {
      return false;
    }

    foreach (char value in identity) {
      if (value is not ((>= 'a' and <= 'z') or '-'
        or '.')) {
        return false;
      }
    }

    return true;
  }

  private static WriterLookupResult LookupWriter (
    string root, string identity) {
    string identities = Path.Combine (root, IdentitiesDirectoryName);

    try {
      foreach (string directory in Directory.EnumerateDirectories (
        identities
      )) {
        string name = Path.GetFileName (directory);

        if (string.Equals (
          name, identity, StringComparison.Ordinal
        )) {
          return WriterLookupResult.Defined;
        }
      }
    }
    catch (DirectoryNotFoundException) {
      return WriterLookupResult.IdentitiesMissing;
    }
    catch (PathTooLongException) {
      return WriterLookupResult.IoFailure;
    }
    catch (IOException) {
      return WriterLookupResult.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return WriterLookupResult.IoFailure;
    }
    catch (ArgumentException) {
      return WriterLookupResult.IoFailure;
    }
    catch (NotSupportedException) {
      return WriterLookupResult.IoFailure;
    }
    catch (SecurityException) {
      return WriterLookupResult.IoFailure;
    }

    return WriterLookupResult.NotDefined;
  }

  private string GetSlicePath (SliceId id) {
    Span<char> chars = stackalloc char[36];

    _ = id.TryFormat (chars);

    return Path.Combine (
      this.Root,
      SourceDirectoryName,
      new (chars[..2]),
      $"{chars[2..]}.md"
    );
  }

  private static (SafeFileHandle? Handle, ReadSliceError Error)
    OpenSliceFile (string path) {
    try {
      return (
        File.OpenHandle (
          path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
        ),
        ReadSliceError.None
      );
    }
    catch (FileNotFoundException) {
      return (null, ReadSliceError.SliceNotFound);
    }
    catch (DirectoryNotFoundException) {
      return (null, ReadSliceError.SliceNotFound);
    }
    catch (PathTooLongException) {
      return (null, ReadSliceError.IoFailure);
    }
    catch (IOException) {
      return (null, ReadSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null, ReadSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return (null, ReadSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null, ReadSliceError.IoFailure);
    }
    catch (SecurityException) {
      return (null, ReadSliceError.IoFailure);
    }
  }

  private static AppendSliceError MapAppendValidationError (
    ReadSliceError error) => error switch {
      ReadSliceError.None => AppendSliceError.None,
      ReadSliceError.RepositoryNotFound =>
        AppendSliceError.RepositoryNotFound,
      ReadSliceError.InvalidUuid => AppendSliceError.InvalidUuid,
      ReadSliceError.SliceNotFound => AppendSliceError.SliceNotFound,
      ReadSliceError.IdentitiesMissing =>
        AppendSliceError.IdentitiesMissing,
      ReadSliceError.FrontMatterMissing =>
        AppendSliceError.FrontMatterMissing,
      ReadSliceError.IdentityInvalid =>
        AppendSliceError.IdentityInvalid,
      ReadSliceError.IdentityNotDefined =>
        AppendSliceError.IdentityNotDefined,
      ReadSliceError.TimestampInvalid =>
        AppendSliceError.TimestampInvalid,
      ReadSliceError.FrontMatterMalformed =>
        AppendSliceError.FrontMatterMalformed,
      ReadSliceError.DuplicateField => AppendSliceError.DuplicateField,
      ReadSliceError.ArchivedEmpty => AppendSliceError.ArchivedEmpty,
      ReadSliceError.AppendInvalid => AppendSliceError.AppendInvalid,
      ReadSliceError.ArchivedAppendPresent =>
        AppendSliceError.ArchivedAppendPresent,
      ReadSliceError.IoFailure => AppendSliceError.IoFailure,
      ReadSliceError.FileTooLarge => AppendSliceError.FileTooLarge,
      _ => AppendSliceError.IoFailure,
    };

  private static ArchiveSliceError MapArchiveValidationError
    (ReadSliceError error) => error switch {
      ReadSliceError.None => ArchiveSliceError.None,
      ReadSliceError.RepositoryNotFound =>
        ArchiveSliceError.RepositoryNotFound,
      ReadSliceError.InvalidUuid => ArchiveSliceError.InvalidUuid,
      ReadSliceError.SliceNotFound => ArchiveSliceError.SliceNotFound,
      ReadSliceError.IdentitiesMissing =>
        ArchiveSliceError.IdentitiesMissing,
      ReadSliceError.FrontMatterMissing =>
        ArchiveSliceError.FrontMatterMissing,
      ReadSliceError.IdentityInvalid =>
        ArchiveSliceError.IdentityInvalid,
      ReadSliceError.IdentityNotDefined =>
        ArchiveSliceError.IdentityNotDefined,
      ReadSliceError.TimestampInvalid =>
        ArchiveSliceError.TimestampInvalid,
      ReadSliceError.FrontMatterMalformed =>
        ArchiveSliceError.FrontMatterMalformed,
      ReadSliceError.DuplicateField => ArchiveSliceError.DuplicateField,
      ReadSliceError.ArchivedEmpty => ArchiveSliceError.ArchivedEmpty,
      ReadSliceError.AppendInvalid => ArchiveSliceError.AppendInvalid,
      ReadSliceError.ArchivedAppendPresent =>
        ArchiveSliceError.ArchivedAppendPresent,
      ReadSliceError.IoFailure => ArchiveSliceError.IoFailure,
      ReadSliceError.FileTooLarge => ArchiveSliceError.FileTooLarge,
      _ => ArchiveSliceError.IoFailure,
    };

  private enum WriterLookupResult {
    Defined = 0,
    NotDefined = 1,
    IdentitiesMissing = 2,
    IoFailure = 3,
  }
}
