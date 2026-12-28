// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

/// <summary>Reports the outcome of opening or creating a repository.</summary>
public enum OpenRepositoryError : sbyte {
  /// <summary>The repository was opened.</summary>
  None = 1,
  /// <summary>The repository path is not usable.</summary>
  InvalidPath = 2,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 3,
}

/// <summary>Reports the outcome of creating a slice.</summary>
public enum CreateSliceError : sbyte {
  /// <summary>The slice was created.</summary>
  None = 1,
  /// <summary>The repository could not be found.</summary>
  RepositoryNotFound = 2,
  /// <summary>The identities directory is missing.</summary>
  IdentitiesMissing = 3,
  /// <summary>The identity does not follow the identity syntax.</summary>
  IdentityInvalid = 4,
  /// <summary>The identity is not in the identities directory.</summary>
  IdentityNotDefined = 5,
  /// <summary>The append value is not a valid append style.</summary>
  AppendInvalid = 6,
  /// <summary>A slice with the same identifier already exists.</summary>
  SliceAlreadyExists = 7,
  /// <summary>The configuration file is malformed.</summary>
  ConfigMalformed = 8,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 9,
  /// <summary>The configuration path is not usable.</summary>
  ConfigPathInvalid = 10,
  /// <summary>The configuration file exceeds the size limit.</summary>
  ConfigTooLarge = 11,
  /// <summary>The temporary directory is missing.</summary>
  TempDirectoryNotFound = 12,
}

/// <summary>Reports the outcome of reading slice metadata.</summary>
public enum ReadSliceError : sbyte {
  /// <summary>The slice metadata was read.</summary>
  None = 1,
  /// <summary>The repository could not be found.</summary>
  RepositoryNotFound = 2,
  /// <summary>The slice identifier is not a valid version-4 UUID.</summary>
  InvalidUuid = 3,
  /// <summary>The slice file does not exist.</summary>
  SliceNotFound = 4,
  /// <summary>The identities directory is missing.</summary>
  IdentitiesMissing = 5,
  /// <summary>The slice file has no front matter.</summary>
  FrontMatterMissing = 6,
  /// <summary>The identity does not follow the identity syntax.</summary>
  IdentityInvalid = 7,
  /// <summary>The identity is not in the identities directory.</summary>
  IdentityNotDefined = 8,
  /// <summary>A timestamp field is not a valid UTC timestamp.</summary>
  TimestampInvalid = 9,
  /// <summary>The front matter structure is malformed.</summary>
  FrontMatterMalformed = 10,
  /// <summary>A front matter field appears more than once.</summary>
  DuplicateField = 11,
  /// <summary>The archived field has no value.</summary>
  ArchivedEmpty = 12,
  /// <summary>The append field is not a valid append style.</summary>
  AppendInvalid = 13,
  /// <summary>A slice cannot have both archived and append fields.</summary>
  ArchivedAppendPresent = 14,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 15,
  /// <summary>The slice file exceeds the size limit.</summary>
  FileTooLarge = 16,
}

/// <summary>Reports the outcome of appending content to a slice.</summary>
public enum AppendSliceError : sbyte {
  /// <summary>The content was appended.</summary>
  None = 1,
  /// <summary>The repository could not be found.</summary>
  RepositoryNotFound = 2,
  /// <summary>The slice identifier is not a valid version-4 UUID.</summary>
  InvalidUuid = 3,
  /// <summary>The slice file does not exist.</summary>
  SliceNotFound = 4,
  /// <summary>The identities directory is missing.</summary>
  IdentitiesMissing = 5,
  /// <summary>The slice file has no front matter.</summary>
  FrontMatterMissing = 6,
  /// <summary>The identity does not follow the identity syntax.</summary>
  IdentityInvalid = 7,
  /// <summary>The identity is not in the identities directory.</summary>
  IdentityNotDefined = 8,
  /// <summary>The identity does not match the slice front matter.</summary>
  IdentityMismatch = 9,
  /// <summary>A timestamp field is not a valid UTC timestamp.</summary>
  TimestampInvalid = 10,
  /// <summary>The front matter structure is malformed.</summary>
  FrontMatterMalformed = 11,
  /// <summary>A front matter field appears more than once.</summary>
  DuplicateField = 12,
  /// <summary>The archived field has no value.</summary>
  ArchivedEmpty = 13,
  /// <summary>The append field is not a valid append style.</summary>
  AppendInvalid = 14,
  /// <summary>A slice cannot have both archived and append fields.</summary>
  ArchivedAppendPresent = 15,
  /// <summary>The slice is archived and accepts no appended content.</summary>
  SliceArchived = 16,
  /// <summary>The slice is not in append mode.</summary>
  NotAppendMode = 17,
  /// <summary>The slice lock could not be acquired in time.</summary>
  LockTimeout = 18,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 19,
  /// <summary>The slice file exceeds the size limit.</summary>
  FileTooLarge = 20,
  /// <summary>The lock directory is missing.</summary>
  LockDirectoryNotFound = 21,
  /// <summary>The temporary directory is missing.</summary>
  TempDirectoryNotFound = 22,
}

/// <summary>Reports the outcome of archiving a slice.</summary>
public enum ArchiveSliceError : sbyte {
  /// <summary>The slice was archived.</summary>
  None = 1,
  /// <summary>The repository could not be found.</summary>
  RepositoryNotFound = 2,
  /// <summary>The slice identifier is not a valid version-4 UUID.</summary>
  InvalidUuid = 3,
  /// <summary>The slice file does not exist.</summary>
  SliceNotFound = 4,
  /// <summary>The identities directory is missing.</summary>
  IdentitiesMissing = 5,
  /// <summary>The slice file has no front matter.</summary>
  FrontMatterMissing = 6,
  /// <summary>The identity does not follow the identity syntax.</summary>
  IdentityInvalid = 7,
  /// <summary>The identity is not in the identities directory.</summary>
  IdentityNotDefined = 8,
  /// <summary>A timestamp field is not a valid UTC timestamp.</summary>
  TimestampInvalid = 9,
  /// <summary>The front matter structure is malformed.</summary>
  FrontMatterMalformed = 10,
  /// <summary>A front matter field appears more than once.</summary>
  DuplicateField = 11,
  /// <summary>The archived field has no value.</summary>
  ArchivedEmpty = 12,
  /// <summary>The append field is not a valid append style.</summary>
  AppendInvalid = 13,
  /// <summary>A slice cannot have both archived and append fields.</summary>
  ArchivedAppendPresent = 14,
  /// <summary>The slice is already archived.</summary>
  SliceAlreadyArchived = 15,
  /// <summary>The slice lock could not be acquired in time.</summary>
  LockTimeout = 16,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 17,
  /// <summary>The slice file exceeds the size limit.</summary>
  FileTooLarge = 18,
  /// <summary>The lock directory is missing.</summary>
  LockDirectoryNotFound = 19,
  /// <summary>The temporary directory is missing.</summary>
  TempDirectoryNotFound = 20,
}

/// <summary>Reports the outcome of creating an atomic target.</summary>
public enum AtomicCreateError : sbyte {
  /// <summary>The atomic target was created.</summary>
  None = 1,
  /// <summary>The target path is not usable.</summary>
  InvalidPath = 2,
}

/// <summary>Reports the outcome of opening an atomic target.</summary>
public enum AtomicOpenError : sbyte {
  /// <summary>The target file was opened.</summary>
  None = 1,
  /// <summary>The target file does not exist.</summary>
  NotFound = 2,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 3,
}

/// <summary>Reports the outcome of acquiring a lock file.</summary>
public enum LockError : sbyte {
  /// <summary>The lock was acquired.</summary>
  None = 1,
  /// <summary>The lock is currently held by another caller.</summary>
  Busy = 2,
  /// <summary>The lock directory is missing.</summary>
  LockDirectoryNotFound = 3,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 4,
  /// <summary>The lock path is not usable.</summary>
  InvalidPath = 5,
}

/// <summary>Reports the outcome of creating a temporary file.</summary>
public enum TempError : sbyte {
  /// <summary>The temporary file was created.</summary>
  None = 1,
  /// <summary>The temporary directory is missing.</summary>
  TempDirectoryNotFound = 2,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 3,
  /// <summary>The temporary path is not usable.</summary>
  InvalidPath = 4,
}

/// <summary>Reports the outcome of committing a temporary file.</summary>
public enum CommitError : sbyte {
  /// <summary>The temporary file was committed to the target.</summary>
  None = 1,
  /// <summary>The target exists and overwriting was not enabled.</summary>
  AlreadyExists = 2,
  /// <summary>A file-system operation failed.</summary>
  IoFailure = 3,
  /// <summary>The temporary path is not usable.</summary>
  InvalidPath = 4,
}

/// <summary>Holds the outcome of creating a slice.</summary>
public readonly struct CreateSliceResult {
  /// <summary>Initializes a successful result for a created slice.</summary>
  /// <param name="meta">The metadata of the created slice.</param>
  /// <param name="path">The path of the created slice file, or null.</param>
  public CreateSliceResult (SliceMeta meta, string? path) {
    this.Meta = meta;
    this.Path = path;
    this.Error = CreateSliceError.None;
  }

  /// <summary>Initializes a failed result with the given error.</summary>
  /// <param name="error">The error that describes the outcome.</param>
  public CreateSliceResult (CreateSliceError error) {
    this.Meta = default;
    this.Path = null;
    this.Error = error;
  }

  /// <summary>Gets the metadata of the created slice.</summary>
  public SliceMeta Meta { get; }

  /// <summary>Gets the path of the created slice file.</summary>
  public string? Path { get; }

  /// <summary>Gets the outcome of the create operation.</summary>
  public CreateSliceError Error { get; }
}

/// <summary>Holds the outcome of reading slice metadata.</summary>
public readonly struct ReadSliceResult {
  /// <summary>Initializes a successful result for an active slice.</summary>
  /// <param name="meta">The metadata of the active slice.</param>
  public ReadSliceResult (SliceMeta meta) {
    this.Meta = meta;
    this.ArchivedMeta = default;
    this.Error = ReadSliceError.None;
    this.IsArchived = false;
  }

  /// <summary>Initializes a successful result for an archived slice.</summary>
  /// <param name="archived_meta">The metadata of the archived slice.</param>
  public ReadSliceResult (ArchivedSliceMeta archived_meta) {
    this.Meta = default;
    this.ArchivedMeta = archived_meta;
    this.Error = ReadSliceError.None;
    this.IsArchived = true;
  }

  /// <summary>Initializes a failed result with the given error.</summary>
  /// <param name="error">The error that describes the outcome.</param>
  public ReadSliceResult (ReadSliceError error) {
    this.Meta = default;
    this.ArchivedMeta = default;
    this.Error = error;
    this.IsArchived = false;
  }

  /// <summary>Gets the metadata of the active slice.</summary>
  public SliceMeta Meta { get; }

  /// <summary>Gets the metadata of the archived slice.</summary>
  public ArchivedSliceMeta ArchivedMeta { get; }

  /// <summary>Gets the outcome of the read operation.</summary>
  public ReadSliceError Error { get; }

  /// <summary>Gets a value indicating whether the slice is archived.</summary>
  public bool IsArchived { get; }
}
