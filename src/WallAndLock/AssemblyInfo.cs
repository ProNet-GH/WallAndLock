// WallAndLock - title and description of WallAndLock.exe (version and maker: Shared/Version.cs).
// SPDX-License-Identifier: GPL-3.0-only
using System.Reflection;

[assembly: AssemblyTitle("WallAndLock")]
[assembly: AssemblyDescription("Changing pictures and videos for the Windows lock screen and desktop")]
// Opening a picture with Windows' picture system must not change how big the windows of this program are drawn.
[assembly: System.Windows.Media.DisableDpiAwareness]
