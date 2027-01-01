@echo off
rem Builds WallAndLockSetup.exe (the installer, with WallAndLock.exe inside).
rem Uses only compilers already on this PC: a .NET SDK, or else Windows' own .NET Framework. Nothing is downloaded.
rem Result: dist\WallAndLockSetup.exe, or ..\WallAndLock_installer when that folder exists next to this one.
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC="
set "SDKVER="
for /f "delims=" %%V in ('dotnet --version 2^>nul') do set "SDKVER=%%V"
if defined SDKVER if exist "%ProgramFiles%\dotnet\sdk\%SDKVER%\Roslyn\bincore\csc.exe" set "CSC=%ProgramFiles%\dotnet\sdk\%SDKVER%\Roslyn\bincore\csc.exe"
if defined CSC goto roslyn
echo Using the compiler of Windows' .NET Framework
set "CSC=%FW%\csc.exe"
set OPTS=/nologo /optimize+ /target:winexe /platform:anycpu /win32icon:src\wallandlock.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll
goto build
:roslyn
echo Using the compiler of .NET SDK %SDKVER%
set OPTS=/nologo /noconfig /nostdlib+ /optimize+ /deterministic+ /target:winexe /platform:anycpu /win32icon:src\wallandlock.ico "/r:%FW%\mscorlib.dll" "/r:%FW%\System.dll" "/r:%FW%\System.Core.dll" "/r:%FW%\System.Drawing.dll" "/r:%FW%\System.Windows.Forms.dll"
:build
set "TMPOUT=%TEMP%\WallAndLock-build"
set "OUTDIR=%~dp0dist"
if exist "%~dp0..\WallAndLock_installer" set "OUTDIR=%~dp0..\WallAndLock_installer"
if not exist "%TMPOUT%" mkdir "%TMPOUT%"
if not exist "%OUTDIR%" mkdir "%OUTDIR%"
rem The texts of every language go into both programs: each file in src\Texts is one language.
set "TEXTS="
for %%F in (src\Texts\*.json) do call set "TEXTS=%%TEXTS%% /resource:%%F,Texts.%%~nxF"

"%CSC%" %OPTS% /win32manifest:src\WallAndLock\app.manifest "/r:%FW%\System.Xml.dll" "/r:%FW%\System.Web.Extensions.dll" "/r:%FW%\WPF\PresentationCore.dll" "/r:%FW%\WPF\WindowsBase.dll" "/r:%FW%\System.Xaml.dll" /resource:src\WallAndLock\Rotate-LockScreen.ps1,Rotate.ps1 %TEXTS% "/out:%TMPOUT%\WallAndLock.exe" src\Shared\*.cs src\WallAndLock\*.cs
if errorlevel 1 (echo BUILD FAILED: WallAndLock.exe& exit /b 1)
echo Built WallAndLock.exe

rem Rollback: the setup of the version before is kept in Previous\ before it is replaced. Only that one is kept;
rem older versions are on GitHub Releases. Files are compared by name: OUTDIR may hold "..", so full paths differ.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$o='%OUTDIR%\WallAndLockSetup.exe'; if(Test-Path $o){$ov=(Get-Item $o).VersionInfo.FileVersion; $nv=(Get-Item '%TMPOUT%\WallAndLock.exe').VersionInfo.FileVersion; if($ov -ne $nv){$v=($ov -split '\.')[0..2] -join '.'; $d='%OUTDIR%\Previous'; New-Item -ItemType Directory -Force $d | Out-Null; $t=Join-Path $d ('WallAndLockSetup-'+$v+'.exe'); if(-not(Test-Path $t)){Copy-Item $o $t; 'Kept the previous setup '+$v+' in Previous'}; Get-ChildItem $d -Filter 'WallAndLockSetup-*.exe' | Where-Object { $_.Name -ne (Split-Path $t -Leaf) } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force; 'Removed the older setup '+$_.Name }}}"

"%CSC%" %OPTS% /win32manifest:src\Setup\setup.manifest "/r:%FW%\System.Web.Extensions.dll" %TEXTS% "/resource:%TMPOUT%\WallAndLock.exe,WallAndLock.exe" "/out:%OUTDIR%\WallAndLockSetup.exe" src\Shared\*.cs src\Setup\*.cs
if errorlevel 1 (echo BUILD FAILED: WallAndLockSetup.exe& exit /b 1)
del "%TMPOUT%\WallAndLock.exe"
echo Built WallAndLockSetup.exe in %OUTDIR%
