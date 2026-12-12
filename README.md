# Kara Launcher

Лончер для [VODKA](https://github.com/skuza-oss/vodka) — ПК-порта на основе [Larp](https://github.com/larpcity/larp). Всё в одном окне: лончер скачивает официальный релиз VODKA, ставит к нему всё нужное, на видеокартах NVIDIA накладывает RT-фикс (без него RTX 40 зависает), а дальше остаётся нажать «Играть».

> **Файлов игры здесь нет и не будет.** Нужен собственный дамп игры — папка, где лежит `game_scarlett_master.exe`.

![Главная](docs/home.png)

## Как начать

1. Скачай `KaraLauncher-1.0.0.zip` из [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest) и распакуй в любую папку, например `C:\Games\KaraLauncher`. Под сборку и кэш шейдеров нужно около 6 ГБ.
2. Запусти `KaraLauncher.exe`. Программа без подписи, поэтому Windows может предупредить: «Подробнее» → «Выполнить в любом случае».
3. Укажи папку с дампом игры.
4. Согласись скачать VODKA. Лончер скачает его (около 17 МБ) и рантаймы (около 200 МБ) и сверит контрольные суммы.
5. Нажми «Играть». Первый запуск 5–10 минут собирает шейдеры, дальше старт быстрый.

Настройки — на страницах «Графика», «Свет и RT», «Картинка» и «Игра». Например, вывод в 4K с DLSS «Производительность» рисует 1920×1080 и растягивает до 4K, а генерация кадров DLSS ×2 удваивает кадры на экране.

## Требования

- Windows 10 или 11, 64 бита (.NET Framework 4.7.2+ уже есть в системе).
- Видеокарта NVIDIA со свежим драйвером: VODKA работает только на NVIDIA. Проверено на RTX 4080.
- Дамп игры.

## Где что лежит

Всё остаётся в папке лончера:

| Папка или файл | Что это |
| --- | --- |
| `builds\VODKA-0.6.3\` | VODKA, его рантаймы, `cache\` (шейдеры) и `logs\` |
| `data\` | Сейвы и настройки игры |
| `Saves\Vodka-auto\` | Копия `data\` перед каждым запуском, последние 10 |
| `downloads\` | Скачанные архивы; можно удалить |
| `game-dir.txt`, `kara-launcher.txt` | Путь к игре и настройки лончера |

## RT-фикс

11 RT-шейдеров света и теней VODKA пересобраны так, что их лучи видят всю геометрию непрозрачной. Без этого обход непрозрачных кандидатов вешает видеокарты NVIDIA (`DXGI_ERROR_DEVICE_HUNG`). Цена: листва и стекло для этих лучей сплошные, поэтому RT-тени от них чуть плотнее. Исходники и команда сборки — в [`rtfix/`](rtfix/README.md); то же исправление для Larp — [larpcity/larp#3813](https://github.com/larpcity/larp/pull/3813). Оригинальные шейдеры лончер сохраняет в `bin\shader-replace-orig`.

## Сборка из исходников

```powershell
.\build.ps1            # out\KaraLauncher.exe
.\build.ps1 -Package   # и dist\KaraLauncher-<версия>.zip
```

Нужен только компилятор C# из .NET Framework 4, он есть в любой Windows 10/11.

---

## English

Kara Launcher is a one-window launcher for [VODKA](https://github.com/skuza-oss/vodka), a PC port based on [Larp](https://github.com/larpcity/larp). It downloads VODKA's official release and checks its SHA-256, installs the runtimes with VODKA's own script, applies an RT fix on NVIDIA cards (without it RTX 40 cards hang), and starts the game. The interface is in Russian for now.

**No game files are included.** You need your own dump of the game: the folder with `game_scarlett_master.exe`.

1. Download `KaraLauncher-1.0.0.zip` from [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest), unpack it anywhere (about 6 GB free for the build and shader cache).
2. Run `KaraLauncher.exe` (it is unsigned: SmartScreen → More info → Run anyway).
3. Pick the folder of your game dump.
4. Agree to download VODKA (about 17 MB plus about 200 MB of runtimes).
5. Press «ИГРАТЬ» (Play). The first start builds shaders for 5–10 minutes.

Requirements: Windows 10/11 x64, an NVIDIA card with a recent driver (VODKA is NVIDIA-only; tested on an RTX 4080).

## Credits and license

- [VODKA](https://github.com/skuza-oss/vodka) by skuza-oss and [Larp](https://github.com/larpcity/larp) by larpcity, GPL-3.0. The launcher downloads their official releases and does not bundle them.
- Yellowtail font, Apache 2.0 (`assets/fonts`).
- Not affiliated with the game's developer or publisher.

Kara Launcher is licensed under the [GPL-3.0](LICENSE).