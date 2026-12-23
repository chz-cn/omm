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
using Omm.Yaml;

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

  private static readonly UTF8Encoding _strict_utf8 = new (false, true);

  public string Root { get; } = root;

  public bool IsOpened => !string.IsNullOrEmpty (this.Root);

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

  public ReadSliceResult ReadSlice (ReadOnlySpan<byte> uuid) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: false);
  }

  public ReadSliceResult ReadSlice (string? uuid) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: false);
  }

  public ReadSliceResult ReadSlice (SliceId id) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: false);
  }

  public ReadSliceResult ReadSliceLarge (ReadOnlySpan<byte> uuid) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: true);
  }

  public ReadSliceResult ReadSliceLarge (string? uuid) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!SliceId.TryParse (uuid, out var id)) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: true);
  }

  public ReadSliceResult ReadSliceLarge (SliceId id) {
    if (!this.IsOpened) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotOpened);
    }

    var rootStatus = this.GetRootStatus ();

    if (rootStatus is RepositoryRootStatus.Missing) {
      return new ReadSliceResult (ReadSliceError.RepositoryNotFound);
    }

    if (rootStatus is RepositoryRootStatus.IoFailure) {
      return new ReadSliceResult (ReadSliceError.IoFailure);
    }

    if (!id.IsValid) {
      return new ReadSliceResult (ReadSliceError.InvalidUuid);
    }

    return this.ReadSliceCore (id, largeFile: true);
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

      DateTime created = Timestamp.Now ();
      SliceMeta meta = append is SliceAppend value
        ? new SliceMeta (id, identity, created, value)
        : new SliceMeta (id, identity, created);
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var writeResult = this.WriteAtomicFile (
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
      ReleaseLock (lockPath);
    }
  }

  private ReadSliceResult ReadSliceCore (SliceId id, bool largeFile) {
    string path = this.GetSlicePath (id);
    var layout = largeFile
      ? SliceFrontMatter.ReadLargeFileLayout (path)
      : SliceFrontMatter.ReadFileLayout (path);

    if (layout.Error is not ReadSliceError.None) {
      return new ReadSliceResult (layout.Error);
    }

    return this.ValidateFrontMatter (
      layout.Fields, id, layout.Warning
    );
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
      var layout =
        SliceFrontMatter.ReadFileLayout (path, buffer);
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

      SliceMeta meta = validation.Meta;

      if (meta.Append is not SliceAppend append) {
        return AppendSliceError.NotAppendMode;
      }

      DateTime timestamp = append is SliceAppend.Timestamp
        ? Timestamp.Now ()
        : default;

      var writeResult = this.WriteAtomicFile (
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
      var layout =
        SliceFrontMatter.ReadFileLayout (path, buffer);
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

      SliceMeta meta = validation.Meta;
      ArchivedSliceMeta archivedMeta = new (
        id,
        meta.Identity,
        meta.Created,
        Timestamp.Now ()
      );
      var writeResult = this.WriteAtomicFile (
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

  private ReadSliceResult ValidateFrontMatter (
    SliceFrontMatterFields fields, SliceId id,
    ReadSliceWarning warning = ReadSliceWarning.None) {
    if (string.IsNullOrEmpty (fields.Identity)) {
      return new ReadSliceResult (
        ReadSliceError.FrontMatterMissing, warning
      );
    }

    if (fields.Archived is not null && fields.Append is not null) {
      return new ReadSliceResult (
        ReadSliceError.ArchivedAppendPresent, warning
      );
    }

    if (fields.Append is SliceAppend append && !IsDefinedAppend (append)) {
      return new ReadSliceResult (
        ReadSliceError.AppendInvalid, warning
      );
    }

    if (!IsValidIdentity (fields.Identity)) {
      return new ReadSliceResult (
        ReadSliceError.IdentityInvalid, warning
      );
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
      return new ReadSliceResult (lookupError, warning);
    }

    if (fields.Archived is DateTime archived) {
      return new ReadSliceResult (new ArchivedSliceMeta (
        id, fields.Identity, fields.Created, archived
      ), warning);
    }

    if (fields.Append is SliceAppend appendMode) {
      return new ReadSliceResult (new SliceMeta (
        id, fields.Identity, fields.Created, appendMode
      ), warning);
    }

    return new ReadSliceResult (
      new SliceMeta (id, fields.Identity, fields.Created), warning
    );
  }

  private static bool TryWriteAppendContent (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceAppend append,
    DateTime timestamp,
    ReadOnlySpan<byte> content
  ) {
    WriteLiteral (destination, ref position, "\n\n"u8);
    WriteBytes (destination, ref position, buffer, content);

    switch (append) {
      case SliceAppend.None:
        return true;
      case SliceAppend.Divider:
        WriteLiteral (destination, ref position, "\n\n---"u8);
        return true;
      case SliceAppend.Timestamp:
        Span<byte> timestamp_bytes = stackalloc byte[20];

        if (Timestamp.TryFormatTo (timestamp, timestamp_bytes) is 0) {
          return false;
        }

        WriteLiteral (destination, ref position, "\n\n> "u8);
        WriteLiteral (destination, ref position, timestamp_bytes);
        WriteLiteral (destination, ref position, "\n\n---"u8);
        return true;
      default:
        return false;
    }
  }

  private static void WriteLiteral (
    SafeFileHandle destination,
    ref long position,
    ReadOnlySpan<byte> data
  ) {
    RandomAccess.Write (destination, data, position);
    position += data.Length;
  }

  private static bool TryWriteHeader (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceMeta meta
  ) {
    int written = meta.TryFormatTo (buffer);

    if (written is 0) {
      return false;
    }

    RandomAccess.Write (destination, buffer[..written], position);
    position += written;
    return true;
  }

  private static bool TryWriteHeader (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    ArchivedSliceMeta meta
  ) {
    int written = meta.TryFormatTo (buffer);

    if (written is 0) {
      return false;
    }

    RandomAccess.Write (destination, buffer[..written], position);
    position += written;
    return true;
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

  private static string CreateFileToken () {
    Span<char> chars = stackalloc char[32];
    _ = Guid.NewGuid ().TryFormat (chars, out int written, "N");

    return new string (chars[..written]);
  }

  private static bool TryCopyRange (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    long start,
    long length,
    Span<byte> buffer
  ) {
    if (start < 0 || length < 0 || start > sourceLength - length) {
      return false;
    }

    long readPosition = start;
    long remaining = length;

    while (remaining > 0) {
      int wanted = (int)Math.Min (remaining, buffer.Length);
      int read = RandomAccess.Read (
        source, buffer[..wanted], readPosition
      );

      if (read is 0) {
        return false;
      }

      RandomAccess.Write (destination, buffer[..read], position);
      readPosition += read;
      position += read;
      remaining -= read;
    }

    return true;
  }

  private static bool TryCopyExistingFile (
    string path,
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer
  ) {
    using var source = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    return TryCopyRange (
      source, sourceLength, destination, ref position,
      0, sourceLength, buffer
    );
  }

  private static bool TryWriteArchiveContent (
    string sourcePath,
    SafeFileHandle destination,
    ref long position,
    ArchivedSliceMeta meta,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    if (!TryWriteHeader (destination, ref position, buffer, meta)) {
      return false;
    }

    using var source = File.OpenHandle (
      sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    if (!TryCopyUncoveredFrontMatter (
      source, sourceLength, destination, ref position, layout, buffer
    )) {
      return false;
    }

    WriteLiteral (destination, ref position, "---"u8);
    return TryCopyRange (
      source,
      sourceLength,
      destination,
      ref position,
      layout.BodyStart,
      sourceLength - (long)layout.BodyStart,
      buffer
    );
  }

  private static bool TryCopyUncoveredFrontMatter (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    Span<uint> starts = stackalloc uint[4];
    Span<uint> ends = stackalloc uint[4];
    int count = 0;

    AddLineRange (layout.IdentityLine, starts, ends, ref count);
    AddLineRange (layout.CreatedLine, starts, ends, ref count);
    AddLineRange (layout.AppendLine, starts, ends, ref count);
    AddLineRange (layout.ArchivedLine, starts, ends, ref count);

    for (int index = 1; index < count; index++) {
      uint start = starts[index];
      uint end = ends[index];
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

      if (start > cursor && !TryCopyRange (
        source, sourceLength, destination, ref position,
        cursor, start - cursor, buffer
      )) {
        return false;
      }

      if (end > cursor) {
        cursor = end;
      }
    }

    if (cursor < contentEnd) {
      return TryCopyRange (
        source, sourceLength, destination, ref position,
        cursor, contentEnd - cursor, buffer
      );
    }

    return true;
  }

  private static void AddLineRange (
    LineRange line,
    Span<uint> starts,
    Span<uint> ends,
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
          name, identity, StringComparison.Ordinal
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
    var decoder = _strict_utf8.GetDecoder ();
    Span<byte> bytes = stackalloc byte[MapBufferSize];
    Span<char> chars = stackalloc char[MapBufferSize];
    StringBuilder line = new ();
    Dictionary<string, string> entries = new (
      StringComparer.Ordinal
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
          var lineError = AddMapLine (line, entries);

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
          var lineError = AddMapLine (line, entries);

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
      var lineError = AddMapLine (line, entries);

      if (lineError is not ReadMapError.None) {
        return (null!, lineError);
      }
    }

    return (
      entries.ToFrozenDictionary (StringComparer.Ordinal),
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
    ArchivedSliceMeta archivedMeta,
    DateTime timestamp,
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

      using (var destination = File.OpenHandle (
        temp, FileMode.CreateNew, FileAccess.Write, FileShare.None
      )) {
        long position = 0;

        switch (kind) {
          case AtomicWriteKind.Create:
            if (!TryWriteHeader (destination, ref position, buffer, meta)) {
              return AtomicWriteResult.IoFailure;
            }

            WriteLiteral (destination, ref position, "---"u8);
            break;
          case AtomicWriteKind.Append:
            if (meta.Append is not SliceAppend append) {
              return AtomicWriteResult.IoFailure;
            }

            if (!TryCopyExistingFile (
              targetPath, destination, ref position, buffer
            )) {
              return AtomicWriteResult.IoFailure;
            }

            if (!TryWriteAppendContent (
              destination,
              ref position,
              buffer,
              append,
              timestamp,
              content
            )) {
              return AtomicWriteResult.IoFailure;
            }

            break;
          case AtomicWriteKind.Archive:
            if (!TryWriteArchiveContent (
              targetPath,
              destination,
              ref position,
              archivedMeta,
              layout,
              buffer
            )) {
              return AtomicWriteResult.IoFailure;
            }

            break;
          default:
            return AtomicWriteResult.IoFailure;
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
      ReadSliceError.FileTooLarge => AppendSliceError.FileTooLarge,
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
      ReadSliceError.FileTooLarge => ArchiveSliceError.FileTooLarge,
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
