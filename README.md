# Kadraki — art on your desktop

*Kadraki* (καδράκι) is Greek for "little framed picture". It is a small Windows tray app that changes your desktop wallpaper to a painting at an interval you choose.

- Sources: The Metropolitan Museum of Art, the Cleveland Museum of Art, the Rijksmuseum, famous works via Wikipedia, and Greek painters via Wikimedia Commons
- Periods from the Renaissance to early modern and abstract art
- The whole painting is shown, never cropped
- Menu in English or Greek (**Language / Γλώσσα**)

- Thousands of works; each source is picked in proportion to the size of its collection

## Install (Windows 10/11)

1. Download the zip from [Releases](https://github.com/apoplous/art-wallpaper/releases/latest) and extract all of it.
2. Double-click `install.bat`. No administrator rights needed. The app is compiled on your computer from `src`.
3. Right-click the tray icon for settings. Double-click it for the next artwork.

To remove it, right-click the tray icon and choose **Uninstall…**, or run `uninstall.bat`. To upgrade, run `install.bat` from the new version. Upgrading from **Art Wallpaper** (the former name) keeps your settings.

## Privacy

- No telemetry, accounts or cookies. It does not read your personal files.
- It connects only to the hosts listed in `AllowedHosts` in `src/Core.cs`.
- Those servers see your IP address and what was requested, as with any visit.
- Settings, history, cached images and the error log stay in `%LOCALAPPDATA%\Kadraki`.

## Ελληνικά

Το **Kadraki** είναι ένα μικρό πρόγραμμα για Windows που αλλάζει την ταπετσαρία με πίνακες ζωγραφικής. Εγκατάσταση με διπλό κλικ στο `install.bat`, απεγκατάσταση με το `uninstall.bat`. Για ελληνικό μενού: **Language / Γλώσσα → Ελληνικά**.
