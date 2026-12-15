@echo off
rem tela-Studio single exe build (ASCII only: cmd.exe reads .cmd in GBK)
rem usage: build.cmd [outname]   default tela-Studio.exe
setlocal
set OUT=tela-Studio.exe
if not "%~1"=="" set OUT=%~1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe not found - install .NET Framework 4.x
  exit /b 1
)

"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /warn:4 ^
  /out:%OUT% ^
  /win32icon:icon.ico ^
  /resource:qr_group.png,qr_group.png ^
  /resource:qr_comfy.png,qr_comfy.png ^
  /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Management.dll ^
  H3Tela.cs ServeHost.cs MainForm.cs StudioShell.cs StudioLook.cs StudioLayout.cs ModelDownloadForm.cs EnvCheck.cs EnvForm.cs MaskDialog.cs RefModDialog.cs SelfTest.cs LoraDialog.cs PlatoKey.cs PlatoKeyForm.cs Program.cs StudioSettings.cs StudioPersist.cs

if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK: %OUT%
endlocal
