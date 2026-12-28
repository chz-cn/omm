// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

public enum OpenRepositoryError : sbyte {
  None = 1,
  InvalidPath = 2,
  IoFailure = 3,
}

public enum CreateSliceError : sbyte {
  None = 1,
  RepositoryNotFound = 2,
  IdentitiesMissing = 3,
  IdentityInvalid = 4,
  IdentityNotDefined = 5,
  AppendInvalid = 6,
  SliceAlreadyExists = 7,
  ConfigMalformed = 8,
  IoFailure = 9,
  ConfigPathInvalid = 10,
  ConfigTooLarge = 11,
  TempDirectoryNotFound = 12,
}

public enum ReadSliceError : sbyte {
  None = 1,
  RepositoryNotFound = 2,
  InvalidUuid = 3,
  SliceNotFound = 4,
  IdentitiesMissing = 5,
  FrontMatterMissing = 6,
  IdentityInvalid = 7,
  IdentityNotDefined = 8,
  TimestampInvalid = 9,
  FrontMatterMalformed = 10,
  DuplicateField = 11,
  ArchivedEmpty = 12,
  AppendInvalid = 13,
  ArchivedAppendPresent = 14,
  IoFailure = 15,
  FileTooLarge = 16,
}

public enum AppendSliceError : sbyte {
  None = 1,
  RepositoryNotFound = 2,
  InvalidUuid = 3,
  SliceNotFound = 4,
  IdentitiesMissing = 5,
  FrontMatterMissing = 6,
  IdentityInvalid = 7,
  IdentityNotDefined = 8,
  IdentityMismatch = 9,
  TimestampInvalid = 10,
  FrontMatterMalformed = 11,
  DuplicateField = 12,
  ArchivedEmpty = 13,
  AppendInvalid = 14,
  ArchivedAppendPresent = 15,
  SliceArchived = 16,
  NotAppendMode = 17,
  LockTimeout = 18,
  IoFailure = 19,
  FileTooLarge = 20,
  LockDirectoryNotFound = 21,
  TempDirectoryNotFound = 22,
}

public enum ArchiveSliceError : sbyte {
  None = 1,
  RepositoryNotFound = 2,
  InvalidUuid = 3,
  SliceNotFound = 4,
  IdentitiesMissing = 5,
  FrontMatterMissing = 6,
  IdentityInvalid = 7,
  IdentityNotDefined = 8,
  TimestampInvalid = 9,
  FrontMatterMalformed = 10,
  DuplicateField = 11,
  ArchivedEmpty = 12,
  AppendInvalid = 13,
  ArchivedAppendPresent = 14,
  SliceAlreadyArchived = 15,
  LockTimeout = 16,
  IoFailure = 17,
  FileTooLarge = 18,
  LockDirectoryNotFound = 19,
  TempDirectoryNotFound = 20,
}

public enum AtomicCreateError : sbyte {
  None = 1,
  InvalidPath = 2,
}

public enum AtomicOpenError : sbyte {
  None = 1,
  NotFound = 2,
  IoFailure = 3,
}

public enum LockError : sbyte {
  None = 1,
  Busy = 2,
  LockDirectoryNotFound = 3,
  IoFailure = 4,
  InvalidPath = 5,
}

public enum TempError : sbyte {
  None = 1,
  TempDirectoryNotFound = 2,
  IoFailure = 3,
  InvalidPath = 4,
}

public enum CommitError : sbyte {
  None = 1,
  AlreadyExists = 2,
  IoFailure = 3,
  InvalidPath = 4,
}

public readonly struct CreateSliceResult {
  public CreateSliceResult (SliceMeta meta, string? path) {
    this.Meta = meta;
    this.Path = path;
    this.Error = CreateSliceError.None;
  }

  public CreateSliceResult (CreateSliceError error) {
    this.Meta = default;
    this.Path = null;
    this.Error = error;
  }

  public SliceMeta Meta { get; }

  public string? Path { get; }

  public CreateSliceError Error { get; }
}

public readonly struct ReadSliceResult {
  public ReadSliceResult (SliceMeta meta) {
    this.Meta = meta;
    this.ArchivedMeta = default;
    this.Error = ReadSliceError.None;
    this.IsArchived = false;
  }

  public ReadSliceResult (ArchivedSliceMeta archived_meta) {
    this.Meta = default;
    this.ArchivedMeta = archived_meta;
    this.Error = ReadSliceError.None;
    this.IsArchived = true;
  }

  public ReadSliceResult (ReadSliceError error) {
    this.Meta = default;
    this.ArchivedMeta = default;
    this.Error = error;
    this.IsArchived = false;
  }

  public SliceMeta Meta { get; }

  public ArchivedSliceMeta ArchivedMeta { get; }

  public ReadSliceError Error { get; }

  public bool IsArchived { get; }
}
