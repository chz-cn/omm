// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Test;

internal abstract class FilePermissionScope : IDisposable {
  public static FilePermissionScope? TryDenyDirectoryWrite (string path) {
    if (OperatingSystem.IsWindows ()) {
      return new WindowsFilePermissionScope (
        path,
        FileSystemRights.CreateFiles
          | FileSystemRights.CreateDirectories
      );
    }

    return Environment.IsPrivilegedProcess switch {
      true => null,
      false => new UnixFilePermissionScope (
        path,
        UnixFileMode.UserWrite
          | UnixFileMode.GroupWrite
          | UnixFileMode.OtherWrite
      ),
    };
  }

  public void Dispose () {
    this.Dispose (true);
    GC.SuppressFinalize (this);
  }

  protected virtual void Dispose (bool disposing) { }

  private sealed class WindowsFilePermissionScope : FilePermissionScope {
    private readonly string _path;
    private readonly FileSystemRights _rights;
    private readonly SecurityIdentifier _user;
    private bool _disposed;

    [SupportedOSPlatform ("windows")]
    internal WindowsFilePermissionScope (
      string path,
      FileSystemRights rights
    ) {
      this._path = path;
      this._rights = rights;

      var directory = new DirectoryInfo (path);
      var security = directory.GetAccessControl ();
      var user = WindowsIdentity.GetCurrent ().User
        ?? throw new InvalidOperationException ("Current user has no SID.");

      this._user = user;
      var rule = new FileSystemAccessRule (
        user,
        rights,
        AccessControlType.Deny
      );

      security.AddAccessRule (rule);
      directory.SetAccessControl (security);
    }

    [SupportedOSPlatform ("windows")]
    protected override void Dispose (bool disposing) {
      if (disposing && !this._disposed) {
        this._disposed = true;
        var directory = new DirectoryInfo (this._path);
        var security = directory.GetAccessControl ();
        var rule = new FileSystemAccessRule (
          this._user,
          this._rights,
          AccessControlType.Deny
        );

        _ = security.RemoveAccessRule (rule);
        directory.SetAccessControl (security);
      }

      base.Dispose (disposing);
    }
  }

  private sealed class UnixFilePermissionScope : FilePermissionScope {
    private readonly string _path;
    private readonly UnixFileMode _original;
    private bool _disposed;

    [UnsupportedOSPlatform ("windows")]
    internal UnixFilePermissionScope (string path, UnixFileMode remove) {
      this._path = path;
      this._original = File.GetUnixFileMode (path);
      File.SetUnixFileMode (path, this._original & ~remove);
    }

    [UnsupportedOSPlatform ("windows")]
    protected override void Dispose (bool disposing) {
      if (disposing && !this._disposed) {
        this._disposed = true;
        File.SetUnixFileMode (this._path, this._original);
      }

      base.Dispose (disposing);
    }
  }
}
