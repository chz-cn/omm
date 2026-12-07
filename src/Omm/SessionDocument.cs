// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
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
/// </remarks>
internal sealed class SessionDocument {
  private const string FrontMatterFence = "---";
  private const string IdentityKey = "identity";
  private const string CreatedKey = "created";
  private const string UpdatedKey = "updated";
  private const string ArchivedKey = "archived";
  private const string SectionPrefix = "## ";
  private const string TitlePrefix = "# ";

  private SessionDocument (
    string path,
    SessionId id,
    Dictionary<string, string> frontMatter,
    List<string> preamble,
    SectionCollection sections) {
    this.Path = path;
    this.Id = id;
    this.FrontMatter = frontMatter;
    this.Preamble = preamble;
    this.Sections = sections;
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
  /// Gets the session sections.
  /// </summary>
  public SectionCollection Sections { get; }

  /// <summary>
  /// Reads and parses a session file.
  /// </summary>
  /// <param name="path">The absolute path of the session file.</param>
  /// <param name="id">The identifier the path encodes.</param>
  /// <returns>The parsed document.</returns>
  /// <exception cref="InvalidOperationException">
  /// The file is missing or empty.
  /// </exception>
  public static SessionDocument Read (string path, SessionId id) {
    if (!File.Exists (path)) {
      throw new InvalidOperationException ($"找不到会话：{id}");
    }

    string[] lines = File.ReadAllLines (path);

    if (lines.Length == 0) {
      throw new InvalidOperationException ($"会话文件为空：{path}");
    }

    Dictionary<string, string> frontMatter =
      new (StringComparer.OrdinalIgnoreCase);
    List<string> body;
    int start = 0;

    if (string.Equals (
      lines[0].Trim (), FrontMatterFence, StringComparison.Ordinal)) {
      int index = 1;
      bool closed = false;

      while (index < lines.Length) {
        string line = lines[index];

        if (string.Equals (
          line.Trim (), FrontMatterFence, StringComparison.Ordinal)) {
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

    return new SessionDocument (
      path, id, frontMatter, preamble, sections);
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
  /// <returns>The new document.</returns>
  public static SessionDocument Create (
    string path,
    SessionId id,
    string title,
    string identity,
    IReadOnlyList<string> defaultSections) {
    string now = OmmTimestamp.Now ();

    Dictionary<string, string> frontMatter =
      new (StringComparer.OrdinalIgnoreCase) {
        [IdentityKey] = identity,
        [CreatedKey] = now,
        [UpdatedKey] = now,
      };

    SectionCollection sections = new ();

    foreach (string name in defaultSections) {
      sections.Set (name, "");
    }

    return new SessionDocument (
      path, id, frontMatter, [TitlePrefix + title], sections);
  }

  /// <summary>
  /// Gets the H1 title, or <see langword="null"/> when there is none.
  /// </summary>
  /// <returns>The title text without the heading marker.</returns>
  public string? GetTitle () {
    string? heading = this.Preamble.Find (
      (line) => line.StartsWith (TitlePrefix, StringComparison.Ordinal));

    return heading?[TitlePrefix.Length..].Trim ();
  }

  /// <summary>
  /// Replaces the H1 title, inserting one when absent.
  /// </summary>
  /// <param name="title">The new title.</param>
  public void SetTitle (string title) {
    for (int index = 0; index < this.Preamble.Count; index++) {
      if (this.Preamble[index].StartsWith (
        TitlePrefix, StringComparison.Ordinal)) {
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
  /// Writes the document back to its file.
  /// </summary>
  /// <remarks>
  /// The write goes to a temporary file in the same directory and is then
  /// renamed over the target. Nothing under the session root is ever
  /// modified in place, which is what makes hard-link snapshots safe.
  /// </remarks>
  public void Save () {
    this.FrontMatter[UpdatedKey] = OmmTimestamp.Now ();
    this.Write ();
  }

  /// <summary>
  /// Writes the document without refreshing the update timestamp.
  /// </summary>
  public void Write () {
    List<string> output = [FrontMatterFence];

    AppendRequired (output, IdentityKey, this.FrontMatter);
    AppendRequired (output, CreatedKey, this.FrontMatter);
    AppendRequired (output, UpdatedKey, this.FrontMatter);

    if (this.FrontMatter.TryGetValue (ArchivedKey, out string? archived)
      && !string.IsNullOrEmpty (archived)) {
      output.Add ($"{ArchivedKey}: {archived}");
    }

    output.Add (FrontMatterFence);
    output.Add ("");
    output.AddRange (this.Preamble);

    foreach (var section in this.Sections) {
      output.Add ("");
      output.Add (SectionPrefix + section.Key);

      if (section.Value.Length > 0) {
        output.Add ("");
        output.AddRange (section.Value.Split ('\n'));
      }
    }

    string text = string.Join ("\n", Compress (output));
    string directory = System.IO.Path.GetDirectoryName (this.Path) ?? ".";
    string temporary = System.IO.Path.Combine (
      directory, ".omm-tmp-" + Guid.NewGuid ().ToString ("N"));

    File.WriteAllText (
      temporary, text, new UTF8Encoding (false));
    File.Move (temporary, this.Path, true);
  }

  private static void AppendRequired (
    List<string> output,
    string key,
    Dictionary<string, string> frontMatter) {
    if (!frontMatter.TryGetValue (key, out string? value)
      || string.IsNullOrEmpty (value)) {
      throw new InvalidOperationException ($"front-matter 缺少必填字段：{key}");
    }

    output.Add ($"{key}: {value}");
  }

  private static (List<string> Preamble, SectionCollection Sections)
    SplitSections (List<string> lines) {
    List<string> preamble = [];
    SectionCollection sections = new ();
    string? currentName = null;
    List<string> currentLines = [];

    foreach (string line in lines) {
      if (TryReadHeading (line, out string? name)) {
        if (currentName is not null) {
          sections.Set (currentName, Join (TrimBlankEdges (currentLines)));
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
      sections.Set (currentName, Join (TrimBlankEdges (currentLines)));
    }

    return (TrimBlankEdges (preamble), sections);
  }

  private static bool TryReadHeading (string line, out string name) {
    name = "";

    if (!line.StartsWith (SectionPrefix, StringComparison.Ordinal)) {
      return false;
    }

    string trimmed = line[SectionPrefix.Length..].Trim ();

    if (trimmed.Length == 0) {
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
}
