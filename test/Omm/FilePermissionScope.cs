// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Test;

internal abstract class FilePermissionScope : IDisposable {
  public static FilePermissionScope? TryDenyDirectoryList (string path) {
    if (OperatingSystem.IsWindows ()) {
      return new WindowsFilePermissionScope (
        path, FileSystemRights.ListDirectory
      );
    }

    if (Environment.IsPrivilegedProcess) {
      return null;
    }

    return new UnixFilePermissionScope (
      path,
      UnixFileMode.UserRead
        | UnixFileMode.GroupRead
        | UnixFileMode.OtherRead
    );
  }

  public static FilePermissionScope? TryDenyDirectoryWrite (string path) {
    if (OperatingSystem.IsWindows ()) {
      return new WindowsFilePermissionScope (
        path,
        FileSystemRights.CreateFiles
          | FileSystemRights.CreateDirectories
      );
    }

    if (Environment.IsPrivilegedProcess) {
      return null;
    }

    return new UnixFilePermissionScope (
      path,
      UnixFileMode.UserWrite
        | UnixFileMode.GroupWrite
        | UnixFileMode.OtherWrite
    );
  }

  public abstract void Dispose ();

  private sealed class WindowsFilePermissionScope : FilePermissionScope {
    private readonly string _path;
    private readonly FileSystemRights _rights;
    private readonly SecurityIdentifier _user;
    private bool _disposed;

    [SupportedOSPlatform ("windows")]
    internal WindowsFilePermissionScope (
      string path, FileSystemRights rights) {
      this._path = path;
      this._rights = rights;
      DirectoryInfo directory = new (path);
      DirectorySecurity security = directory.GetAccessControl ();
      SecurityIdentifier? user = WindowsIdentity.GetCurrent ().User
        ?? throw new InvalidOperationException ("Current user has no SID.");

      this._user = user;
      FileSystemAccessRule rule = new (
        user, rights, AccessControlType.Deny
      );

      security.AddAccessRule (rule);
      directory.SetAccessControl (security);
    }

    [SupportedOSPlatform ("windows")]
    public override void Dispose () {
      if (this._disposed) {
        return;
      }

      this._disposed = true;
      DirectoryInfo directory = new (this._path);
      DirectorySecurity security = directory.GetAccessControl ();
      FileSystemAccessRule rule = new (
        this._user, this._rights, AccessControlType.Deny
      );

      _ = security.RemoveAccessRule (rule);
      directory.SetAccessControl (security);
    }
  }

  private sealed class UnixFilePermissionScope : FilePermissionScope {
    private readonly string _path;
    private readonly UnixFileMode _original;
    private bool _disposed;

    [UnsupportedOSPlatform ("windows")]
    internal UnixFilePermissionScope (
      string path, UnixFileMode remove) {
      this._path = path;
      this._original = File.GetUnixFileMode (path);
      File.SetUnixFileMode (path, this._original & ~remove);
    }

    [UnsupportedOSPlatform ("windows")]
    public override void Dispose () {
      if (this._disposed) {
        return;
      }

      this._disposed = true;
      File.SetUnixFileMode (this._path, this._original);
    }
  }
}
