// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

public readonly struct ReadSliceResult {
  public ReadSliceResult (
    SliceMeta meta,
    ReadSliceWarning warning = ReadSliceWarning.None
  ) {
    this.Meta = meta;
    this.ArchivedMeta = default;
    this.Error = ReadSliceError.None;
    this.IsArchived = false;
    this.Warning = warning;
  }

  public ReadSliceResult (
    ArchivedSliceMeta archivedMeta,
    ReadSliceWarning warning = ReadSliceWarning.None
  ) {
    this.Meta = default;
    this.ArchivedMeta = archivedMeta;
    this.Error = ReadSliceError.None;
    this.IsArchived = true;
    this.Warning = warning;
  }

  public ReadSliceResult (
    ReadSliceError error,
    ReadSliceWarning warning = ReadSliceWarning.None
  ) {
    this.Meta = default;
    this.ArchivedMeta = default;
    this.Error = error;
    this.IsArchived = false;
    this.Warning = warning;
  }

  public SliceMeta Meta { get; }

  public ArchivedSliceMeta ArchivedMeta { get; }

  public ReadSliceError Error { get; }

  public bool IsArchived { get; }

  public ReadSliceWarning Warning { get; }
}
