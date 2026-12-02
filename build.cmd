@echo off
setlocal
rem Builds ClipLine.exe with the C# compiler that ships inside Windows itself.
rem Nothing to install: no .NET SDK, no NuGet, no Visual Studio. The result is a
rem single lightweight exe that runs on Windows 10 and 11 out of the box.

set ROOT=%~dp0
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319

if not exist "%FW%\csc.exe" (
  echo Could not find the .NET Framework compiler in %FW%.
  echo ClipLine needs .NET Framework 4.8, which every Windows 10 and 11 already has.
  exit /b 1
)

if not exist "%ROOT%build" mkdir "%ROOT%build"

cd /d "%ROOT%src\ClipLine"

"%FW%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /debug- ^
  /out:"%ROOT%build\ClipLine.exe" ^
  /win32icon:app.ico ^
  /win32manifest:app.manifest ^
  /r:"%FW%\System.dll" ^
  /r:"%FW%\System.Core.dll" ^
  /r:"%FW%\System.Drawing.dll" ^
  /r:"%FW%\System.Windows.Forms.dll" ^
  /r:"%FW%\System.Xaml.dll" ^
  /r:"%FW%\WPF\PresentationFramework.dll" ^
  /r:"%FW%\WPF\PresentationCore.dll" ^
  /r:"%FW%\WPF\WindowsBase.dll" ^
  App.cs AssemblyInfo.cs CardView.cs FirstRun.cs Chime.cs ClipboardWatcher.cs Json.cs Layout.cs LineItem.cs ^
  LineStore.cs LineWindow.cs Loc.cs Native.cs NoteEditor.cs RopeView.cs ^
  ScreenshotWatcher.cs Settings.cs Startup.cs Theme.cs

if errorlevel 1 (
  echo.
  echo Build failed.
  exit /b 1
)

echo.
echo Built %ROOT%build\ClipLine.exe
endlocal
