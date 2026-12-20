// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;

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
  private const string MapFileName = "omm.map";
  private const int MaxRepositoryIdLength = 50;
  private const int MaxIdentityLength = 64;
  private const int LockMaxRetries = 3;
  private const int LockBaseDelayMilliseconds = 10;
  private const int IoBufferSize = 64 * 1024;
  private const int FrontMatterContentStart = 4;
  private const int MapBufferSize = 4096;

  private static readonly UTF8Encoding _utf8 = new (false);
  private static readonly UTF8Encoding _strictUtf8 = new (false, true);

  public string Root { get; } = root;

  public bool IsOpened => this.Root.Length > 0;

  public static (Repository Repository, CreateRepositoryError Error)
    Create (string? path) {
    if (!PathRules.TryGetFullPath (path, out string full)) {
      return (default, CreateRepositoryError.PathInvalid);
    }

    var entryStatus = PathRules.ProbeEntry (full);

    if (entryStatus is PathEntryStatus.Directory or PathEntryStatus.File) {
      return (default, CreateRepositoryError.PathAlreadyExists);
    }

    if (entryStatus is not PathEntryStatus.Missing) {
      return (default, CreateRepositoryError.IoFailure);
    }

    try {
      _ = Directory.CreateDirectory (full);
    }
    catch (PathTooLongException) {
      return (default, CreateRepositoryError.PathInvalid);
    }
    catch (ArgumentException) {
      return (default, CreateRepositoryError.PathInvalid);
    }
    catch (NotSupportedException) {
      return (default, CreateRepositoryError.PathInvalid);
    }
    catch (IOException) {
      return (default, CreateRepositoryError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (default, CreateRepositoryError.IoFailure);
    }
    catch (SecurityException) {
      return (default, CreateRepositoryError.IoFailure);
    }

    return (new Repository (full), CreateRepositoryError.None);
  }

  public static OpenRepositoryError TryOpen (
    string? path,
    out Repository repository) {
    repository = default;

    if (!PathRules.TryGetFullPath (path, out string full)) {
      return OpenRepositoryError.InvalidPath;
    }

    var entryStatus = PathRules.ProbeDirectory (
      full, verifyAccess: true
    );

    if (entryStatus is PathEntryStatus.Missing) {
      return OpenRepositoryError.RepositoryNotFound;
    }

    if (entryStatus is not PathEntryStatus.Directory) {
      return OpenRepositoryError.IoFailure;
    }

    repository = new Repository (full);
    return OpenRepositoryError.None;
  }

  public CreateSliceResult CreateSlice (string? identity)
    => this.CreateSliceWithConfig (identity, SliceId.New ());

  public CreateSliceResult CreateSlice (string? identity, SliceAppend append)
    => this.CreateSliceExplicit (identity, append, SliceId.New ());

  public CreateSliceResult CreateSliceExclusive (string? identity)
    => this.CreateSliceExplicit (identity, null, SliceId.New ());

  public (SliceMeta Meta, ReadSliceError Error) ReadSlice (
    ReadOnlySpan<byte> uuid) {
    if (!this.IsOpened) {
      return (default, ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return (default, ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return (default, ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return (default, ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id);
  }

  public (SliceMeta Meta, ReadSliceError Error) ReadSlice (string? uuid) {
    if (!this.IsOpened) {
      return (default, ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return (default, ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return (default, ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return (default, ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id);
  }

  public (SliceMeta Meta, ReadSliceError Error) ReadSlice (SliceId id) {
    if (!this.IsOpened) {
      return (default, ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return (default, ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return (default, ReadSliceError.IoFailure);
    }

    if (!id.IsValid) {
      return (default, ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id);
  }

  public AppendSliceError Append (
    ReadOnlySpan<byte> uuid, string? writer, ReadOnlySpan<byte> content) {
    if (!this.IsOpened) {
      return AppendSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return AppendSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return AppendSliceError.IoFailure;
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return AppendSliceError.InvalidUuid;
    }

    return this.AppendCore (id, writer, content);
  }

  public AppendSliceError Append (
    string? uuid, string? writer, ReadOnlySpan<byte> content) {
    if (!this.IsOpened) {
      return AppendSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return AppendSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return AppendSliceError.IoFailure;
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return AppendSliceError.InvalidUuid;
    }

    return this.AppendCore (id, writer, content);
  }

  public AppendSliceError Append (
    SliceId id, string? writer, ReadOnlySpan<byte> content) {
    if (!this.IsOpened) {
      return AppendSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return AppendSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return AppendSliceError.IoFailure;
    }

    if (!id.IsValid) {
      return AppendSliceError.InvalidUuid;
    }

    return this.AppendCore (id, writer, content);
  }

  public ArchiveSliceError Archive (ReadOnlySpan<byte> uuid) {
    if (!this.IsOpened) {
      return ArchiveSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return ArchiveSliceError.IoFailure;
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return ArchiveSliceError.InvalidUuid;
    }

    return this.ArchiveCore (id);
  }

  public ArchiveSliceError Archive (string? uuid) {
    if (!this.IsOpened) {
      return ArchiveSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return ArchiveSliceError.IoFailure;
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return ArchiveSliceError.InvalidUuid;
    }

    return this.ArchiveCore (id);
  }

  public ArchiveSliceError Archive (SliceId id) {
    if (!this.IsOpened) {
      return ArchiveSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return ArchiveSliceError.IoFailure;
    }

    if (!id.IsValid) {
      return ArchiveSliceError.InvalidUuid;
    }

    return this.ArchiveCore (id);
  }

  public (Dict Entries, ReadMapError Error)
    ReadMap () {
    if (!this.IsOpened) {
      return (null!, ReadMapError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return (null!, ReadMapError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return (null!, ReadMapError.IoFailure);
    }

    string mapPath = Path.Combine (this.Root, MapFileName);

    try {
      using FileStream stream = new (
        mapPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      return ParseMapStream (stream);
    }
    catch (FileNotFoundException) {
      return (null!, ClassifyMissingMapPath (mapPath));
    }
    catch (DirectoryNotFoundException) {
      return (null!, ClassifyMissingMapPath (mapPath));
    }
    catch (PathTooLongException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (IOException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (ArgumentException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, ReadMapError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, ReadMapError.IoFailure);
    }
  }

  public (string MapInfo, ReadMapError Error) GetMapInfo (
    string? repositoryId) {
    if (!this.IsOpened) {
      return ("", ReadMapError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return ("", ReadMapError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return ("", ReadMapError.IoFailure);
    }

    if (repositoryId is null || !IsValidRepositoryId (repositoryId)) {
      return ("", ReadMapError.RepositoryIdInvalid);
    }

    var (entries, mapError) = this.ReadMap ();

    if (mapError is not ReadMapError.None) {
      return ("", mapError);
    }

    if (!entries.TryGetValue (repositoryId, out string? mapInfo)) {
      return ("", ReadMapError.RepositoryIdNotFound);
    }

    return (mapInfo, ReadMapError.None);
  }

  public static (string Link, GenerateLinkError Error) GenerateLink (
    string? repositoryId, ReadOnlySpan<byte> uuid) {
    if (repositoryId is null || !IsValidRepositoryId (repositoryId)) {
      return ("", GenerateLinkError.RepositoryIdInvalid);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return ("", GenerateLinkError.InvalidUuid);
    }

    return (BuildLink (repositoryId, id), GenerateLinkError.None);
  }

  public static (string Link, GenerateLinkError Error) GenerateLink (
    string? repositoryId, string? uuid) {
    if (repositoryId is null || !IsValidRepositoryId (repositoryId)) {
      return ("", GenerateLinkError.RepositoryIdInvalid);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return ("", GenerateLinkError.InvalidUuid);
    }

    return (BuildLink (repositoryId, id), GenerateLinkError.None);
  }

  public static (string Link, GenerateLinkError Error) GenerateLink (
    string? repositoryId, SliceId id) {
    if (repositoryId is null || !IsValidRepositoryId (repositoryId)) {
      return ("", GenerateLinkError.RepositoryIdInvalid);
    }

    if (!id.IsValid) {
      return ("", GenerateLinkError.InvalidUuid);
    }

    return (BuildLink (repositoryId, id), GenerateLinkError.None);
  }

  public override string ToString ()
    => this.IsOpened ? this.Root : "{unbound}";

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

    return this.CreateSliceCore (id, identity, append);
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
    var lockResult = this.AcquireLock (lockPath);

    if (lockResult is LockResult.Busy) {
      return new CreateSliceResult (CreateSliceError.LockTimeout);
    }

    if (lockResult is LockResult.IoFailure) {
      return new CreateSliceResult (CreateSliceError.IoFailure);
    }

    try {
      var targetStatus = PathRules.ProbeEntry (path);

      if (targetStatus is PathEntryStatus.File or PathEntryStatus.Directory) {
        return new CreateSliceResult (CreateSliceError.SliceAlreadyExists);
      }

      if (targetStatus is not PathEntryStatus.Missing) {
        return new CreateSliceResult (CreateSliceError.IoFailure);
      }

      SliceMeta meta = new (
        id, identity, Timestamp.Now (), append, null
      );
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var writeResult = this.WriteAtomicFile (
        path,
        false,
        AtomicWriteKind.Create,
        meta,
        "",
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

      return new CreateSliceResult (meta, exposedPath, CreateSliceError.None);
    }
    finally {
      ReleaseLock (lockPath);
    }
  }

  private (SliceMeta Meta, ReadSliceError Error) ReadSliceCore (SliceId id) {
    string path = this.GetSlicePath (id);
    var (fields, parseError) = SliceFrontMatter.ReadFile (path);

    if (parseError is not ReadSliceError.None) {
      return (default, parseError);
    }

    var validation = this.ValidateFrontMatter (
      fields, id, out var meta
    );

    if (validation is not ReadSliceError.None) {
      return (default, validation);
    }

    return (meta, ReadSliceError.None);
  }

  private AppendSliceError AppendCore (
    SliceId id, string? writer, ReadOnlySpan<byte> content) {
    var writerError = this.ValidateWriterForAppend (writer);

    if (writerError is not AppendSliceError.None) {
      return writerError;
    }

    string path = this.GetSlicePath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is null) {
      return AppendSliceError.IoFailure;
    }

    var directoryStatus = PathRules.ProbeDirectory (
      directory, verifyAccess: true
    );

    if (directoryStatus is PathEntryStatus.Missing) {
      return AppendSliceError.SliceNotFound;
    }

    if (directoryStatus is not PathEntryStatus.Directory) {
      return AppendSliceError.IoFailure;
    }

    string lockPath = path + ".lock";
    var lockResult = this.AcquireLock (lockPath);

    if (lockResult is LockResult.Busy) {
      return AppendSliceError.LockTimeout;
    }

    if (lockResult is LockResult.IoFailure) {
      return AppendSliceError.IoFailure;
    }

    try {
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      SliceFrontMatterLayout layout =
        SliceFrontMatter.ReadFileLayout (path, buffer);
      SliceFrontMatterFields fields = layout.Fields;
      ReadSliceError parseError = layout.Error;

      if (parseError is ReadSliceError.SliceNotFound) {
        return AppendSliceError.SliceNotFound;
      }

      if (parseError is not ReadSliceError.None) {
        return MapAppendValidationError (parseError);
      }

      var validation = this.ValidateFrontMatter (
        fields, id, out var meta
      );

      if (validation is not ReadSliceError.None) {
        return MapAppendValidationError (validation);
      }

      if (meta.IsArchived) {
        return AppendSliceError.SliceArchived;
      }

      if (meta.Append is not SliceAppend append) {
        return AppendSliceError.NotAppendMode;
      }

      string timestamp = append is SliceAppend.Timestamp
        ? Timestamp.Now ()
        : "";

      var writeResult = this.WriteAtomicFile (
        path,
        true,
        AtomicWriteKind.Append,
        meta,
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
      ReleaseLock (lockPath);
    }
  }

  private ArchiveSliceError ArchiveCore (SliceId id) {
    string path = this.GetSlicePath (id);
    string? directory = Path.GetDirectoryName (path);

    if (directory is null) {
      return ArchiveSliceError.IoFailure;
    }

    var directoryStatus = PathRules.ProbeDirectory (
      directory, verifyAccess: true
    );

    if (directoryStatus is PathEntryStatus.Missing) {
      return ArchiveSliceError.SliceNotFound;
    }

    if (directoryStatus is not PathEntryStatus.Directory) {
      return ArchiveSliceError.IoFailure;
    }

    string lockPath = path + ".lock";
    var lockResult = this.AcquireLock (lockPath);

    if (lockResult is LockResult.Busy) {
      return ArchiveSliceError.LockTimeout;
    }

    if (lockResult is LockResult.IoFailure) {
      return ArchiveSliceError.IoFailure;
    }

    try {
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      SliceFrontMatterLayout layout =
        SliceFrontMatter.ReadFileLayout (path, buffer);
      ReadSliceError parseError = layout.Error;

      if (parseError is ReadSliceError.SliceNotFound) {
        return ArchiveSliceError.SliceNotFound;
      }

      if (parseError is not ReadSliceError.None) {
        return MapArchiveValidationError (parseError);
      }

      var validation = this.ValidateFrontMatter (
        layout.Fields, id, out var meta
      );

      if (validation is not ReadSliceError.None) {
        return MapArchiveValidationError (validation);
      }

      if (meta.IsArchived) {
        return ArchiveSliceError.SliceAlreadyArchived;
      }

      SliceMeta archivedMeta = new (
        id,
        meta.Identity,
        meta.Created,
        null,
        Timestamp.Now ()
      );
      var writeResult = this.WriteAtomicFile (
        path,
        true,
        AtomicWriteKind.Archive,
        archivedMeta,
        "",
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
      ReleaseLock (lockPath);
    }
  }

  private CreateSliceError CheckCreatePreconditions (SliceId id) {
    if (!this.IsOpened) {
      return CreateSliceError.RepositoryNotOpened;
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return CreateSliceError.RepositoryNotFound;
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return CreateSliceError.IoFailure;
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

  private ReadSliceError ValidateFrontMatter (
    SliceFrontMatterFields fields, SliceId id, out SliceMeta meta) {
    meta = default;

    if (string.IsNullOrEmpty (fields.Identity)) {
      return ReadSliceError.FrontMatterMissing;
    }

    if (string.IsNullOrEmpty (fields.Created)) {
      return ReadSliceError.FrontMatterMissing;
    }

    if (fields.Archived is not null && fields.Append is not null) {
      return ReadSliceError.ArchivedAppendPresent;
    }

    if (fields.Archived?.Length is 0) {
      return ReadSliceError.ArchivedEmpty;
    }

    if (fields.Append is SliceAppend append && !IsDefinedAppend (append)) {
      return ReadSliceError.AppendInvalid;
    }

    if (!IsValidIdentity (fields.Identity)) {
      return ReadSliceError.IdentityInvalid;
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
      return lookupError;
    }

    meta = new SliceMeta (
      id,
      fields.Identity,
      fields.Created,
      fields.Append,
      fields.Archived
    );

    return ReadSliceError.None;
  }

  private static void WriteAppendContent (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceAppend append,
    string timestamp,
    ReadOnlySpan<byte> content
  ) {
    WriteBytes (destination, ref position, buffer, "\n\n"u8);
    WriteBytes (destination, ref position, buffer, content);

    switch (append) {
      case SliceAppend.None:
        break;
      case SliceAppend.Divider:
        WriteBytes (destination, ref position, buffer, "\n\n---"u8);
        break;
      case SliceAppend.Timestamp:
        WriteBytes (destination, ref position, buffer, "\n\n> "u8);
        WriteUtf8 (destination, ref position, buffer, timestamp);
        WriteBytes (destination, ref position, buffer, "\n\n---"u8);
        break;
      default:
        throw new InvalidOperationException ("Unknown append mode.");
    }
  }

  private static void WriteBytes (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    ReadOnlySpan<byte> data
  ) {
    while (!data.IsEmpty) {
      int count = Math.Min (data.Length, buffer.Length);
      data[..count].CopyTo (buffer);
      RandomAccess.Write (destination, buffer[..count], position);
      position += count;
      data = data[count..];
    }
  }

  private static void WriteUtf8 (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    string text
  ) {
    int count = _utf8.GetByteCount (text);

    if (count <= buffer.Length) {
      int written = _utf8.GetBytes (text.AsSpan (), buffer);
      RandomAccess.Write (destination, buffer[..written], position);
      position += written;
      return;
    }

    byte[] bytes = _utf8.GetBytes (text);
    WriteBytes (destination, ref position, buffer, bytes);
  }

  private static string CreateFileToken () {
    Span<char> chars = stackalloc char[32];
    _ = Guid.NewGuid ().TryFormat (chars, out int written, "N");

    return new string (chars[..written]);
  }

  private static void CopyRange (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    long start,
    long length,
    Span<byte> buffer
  ) {
    if (start < 0 || length < 0 || start > sourceLength - length) {
      throw new IOException ("Source file changed during copy.");
    }

    long readPosition = start;
    long remaining = length;

    while (remaining > 0) {
      int wanted = (int)Math.Min (remaining, buffer.Length);
      int read = RandomAccess.Read (
        source, buffer[..wanted], readPosition
      );

      if (read is 0) {
        throw new IOException ("Unexpected end of source file.");
      }

      RandomAccess.Write (destination, buffer[..read], position);
      readPosition += read;
      position += read;
      remaining -= read;
    }
  }

  private static void CopyExistingFile (
    string path,
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer
  ) {
    using SafeFileHandle source = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    CopyRange (
      source, sourceLength, destination, ref position,
      0, sourceLength, buffer
    );
  }

  private static void WriteArchiveContent (
    string sourcePath,
    SafeFileHandle destination,
    ref long position,
    SliceMeta meta,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    SliceFrontMatter.WriteStandardFields (
      destination, ref position, buffer, meta
    );

    using SafeFileHandle source = File.OpenHandle (
      sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    CopyUncoveredFrontMatter (
      source, sourceLength, destination, ref position, layout, buffer
    );
    SliceFrontMatter.WriteClosingFence (destination, ref position);
    CopyRange (
      source,
      sourceLength,
      destination,
      ref position,
      layout.BodyStart,
      sourceLength - layout.BodyStart,
      buffer
    );
  }

  private static void CopyUncoveredFrontMatter (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    Span<int> starts = stackalloc int[4];
    Span<int> ends = stackalloc int[4];
    int count = 0;

    AddLineRange (layout.IdentityLine, starts, ends, ref count);
    AddLineRange (layout.CreatedLine, starts, ends, ref count);
    AddLineRange (layout.AppendLine, starts, ends, ref count);
    AddLineRange (layout.ArchivedLine, starts, ends, ref count);

    for (int index = 1; index < count; index++) {
      int start = starts[index];
      int end = ends[index];
      int target = index - 1;

      while (target >= 0 && starts[target] > start) {
        starts[target + 1] = starts[target];
        ends[target + 1] = ends[target];
        target--;
      }

      starts[target + 1] = start;
      ends[target + 1] = end;
    }

    long cursor = FrontMatterContentStart;
    long contentEnd = layout.ContentEnd;

    for (int index = 0; index < count; index++) {
      long start = starts[index];
      long end = ends[index];

      if (start > cursor) {
        CopyRange (
          source, sourceLength, destination, ref position,
          cursor, start - cursor, buffer
        );
      }

      if (end > cursor) {
        cursor = end;
      }
    }

    if (cursor < contentEnd) {
      CopyRange (
        source, sourceLength, destination, ref position,
        cursor, contentEnd - cursor, buffer
      );
    }
  }

  private static void AddLineRange (
    SliceFrontMatterLineRange line,
    Span<int> starts,
    Span<int> ends,
    ref int count
  ) {
    if (line.IsEmpty) {
      return;
    }

    starts[count] = line.Start;
    ends[count] = line.End;
    count++;
  }

  private static string BuildLink (string repositoryId, SliceId id) {
    Span<char> chars = stackalloc char[36];

    id.WriteCanonical (chars);

    return $"omm://{repositoryId}/s/{chars}";
  }

  private static bool IsDefinedAppend (SliceAppend append)
    => append is SliceAppend.None
      or SliceAppend.Divider
      or SliceAppend.Timestamp;

  public static bool IsValidIdentity (string? identity) {
    if (string.IsNullOrEmpty (identity)
      || identity.Length > MaxIdentityLength
      || string.Equals (identity, ".", StringComparison.OrdinalIgnoreCase)
      || identity.Contains ("..", StringComparison.OrdinalIgnoreCase)) {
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

  private static bool IsValidRepositoryId (string id) {
    if (string.IsNullOrEmpty (id) || id.Length > MaxRepositoryIdLength) {
      return false;
    }

    foreach (char value in id) {
      if (value is not ((>= 'a' and <= 'z') or '-'
        or '.'
        or ':')) {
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
          name, identity, StringComparison.OrdinalIgnoreCase
        )) {
          return WriterLookupResult.Defined;
        }
      }
    }
    catch (DirectoryNotFoundException) {
      return PathRules.ClassifyNotFound (identities)
        is PathEntryStatus.Missing
        ? WriterLookupResult.IdentitiesMissing
        : WriterLookupResult.IoFailure;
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

    id.WriteCanonical (chars);

    string text = new (chars);

    return Path.Combine (
      Path.Combine (this.Root, SourceDirectoryName, text[..2]),
      text[2..] + ".md"
    );
  }

  private static (Dict Entries, ReadMapError Error)
    ParseMapStream (FileStream stream) {
    Decoder decoder = _strictUtf8.GetDecoder ();
    Span<byte> bytes = stackalloc byte[MapBufferSize];
    Span<char> chars = stackalloc char[MapBufferSize];
    StringBuilder line = new ();
    Dictionary<string, string> entries = new (
      StringComparer.OrdinalIgnoreCase
    );
    bool isFirstChar = true;
    int read;

    while ((read = stream.Read (bytes)) > 0) {
      int charCount;

      try {
        charCount = decoder.GetChars (bytes[..read], chars, false);
      }
      catch (DecoderFallbackException) {
        return (null!, ReadMapError.MapMalformed);
      }

      for (int index = 0; index < charCount; index++) {
        char value = chars[index];

        if (isFirstChar) {
          isFirstChar = false;

          if (value is '\uFEFF') {
            return (null!, ReadMapError.MapMalformed);
          }
        }

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          ReadMapError lineError = AddMapLine (line, entries);

          if (lineError is not ReadMapError.None) {
            return (null!, lineError);
          }

          line.Clear ();
          continue;
        }

        line.Append (value);
      }
    }

    try {
      int tail = decoder.GetChars (
        ReadOnlySpan<byte>.Empty, chars, true
      );

      for (int index = 0; index < tail; index++) {
        char value = chars[index];

        if (value is '\r') {
          return (null!, ReadMapError.MapMalformed);
        }

        if (value is '\n') {
          ReadMapError lineError = AddMapLine (line, entries);

          if (lineError is not ReadMapError.None) {
            return (null!, lineError);
          }

          line.Clear ();
          continue;
        }

        line.Append (value);
      }
    }
    catch (DecoderFallbackException) {
      return (null!, ReadMapError.MapMalformed);
    }

    if (line.Length > 0) {
      ReadMapError lineError = AddMapLine (line, entries);

      if (lineError is not ReadMapError.None) {
        return (null!, lineError);
      }
    }

    return (
      entries.ToFrozenDictionary (StringComparer.OrdinalIgnoreCase),
      ReadMapError.None
    );
  }

  private static ReadMapError AddMapLine (
    StringBuilder line, Dictionary<string, string> entries) {
    if (line.Length is 0) {
      return ReadMapError.None;
    }

    if (line[^1] is ' ') {
      return ReadMapError.MapMalformed;
    }

    int separator = -1;

    for (int index = 0; index < line.Length; index++) {
      if (line[index] is ' ') {
        separator = index;
        break;
      }
    }

    if (separator <= 0 || separator == line.Length - 1) {
      return ReadMapError.MapMalformed;
    }

    string id = line.ToString (0, separator);

    if (!IsValidRepositoryId (id)) {
      return ReadMapError.RepositoryIdInvalid;
    }

    string mapInfo = line.ToString (
      separator + 1, line.Length - separator - 1
    );

    return entries.TryAdd (id, mapInfo)
      ? ReadMapError.None
      : ReadMapError.DuplicateRepositoryId;
  }

  private static ReadMapError ClassifyMissingMapPath (string path)
    => PathRules.ClassifyNotFound (path)
      is PathEntryStatus.Missing
        ? ReadMapError.MapNotFound
        : ReadMapError.IoFailure;

  private LockResult AcquireLock (string lockPath) {
    for (int attempt = 0; attempt <= LockMaxRetries; attempt++) {
      try {
        using var stream = new FileStream (
          lockPath,
          FileMode.CreateNew,
          FileAccess.Write,
          FileShare.None
        );

        return LockResult.Acquired;
      }
      catch (UnauthorizedAccessException) {
        return LockResult.IoFailure;
      }
      catch (IOException exception) when (
        this.IsLockContention (lockPath, exception)) {
        if (!WaitBeforeLockRetry (attempt)) {
          return LockResult.Busy;
        }
      }
      catch (IOException) {
        return LockResult.IoFailure;
      }
      catch (ArgumentException) {
        return LockResult.IoFailure;
      }
      catch (NotSupportedException) {
        return LockResult.IoFailure;
      }
      catch (SecurityException) {
        return LockResult.IoFailure;
      }
    }

    return LockResult.Busy;
  }

  private bool IsLockContention (
    string lockPath, IOException exception) {
    int code = exception.HResult & 0xFFFF;
    bool isContentionCode = OperatingSystem.IsWindows ()
      ? code is 0x20 or 0x21 or 0x50 or 0xB7
      : code is 0x11;

    if (!isContentionCode) {
      return false;
    }

    if (OperatingSystem.IsWindows () && code is (0x20 or 0x21)) {
      return true;
    }

    try {
      var attributes = File.GetAttributes (lockPath);

      if ((attributes & FileAttributes.Directory) != 0) {
        return false;
      }
    }
    catch (FileNotFoundException) {
      // The lock file existed when creation failed and is now gone.
    }
    catch (DirectoryNotFoundException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }

    return CanCreateInDirectory (lockPath);
  }

  private static bool CanCreateInDirectory (string path) {
    string directory = Path.GetDirectoryName (path) ?? "";
    string probePath = Path.Combine (
      directory, ".omm-lock-probe-" + CreateFileToken ()
    );

    try {
      using var probe = new FileStream (
        probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None
      );

      return true;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }
    finally {
      try {
        File.Delete (probePath);
      }
      catch (IOException) {
        // Best effort cleanup of the contention probe.
      }
      catch (UnauthorizedAccessException) {
        // Best effort cleanup of the contention probe.
      }
      catch (ArgumentException) {
        // Best effort cleanup of the contention probe.
      }
      catch (NotSupportedException) {
        // Best effort cleanup of the contention probe.
      }
      catch (SecurityException) {
        // Best effort cleanup of the contention probe.
      }
    }
  }

  private static bool WaitBeforeLockRetry (int attempt) {
    if (attempt >= LockMaxRetries) {
      return false;
    }

    TimeSpan delay = TimeSpan.FromMilliseconds (
      LockBaseDelayMilliseconds * (1 << attempt)
    );

    Thread.Sleep (delay);
    return true;
  }

  private static void ReleaseLock (string lockPath) {
    try {
      File.Delete (lockPath);
    }
    catch (IOException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (UnauthorizedAccessException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (ArgumentException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (NotSupportedException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (SecurityException) {
      // A failed release leaves the lock for manual removal.
    }
  }

  private static bool EntryExists (string path)
    => PathRules.ProbeEntry (path)
      is PathEntryStatus.File or PathEntryStatus.Directory;

  private AtomicWriteResult WriteAtomicFile (
    string targetPath,
    bool overwrite,
    AtomicWriteKind kind,
    SliceMeta meta,
    string timestamp,
    ReadOnlySpan<byte> content,
    SliceFrontMatterLayout layout,
    byte[] buffer
  ) {
    string? tempPath = null;

    try {
      string directory = Path.GetDirectoryName (targetPath) ?? "";
      string temp = Path.Combine (
        directory,
        "." + Path.GetFileName (targetPath) + "."
          + CreateFileToken () + ".tmp"
      );

      tempPath = temp;

      using (SafeFileHandle destination = File.OpenHandle (
        temp, FileMode.CreateNew, FileAccess.Write, FileShare.None
      )) {
        long position = 0;

        switch (kind) {
          case AtomicWriteKind.Create:
            SliceFrontMatter.WriteStandardFields (
              destination, ref position, buffer, meta
            );
            SliceFrontMatter.WriteClosingFence (destination, ref position);
            break;
          case AtomicWriteKind.Append:
            if (meta.Append is not SliceAppend append) {
              throw new InvalidOperationException ("Append mode missing.");
            }

            CopyExistingFile (
              targetPath, destination, ref position, buffer
            );
            WriteAppendContent (
              destination,
              ref position,
              buffer,
              append,
              timestamp,
              content
            );
            break;
          case AtomicWriteKind.Archive:
            WriteArchiveContent (
              targetPath,
              destination,
              ref position,
              meta,
              layout,
              buffer
            );
            break;
          default:
            throw new InvalidOperationException ("Unknown write kind.");
        }

        RandomAccess.FlushToDisk (destination);
      }

      try {
        File.Move (temp, targetPath, overwrite);
      }
      catch (IOException) when (
        !overwrite && EntryExists (targetPath)) {
        return AtomicWriteResult.AlreadyExists;
      }
      catch (UnauthorizedAccessException) when (
        !overwrite && EntryExists (targetPath)) {
        return AtomicWriteResult.AlreadyExists;
      }

      tempPath = null;
      return AtomicWriteResult.Success;
    }
    catch (PathTooLongException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (IOException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (ArgumentException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (NotSupportedException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (SecurityException) {
      return AtomicWriteResult.IoFailure;
    }
    finally {
      if (tempPath is not null) {
        try {
          File.Delete (tempPath);
        }
        catch (IOException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (UnauthorizedAccessException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (ArgumentException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (NotSupportedException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (SecurityException) {
          // Best effort cleanup; the target file is never modified.
        }
      }
    }
  }

  private RepositoryRootStatus GetRootStatus ()
    => PathRules.ProbeDirectory (
      this.Root, verifyAccess: true
    ) switch {
      PathEntryStatus.Directory => RepositoryRootStatus.Ok,
      PathEntryStatus.Missing => RepositoryRootStatus.Missing,
      PathEntryStatus.File => RepositoryRootStatus.IoFailure,
      PathEntryStatus.InvalidComponent => RepositoryRootStatus.IoFailure,
      PathEntryStatus.IoFailure => RepositoryRootStatus.IoFailure,
      _ => RepositoryRootStatus.IoFailure,
    };

  private static AppendSliceError MapAppendValidationError (
    ReadSliceError error) => error switch {
      ReadSliceError.None => AppendSliceError.None,
      ReadSliceError.RepositoryNotOpened =>
        AppendSliceError.RepositoryNotOpened,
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
      _ => AppendSliceError.IoFailure,
    };

  private static ArchiveSliceError MapArchiveValidationError
    (ReadSliceError error) => error switch {
      ReadSliceError.None => ArchiveSliceError.None,
      ReadSliceError.RepositoryNotOpened =>
        ArchiveSliceError.RepositoryNotOpened,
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
      _ => ArchiveSliceError.IoFailure,
    };

  private enum RepositoryRootStatus {
    Ok = 0,
    Missing = 1,
    IoFailure = 2,
  }

  private enum WriterLookupResult {
    Defined = 0,
    NotDefined = 1,
    IdentitiesMissing = 2,
    IoFailure = 3,
  }

  private enum AtomicWriteKind {
    Create = 0,
    Append = 1,
    Archive = 2,
  }

  private enum LockResult {
    Acquired = 0,
    Busy = 1,
    IoFailure = 2,
  }

  private enum AtomicWriteResult {
    Success = 0,
    AlreadyExists = 1,
    IoFailure = 2,
  }
}
