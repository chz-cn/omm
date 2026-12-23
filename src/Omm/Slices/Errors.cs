// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

public enum CreateRepositoryError {
  None = 0,
  PathInvalid = 1,
  PathAlreadyExists = 2,
  IoFailure = 3,
}

public enum OpenRepositoryError {
  None = 0,
  InvalidPath = 1,
  RepositoryNotFound = 2,
  IoFailure = 3,
}

public enum CreateSliceError {
  None = 0,
  RepositoryNotOpened = 1,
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
  None = 0,
  RepositoryNotOpened = 1,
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

public enum ReadSliceWarning {
  None = 0,
  LargeFile = 1,
}

public enum AppendSliceError {
  None = 0,
  RepositoryNotOpened = 1,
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
  None = 0,
  RepositoryNotOpened = 1,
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

public enum ReadMapError {
  None = 0,
  RepositoryNotOpened = 1,
  RepositoryNotFound = 2,
  MapNotFound = 3,
  MapMalformed = 4,
  RepositoryIdInvalid = 5,
  DuplicateRepositoryId = 6,
  RepositoryIdNotFound = 7,
  IoFailure = 8,
}

public enum GenerateLinkError {
  None = 0,
  RepositoryIdInvalid = 1,
  InvalidUuid = 2,
}
