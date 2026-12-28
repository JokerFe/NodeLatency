@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FX%\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.8 x64 compiler not found.
  goto fail
)
if not exist build mkdir build
if not exist build goto fail
set "FLAGS=/nologo /codepage:65001 /platform:x64 /optimize+ /warn:4"
set "REFS=/r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xaml.dll"
set "WPF=/r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll"
set "SRC=NodeLatency.cs Probe.cs TaskbarReadout.cs"

"%CSC%" %FLAGS% /target:exe /r:System.Drawing.dll /out:build\MakeIcon.exe MakeIcon.cs || goto fail
pushd build || goto fail
MakeIcon.exe
if errorlevel 1 (
  popd
  goto fail
)
popd
"%CSC%" %FLAGS% %REFS% /lib:"%FX%\WPF" %WPF% /target:winexe /win32icon:build\NodeLatency.ico /out:build\NodeLatency.exe %SRC% || goto fail
echo Built build\NodeLatency.exe
if "%~1"=="" goto done
set "NODELATENCY_TEST_LIVE=0"
set "RENDER_PREVIEW=no"
if /I "%~1"=="test" goto tests
if /I "%~1"=="test-live" (
  set "NODELATENCY_TEST_LIVE=1"
  goto tests
)
if /I "%~1"=="preview" (
  set "RENDER_PREVIEW=yes"
  goto tests
)
echo Usage: build.cmd [test^|test-live^|preview]
goto fail

:tests
"%CSC%" %FLAGS% %REFS% /lib:"%FX%\WPF" %WPF% /target:exe /main:NodeLatency.SmokeTests /out:build\Tests.exe %SRC% SmokeTests.cs ProbeTests.cs || goto fail
pushd build || goto fail
Tests.exe
if errorlevel 1 (
  popd
  goto fail
)
popd
:done
popd
exit /b 0

:fail
popd
exit /b 1
