# Kadraki — art on your desktop

*Kadraki* (καδράκι) is Greek for "little framed picture". It fills a screen with a painting and changes it at an interval you choose.

- **In a browser, on a TV or computer**: [apoplous.tech/kadraki](https://apoplous.tech/kadraki/).
- **As your Windows wallpaper**: Kadraki for Windows, in this repository. It also draws directly from three museums.

## The Windows app

- Sources: The Metropolitan Museum of Art, the Cleveland Museum of Art, the Rijksmuseum, works with an article on Wikipedia, more than 1,000 other paintings and Greek painters via Wikimedia Commons
- Periods from the Renaissance to early modern and abstract art
- The whole painting is shown, never cropped
- Show all works, only the famous ones, or only Greek painters
- **Only works suitable for everyone**: for an office or a shared computer; leaves out nudity and violence
- **My wall**: keep the paintings you like and show only those
- **The story**: a few lines about the painting from Wikipedia, in English or Greek
- Optionally dimmer in the evening; a separate picture for the shape of each screen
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

## Licence

The code is public. You may read, use, change and share it for any noncommercial purpose, under the [PolyForm Noncommercial License](LICENSE). Businesses may also [run it for free](LICENSE-BUSINESS-USE.md) in their offices and on screens for their customers; selling it is not allowed. The paintings are in the public domain; Wikipedia texts are CC BY-SA.

## Ελληνικά

Το **Kadraki** είναι ένα μικρό πρόγραμμα για Windows που αλλάζει την ταπετσαρία με πίνακες ζωγραφικής. Εγκατάσταση με διπλό κλικ στο `install.bat`, απεγκατάσταση με το `uninstall.bat`. Για ελληνικό μενού: **Language / Γλώσσα → Ελληνικά**.
