// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

public readonly struct CreateSliceResult {
  public CreateSliceResult (
    SliceMeta meta,
    string? path,
    CreateSliceError error
  ) {
    this.Meta = meta;
    this.Path = path;
    this.Error = error;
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
