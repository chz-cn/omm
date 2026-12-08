// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Omm;

/// <summary>
/// Represents one session file and its parsed parts.
/// </summary>
/// <remarks>
/// A session file is front-matter, an optional preamble holding the H1
/// title, and zero or more <c>##</c> sections. The identifier lives in the
/// file name only and the title lives in the H1 only, so neither is
/// duplicated in the front-matter.
/// <para>
/// The section collection is reachable through a <see langword="ref"/>
/// property. Returning it by value would hand the caller a copy whose
/// first-use initialization is discarded, losing the very section that was
/// just added.
/// </para>
/// </remarks>
internal sealed class SessionDocument {
  private const string FrontMatterFence = "---";
  private const string IdentityKey = "identity";
  private const string CreatedKey = "created";
  private const string UpdatedKey = "updated";
  private const string ArchivedKey = "archived";
  private const string SectionPrefix = "## ";
  private const string TitlePrefix = "# ";

  private Sections _sections;

  private SessionDocument (
    string path,
    SessionId id,
    Dictionary<string, string> frontMatter,
    List<string> preamble,
    Sections sections
  ) {
    this.Path = path;
    this.Id = id;
    this.FrontMatter = frontMatter;
    this.Preamble = preamble;
    this._sections = sections;
  }

  /// <summary>
  /// Gets the absolute path of the backing file.
  /// </summary>
  public string Path { get; }

  /// <summary>
  /// Gets the session identifier derived from the file path.
  /// </summary>
  public SessionId Id { get; }

  /// <summary>
  /// Gets the front-matter entries.
  /// </summary>
  public Dictionary<string, string> FrontMatter { get; }

  /// <summary>
  /// Gets the lines preceding the first section.
  /// </summary>
  public List<string> Preamble { get; }

  /// <summary>
  /// Gets the session sections, by reference so mutations reach the file.
  /// </summary>
  /// <value>A live reference to the parsed sections.</value>
  public ref Sections Sections => ref this._sections;

  /// <summary>
  /// Determines whether a line would read back as a section heading.
  /// </summary>
  /// <param name="line">A candidate line.</param>
  /// <returns>
  /// <see langword="true"/> when the line starts with <c>##</c> followed by
  /// a space or tab and a non-blank name.
  /// </returns>
  /// <remarks>
  /// This is the parser's own test, so a body containing such a line is
  /// guaranteed to gain a section when the file is read back.
  /// </remarks>
  internal static bool IsHeadingLine (string line)
    => TryReadHeading (line, out _);

  /// <summary>
  /// Determines whether any line of a text would read back as a heading.
  /// </summary>
  /// <param name="text">The candidate body.</param>
  /// <returns>
  /// <see langword="true"/> when at least one line is a heading line.
  /// </returns>
  internal static bool HasHeadingLine (string text)
    => text.Split ('\n').Any (IsHeadingLine);

  /// <summary>
  /// Reads and parses a session file.
  /// </summary>
  /// <param name="path">The absolute path of the session file.</param>
  /// <param name="id">The identifier the path encodes.</param>
  /// <returns>
  /// The parsed document and <see cref="OmmError.None"/>, or
  /// <see langword="null"/> and the reason it could not be read.
  /// </returns>
  public static (SessionDocument? Document, OmmError Error)
    Read (string path, SessionId id) {
    string[] lines;

    try {
      if (!File.Exists (path)) {
        return (null, OmmError.SessionNotFound);
      }

      lines = File.ReadAllLines (path);
    }
    catch (IOException) {
      return (null, OmmError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null, OmmError.IoFailure);
    }

    if (lines.Length is 0) {
      return (null, OmmError.SessionFileEmpty);
    }

    Dictionary<string, string> frontMatter =
      new (StringComparer.OrdinalIgnoreCase);
    List<string> body;
    int start = 0;

    if (string.Equals (
      lines[0].Trim (), FrontMatterFence, StringComparison.Ordinal
    )) {
      int index = 1;
      bool closed = false;

      while (index < lines.Length) {
        string line = lines[index];

        if (string.Equals (
          line.Trim (), FrontMatterFence, StringComparison.Ordinal
        )) {
          closed = true;
          index++;
          break;
        }

        int separator = line.IndexOf (':', StringComparison.Ordinal);

        if (separator > 0) {
          string key = line[..separator].Trim ();
          string value = line[(separator + 1)..].Trim ();

          if (key.Length > 0) {
            frontMatter[key] = value;
          }
        }

        index++;
      }

      start = closed ? index : 0;
    }

    body = [.. lines[start..]];
    (var preamble, var sections) = SplitSections (body);

    return (
      new SessionDocument (path, id, frontMatter, preamble, sections),
      OmmError.None
    );
  }

  /// <summary>
  /// Creates a document for a new session.
  /// </summary>
  /// <param name="path">The absolute path to write.</param>
  /// <param name="id">The identifier for the session.</param>
  /// <param name="title">The session title.</param>
  /// <param name="identity">The owning identity.</param>
  /// <param name="defaultSections">
  /// The section names to create as empty headings.
  /// </param>
  /// <returns>
  /// A document that has not been written yet.
  /// </returns>
  public static SessionDocument Create (
    string path,
    SessionId id,
    string title,
    string identity,
    List<string> defaultSections
  ) {
    string now = OmmTimestamp.Now ();

    Dictionary<string, string> frontMatter =
      new (StringComparer.OrdinalIgnoreCase) {
        [IdentityKey] = identity,
        [CreatedKey] = now,
        [UpdatedKey] = now,
      };

    Sections sections = new ();

    foreach (string name in defaultSections) {
      _ = sections.Set (name, "");
    }

    return new SessionDocument (
      path, id, frontMatter, [TitlePrefix + title], sections
    );
  }

  /// <summary>
  /// Gets the H1 title, or <see langword="null"/> when there is none.
  /// </summary>
  /// <returns>The title text without the heading marker.</returns>
  public string? GetTitle () {
    string? heading = this.Preamble.Find (
      (line) => line.StartsWith (TitlePrefix, StringComparison.Ordinal)
    );

    return heading?[TitlePrefix.Length..].Trim ();
  }

  /// <summary>
  /// Replaces the H1 title, inserting one when absent.
  /// </summary>
  /// <param name="title">The new title.</param>
  public void SetTitle (string title) {
    for (int index = 0; index < this.Preamble.Count; index++) {
      if (this.Preamble[index].StartsWith (
        TitlePrefix, StringComparison.Ordinal
      )) {
        this.Preamble[index] = TitlePrefix + title;
        return;
      }
    }

    this.Preamble.Insert (0, TitlePrefix + title);
  }

  /// <summary>
  /// Gets a value indicating whether the session is archived.
  /// </summary>
  /// <value><see langword="true"/> when an archive stamp is present.</value>
  public bool IsArchived
    => this.FrontMatter.TryGetValue (ArchivedKey, out string? value)
    && !string.IsNullOrEmpty (value);

  /// <summary>
  /// Gets a required front-matter value.
  /// </summary>
  /// <param name="key">The field name.</param>
  /// <param name="value">Receives the value when present and non-empty.</param>
  /// <returns>
  /// <see langword="true"/> when the field holds a non-empty value;
  /// otherwise <see langword="false"/>.
  /// </returns>
  public bool TryGetRequired (string key, out string value) {
    value = "";

    if (!this.FrontMatter.TryGetValue (key, out string? found)) {
      return false;
    }

    if (string.IsNullOrEmpty (found)) {
      return false;
    }

    value = found;
    return true;
  }

  /// <summary>
  /// Writes the document back to its file.
  /// </summary>
  /// <returns>
  /// <see cref="OmmError.None"/> on success; otherwise the reason the write
  /// failed.
  /// </returns>
  /// <remarks>
  /// The write goes to a temporary file in the same directory and is then
  /// renamed over the target. Nothing under the session root is ever
  /// modified in place, which is what makes hard-link snapshots safe.
  /// </remarks>
  public OmmError Save () {
    this.FrontMatter[UpdatedKey] = OmmTimestamp.Now ();

    return this.Write ();
  }

  /// <summary>
  /// Writes the document without refreshing the update timestamp.
  /// </summary>
  /// <returns>
  /// <see cref="OmmError.None"/> on success; otherwise the reason the write
  /// failed.
  /// </returns>
  public OmmError Write () {
    List<string> output = [FrontMatterFence];

    if (!this.TryAppendRequired (output, IdentityKey)) {
      return OmmError.FrontMatterMissing;
    }

    if (!this.TryAppendRequired (output, CreatedKey)) {
      return OmmError.FrontMatterMissing;
    }

    if (!this.TryAppendRequired (output, UpdatedKey)) {
      return OmmError.FrontMatterMissing;
    }

    if (this.FrontMatter.TryGetValue (ArchivedKey, out string? archived)
      && !string.IsNullOrEmpty (archived)) {
      output.Add ($"{ArchivedKey}: {archived}");
    }

    output.Add (FrontMatterFence);
    output.Add ("");
    output.AddRange (this.Preamble);

    foreach (string name in this._sections.Keys) {
      string body = this._sections[name] ?? "";

      output.Add ("");
      output.Add (SectionPrefix + name);

      if (body.Length > 0) {
        output.Add ("");
        output.AddRange (body.Split ('\n'));
      }
    }

    string text = string.Join ("\n", Compress (output));
    string directory = System.IO.Path.GetDirectoryName (this.Path) ?? ".";
    string temporary = System.IO.Path.Combine (
      directory, ".omm-tmp-" + Guid.NewGuid ().ToString ("N")
    );

    try {
      _ = Directory.CreateDirectory (directory);

      File.WriteAllText (temporary, text, new UTF8Encoding (false));
      File.Move (temporary, this.Path, true);
    }
    catch (IOException) {
      return OmmError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return OmmError.IoFailure;
    }

    return OmmError.None;
  }

  private static (List<string> Preamble, Sections Sections)
    SplitSections (List<string> lines) {
    List<string> preamble = [];
    Sections sections = new ();
    string? currentName = null;
    List<string> currentLines = [];

    foreach (string line in lines) {
      if (TryReadHeading (line, out string? name)) {
        if (currentName is not null) {
          _ = sections.Set (currentName, Join (TrimBlankEdges (currentLines)));
        }

        currentName = name;
        currentLines = [];
        continue;
      }

      if (currentName is null) {
        preamble.Add (line);
      }
      else {
        currentLines.Add (line);
      }
    }

    if (currentName is not null) {
      _ = sections.Set (currentName, Join (TrimBlankEdges (currentLines)));
    }

    return (TrimBlankEdges (preamble), sections);
  }

  private static bool TryReadHeading (string line, out string name) {
    name = "";

    if (!line.StartsWith ("##", StringComparison.Ordinal)) {
      return false;
    }

    if (line.Length is 2) {
      return false;
    }

    char separator = line[2];

    if (separator is not (' ' or '\t')) {
      return false;
    }

    string trimmed = line[2..].Trim ();

    if (trimmed.Length is 0) {
      return false;
    }

    name = trimmed;
    return true;
  }

  private static List<string> TrimBlankEdges (List<string> lines) {
    int start = 0;
    int end = lines.Count - 1;

    while (start <= end && string.IsNullOrWhiteSpace (lines[start])) {
      start++;
    }

    while (end >= start && string.IsNullOrWhiteSpace (lines[end])) {
      end--;
    }

    return start > end ? [] : [.. lines[start..(end + 1)]];
  }

  private static List<string> Compress (List<string> lines) {
    List<string> output = [];

    foreach (string line in lines) {
      if (string.IsNullOrWhiteSpace (line)
        && output.Count > 0
        && string.IsNullOrWhiteSpace (output[^1])) {
        continue;
      }

      output.Add (line);
    }

    return output;
  }

  private static string Join (List<string> lines)
    => string.Join ("\n", lines);

  private bool TryAppendRequired (List<string> output, string key) {
    if (!this.TryGetRequired (key, out string value)) {
      return false;
    }

    output.Add ($"{key}: {value}");
    return true;
  }
}
