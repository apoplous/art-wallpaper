@echo off
chcp 65001 >nul
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework 4 was not found. & pause & exit /b 1)
set "DEST=%LOCALAPPDATA%\Kadraki"
set "RUN=HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
if not exist "%DEST%" mkdir "%DEST%"

rem Build first: if this fails, the installed version keeps running.
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:"%~dp0src\kadraki.ico" /resource:"%~dp0src\kadraki.ico",kadraki.ico /out:"%DEST%\Kadraki.new.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Xml.dll "%~dp0src\Core.cs" "%~dp0src\Data.cs" "%~dp0src\App.cs"
if errorlevel 1 (echo Installation failed. See the messages above. & pause & exit /b 1)

rem Start with Windows: on for a first installation, otherwise as the user left it.
set "AUTO=1"
if exist "%DEST%\Kadraki.exe" (
  reg query "%RUN%" /v Kadraki >nul 2>&1
  if errorlevel 1 set "AUTO=0"
)

taskkill /im Kadraki.exe /f >nul 2>&1
taskkill /im ArtWallpaper.exe /f >nul 2>&1
ping 127.0.0.1 -n 3 >nul
move /y "%DEST%\Kadraki.new.exe" "%DEST%\Kadraki.exe" >nul
if errorlevel 1 (echo The old version is still open. Exit it from its menu and try again. & pause & exit /b 1)
if "%AUTO%"=="1" reg add "%RUN%" /v Kadraki /t REG_SZ /d "\"%DEST%\Kadraki.exe\"" /f >nul
start "" "%DEST%\Kadraki.exe"
echo Done. Kadraki is running: look for the picture-frame icon next to the clock.
pause
