// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test.Storage;

public sealed class RepositoryIoTests {
  [Fact]
  public void ReadMap_IoFailureReturnsErrorWithoutThrowing () {
    using var context = new SliceTestContext ();
    string mapPath = Path.Combine (context.RepositoryPath, "omm.map");
    _ = Directory.CreateDirectory (mapPath);

    Assert.Equal (
      ReadMapError.IoFailure,
      Link.ReadMap (context.RepositoryPath).Error
    );
    Assert.Equal (
      ReadMapError.IoFailure,
      Link.GetMapInfo (context.RepositoryPath, "project").Error
    );
  }

  [Fact]
  public void SliceFileIoFailuresReturnIoFailureWithoutThrowing () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string path = context.GetSlicePath (id);
    File.Delete (path);
    _ = Directory.CreateDirectory (path);

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.IoFailure, read.Error);
    Assert.Equal (default (SliceMeta), read.Meta);

    var appended = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, appended.Error);
    var appendedId = appended.Meta.Id;
    string appendedPath = context.GetSlicePath (appendedId);
    File.Delete (appendedPath);
    _ = Directory.CreateDirectory (appendedPath);

    Assert.Equal (
      AppendSliceError.IoFailure,
      repository.Append (appendedId, "alice", [0x41])
    );
    Assert.True (File.Exists (context.GetLockPath (appendedId)));
    Assert.Equal (
      ArchiveSliceError.IoFailure, repository.Archive (appendedId)
    );
    Assert.True (File.Exists (context.GetLockPath (appendedId)));
    AssertNoTempFiles (context.Path);
  }

  [Fact]
  public void TryOpen_ExistingFileAndInvalidComponentsReturnIoFailure () {
    using var context = new SliceTestContext ();
    string existingFile = Path.Combine (context.Path, "repo-as-file");
    File.WriteAllText (existingFile, "{}");

    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (existingFile).Error
    );
    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (
        Path.Combine (existingFile, "nested")
      ).Error
    );
  }

  [Fact]
  public void TryOpen_DeniedRepositoryReturnsIoFailure () {
    using var context = new SliceTestContext ();
    FilePermissionScope? scope =
      FilePermissionScope.TryDenyDirectoryList (
        context.RepositoryPath
      );

    try {
      if (scope is null) {
        return;
      }

      Assert.Equal (
        OpenRepositoryError.IoFailure,
        Repository.TryOpen (context.RepositoryPath).Error
      );
    }
    finally {
      scope?.Dispose ();
    }
  }

  [Fact]
  public void ReadSliceAndReadMap_FilePathComponentsReturnIoFailure () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSlice ("alice");

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string bucket = context.GetSliceDirectory (id);
    Directory.Delete (bucket, true);
    File.WriteAllText (bucket, "not-a-directory");

    var read = repository.ReadSliceMeta (id);

    Assert.Equal (ReadSliceError.IoFailure, read.Error);
    Assert.Equal (default (SliceMeta), read.Meta);

    Directory.Delete (context.RepositoryPath, true);
    File.WriteAllText (context.RepositoryPath, "not-a-directory");

    Assert.Equal (
      ReadMapError.IoFailure, Link.ReadMap (context.RepositoryPath).Error
    );
    Assert.Equal (
      ReadMapError.IoFailure,
      Link.GetMapInfo (context.RepositoryPath, "project").Error
    );
  }

  [Fact]
  public void AppendAndArchive_FileBucketReturnsIoFailure () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    string bucket = context.GetSliceDirectory (id);
    Directory.Delete (bucket, true);
    File.WriteAllText (bucket, "not-a-directory");

    Assert.Equal (
      AppendSliceError.IoFailure,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.IoFailure, repository.Archive (id)
    );
    Assert.True (File.Exists (bucket));
    Assert.True (File.Exists (context.GetLockPath (id)));
    AssertNoTempFiles (context.Path);
  }

  [Fact]
  public void AppendAndArchive_DeniedBucketReturnsIoFailure () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] original = context.ReadSliceBytes (id);
    string bucket = context.GetSliceDirectory (id);
    FilePermissionScope? scope =
      FilePermissionScope.TryDenyDirectoryWrite (bucket);

    try {
      if (scope is null) {
        return;
      }

      Assert.Equal (
        AppendSliceError.IoFailure,
        repository.Append (id, "alice", [0x41])
      );
      Assert.Equal (
        ArchiveSliceError.IoFailure, repository.Archive (id)
      );
    }
    finally {
      scope?.Dispose ();
    }

    Assert.Equal (original, context.ReadSliceBytes (id));
    Assert.True (File.Exists (context.GetLockPath (id)));
    AssertNoTempFiles (context.Path);
  }

  [Fact]
  public void AppendAndArchive_MissingSliceReturnsSliceNotFound () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    File.Delete (context.GetSlicePath (id));

    Assert.Equal (
      AppendSliceError.SliceNotFound,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.SliceNotFound, repository.Archive (id)
    );
    Assert.True (File.Exists (context.GetLockPath (id)));
    AssertNoTempFiles (context.Path);

    SliceId missing = SliceId.New ();

    Assert.Equal (
      AppendSliceError.SliceNotFound,
      repository.Append (missing, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.SliceNotFound, repository.Archive (missing)
    );
  }

  [Fact]
  public void AppendAndArchive_LockInUnwritableDirectoryReturnsIoFailure () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    Assert.Equal (
      AppendSliceError.None,
      repository.Append (id, "alice", [0x41])
    );
    byte[] original = context.ReadSliceBytes (id);
    string bucket = context.GetSliceDirectory (id);
    string lockPath = context.GetLockPath (id);
    File.WriteAllBytes (lockPath, [0x01]);

    FilePermissionScope? scope =
      FilePermissionScope.TryDenyDirectoryWrite (bucket);

    try {
      if (scope is null) {
        return;
      }

      Assert.Equal (
        AppendSliceError.IoFailure,
        repository.Append (id, "alice", [0x42])
      );
      Assert.Equal (original, context.ReadSliceBytes (id));
      Assert.Equal ([0x01], File.ReadAllBytes (lockPath));

      Assert.Equal (
        ArchiveSliceError.IoFailure, repository.Archive (id)
      );
      Assert.Equal (original, context.ReadSliceBytes (id));
      Assert.Equal ([0x01], File.ReadAllBytes (lockPath));
      Assert.Empty (
        Directory.GetFiles (bucket, ".omm-lock-probe-*")
      );
    }
    finally {
      scope?.Dispose ();
      File.Delete (lockPath);
    }
  }

  private static void AssertNoTempFiles (string directory) {
    foreach (string file in Directory.GetFiles (
      directory, "*.tmp", SearchOption.AllDirectories
    )) {
      Assert.Fail ($"leftover temp file: {file}");
    }
  }
}
