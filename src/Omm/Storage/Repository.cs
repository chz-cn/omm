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

/// <summary>Represents an opened Omm repository directory.</summary>
public readonly struct Repository {
  private const string SourceDirectoryName = "src";
  private const string LockDirectoryName = "lock";
  private const string TempDirectoryName = "tmp";
  private const int HeaderBufferSize = 256;
  private const int IoBufferSize = 64 * 1024;

  /// <summary>Gets the absolute path of the repository root.</summary>
  public string Root { get; }

  private Repository (string root) {
    this.Root = root;
  }

  /// <summary>Opens or initializes the repository at the given path.</summary>
  /// <param name="path">The repository directory path.</param>
  /// <returns>The repository and open outcome.</returns>
  public static (Repository Repository, OpenRepositoryError Error) TryOpen (
    string path
  ) {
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
    bool temp_ready = temp_error is OpenRepositoryError.None;

    return temp_ready switch {
      true => (new (full), OpenRepositoryError.None),
      false => (default, temp_error),
    };
  }

  /// <summary>Creates a new slice with the default style.</summary>
  /// <param name="identity">The identity that owns the slice.</param>
  /// <returns>The creation result.</returns>
  public CreateSliceResult CreateSlice (string identity) {
    var validation = this.ValidateNewSlice (identity);

    if (validation is not CreateSliceError.None) {
      return new (validation);
    }

    var id = SliceId.New ();
    SliceMeta meta = new (id, identity, Timestamp.Now (), default);

    return this.WriteNewSlice (meta, SliceStyle.Default);
  }

  /// <summary>Creates a new slice using the configured append style.</summary>
  /// <param name="identity">The identity that owns the slice.</param>
  /// <returns>The creation result.</returns>
  public CreateSliceResult CreateSliceAppend (string identity) {
    var (append, config_error) = ConfigFile.TryLoadDefaultAppend ();

    return (config_error is CreateSliceError.None) switch {
      false => new (config_error),
      true => SliceAppendText.IsDefined (append) switch {
        true => this.CreateSliceAppend (identity, append),
        false => this.CreateSlice (identity),
      },
    };
  }

  /// <summary>Creates a new slice with an explicit append style.</summary>
  /// <param name="identity">The identity that owns the slice.</param>
  /// <param name="append">The append style for the slice.</param>
  /// <returns>The creation result.</returns>
  public CreateSliceResult CreateSliceAppend (
    string identity,
    SliceAppend append
  ) => SliceAppendText.IsDefined (append) switch {
    true => this.CreateAppendSlice (identity, append),
    false => new (CreateSliceError.AppendInvalid),
  };

  /// <summary>Reads the metadata of an active or archived slice.</summary>
  /// <param name="id">The identifier of the slice to read.</param>
  /// <returns>The slice metadata and read outcome.</returns>
  public ReadSliceResult ReadSliceMeta (SliceId id)
    => this.ReadMeta (id, large_file: false);

  /// <summary>Reads slice metadata without the standard size limit.</summary>
  /// <param name="id">The identifier of the slice to read.</param>
  /// <returns>The slice metadata and read outcome.</returns>
  public ReadSliceResult ReadSliceMetaLarge (SliceId id)
    => this.ReadMeta (id, large_file: true);

  /// <summary>Appends content to an append-mode slice.</summary>
  /// <param name="id">The identifier of the slice to append to.</param>
  /// <param name="identity">The identity that must match the slice.</param>
  /// <param name="content">The content bytes to append.</param>
  /// <returns>The append outcome.</returns>
  public AppendSliceError Append (
    SliceId id,
    string identity,
    ReadOnlySpan<byte> content
  ) {
    if (!id.IsValid) {
      return AppendSliceError.InvalidUuid;
    }

    if (!SliceFrontMatterFields.IsValidIdentity (identity)) {
      return AppendSliceError.IdentityInvalid;
    }

    string path = this.GetSlicePath (id);
    var (target, create_error) = Atomic.TryCreate (path);

    switch (create_error) {
      case AtomicCreateError.None:
        break;
      case AtomicCreateError.InvalidPath:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    var (lock_handle, lock_error) = Atomic.Lock (this.GetLockPath (id));

    switch (lock_error) {
      case LockError.None:
        break;
      case LockError.Busy:
        return AppendSliceError.LockTimeout;
      case LockError.LockDirectoryNotFound:
        return AppendSliceError.LockDirectoryNotFound;
      case LockError.IoFailure or LockError.InvalidPath:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    using var lock_guard = lock_handle;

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

    SliceFrontMatterLayout layout;
    using (var source = source_handle) {
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      layout = SliceFrontMatter.ReadFileLayout (source, buffer);
    }

    var fields = layout.Fields;
    var (style, read_error) = (layout.Error is ReadSliceError.None) switch {
      true => fields.Validate (),
      false => (default, layout.Error),
    };

    if (read_error is not ReadSliceError.None) {
      return read_error switch {
        ReadSliceError.None => AppendSliceError.None,
        ReadSliceError.RepositoryNotFound =>
          AppendSliceError.RepositoryNotFound,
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

    switch (IdentityLookup.Lookup (this.Root, identity)) {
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

    switch (style) {
      case SliceStyle.Archived:
        return AppendSliceError.SliceArchived;
      case SliceStyle.Default:
        return AppendSliceError.NotAppendMode;
      case SliceStyle.Append:
        break;
      default:
        return (AppendSliceError)(-1);
    }

    var timestamp = (fields.Append is SliceAppend.Timestamp) switch {
      true => Timestamp.Now (),
      false => default,
    };
    Span<byte> suffix = stackalloc byte[SliceAppendText.MaxSuffixLength];
    int suffix_length = SliceAppendText.TryFormatSuffix (
      fields.Append,
      timestamp,
      suffix
    );

    if (suffix_length is 0 && fields.Append is not SliceAppend.None) {
      return AppendSliceError.IoFailure;
    }

    string temp_path = this.GetTempPath ();
    var (temp_handle, temp_error) = Atomic.CreateTemp (temp_path);

    switch (temp_error) {
      case TempError.None:
        temp_handle.Dispose ();
        break;
      case TempError.TempDirectoryNotFound:
        return AppendSliceError.TempDirectoryNotFound;
      case TempError.IoFailure or TempError.InvalidPath:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }

    try {
      File.Copy (path, temp_path, overwrite: true);
    }
    catch (PathTooLongException) {
      return AppendSliceError.IoFailure;
    }
    catch (IOException) {
      return AppendSliceError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return AppendSliceError.IoFailure;
    }
    catch (NotSupportedException) {
      return AppendSliceError.IoFailure;
    }
    catch (SecurityException) {
      return AppendSliceError.IoFailure;
    }

    SafeFileHandle reopened_handle;

    try {
      reopened_handle = File.OpenHandle (
        temp_path,
        FileMode.Open,
        FileAccess.Write,
        FileShare.None
      );
    }
    catch (PathTooLongException) {
      return AppendSliceError.IoFailure;
    }
    catch (IOException) {
      return AppendSliceError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return AppendSliceError.IoFailure;
    }
    catch (NotSupportedException) {
      return AppendSliceError.IoFailure;
    }
    catch (SecurityException) {
      return AppendSliceError.IoFailure;
    }

    using (var handle = reopened_handle) {
      uint length = Atomic.TryGetLength (handle);

      if (length is 0) {
        return AppendSliceError.IoFailure;
      }

      uint position = length;

      bool all_done = Atomic.TryWrite (
        handle,
        SliceAppendText.Separator,
        ref position
      )
        && Atomic.TryWrite (handle, content, ref position)
        && Atomic.TryWrite (handle, suffix[..suffix_length], ref position);

      if (!all_done) {
        return AppendSliceError.IoFailure;
      }

      RandomAccess.FlushToDisk (handle);
    }

    switch (target.Commit (temp_path, overwrite: true)) {
      case CommitError.None:
        return AppendSliceError.None;

      case CommitError.AlreadyExists or CommitError.IoFailure:
        File.Delete (temp_path);
        return AppendSliceError.IoFailure;
      case CommitError.InvalidPath:
        return AppendSliceError.IoFailure;
      default:
        return (AppendSliceError)(-1);
    }
  }

  /// <summary>Archives an active slice, recording the archive time.</summary>
  /// <param name="id">The identifier of the slice to archive.</param>
  /// <returns>The archive outcome.</returns>
  public ArchiveSliceError Archive (SliceId id) {
    if (!id.IsValid) {
      return ArchiveSliceError.InvalidUuid;
    }

    string path = this.GetSlicePath (id);
    var (target, create_error) = Atomic.TryCreate (path);

    switch (create_error) {
      case AtomicCreateError.None:
        break;
      case AtomicCreateError.InvalidPath:
        return ArchiveSliceError.IoFailure;
      default:
        return (ArchiveSliceError)(-1);
    }

    var (lock_handle, lock_error) = Atomic.Lock (this.GetLockPath (id));

    switch (lock_error) {
      case LockError.None:
        break;
      case LockError.Busy:
        return ArchiveSliceError.LockTimeout;
      case LockError.LockDirectoryNotFound:
        return ArchiveSliceError.LockDirectoryNotFound;
      case LockError.IoFailure or LockError.InvalidPath:
        return ArchiveSliceError.IoFailure;
      default:
        return (ArchiveSliceError)(-1);
    }

    using var lock_guard = lock_handle;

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

    string temp_path = this.GetTempPath ();

    using (var source = source_handle) {
      byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
      var layout = SliceFrontMatter.ReadFileLayout (source, buffer);
      var (validation, style) = (layout.Error is ReadSliceError.None) switch {
        true => this.ValidateFrontMatter (layout.Fields, id),
        false => (new ReadSliceResult (layout.Error), default (SliceStyle)),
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
          _ => (ArchiveSliceError)(-1),
        };
      }

      switch (style) {
        case SliceStyle.Archived:
          return ArchiveSliceError.SliceAlreadyArchived;
        case SliceStyle.Default or SliceStyle.Append:
          break;
        default:
          return (ArchiveSliceError)(-1);
      }

      var meta = validation.Meta;
      ArchivedSliceMeta archived_meta = new (
        id,
        meta.Identity,
        meta.Created,
        Timestamp.Now ()
      );
      Span<byte> header = stackalloc byte[HeaderBufferSize];
      int header_length = archived_meta.TryFormatTo (header);

      if (header_length is 0) {
        return ArchiveSliceError.IoFailure;
      }

      var (temp_handle, temp_error) = Atomic.CreateTemp (temp_path);

      switch (temp_error) {
        case TempError.None:
          break;
        case TempError.TempDirectoryNotFound:
          return ArchiveSliceError.TempDirectoryNotFound;
        case TempError.IoFailure:
        case TempError.InvalidPath:
          return ArchiveSliceError.IoFailure;
        default:
          return (ArchiveSliceError)(-1);
      }

      using var handle = temp_handle;
      uint source_length = Atomic.TryGetLength (source);

      if (source_length is 0) {
        return ArchiveSliceError.IoFailure;
      }

      Span<LineRange> preserved = stackalloc LineRange[
        SliceFrontMatterLayout.PreservedRangeCapacity
      ];
      int preserved_count = layout.CollectPreservedRanges (preserved);
      uint position = 0;

      if (!Atomic.TryWrite (handle, header[..header_length], ref position)) {
        return ArchiveSliceError.IoFailure;
      }

      for (int index = 0; index < preserved_count; index += 1) {
        var range = preserved[index];

        bool copyright = Atomic.TryCopyRange (
          source,
          range.Start,
          range.End - range.Start,
          handle,
          buffer,
          ref position
        );

        if (!copyright) {
          return ArchiveSliceError.IoFailure;
        }
      }

      bool all_done = Atomic.TryWrite (handle, "---"u8, ref position)
        && Atomic.TryCopyRange (
          source,
          layout.BodyStart,
          source_length - layout.BodyStart,
          handle,
          buffer,
          ref position
        );

      if (!all_done) {
        return ArchiveSliceError.IoFailure;
      }

      RandomAccess.FlushToDisk (handle);
    }

    switch (target.Commit (temp_path, overwrite: true)) {
      case CommitError.None:
        return ArchiveSliceError.None;
      case CommitError.AlreadyExists or CommitError.IoFailure:
        File.Delete (temp_path);
        return ArchiveSliceError.IoFailure;
      case CommitError.InvalidPath:
        return ArchiveSliceError.IoFailure;
      default:
        return (ArchiveSliceError)(-1);
    }
  }

  /// <summary>Returns the repository root path.</summary>
  public override string ToString () => this.Root;

  private CreateSliceResult CreateAppendSlice (
    string identity,
    SliceAppend append
  ) {
    var validation = this.ValidateNewSlice (identity);

    if (validation is not CreateSliceError.None) {
      return new (validation);
    }

    var id = SliceId.New ();
    SliceMeta meta = new (id, identity, Timestamp.Now (), append);

    return this.WriteNewSlice (meta, SliceStyle.Append);
  }

  private CreateSliceError ValidateNewSlice (string identity)
    => SliceFrontMatterFields.IsValidIdentity (identity) switch {
      false => CreateSliceError.IdentityInvalid,
      true => IdentityLookup.Lookup (this.Root, identity) switch {
        IdentityLookupError.None => CreateSliceError.None,
        IdentityLookupError.IdentitiesMissing
          => CreateSliceError.IdentitiesMissing,
        IdentityLookupError.NotDefined => CreateSliceError.IdentityNotDefined,
        IdentityLookupError.IoFailure => CreateSliceError.IoFailure,
        _ => (CreateSliceError)(-1),
      },
    };

  private CreateSliceResult WriteNewSlice (SliceMeta meta, SliceStyle style) {
    var id = meta.Id;
    var directory_error = CreateDirectory (this.GetSliceDirectory (id));

    if (directory_error is not OpenRepositoryError.None) {
      return new (CreateSliceError.IoFailure);
    }

    string path = this.GetSlicePath (id);
    var (target, create_error) = Atomic.TryCreate (path);

    switch (create_error) {
      case AtomicCreateError.None:
        break;
      case AtomicCreateError.InvalidPath:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    string temp_path = this.GetTempPath ();
    var (temp_handle, temp_error) = Atomic.CreateTemp (temp_path);

    switch (temp_error) {
      case TempError.None:
        break;
      case TempError.TempDirectoryNotFound:
        return new (CreateSliceError.TempDirectoryNotFound);
      case TempError.IoFailure:
      case TempError.InvalidPath:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    Span<byte> header = stackalloc byte[HeaderBufferSize];
    int header_length = meta.TryFormatTo (header);

    using (var handle = temp_handle) {
      uint position = 0;

      if (header_length is 0) {
        return new (CreateSliceError.IoFailure);
      }

      bool all_done = Atomic.TryWrite (
        handle,
        header[..header_length],
        ref position
      )
        && Atomic.TryWrite (handle, "---"u8, ref position);

      if (!all_done) {
        return new (CreateSliceError.IoFailure);
      }

      RandomAccess.FlushToDisk (handle);
    }

    switch (target.Commit (temp_path, overwrite: false)) {
      case CommitError.None:
        break;
      case CommitError.AlreadyExists:
        File.Delete (temp_path);
        return new (CreateSliceError.SliceAlreadyExists);
      case CommitError.IoFailure:
        File.Delete (temp_path);
        return new (CreateSliceError.IoFailure);
      case CommitError.InvalidPath:
        return new (CreateSliceError.IoFailure);
      default:
        return new ((CreateSliceError)(-1));
    }

    return style switch {
      SliceStyle.Default => new (meta, path),
      SliceStyle.Append => new (meta, null),
      SliceStyle.Archived => new ((CreateSliceError)(-1)),
      _ => new ((CreateSliceError)(-1)),
    };
  }

  private ReadSliceResult ReadMeta (SliceId id, bool large_file) {
    if (!id.IsValid) {
      return new (ReadSliceError.InvalidUuid);
    }

    var (target, create_error) = Atomic.TryCreate (this.GetSlicePath (id));

    switch (create_error) {
      case AtomicCreateError.None:
        break;
      case AtomicCreateError.InvalidPath:
        return new (ReadSliceError.IoFailure);
      default:
        return new ((ReadSliceError)(-1));
    }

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
    byte[] buffer = GC.AllocateUninitializedArray<byte> (IoBufferSize);
    var layout = large_file switch {
      true => SliceFrontMatter.ReadLargeFileLayout (source, buffer),
      false => SliceFrontMatter.ReadFileLayout (source, buffer),
    };

    return (layout.Error is ReadSliceError.None) switch {
      false => new (layout.Error),
      true => this.ValidateFrontMatter (layout.Fields, id).Result,
    };
  }

  private (ReadSliceResult Result, SliceStyle Style) ValidateFrontMatter (
    SliceFrontMatterFields fields,
    SliceId id
  ) {
    var (style, field_error) = fields.Validate ();

    if (field_error is not ReadSliceError.None) {
      return (new (field_error), default);
    }

    switch (IdentityLookup.Lookup (this.Root, fields.Identity)) {
      case IdentityLookupError.None:
        break;
      case IdentityLookupError.IdentitiesMissing:
        return (new (ReadSliceError.IdentitiesMissing), default);
      case IdentityLookupError.NotDefined:
        return (new (ReadSliceError.IdentityNotDefined), default);
      case IdentityLookupError.IoFailure:
        return (new (ReadSliceError.IoFailure), default);
      default:
        return (new ((ReadSliceError)(-1)), default);
    }

    return style switch {
      SliceStyle.Archived => (
        new ReadSliceResult (
          new ArchivedSliceMeta (
            id,
            fields.Identity,
            fields.Created,
            fields.Archived
          )
        ),
        style
      ),
      SliceStyle.Default or SliceStyle.Append => (
        new ReadSliceResult (
          new SliceMeta (id, fields.Identity, fields.Created, fields.Append)
        ),
        style
      ),
      _ => (new ReadSliceResult ((ReadSliceError)(-1)), default),
    };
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
      this.Root.AsSpan (),
      SourceDirectoryName,
      chars[..2],
      file_name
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

file enum IdentityLookupError : sbyte {
  None = 1,
  NotDefined = 2,
  IdentitiesMissing = 3,
  IoFailure = 4,
}

file static class IdentityLookup {
  private const string IdentitiesDirectoryName = "identities";

  public static IdentityLookupError Lookup (string root, string identity) {
    string id_dir = Path.Join (root, IdentitiesDirectoryName);

    try {
      foreach (string directory in Directory.EnumerateDirectories (id_dir)) {
        string name = Path.GetFileName (directory);

        if (string.Equals (name, identity, StringComparison.Ordinal)) {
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
    catch (NotSupportedException) {
      return IdentityLookupError.IoFailure;
    }
    catch (SecurityException) {
      return IdentityLookupError.IoFailure;
    }

    return IdentityLookupError.NotDefined;
  }
}
