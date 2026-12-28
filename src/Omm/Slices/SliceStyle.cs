// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Slices;

/// <summary>Describes the lifecycle and append behavior of a slice.</summary>
public enum SliceStyle : sbyte {
  /// <summary>A plain slice without append or archive metadata.</summary>
  Default = 1,
  /// <summary>An active slice that accepts appended content.</summary>
  Append = 2,
  /// <summary>A slice that has been archived and is read-only.</summary>
  Archived = 3,
}
