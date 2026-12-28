@echo off
chcp 65001 >nul
taskkill /im Kadraki.exe /f >nul 2>&1
taskkill /im ArtWallpaper.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Kadraki /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v ArtWallpaper /f >nul 2>&1
if exist "%LOCALAPPDATA%\Kadraki" rmdir /s /q "%LOCALAPPDATA%\Kadraki"
if exist "%LOCALAPPDATA%\ArtWallpaper" rmdir /s /q "%LOCALAPPDATA%\ArtWallpaper"
echo Uninstalled. Pick another wallpaper in Windows Settings.
echo Artworks you saved to Pictures were not touched.
pause
