// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test;

public sealed class OmmMapTests {
  private const string FixedUuid
    = "550e8400-e29b-41d4-a716-446655440000";

  private static SliceId FixedId {
    get {
      Assert.True (SliceId.TryParse (FixedUuid, out SliceId id));
      return id;
    }
  }

  [Fact]
  public void ReadMap_MissingFileReportsMapNotFound () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();

    Assert.Equal (
      ReadMapError.MapNotFound, repository.ReadMap ().Error
    );
    Assert.Equal (
      ReadMapError.MapNotFound, repository.GetMapInfo ("project").Error
    );
  }

  [Fact]
  public void ReadMap_ParsesEntriesAndPreservesMapInfo () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();
    const string map = "\n\n"
      + "a-b.c:d D:/a b/c\n"
      + "q https://example.com/x y\n"
      + "u 路径 空格\n"
      + "lead  leading space\n\n";
    File.WriteAllBytes (
      Path.Combine (context.RepositoryPath, "omm.map"),
      Encoding.UTF8.GetBytes (map)
    );

    var (entries, error) = repository.ReadMap ();

    Assert.Equal (ReadMapError.None, error);
    Assert.Equal (4, entries.Count);
    Assert.Same (StringComparer.OrdinalIgnoreCase, entries.Comparer);
    Assert.Equal ("D:/a b/c", entries["a-b.c:d"]);
    Assert.Equal ("D:/a b/c", entries["A-B.C:D"]);
    Assert.Equal ("https://example.com/x y", entries["q"]);
    Assert.Equal ("路径 空格", entries["u"]);
    Assert.Equal (" leading space", entries["lead"]);
    Assert.Equal (
      "D:/a b/c", repository.GetMapInfo ("a-b.c:d").MapInfo
    );
    Assert.Equal (
      ReadMapError.None, repository.GetMapInfo ("q").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryIdNotFound,
      repository.GetMapInfo ("missing").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryIdInvalid,
      repository.GetMapInfo ("Bad").Error
    );
  }

  [Fact]
  public void ReadMap_ParsesLargeLinesAcrossBufferBoundaries () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();
    string mapPath = Path.Combine (context.RepositoryPath, "omm.map");
    string path = new string ('x', 20000);
    string map = "p " + path + "\nq second\n";
    File.WriteAllBytes (mapPath, Encoding.UTF8.GetBytes (map));

    var (entries, error) = repository.ReadMap ();

    Assert.Equal (ReadMapError.None, error);
    Assert.Equal (path, entries["p"]);
    Assert.Equal ("second", entries["q"]);
  }

  [Fact]
  public void ReadMap_IgnoresEmptyLinesAndAcceptsEmptyFile () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();
    string mapPath = Path.Combine (context.RepositoryPath, "omm.map");
    File.WriteAllBytes (mapPath, []);

    var empty = repository.ReadMap ();

    Assert.Equal (ReadMapError.None, empty.Error);
    Assert.Empty (empty.Entries);

    File.WriteAllBytes (mapPath, Encoding.UTF8.GetBytes ("\n\n\n"));

    var lines = repository.ReadMap ();

    Assert.Equal (ReadMapError.None, lines.Error);
    Assert.Empty (lines.Entries);
  }

  [Fact]
  public void ReadMap_RejectsBomCrlfInvalidUtf8AndMalformedLines () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();
    string mapPath = Path.Combine (context.RepositoryPath, "omm.map");
    byte[][] cases = [
      Concat ([0xEF, 0xBB, 0xBF], Encoding.UTF8.GetBytes ("p path\n")),
      Encoding.UTF8.GetBytes ("p path\r\n"),
      Concat (
        Encoding.UTF8.GetBytes ("p "),
        [0xFF],
        Encoding.UTF8.GetBytes ("\n")
      ),
      Encoding.UTF8.GetBytes ("broken"),
      Encoding.UTF8.GetBytes (" p path\n"),
      Encoding.UTF8.GetBytes ("p \n"),
      Encoding.UTF8.GetBytes ("p  \n"),
      Encoding.UTF8.GetBytes ("p path \n"),
      Encoding.UTF8.GetBytes ("p path  \n"),
      Encoding.UTF8.GetBytes ("u 路径 空格 \n"),
      Encoding.UTF8.GetBytes ("   \n"),
      Encoding.UTF8.GetBytes ("p\tpath\n"),
      Encoding.UTF8.GetBytes ("p path\rq\n"),
    ];

    foreach (byte[] bytes in cases) {
      File.WriteAllBytes (mapPath, bytes);

      Assert.Equal (
        ReadMapError.MapMalformed, repository.ReadMap ().Error
      );
    }
  }

  [Fact]
  public void ReadMap_RejectsInvalidRecordIdAndDuplicates () {
    using var context = new SliceTestContext ();
    var repository = context.Open ();
    string mapPath = Path.Combine (context.RepositoryPath, "omm.map");
    string[] invalid = [
      "P path\n",
      "p1 path\n",
      "p/q path\n",
      "p_q path\n",
      new string ('a', 51) + " path\n",
    ];

    foreach (string text in invalid) {
      File.WriteAllBytes (
        mapPath, Encoding.UTF8.GetBytes (text)
      );

      Assert.Equal (
        ReadMapError.RepositoryIdInvalid, repository.ReadMap ().Error
      );
    }

    File.WriteAllBytes (
      mapPath, Encoding.UTF8.GetBytes ("p one\np two\n")
    );

    Assert.Equal (
      ReadMapError.DuplicateRepositoryId, repository.ReadMap ().Error
    );
  }

  [Fact]
  public void GenerateLink_AcceptsValidRepositoryIdsAndProducesNoNewline () {
    string[] validIds = [
      "project",
      "a-b.c:d",
      new string ('a', 50),
    ];

    foreach (string id in validIds) {
      var fromBytes = Repository.GenerateLink (
        id, Encoding.UTF8.GetBytes (FixedUuid)
      );
      var fromString = Repository.GenerateLink (id, FixedUuid);
      var fromId = Repository.GenerateLink (id, FixedId);

      Assert.Equal (GenerateLinkError.None, fromBytes.Error);
      Assert.Equal (GenerateLinkError.None, fromString.Error);
      Assert.Equal (GenerateLinkError.None, fromId.Error);
      Assert.Equal (
        "omm://" + id + "/s/" + FixedUuid, fromBytes.Link
      );
      Assert.Equal (fromBytes.Link, fromString.Link);
      Assert.Equal (fromBytes.Link, fromId.Link);
      Assert.DoesNotContain (
        "\n", fromBytes.Link, StringComparison.OrdinalIgnoreCase
      );
      Assert.DoesNotContain (
        "\r", fromBytes.Link, StringComparison.OrdinalIgnoreCase
      );
    }
  }

  [Fact]
  public void GenerateLink_RejectsInvalidRepositoryIds () {
    string?[] invalidIds = [
      null,
      "",
      "Project",
      "project1",
      "project_x",
      "bad id",
      "bad/id",
      "bad\nid",
      new string ('a', 51),
    ];

    foreach (string? id in invalidIds) {
      var result = Repository.GenerateLink (id, FixedId);

      Assert.Equal (GenerateLinkError.RepositoryIdInvalid, result.Error);
      Assert.Equal ("", result.Link);
    }
  }

  [Fact]
  public void GenerateLink_RejectsInvalidUuidAndTrailingNewline () {
    var byteNewline = Repository.GenerateLink (
      "project", Encoding.UTF8.GetBytes (FixedUuid + "\n")
    );
    var stringNewline = Repository.GenerateLink (
      "project", FixedUuid + "\n"
    );
    var defaultId = Repository.GenerateLink (
      "project", new SliceId (0, 0)
    );

    Assert.Equal (GenerateLinkError.InvalidUuid, byteNewline.Error);
    Assert.Equal ("", byteNewline.Link);
    Assert.Equal (GenerateLinkError.InvalidUuid, stringNewline.Error);
    Assert.Equal ("", stringNewline.Link);
    Assert.Equal (GenerateLinkError.InvalidUuid, defaultId.Error);
    Assert.Equal ("", defaultId.Link);
  }

  private static byte[] Concat (params byte[][] parts) {
    using MemoryStream buffer = new ();

    foreach (byte[] part in parts) {
      buffer.Write (part, 0, part.Length);
    }

    return buffer.ToArray ();
  }
}
