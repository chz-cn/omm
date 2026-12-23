// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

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
