// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;

namespace Omm;

/// <summary>
/// Builds <see cref="SessionMeta"/> from a parsed document.
/// </summary>
internal static class SessionMetaFactory {
  /// <summary>
  /// Projects the metadata fields of a document.
  /// </summary>
  /// <param name="document">The document to read.</param>
  /// <returns>The session metadata.</returns>
  internal static SessionMeta Create (SessionDocument document)
    => new (
      document.Id,
      document.FrontMatter["identity"],
      document.GetTitle (),
      document.FrontMatter["created"],
      document.FrontMatter["updated"],
      document.FrontMatter.GetValueOrDefault ("archived"));
}
