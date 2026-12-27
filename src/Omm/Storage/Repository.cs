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
using Omm.Yaml;

namespace Omm.Storage;

public readonly struct Repository (string root) {
  private const string SourceDirectoryName = "src";
  private const string LockDirectoryName = "lock";
  private const string TempDirectoryName = "tmp";
  private const int HeaderBufferSize = 256;

  public string Root { get; } = root;

  public static (Repository Repository, OpenRepositoryError Error)
    TryOpen (string? path) {
    string? full = PathRules.TryGetFullPath (path);

    if (full is null) {
      return (default, OpenRepositoryError.InvalidPath);
    }

    var root_error = CreateDirectory (full);

    if (root_error is not OpenRepositoryError.None) {
      return (default, root_error);
    }

    var lock_error = CreateDirectory (Path.Join (full, LockDirectoryName));

    if (lock_error is not OpenRepositoryError.None) {
      return (default, lock_error);
    }

    var temp_error = CreateDirectory (Path.Join (full, TempDirectoryName));

    if (temp_error is not OpenRepositoryError.None) {
      return (default, temp_error);
    }

    return (new (full), OpenRepositoryError.None);
  }

  public CreateSliceResult CreateSlice (string identity)
    => this.CreateSliceWithAppend (identity, default);

  public CreateSliceResult CreateSliceAppend (string identity) {
    var (append, config_error) = ConfigFile.TryLoadDefaultAppend ();

    if (config_error is not CreateSliceError.None) {
      return new (config_error);
    }

    return this.CreateSliceWithAppend (identity, append);
  }

  public CreateSliceResult CreateSliceAppend (
    string identity, SliceAppend append)
    => this.CreateSliceWithAppend (identity, append);

  public ReadSliceResult ReadSliceMeta (SliceId id)
    => this.ReadMeta (id, large_file: false);

  public ReadSliceResult ReadSliceMetaLarge (SliceId id)
    => this.ReadMeta (id, large_file: true);

  public AppendSliceError Append (
    SliceId id, string identity, ReadOnlySpan<byte> content) {
    if (!Directory.Exists (this.Root)) {
      return AppendSliceError.RepositoryNotFound;
    }

    if (!id.IsValid) {
      return AppendSliceError.InvalidUuid;
    }

    if (!SliceFrontMatterFields.IsValidIdentity (identity)) {
      return AppendSliceError.IdentityInvalid;
    }

    string path = this.GetSlicePath (id);
    var target = new Atomic (path);
    using var write = new WriteSlice (
      target, this.GetLockPath (id), this.GetTempPath ()
    );

    switch (write.LockError) {
      case LockError.None:
        break;
      case LockError.Busy:
        return AppendSliceError.LockTimeout;
      case LockError.LockDirectoryNotFound:
        return AppendSliceError.LockDirectoryNotFound;
      case LockError.IoFailure:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    SliceFrontMatterLayout layout;

    var (source_handle, open_error) = target.TryOpen ();

    switch (open_error) {
      case AtomicOpenError.None:
        break;
      case AtomicOpenError.NotFound:
        return AppendSliceError.SliceNotFound;
      case AtomicOpenError.IoFailure:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    using (var source = source_handle) {
      layout = SliceFrontMatter.ReadFileLayout (source);
    }

    var fields = layout.Fields;
    var read_error = (layout.Error is ReadSliceError.None) switch {
      true => fields.Validate (),
      false => layout.Error,
    };

    if (read_error is not ReadSliceError.None) {
      return read_error switch {
        ReadSliceError.None => AppendSliceError.None,
        ReadSliceError.RepositoryNotFound => AppendSliceError.RepositoryNotFound,
        ReadSliceError.InvalidUuid => AppendSliceError.InvalidUuid,
        ReadSliceError.SliceNotFound => AppendSliceError.SliceNotFound,
        ReadSliceError.IdentitiesMissing => AppendSliceError.IdentitiesMissing,
        ReadSliceError.FrontMatterMissing =>
          AppendSliceError.FrontMatterMissing,
        ReadSliceError.IdentityInvalid => AppendSliceError.IdentityInvalid,
        ReadSliceError.IdentityNotDefined =>
          AppendSliceError.IdentityNotDefined,
        ReadSliceError.TimestampInvalid => AppendSliceError.TimestampInvalid,
        ReadSliceError.FrontMatterMalformed =>
          AppendSliceError.FrontMatterMalformed,
        ReadSliceError.DuplicateField => AppendSliceError.DuplicateField,
        ReadSliceError.ArchivedEmpty => AppendSliceError.ArchivedEmpty,
        ReadSliceError.AppendInvalid => AppendSliceError.AppendInvalid,
        ReadSliceError.ArchivedAppendPresent =>
          AppendSliceError.ArchivedAppendPresent,
        ReadSliceError.IoFailure => AppendSliceError.IoFailure,
        ReadSliceError.FileTooLarge => AppendSliceError.FileTooLarge,
        _ => (AppendSliceError)(-1),
      };
    }

    switch (IdentityDirectory.Lookup (this.Root, identity)) {
      case IdentityLookupError.None:
        break;
      case IdentityLookupError.IdentitiesMissing:
        return AppendSliceError.IdentitiesMissing;
      case IdentityLookupError.NotDefined:
        return AppendSliceError.IdentityNotDefined;
      case IdentityLookupError.IoFailure:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    if (!string.Equals (identity, fields.Identity, StringComparison.Ordinal)) {
      return AppendSliceError.IdentityMismatch;
    }

    if (fields.Archived != default) {
      return AppendSliceError.SliceArchived;
    }

    if (!SliceAppendText.IsDefined (fields.Append)) {
      return AppendSliceError.NotAppendMode;
    }

    var timestamp = (fields.Append is SliceAppend.Timestamp) switch {
      true => Timestamp.Now (),
      false => default,
    };
    Span<byte> suffix = stackalloc byte[SliceAppendText.MaxSuffixLength];
    int suffix_length = SliceAppendText.TryFormatSuffix (
      fields.Append, timestamp, suffix
    );

    if (suffix_length is 0 && fields.Append is not SliceAppend.None) {
      return AppendSliceError.IoFailure;
    }

    switch (write.CreateTemp ()) {
      case TempError.None:
        break;
      case TempError.TempDirectoryNotFound:
        return AppendSliceError.TempDirectoryNotFound;
      case TempError.IoFailure:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    if (!write.TryCopyFrom (path)) {
      return AppendSliceError.IoFailure;
    }

    if (!write.TryWrite (SliceAppendText.Separator)
      || !write.TryWrite (content)
      || !write.TryWrite (suffix[..suffix_length])
      || !write.TryFlush ()) {
      return AppendSliceError.IoFailure;
    }

    return write.Commit (overwrite: true) switch {
      CommitError.None => AppendSliceError.None,
      CommitError.AlreadyExists or CommitError.IoFailure =>
        AppendSliceError.IoFailure,
      _ => (AppendSliceError)(-1),
    };
  }

  public ArchiveSliceError Archive (SliceId id) {
    if (!Directory.Exists (this.Root)) {
      return ArchiveSliceError.RepositoryNotFound;
    }

    if (!id.IsValid) {
      return ArchiveSliceError.InvalidUuid;
    }

    string path = this.GetSlicePath (id);
    var target = new Atomic (path);
    using var write = new WriteSlice (
      target, this.GetLockPath (id), this.GetTempPath ()
    );

    switch (write.LockError) {
      case LockError.None:
        break;
      case LockError.Busy:
        return ArchiveSliceError.LockTimeout;
      case LockError.LockDirectoryNotFound:
        return ArchiveSliceError.LockDirectoryNotFound;
      case LockError.IoFailure:
        return ArchiveSliceError.IoFailure;
      default:
        return (ArchiveSliceError)(-1);
    }

    {
      var (source_handle, open_error) = target.TryOpen ();

      switch (open_error) {
        case AtomicOpenError.None:
          break;
        case AtomicOpenError.NotFound:
          return ArchiveSliceError.SliceNotFound;
        case AtomicOpenError.IoFailure:
          return ArchiveSliceError.IoFailure;
        default:
          return (ArchiveSliceError)(-1);
      }

      using var source = source_handle;
      var layout = SliceFrontMatter.ReadFileLayout (source);
      var validation = (layout.Error is ReadSliceError.None) switch {
        true => this.ValidateFrontMatter (layout.Fields, id),
        false => new ReadSliceResult (layout.Error),
      };

      if (validation.Error is not ReadSliceError.None) {
        return validation.Error switch {
          ReadSliceError.None => ArchiveSliceError.None,
          ReadSliceError.RepositoryNotFound =>
            ArchiveSliceError.RepositoryNotFound,
          ReadSliceError.InvalidUuid => ArchiveSliceError.InvalidUuid,
          ReadSliceError.SliceNotFound => ArchiveSliceError.SliceNotFound,
          ReadSliceError.IdentitiesMissing =>
            ArchiveSliceError.IdentitiesMissing,
          ReadSliceError.FrontMatterMissing =>
            ArchiveSliceError.FrontMatterMissing,
          ReadSliceError.IdentityInvalid => ArchiveSliceError.IdentityInvalid,
          ReadSliceError.IdentityNotDefined =>
            ArchiveSliceError.IdentityNotDefined,
          ReadSliceError.TimestampInvalid => ArchiveSliceError.TimestampInvalid,
          ReadSliceError.FrontMatterMalformed =>
            ArchiveSliceError.FrontMatterMalformed,
          ReadSliceError.DuplicateField => ArchiveSliceError.DuplicateField,
          ReadSliceError.ArchivedEmpty => ArchiveSliceError.ArchivedEmpty,
          ReadSliceError.AppendInvalid => ArchiveSliceError.AppendInvalid,
          ReadSliceError.ArchivedAppendPresent =>
            ArchiveSliceError.ArchivedAppendPresent,
          ReadSliceError.IoFailure => ArchiveSliceError.IoFailure,
          ReadSliceError.FileTooLarge => ArchiveSliceError.FileTooLarge,
          _ => (ArchiveSliceError)(-1),
        };
      }

      if (validation.IsArchived) {
        return ArchiveSliceError.SliceAlreadyArchived;
      }

      var meta = validation.Meta;
      ArchivedSliceMeta archived_meta = new (
        id, meta.Identity, meta.Created, Timestamp.Now ()
      );
      Span<byte> header = stackalloc byte[HeaderBufferSize];
      int header_length = archived_meta.TryFormatTo (header);

      if (header_length is 0) {
        return ArchiveSliceError.IoFailure;
      }

      switch (write.CreateTemp ()) {
        case TempError.None:
          break;
        case TempError.TempDirectoryNotFound:
          return ArchiveSliceError.TempDirectoryNotFound;
        case TempError.IoFailure:
          return ArchiveSliceError.IoFailure;
        default:
          return (ArchiveSliceError)(-1);
      }

      uint source_length = Atomic.TryGetLength (source);

      if (source_length is 0) {
        return ArchiveSliceError.IoFailure;
      }

      Span<LineRange> preserved = stackalloc LineRange[
        SliceFrontMatterLayout.PreservedRangeCapacity
      ];
      int preserved_count = layout.CollectPreservedRanges (preserved);

      if (!write.TryWrite (header[..header_length])) {
        return ArchiveSliceError.IoFailure;
      }

      for (int index = 0; index < preserved_count; index += 1) {
        var range = preserved[index];

        if (!write.TryCopyRange (
          source, range.Start, range.End - range.Start
        )) {
          return ArchiveSliceError.IoFailure;
        }
      }

      if (!write.TryWrite ("---"u8)
        || !write.TryCopyRange (
          source, layout.BodyStart, source_length - layout.BodyStart
        )
        || !write.TryFlush ()) {
        return ArchiveSliceError.IoFailure;
      }
    }

    switch (write.Commit (overwrite: true)) {
      case CommitError.None:
        return ArchiveSliceError.None;
      case CommitError.AlreadyExists or CommitError.IoFailure:
        return ArchiveSliceError.IoFailure;
      default:
        return (ArchiveSliceError)(-1);
    }
  }

  public override string ToString () => this.Root;

  private CreateSliceResult CreateSliceWithAppend (
    string identity, SliceAppend append) {
    if (!Directory.Exists (this.Root)) {
      return new (CreateSliceError.RepositoryNotFound);
    }

    if (append != default && !SliceAppendText.IsDefined (append)) {
      return new (CreateSliceError.AppendInvalid);
    }

    if (!SliceFrontMatterFields.IsValidIdentity (identity)) {
      return new (CreateSliceError.IdentityInvalid);
    }

    switch (IdentityDirectory.Lookup (this.Root, identity)) {
      case IdentityLookupError.None:
        break;
      case IdentityLookupError.IdentitiesMissing:
        return new (CreateSliceError.IdentitiesMissing);
      case IdentityLookupError.NotDefined:
        return new (CreateSliceError.IdentityNotDefined);
      case IdentityLookupError.IoFailure:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    var id = SliceId.New ();
    var directory_error = CreateDirectory (this.GetSliceDirectory (id));

    if (directory_error is not OpenRepositoryError.None) {
      return new (CreateSliceError.IoFailure);
    }

    string path = this.GetSlicePath (id);
    var target = new Atomic (path);
    using var write = new WriteSlice (target, this.GetTempPath ());

    switch (write.CreateTemp ()) {
      case TempError.None:
        break;
      case TempError.TempDirectoryNotFound:
        return new (CreateSliceError.TempDirectoryNotFound);
      case TempError.IoFailure:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    var meta = new SliceMeta (id, identity, Timestamp.Now (), append);
    Span<byte> header = stackalloc byte[HeaderBufferSize];
    int header_length = meta.TryFormatTo (header);

    if (header_length is 0) {
      return new (CreateSliceError.IoFailure);
    }

    if (!write.TryWrite (header[..header_length])
      || !write.TryWrite ("---"u8)
      || !write.TryFlush ()) {
      return new (CreateSliceError.IoFailure);
    }

    switch (write.Commit (overwrite: false)) {
      case CommitError.None:
        break;
      case CommitError.AlreadyExists:
        return new (CreateSliceError.SliceAlreadyExists);
      case CommitError.IoFailure:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    string? exposed_path = SliceAppendText.IsDefined (append) switch {
      true => null,
      false => path,
    };
    return new (meta, exposed_path);
  }

  private ReadSliceResult ReadMeta (SliceId id, bool large_file) {
    if (!Directory.Exists (this.Root)) {
      return new (ReadSliceError.RepositoryNotFound);
    }

    if (!id.IsValid) {
      return new (ReadSliceError.InvalidUuid);
    }

    var target = new Atomic (this.GetSlicePath (id));
    var (source_handle, open_error) = target.TryOpen ();

    switch (open_error) {
      case AtomicOpenError.None:
        break;
      case AtomicOpenError.NotFound:
        return new (ReadSliceError.SliceNotFound);
      case AtomicOpenError.IoFailure:
        return new (ReadSliceError.IoFailure);
      default:
        return new ((ReadSliceError)(-1));
    }

    using var source = source_handle;
    var layout = large_file switch {
      true => SliceFrontMatter.ReadLargeFileLayout (source),
      false => SliceFrontMatter.ReadFileLayout (source),
    };

    if (layout.Error is not ReadSliceError.None) {
      return new (layout.Error);
    }

    return this.ValidateFrontMatter (layout.Fields, id);
  }

  private ReadSliceResult ValidateFrontMatter (
    SliceFrontMatterFields fields, SliceId id) {
    var field_error = fields.Validate ();

    if (field_error is not ReadSliceError.None) {
      return new (field_error);
    }

    switch (IdentityDirectory.Lookup (this.Root, fields.Identity)) {
      case IdentityLookupError.None:
        break;
      case IdentityLookupError.IdentitiesMissing:
        return new (ReadSliceError.IdentitiesMissing);
      case IdentityLookupError.NotDefined:
        return new (ReadSliceError.IdentityNotDefined);
      case IdentityLookupError.IoFailure:
        return new (ReadSliceError.IoFailure);
      default:
        return new ((ReadSliceError)(-1));
    }

    if (fields.Archived != default) {
      return new (new ArchivedSliceMeta (
        id, fields.Identity, fields.Created, fields.Archived
      ));
    }

    if (SliceAppendText.IsDefined (fields.Append)) {
      return new (new SliceMeta (
        id, fields.Identity, fields.Created, fields.Append
      ));
    }

    return new (new SliceMeta (
      id, fields.Identity, fields.Created, default
    ));
  }

  private string GetSliceDirectory (SliceId id) {
    Span<char> chars = stackalloc char[36];
    _ = id.TryFormat (chars);

    return Path.Join (this.Root.AsSpan (), SourceDirectoryName, chars[..2]);
  }

  private string GetSlicePath (SliceId id) {
    Span<char> chars = stackalloc char[36];
    _ = id.TryFormat (chars);
    Span<char> file_name = stackalloc char[37];
    chars[2..].CopyTo (file_name);
    ".md".CopyTo (file_name[34..]);

    return Path.Join (
      this.Root.AsSpan (), SourceDirectoryName, chars[..2], file_name
    );
  }

  private string GetLockPath (SliceId id) {
    Span<char> chars = stackalloc char[36];
    _ = id.TryFormat (chars);

    return Path.Join (this.Root.AsSpan (), LockDirectoryName, chars);
  }

  private string GetTempPath () {
    Span<char> chars = stackalloc char[36];
    _ = SliceId.New ().TryFormat (chars);

    return Path.Join (this.Root.AsSpan (), TempDirectoryName, chars);
  }

  private static OpenRepositoryError CreateDirectory (string path) {
    try {
      _ = Directory.CreateDirectory (path);
      return OpenRepositoryError.None;
    }
    catch (PathTooLongException) {
      return OpenRepositoryError.InvalidPath;
    }
    catch (ArgumentException) {
      return OpenRepositoryError.InvalidPath;
    }
    catch (NotSupportedException) {
      return OpenRepositoryError.InvalidPath;
    }
    catch (IOException) {
      return OpenRepositoryError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return OpenRepositoryError.IoFailure;
    }
    catch (SecurityException) {
      return OpenRepositoryError.IoFailure;
    }
  }
}

file enum IdentityLookupError {
  None = 1,
  NotDefined = 2,
  IdentitiesMissing = 3,
  IoFailure = 4,
}

file static class IdentityDirectory {
  private const string IdentitiesDirectoryName = "identities";

  public static IdentityLookupError Lookup (string root, string identity) {
    string identities = Path.Join (root, IdentitiesDirectoryName);

    try {
      foreach (string directory in Directory.EnumerateDirectories (
        identities
      )) {
        string name = Path.GetFileName (directory);

        if (string.Equals (
          name, identity, StringComparison.Ordinal
        )) {
          return IdentityLookupError.None;
        }
      }
    }
    catch (DirectoryNotFoundException) {
      return IdentityLookupError.IdentitiesMissing;
    }
    catch (PathTooLongException) {
      return IdentityLookupError.IoFailure;
    }
    catch (IOException) {
      return IdentityLookupError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return IdentityLookupError.IoFailure;
    }
    catch (ArgumentException) {
      return IdentityLookupError.IoFailure;
    }
    catch (NotSupportedException) {
      return IdentityLookupError.IoFailure;
    }
    catch (SecurityException) {
      return IdentityLookupError.IoFailure;
    }

    return IdentityLookupError.NotDefined;
  }
}

file struct WriteSlice : IDisposable {
  private readonly Atomic _atomic;
  private readonly string _temp_path;
  private (SafeFileHandle Handle, LockError Error) _lock;
  private (SafeFileHandle Handle, TempError Error) _temp;
  private uint _position;
  private bool _committed;
  private bool _temp_created;

  public WriteSlice (Atomic atomic, string temp_path) {
    this._atomic = atomic;
    this._temp_path = temp_path;
    this._lock = default;
    this._temp = default;
    this._position = 0;
    this._committed = false;
    this._temp_created = false;
  }

  public WriteSlice (Atomic atomic, string lock_path, string temp_path)
    : this (atomic, temp_path) {
    this._lock = Atomic.Lock (lock_path);
  }

  public readonly LockError LockError => this._lock.Error;

  public TempError CreateTemp () {
    this._temp = Atomic.CreateTemp (this._temp_path);

    if (this._temp.Error is TempError.None) {
      this._temp_created = true;
      this._position = 0;
    }

    return this._temp.Error;
  }

  public bool TryCopyFrom (string source_path) {
    if (this._temp.Error is not TempError.None) {
      return false;
    }

    this.CloseTempHandle ();

    try {
      File.Copy (source_path, this._temp_path, overwrite: true);
    }
    catch (PathTooLongException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (IOException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (UnauthorizedAccessException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (ArgumentException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (NotSupportedException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (SecurityException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }

    if (!this.TryReopenTemp ()) {
      return false;
    }

    uint length = Atomic.TryGetLength (this._temp.Handle);

    if (length is 0) {
      return false;
    }

    this._position = length;
    return true;
  }

  public bool TryWrite (ReadOnlySpan<byte> data)
    => Atomic.TryWrite (this._temp.Handle, data, ref this._position);

  public bool TryCopyRange (
    SafeFileHandle source, uint start, uint length)
    => Atomic.TryCopyRange (
      source, start, length, this._temp.Handle, ref this._position
    );

  public bool TryFlush () => Atomic.TryFlush (this._temp.Handle);

  public CommitError Commit (bool overwrite) {
    if (this._temp.Error is not TempError.None) {
      return CommitError.IoFailure;
    }

    this.CloseTempHandle ();
    var error = this._atomic.Commit (this._temp_path, overwrite);

    this._committed = error is CommitError.None;
    return error;
  }

  public void Dispose () {
    this.CloseTempHandle ();

    try {
      if (this._temp_created && !this._committed) {
        Atomic.DeleteTemp (this._temp_path);
      }
    }
    finally {
      this.CloseLockHandle ();
    }
  }

  private bool TryReopenTemp () {
    try {
      var handle = File.OpenHandle (
        this._temp_path, FileMode.Open, FileAccess.Write, FileShare.None
      );

      this._temp = (handle, TempError.None);
      return true;
    }
    catch (PathTooLongException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (IOException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (UnauthorizedAccessException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (ArgumentException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (NotSupportedException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
    catch (SecurityException) {
      this._temp = (null!, TempError.IoFailure);
      return false;
    }
  }

  private void CloseTempHandle () {
    if (this._temp.Handle is { } handle) {
      handle.Dispose ();
      this._temp = default;
    }
  }

  private void CloseLockHandle () {
    if (this._lock.Handle is { } handle) {
      handle.Dispose ();
      this._lock = default;
    }
  }
}
