@echo off
chcp 65001 >nul
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo .NET Framework 4 was not found. & pause & exit /b 1)
set "DEST=%LOCALAPPDATA%\Kadraki"
if not exist "%DEST%" mkdir "%DEST%"
taskkill /im Kadraki.exe /f >nul 2>&1
taskkill /im ArtWallpaper.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:"%DEST%\Kadraki.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Xml.dll "%~dp0src\Core.cs" "%~dp0src\Data.cs" "%~dp0src\App.cs"
if errorlevel 1 (echo Installation failed. See the messages above. & pause & exit /b 1)
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Kadraki /t REG_SZ /d "\"%DEST%\Kadraki.exe\"" /f >nul
start "" "%DEST%\Kadraki.exe"
echo Done. Kadraki is running: look for the picture-frame icon next to the clock.
pause
