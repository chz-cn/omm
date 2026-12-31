// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test.Storage;

file ref struct List {
  private int _i;

  public readonly List GetEnumerator () => this;

  public bool MoveNext () {
    this._i += 1;
    return this._i < 14;
  }

  public readonly ReadOnlySpan<byte> Current => this._i switch {
    1 => "\uFEFFp path\n"u8,
    2 => "p path\r\n"u8,
    3 => [0x70, 0x20, 0xFF, 0x0A], // "p " + 0xFF + "\n"
    4 => "broken"u8,
    5 => " p path\n"u8,
    6 => "p \n"u8,
    7 => "p  \n"u8,
    8 => "p path \n"u8,
    9 => "p path  \n"u8,
    10 => "u 路径 空格 \n"u8,
    11 => "   \n"u8,
    12 => "p\tpath\n"u8,
    13 => "p path\rq\n"u8,
    _ => throw new InvalidOperationException (),
  };
}

file ref struct InvalidList {
  private int _i;

  public readonly InvalidList GetEnumerator () => this;

  public bool MoveNext () {
    this._i += 1;
    return this._i < 6;
  }

  public readonly ReadOnlySpan<byte> Current => this._i switch {
    1 => "P path\n"u8,
    2 => "p@1 path\n"u8,
    3 => "p/q path\n"u8,
    4 => "p_q path\n"u8,
    5 => "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa path\n"u8,
    _ => throw new InvalidOperationException (),
  };
}

public static class RepositoryMapTests {
  public const string FixedUuid = "550e8400-e29b-41d4-a716-446655440000";

  public static SliceId FixedId {
    get {
      var id = SliceId.TryParse (Encoding.UTF8.GetBytes (FixedUuid));

      Assert.True (id.IsValid);
      return id;
    }
  }

  [Fact]
  public static void ReadMap_MissingFileReportsMapNotFound () {
    using var context = new SliceTestContext ();

    Assert.Equal (
      ReadMapError.MapNotFound,
      Link.ReadMap (context.RepositoryPath).Error
    );
    Assert.Equal (
      ReadMapError.MapNotFound,
      Link.GetMapInfo (context.RepositoryPath, "project").Error
    );
  }

  [Fact]
  public static void ReadMap_ParsesEntriesAndPreservesMapInfo () {
    using var context = new SliceTestContext ();
    const string Map = """



      a-b.c:d D:/a b/c

      q https://example.com/x y

      u 路径 空格

      lead  leading space

      deepseek-v4.1-flash-1214 D:/ds


      """;
    File.WriteAllBytes (
      Path.Combine (context.RepositoryPath, "omm.map"),
      Encoding.UTF8.GetBytes (Map)
    );

    var (entries, error) = Link.ReadMap (context.RepositoryPath);

    Assert.Equal (ReadMapError.None, error);
    Assert.Equal (5, entries.Count);
    Assert.Same (StringComparer.Ordinal, entries.Comparer);
    Assert.Equal ("D:/a b/c", entries["a-b.c:d"]);
    Assert.False (entries.ContainsKey ("A-B.C:D"));
    Assert.Equal ("https://example.com/x y", entries["q"]);
    Assert.Equal ("路径 空格", entries["u"]);
    Assert.Equal (" leading space", entries["lead"]);
    Assert.Equal ("D:/ds", entries["deepseek-v4.1-flash-1214"]);
    Assert.Equal (
      "D:/ds",
      Link.GetMapInfo (
        context.RepositoryPath,
        "deepseek-v4.1-flash-1214"
      ).MapInfo
    );
    Assert.Equal (
      "D:/a b/c",
      Link.GetMapInfo (context.RepositoryPath, "a-b.c:d").MapInfo
    );
    Assert.Equal (
      ReadMapError.None,
      Link.GetMapInfo (context.RepositoryPath, "q").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryIdNotFound,
      Link.GetMapInfo (context.RepositoryPath, "missing").Error
    );
    Assert.Equal (
      ReadMapError.RepositoryIdInvalid,
      Link.GetMapInfo (context.RepositoryPath, "Bad").Error
    );
  }

  [Fact]
  public static void ReadMap_ParsesLargeLinesAcrossBufferBoundaries () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");
    string path = new ('x', 20000);
    string map = "p " + path + "\nq second\n";
    File.WriteAllBytes (map_path, Encoding.UTF8.GetBytes (map));

    var (entries, error) = Link.ReadMap (context.RepositoryPath);

    Assert.Equal (ReadMapError.None, error);
    Assert.Equal (path, entries["p"]);
    Assert.Equal ("second", entries["q"]);
  }

  [Fact]
  public static void ReadMap_AcceptsFinalLineWithoutTrailingNewline () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");

    File.WriteAllBytes (map_path, "p D:/path"u8.ToArray ());

    var (entries, error) = Link.ReadMap (context.RepositoryPath);

    Assert.Equal (ReadMapError.None, error);
    _ = Assert.Single (entries);
    Assert.Equal ("D:/path", entries["p"]);
  }

  [Fact]
  public static void ReadMap_IgnoresEmptyLinesAndAcceptsEmptyFile () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");
    File.WriteAllBytes (map_path, []);

    var (entries, err) = Link.ReadMap (context.RepositoryPath);

    Assert.Equal (ReadMapError.None, err);
    Assert.Empty (entries);

    File.WriteAllBytes (map_path, Encoding.UTF8.GetBytes ("\n\n\n"));

    (entries, err) = Link.ReadMap (context.RepositoryPath);

    Assert.Equal (ReadMapError.None, err);
    Assert.Empty (entries);
  }

  [Fact]
  public static void ReadMap_RejectsBomCrlfInvalidUtf8AndMalformedLines () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");

    foreach (var text in new List ()) {
      File.WriteAllBytes (map_path, text);

      Assert.Equal (
        ReadMapError.MapMalformed,
        Link.ReadMap (context.RepositoryPath).Error
      );
    }
  }

  [Fact]
  public static void ReadMap_RejectsInvalidRecordIdAndDuplicates () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");

    foreach (var text in new InvalidList ()) {
      File.WriteAllBytes (map_path, text);

      Assert.Equal (
        ReadMapError.RepositoryIdInvalid,
        Link.ReadMap (context.RepositoryPath).Error
      );
    }

    File.WriteAllBytes (map_path, "p one\np two\n"u8);

    Assert.Equal (
      ReadMapError.DuplicateRepositoryId,
      Link.ReadMap (context.RepositoryPath).Error
    );
  }

  [Fact]
  public static void GenerateLink_AcceptsValidIdsAndProducesNoNewline () {
    ReadOnlySpan<string> valid_ids = [
      "project",
      "project1",
      "deepseek-v4.1-flash-1214",
      "a-b.c:d",
      "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    ];

    foreach (string id in valid_ids) {
      var (link, err) = Link.Generate (id, FixedId);
      Assert.Equal (GenerateLinkError.None, err);
      Assert.Equal ($"omm://{id}/s/{FixedUuid}", link);
      Assert.DoesNotContain ("\n", link, StringComparison.Ordinal);
      Assert.DoesNotContain ("\r", link, StringComparison.Ordinal);
    }
  }

  [Fact]
  public static void GenerateLink_RejectsInvalidRepositoryIds () {
    ReadOnlySpan<string?> invalid_ids = [
      null,
      "",
      "Project",
      "project@1",
      "project_x",
      "bad id",
      "bad/id",
      "bad\nid",
      "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    ];

    foreach (string? id in invalid_ids) {
      var (link, err) = Link.Generate (id, FixedId);

      Assert.Equal (GenerateLinkError.RepositoryIdInvalid, err);
      Assert.Null (link);
    }
  }

  [Fact]
  public static void GenerateLink_RejectsInvalidSliceId () {
    var (link, err) = Link.Generate ("project", new SliceId (0, 0));
    Assert.Equal (GenerateLinkError.InvalidUuid, err);
    Assert.Null (link);
  }
}
