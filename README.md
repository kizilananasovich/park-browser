# Парк — тихий браузер для СНГ

[![Release](https://img.shields.io/github/v/release/kizilananasovich/park-browser?include_prereleases&label=release&color=5B8C5A)](https://github.com/kizilananasovich/park-browser/releases) [![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

**Версия: Альфа 0.0.1**

Парк — браузер с «парковым» дизайном: спокойный, без шума, с акцентом на страны СНГ (RU/KZ/UZ/BY/UA/AZ/AM/GE/MD/KG/TJ). Две отдельные версии в одном репозитории, один дизайн и один набор возможностей.

| Версия | Папка | Готовый файл | Стек |
|---|---|---|---|
| Windows (ПК) | `ParkBrowser-Windows/` | `ParkBrowser.exe` (self-contained, один файл) + `ui.html` рядом | C# / .NET 10 + WebView2: HTML-хром (`ui.html`), по одному WebView2 на вкладку |
| Android (телефон) | `ParkBrowser-Android/` | `ParkBrowser.apk` (debug-подпись) | Java + системный Android WebView |

## Что умеет

- **Вкладки и навигация:** назад/вперёд/обновить/домой (иконка карты), адрес или запрос, поиск Яндекс/Google/Bing/DuckDuckGo, страна RU/KZ/UZ/BY/UA/AZ/AM/GE/MD/KG/TJ. Горячие клавиши: `Ctrl+T`, `Ctrl+W`, `Ctrl+L`, `F6`, `F5`.
- **Стартовая страница «Новая тропа»:** частые тропы (по истории), закладки, недавние страницы, карточки возможностей. Поиска на домашней нет - он уже в адресной строке, которая получает фокус при открытии.
- **Медиа-статус в статус-баре:** когда играет музыка/видео на другой вкладке - капсула источника в его цветах (YouTube, SoundCloud, Spotify, RuTube и др.), название и кнопки prev/pause/next. На вкладке самого источника не показывается.
- **Счётчик cookies слева:** `🍪N` появляется с анимацией, как только сайт отдаёт cookies текущего сайта, и «прыгает» при каждом новом.
- **Антиреклама и антитрекеры на уровне запросов** (Windows: `WebResourceRequested`; Android: `shouldInterceptRequest`). Банки и госпорталы в allowlist и не режутся.
- **Свои фильтры** по домену, строка на строку.
- **VirusTotal** (опционально, свой ключ): зелёный/жёлтый/красный щит на вкладке, сайт не блокируется.
- **Машина времени** (`park://timemachine`): ежедневные снимки истории/закладок/загрузок/настроек и откат к состоянию дня.
- **Закладки и история локально:** Windows — `%LOCALAPPDATA%\ParkBrowser\*.json`, Android — SharedPreferences.
- **Тёмная тема** следует за системой («хвоя»), масштаб шрифта, диалоги и тосты в фирменном стиле вместо хромовских.
- **Перевод по запросу** (RU↔KZ/UZ/UK/EN): безопасный режим, офлайн-ONNX-паки подключаются модулем позже.

## Дизайн «Парк»

Mist `#EAF0E2`, Paper `#F7F9F1`, Pine `#23402E`, Moss `#5B8C5A`, Leaf `#7FB069`, Sand `#D9C7A5`. Логотип — тёмно-зелёный квадрат со светлой «П»; в заголовках «П» заменяет первую букву в «Парк» (`[лого]арк`). Внизу стартовой — холмы и тропинка (SVG, без картинок).

## Сборка

### Билдер (обе версии, релизные артефакты)

```bash
./build.sh            # Windows + Android -> release/v0.0.1-alpha/
./build.sh windows    # только Windows
./build.sh android    # только Android
```

Или на Windows PowerShell:

```powershell
./build.ps1           # обе версии
./build.ps1 -Target windows
./build.ps1 -Target android
```

Билдер собирает self-contained `ParkBrowser.exe` (+ `ui.html`, `ParkBrowser.ico`) и `ParkBrowser.apk`, кладёт их в `release/v0.0.1-alpha/` и печатает SHA-256.

### Windows вручную

Требуется .NET 10 SDK и WebView2 Runtime (в Windows 11 предустановлен).

```powershell
dotnet publish ParkBrowser-Windows/src/ParkBrowserWin.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ParkBrowser-Windows/dist-final
# dist-final/ParkBrowser.exe + src/ui.html рядом
```

### Android вручную

Требуется JDK 17+, Android SDK build-tools 35 и platform android-34.

```bash
export JAVA_HOME="/c/Program Files/Java/jdk-22"   # любой JDK 17+
export PATH="$JAVA_HOME/bin:$PATH"
./build-android.sh        # -> ParkBrowser-Android/ParkBrowser.apk
```

Подпись пока debug. Для публичной публикации нужен свой release-ключ.

## Релиз Альфа 0.0.1

Первый публичный снимок: Windows + Android, вкладки, медиа-статус, счётчик cookies, блокировщик, Машина времени, VT-щит. Это альфа - возможны шероховатости в оконном хроме и на редких SPA. Android подписан debug-ключом, для установки может потребоваться разрешение на установку из неизвестных источников.

Скачать: [Releases](https://github.com/kizilananasovich/park-browser/releases/tag/v0.0.1-alpha)

## Дальше по роадмапу

1. Офлайн-ONNX паки перевода RU↔KZ/UZ/UK/EN по запросу.
2. Синхронизация закладок/истории и Rust-ядро фильтров.
3. Черновики форм госуслуг, докачка загрузок, PDF-подтверждения.
4. Passkeys и антифишинг на языке пользователя.
5. Desktop: переход с WebView2 на собственный Chromium/CEF, когда понадобится контроль над движком.

## Данные и приватность

История, закладки, фильтры, настройки и снимки Машины времени хранятся только на вашем устройстве. VirusTotal проверяет URL только если вы сами включили её и вставили ключ.

## Лицензия

MIT — см. [LICENSE](LICENSE).
