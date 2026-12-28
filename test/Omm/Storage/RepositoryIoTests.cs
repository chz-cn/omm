// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System.IO;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test.Storage;

public sealed class RepositoryIoTests {
  [Fact]
  public void ReadMap_IoFailureReturnsErrorWithoutThrowing () {
    using var context = new SliceTestContext ();
    string map_path = Path.Combine (context.RepositoryPath, "omm.map");
    _ = Directory.CreateDirectory (map_path);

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
    var appended_id = appended.Meta.Id;
    string appended_path = context.GetSlicePath (appended_id);
    File.Delete (appended_path);
    _ = Directory.CreateDirectory (appended_path);

    Assert.Equal (
      AppendSliceError.IoFailure,
      repository.Append (appended_id, "alice", [0x41])
    );
    Assert.True (File.Exists (context.GetLockPath (appended_id)));
    Assert.Equal (
      ArchiveSliceError.IoFailure, repository.Archive (appended_id)
    );
    Assert.True (File.Exists (context.GetLockPath (appended_id)));
    AssertNoTempFiles (context);
  }

  [Fact]
  public void TryOpen_ExistingFileAndInvalidComponentsReturnIoFailure () {
    using var context = new SliceTestContext ();
    string existing_file = Path.Combine (context.Path, "repo-as-file");
    File.WriteAllText (existing_file, "{}");

    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (existing_file).Error
    );
    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (
        Path.Combine (existing_file, "nested")
      ).Error
    );
  }

  [Fact]
  public void TryOpen_BlockedLockOrTempComponentReturnsIoFailure () {
    using var context = new SliceTestContext ();
    string lock_path = Path.Combine (context.RepositoryPath, "lock");
    File.WriteAllText (lock_path, "blocked");

    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (context.RepositoryPath).Error
    );

    File.Delete (lock_path);
    string temp_path = Path.Combine (context.RepositoryPath, "tmp");
    File.WriteAllText (temp_path, "blocked");

    Assert.Equal (
      OpenRepositoryError.IoFailure,
      Repository.TryOpen (context.RepositoryPath).Error
    );
  }

  [Fact]
  public void ReadSliceMetaAndReadMap_FilePathComponentsReturnErrors () {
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

    Assert.Equal (ReadSliceError.SliceNotFound, read.Error);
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
  public void AppendAndArchive_FileBucketReturnsSliceNotFound () {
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
      AppendSliceError.SliceNotFound,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.SliceNotFound, repository.Archive (id)
    );
    Assert.True (File.Exists (bucket));
    Assert.True (File.Exists (context.GetLockPath (id)));
    AssertNoTempFiles (context);
  }

  [Fact]
  public void AppendAndArchive_DeniedTempDirectoryReturnsIoFailure () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] original = context.ReadSliceBytes (id);
    FilePermissionScope? scope =
      FilePermissionScope.TryDenyDirectoryWrite (
        context.GetTempDirectory ()
      );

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
    AssertNoTempFiles (context);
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
    AssertNoTempFiles (context);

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
    byte[] original = context.ReadSliceBytes (id);
    string lock_path = context.GetLockPath (id);
    FilePermissionScope? scope =
      FilePermissionScope.TryDenyDirectoryWrite (
        context.GetLockDirectory ()
      );

    try {
      if (scope is null) {
        return;
      }

      Assert.Equal (
        AppendSliceError.IoFailure,
        repository.Append (id, "alice", [0x41])
      );
      Assert.Equal (original, context.ReadSliceBytes (id));
      Assert.False (File.Exists (lock_path));

      Assert.Equal (
        ArchiveSliceError.IoFailure, repository.Archive (id)
      );
      Assert.Equal (original, context.ReadSliceBytes (id));
      Assert.False (File.Exists (lock_path));
      AssertNoTempFiles (context);
    }
    finally {
      scope?.Dispose ();
    }
  }

  [Fact]
  public void AppendAndArchive_MissingLockDirectoryReturnsNotFound () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] original = context.ReadSliceBytes (id);

    Directory.Delete (context.GetLockDirectory (), true);

    Assert.Equal (
      AppendSliceError.LockDirectoryNotFound,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.LockDirectoryNotFound, repository.Archive (id)
    );
    Assert.Equal (original, context.ReadSliceBytes (id));
    Assert.False (Directory.Exists (context.GetLockDirectory ()));
    AssertNoTempFiles (context);
  }

  [Fact]
  public void AppendAndArchive_MissingTempDirectoryReturnsNotFound () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    var created = repository.CreateSliceAppend ("alice", SliceAppend.None);

    Assert.Equal (CreateSliceError.None, created.Error);
    var id = created.Meta.Id;
    byte[] original = context.ReadSliceBytes (id);

    Directory.Delete (context.GetTempDirectory (), true);

    Assert.Equal (
      AppendSliceError.TempDirectoryNotFound,
      repository.Append (id, "alice", [0x41])
    );
    Assert.Equal (
      ArchiveSliceError.TempDirectoryNotFound, repository.Archive (id)
    );
    Assert.Equal (original, context.ReadSliceBytes (id));
    Assert.True (File.Exists (context.GetLockPath (id)));
    Assert.False (Directory.Exists (context.GetTempDirectory ()));
  }

  [Fact]
  public void CreateSlice_MissingTempDirectoryReturnsNotFound () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();

    Directory.Delete (context.GetTempDirectory (), true);

    Assert.Equal (
      CreateSliceError.TempDirectoryNotFound,
      repository.CreateSlice ("alice").Error
    );
    Assert.Equal (
      CreateSliceError.TempDirectoryNotFound,
      repository.CreateSliceAppend ("alice", SliceAppend.Divider).Error
    );
    Assert.Equal (0, context.CountSliceFiles ());
    Assert.Empty (
      Directory.GetFileSystemEntries (context.GetLockDirectory ())
    );
  }

  private static void AssertNoTempFiles (SliceTestContext context) {
    string temp_directory = context.GetTempDirectory ();

    if (!Directory.Exists (temp_directory)) {
      return;
    }

    string[] entries = Directory.GetFileSystemEntries (temp_directory);

    Assert.Empty (entries);
  }
}
