// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;

namespace Omm.Sections;

/// <summary>
/// Builds <see cref="SessionMeta"/> from a parsed document.
/// </summary>
internal static class SessionMetaFactory {
  /// <summary>
  /// Projects the metadata fields of a document.
  /// </summary>
  /// <param name="document">The document to read.</param>
  /// <param name="meta">Receives the metadata when every required field is
  /// present.</param>
  /// <returns>
  /// <see cref="OmmError.None"/> on success;
  /// <see cref="OmmError.FrontMatterMissing"/> when a required field is
  /// absent or empty.
  /// </returns>
  internal static OmmError Create (
    SessionDocument document,
    out SessionMeta meta
  ) {
    meta = default;

    if (!document.TryGetRequired ("identity", out string identity)) {
      return OmmError.FrontMatterMissing;
    }

    if (!document.TryGetRequired ("created", out string created)) {
      return OmmError.FrontMatterMissing;
    }

    if (!document.TryGetRequired ("updated", out string updated)) {
      return OmmError.FrontMatterMissing;
    }

    meta = new SessionMeta (
      document.Id,
      identity,
      document.GetTitle (),
      created,
      updated,
      document.FrontMatter.GetValueOrDefault ("archived")
    );

    return OmmError.None;
  }
}
