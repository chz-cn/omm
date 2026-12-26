// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

public enum OpenRepositoryError {
  None = 1,
  InvalidPath = 2,
  IoFailure = 3,
}

public enum CreateSliceError {
  None = 1,
  RepositoryNotFound = 2,
  IdentitiesMissing = 3,
  IdentityInvalid = 4,
  IdentityNotDefined = 5,
  AppendInvalid = 6,
  InvalidUuid = 7,
  SliceAlreadyExists = 8,
  ConfigMalformed = 9,
  LockTimeout = 10,
  IoFailure = 11,
  ConfigPathInvalid = 12,
  ConfigTooLarge = 13,
}

public enum ReadSliceError {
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

public enum AppendSliceError {
  None = 1,
  RepositoryNotFound = 2,
  InvalidUuid = 3,
  SliceNotFound = 4,
  IdentitiesMissing = 5,
  WriterInvalid = 6,
  WriterNotDefined = 7,
  FrontMatterMissing = 8,
  IdentityInvalid = 9,
  IdentityNotDefined = 10,
  TimestampInvalid = 11,
  FrontMatterMalformed = 12,
  DuplicateField = 13,
  ArchivedEmpty = 14,
  AppendInvalid = 15,
  ArchivedAppendPresent = 16,
  SliceArchived = 17,
  NotAppendMode = 18,
  LockTimeout = 19,
  IoFailure = 20,
  FileTooLarge = 21,
}

public enum ArchiveSliceError {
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

  public ReadSliceResult (ArchivedSliceMeta archivedMeta) {
    this.Meta = default;
    this.ArchivedMeta = archivedMeta;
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
