// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Slices;
using Omm.Storage;

namespace Test;

public sealed class SliceTestContext : IDisposable {
  public SliceTestContext () {
    this.Path = System.IO.Path.Combine (
      System.IO.Path.GetTempPath (),
      "omm-test-" + CreateToken ()
    );
    this.RepositoryPath = System.IO.Path.Combine (this.Path, "repo");
    this.ConfigPath = System.IO.Path.Combine (this.Path, "config.yml");

    _ = Directory.CreateDirectory (this.RepositoryPath);
  }

  public string Path { get; }

  public string RepositoryPath { get; }

  public string ConfigPath { get; }

  public Repository Open () {
    var (repository, error) = Repository.TryOpen (this.RepositoryPath);

    if (error is not OpenRepositoryError.None) {
      throw new InvalidOperationException (
        $"repository could not be opened: {error}"
      );
    }

    return repository;
  }

  private static string CreateToken () {
    Span<char> chars = stackalloc char[32];
    _ = Guid.NewGuid ().TryFormat (chars, out int written, "N");

    return new (chars[..written]);
  }

  public void AddIdentity (string name) => _ = Directory.CreateDirectory (
    System.IO.Path.Combine (this.RepositoryPath, "identities", name)
  );

  public string GetSlicePath (SliceId id) {
    string text = id.ToString ();

    return System.IO.Path.Combine (
      System.IO.Path.Combine (this.RepositoryPath, "src", text[..2]),
      text[2..] + ".md"
    );
  }

  public string GetLockPath (SliceId id) => System.IO.Path.Combine (
    this.RepositoryPath,
    "lock",
    id.ToString ()
  );

  public string GetLockDirectory () => System.IO.Path.Combine (
    this.RepositoryPath,
    "lock"
  );

  public string GetTempDirectory () => System.IO.Path.Combine (
    this.RepositoryPath,
    "tmp"
  );

  public SliceId SeedSlice (
    Repository repository,
    string identity,
    byte[] bytes,
    SliceAppend append = default
  ) {
    var result = append switch {
      SliceAppend.None => repository.CreateSliceAppend (identity, append),
      SliceAppend.Divider => repository.CreateSliceAppend (identity, append),
      SliceAppend.Timestamp => repository.CreateSliceAppend (identity, append),
      _ => repository.CreateSlice (identity),
    };

    if (result.Error is not CreateSliceError.None) {
      throw new InvalidOperationException (
        $"create slice failed: {result.Error}"
      );
    }

    this.WriteSliceBytes (result.Meta.Id, bytes);

    return result.Meta.Id;
  }

  public int CountSliceFiles () {
    string source = System.IO.Path.Combine (this.RepositoryPath, "src");
    string[] files = Directory.Exists (source) switch {
      true => Directory.GetFiles (source, "*", SearchOption.AllDirectories),
      false => [],
    };

    return files.Length;
  }

  public string GetSliceDirectory (SliceId id)
    => System.IO.Path.GetDirectoryName (this.GetSlicePath (id))
      ?? throw new InvalidOperationException ("Slice path has no directory.");

  public void WriteSliceBytes (SliceId id, byte[] bytes) {
    string path = this.GetSlicePath (id);
    string directory = System.IO.Path.GetDirectoryName (path)
      ?? throw new InvalidOperationException ("Slice path has no directory.");

    _ = Directory.CreateDirectory (directory);
    File.WriteAllBytes (path, bytes);
  }

  public byte[] ReadSliceBytes (SliceId id)
    => File.ReadAllBytes (this.GetSlicePath (id));

  public void Dispose () {
    if (Directory.Exists (this.Path)) {
      Directory.Delete (this.Path, true);
    }
  }
}
