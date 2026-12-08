// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Sections;

/// <summary>
/// Every way an operation can fail.
/// </summary>
/// <remarks>
/// Nothing in this library throws. Operations that produce a value return
/// it in a tuple next to this error; operations that produce nothing
/// return the error alone. Callers decide what to do, so a failure never
/// unwinds through code that did not expect it.
/// <para>
/// Success is always <see cref="None"/>.
/// </para>
/// </remarks>
public enum OmmError {
  /// <summary>The operation succeeded.</summary>
  None = 0,

  /// <summary>The session was never bound to a root.</summary>
  Unbound = 1,

  /// <summary>The title is blank or contains a line break.</summary>
  TitleInvalid = 2,

  /// <summary>The identity is blank or contains a line break.</summary>
  IdentityInvalid = 3,

  /// <summary>The section name is blank or contains a line break.</summary>
  SectionNameInvalid = 4,

  /// <summary>The content is <see langword="null"/>.</summary>
  ContentNull = 5,

  /// <summary>
  /// The content holds a line that reads back as a section heading.
  /// </summary>
  /// <remarks>
  /// A section is defined as a line starting with <c>## </c>, so a body
  /// cannot contain such a line without becoming another section when the
  /// file is read. Writing it would silently add a section or merge into
  /// one that already exists, so it is rejected instead.
  /// </remarks>
  ContentHasHeading = 6,

  /// <summary>No session file exists for the identifier.</summary>
  SessionNotFound = 7,

  /// <summary>The session is archived and accepts no change.</summary>
  SessionArchived = 8,

  /// <summary>The session already carries an archive stamp.</summary>
  SessionAlreadyArchived = 9,

  /// <summary>The session has no section of that name.</summary>
  SectionNotFound = 10,

  /// <summary>The memory root directory does not exist.</summary>
  RootNotFound = 11,

  /// <summary>No configuration file exists at the configured path.</summary>
  ConfigNotFound = 12,

  /// <summary>The configuration file is empty.</summary>
  ConfigEmpty = 13,

  /// <summary>
  /// The configuration is not valid JSON, or lacks a string root.
  /// </summary>
  ConfigMalformed = 14,

  /// <summary>
  /// The configuration names a root directory that does not exist.
  /// </summary>
  ConfigRootMissing = 15,

  /// <summary>The session file exists but holds no content.</summary>
  SessionFileEmpty = 16,

  /// <summary>A required front-matter field is absent or empty.</summary>
  FrontMatterMissing = 17,

  /// <summary>The file system refused the operation.</summary>
  IoFailure = 18,
}
