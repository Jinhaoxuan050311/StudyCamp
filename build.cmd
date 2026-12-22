@echo off
setlocal
cd /d "%~dp0"
set "COMPILER=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%COMPILER%" set "COMPILER=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%COMPILER%" (
  echo .NET Framework 4.8 is required.
  exit /b 1
)
if not exist bin mkdir bin
set "COMMON=/nologo /utf8output /codepage:65001 /optimize+ /r:System.Web.Extensions.dll src\Store.cs src\Progress.cs"
set "UI=/r:System.Drawing.dll /r:System.Windows.Forms.dll src\StudyNote.cs src\Artwork.cs src\LocalDashboard.cs"
set "WEB=/resource:web\index.html,StudyCamp.index.html /resource:web\style.css,StudyCamp.style.css /resource:web\app.js,StudyCamp.app.js"
"%COMPILER%" /target:winexe /out:bin\StudyCamp.exe %WEB% %COMMON% %UI%
if errorlevel 1 exit /b 1
"%COMPILER%" /target:exe /out:bin\StudyCli.exe %COMMON% src\StudyCli.cs
if errorlevel 1 exit /b 1
echo Ready: bin\StudyCamp.exe and bin\StudyCli.exe
if /i not "%~1"=="test" exit /b 0
if not exist .build mkdir .build
"%COMPILER%" /main:StoreTests /out:.build\StoreTests.exe %COMMON% tests\StoreTests.cs
if errorlevel 1 exit /b 1
.build\StoreTests.exe
if errorlevel 1 exit /b 1
"%COMPILER%" /main:AppTests /out:.build\AppTests.exe %WEB% %COMMON% %UI% tests\AppTests.cs
if errorlevel 1 exit /b 1
.build\AppTests.exe
if errorlevel 1 exit /b 1
echo All tests passed.
