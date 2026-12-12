# Kara Launcher

Лончер для [VODKA](https://github.com/skuza-oss/vodka) и [Bandaid](https://github.com/dasidk/bandaid) — ПК-портов на основе [Larp](https://github.com/larpcity/larp). Всё в одном окне: лончер скачивает официальный релиз нужной сборки, ставит к нему всё необходимое, на видеокартах NVIDIA накладывает RT-фикс (без него RTX 40 зависает), а дальше остаётся нажать «Играть».

> **Файлов игры здесь нет и не будет.** Нужен собственный дамп игры — папка, где лежит `game_scarlett_master.exe`.

![Главная](docs/home.png)

## Как начать

1. Скачай `KaraLauncher-1.2.3.zip` из [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest) и распакуй в любую папку, например `C:\Games\KaraLauncher`. Под сборку и кэш шейдеров нужно около 6 ГБ на каждую сборку.
2. Запусти `KaraLauncher.exe`. Программа без подписи, поэтому Windows может предупредить: «Подробнее» → «Выполнить в любом случае».
3. Укажи `game_scarlett_master.exe` в папке дампа игры.
4. Согласись скачать VODKA (около 17 МБ и ещё около 200 МБ рантаймов). Bandaid (около 150 МБ) ставится кнопкой на странице «Сборка». Можно поставить обе и переключаться между ними на главной.
5. Нажми «Играть». Первый запуск 15–20 минут собирает шейдеры: игра в это время стоит в меню и грузит процессор (замер на 20-поточном процессоре: Bandaid около 14 минут, VODKA около 20). Дальше до мира меньше минуты.

## Какую сборку выбрать

| | VODKA | Bandaid |
| --- | --- | --- |
| Что это | Форк Larp от skuza: плавность, стабильная видеопамять, DLSS Frame Generation через Streamline | Форк Larp от dasidk: много работы снято с процессора, больше FPS в городе |
| Видеокарты | Только NVIDIA RTX | Проверено на NVIDIA RTX |
| Рантаймы | D3D12, DLSS, Streamline, FSR, SDL3 — скриптом VODKA | Уже в архиве Bandaid |

Обе сборки с RT-фиксом проверены на RTX 4080.

## Управление

Страница «Управление» в лончере:

- **Ввод:** клавиатура и мышь (геймпад при этом тоже работает) или только геймпад.
- **Мышь:** чувствительность, инверсия по вертикали, езда с клавиатуры (W / S за рулём — газ и тормоз).
- **Клавиши выбранной сборки:** клик по клавише, потом нажми новую клавишу или кнопку мыши (Delete тоже можно назначить). Кнопка «Без клавиши» в этом окне убирает клавишу, кнопка «Сбросить клавиши» возвращает раскладку по умолчанию. В Bandaid у некоторых действий есть второе имя в `controls.ini` (например, `pause` у паузы): страница показывает клавиши обоих, а новая клавиша заменяет обе строки.

Лончер пишет всё это в файл раскладки самой сборки: `bindings.ini` у VODKA и `controls.ini` у Bandaid, оба лежат в папке сборки. Их можно открыть кнопкой «Открыть файл раскладки» и править вручную. В игре то же самое меняется на лету: F10 → Controls, и лончер потом показывает то, что записано в файле.

## Обновления

- **Лончер** при запуске сам проверяет, нет ли новой версии на GitHub. Если есть, на главной появляется кнопка «Обновить лончер до …»: она скачивает релиз, сверяет SHA-256, ставит новый `KaraLauncher.exe` и перезапускает лончер. Предыдущий exe лежит рядом как `KaraLauncher.old.exe` до следующего запуска.
- **Сборки.** Если новая версия лончера ставит более новую VODKA или Bandaid, он предложит обновить сборку. Кэш шейдеров, логи и раскладка клавиш переедут в новую версию, сейвы и так общие. Старая папка удаляется только после того, как всё перенеслось.
- С 1.1.x на 1.2.0 `KaraLauncher.exe` нужно один раз заменить вручную: самообновление появилось в 1.2.0.

## Требования

- Windows 10 или 11, 64 бита; процессор с AVX2.
- NVIDIA GeForce RTX 20-й серии и новее со свежим драйвером: нужны аппаратный RT (DXR) и Shader Model 6.6.
- **Видеопамять: 16 ГБ не обязательно.** На страницу «Графика» добавлен «Профиль консоли»:
  - **Xbox Series X** — для карт на 10 ГБ и больше;
  - **Xbox Series S** — для карт на 6–8 ГБ. Автор VODKA мерил на RTX 3070 8 ГБ с этим профилем в 1080p и DLSS «Качество»: пик видеопамяти 6–7,5 ГБ, около 33 кадров в секунду.

  При первом запуске лончер сам выбирает Series S, если у видеокарты меньше 10 ГБ.
- На RTX 20/30 своей генерации кадров DLSS нет: для VODKA лончер подключает MFG-Unlocker, как это делает сам VODKA.
- Дамп игры.

## Где что лежит

Всё остаётся в папке лончера:

| Папка или файл | Что это |
| --- | --- |
| `builds\VODKA-0.6.3\`, `builds\Bandaid-1.0.7\` | Сборки, их `cache\` (шейдеры), `logs\` и раскладка клавиш (`bindings.ini`, `controls.ini`) |
| `data\` | Сейвы и настройки игры, общие для всех сборок |
| `Saves\Vodka-auto\`, `Saves\Bandaid-auto\` | Копия `data\` перед каждым запуском, последние 10 |
| `downloads\` | Скачанные архивы; можно удалить |
| `game-dir.txt`, `kara-launcher.txt` | Путь к игре и настройки лончера |
| `KaraLauncher.old.exe` | Предыдущая версия лончера после самообновления; удаляется при следующем запуске |

## RT-фикс

11 RT-шейдеров света и теней пересобраны так, что их лучи видят всю геометрию непрозрачной. Без этого обход непрозрачных кандидатов вешает видеокарты NVIDIA (`DXGI_ERROR_DEVICE_HUNG`). Цена: листва и стекло для этих лучей сплошные, поэтому RT-тени от них чуть плотнее. Исходники и команда сборки для обеих сборок — в [`rtfix/`](rtfix/README.md); то же исправление для Larp — [larpcity/larp#3813](https://github.com/larpcity/larp/pull/3813). Оригинальные шейдеры лончер сохраняет в `bin\shader-replace-orig`.

## Сборка из исходников

```powershell
.\build.ps1            # out\KaraLauncher.exe
.\build.ps1 -Package   # и dist\KaraLauncher-<версия>.zip
```

Нужен только компилятор C# из .NET Framework 4, он есть в любой Windows 10/11.

---

## English

Kara Launcher is a one-window launcher for [VODKA](https://github.com/skuza-oss/vodka) and [Bandaid](https://github.com/dasidk/bandaid), PC ports based on [Larp](https://github.com/larpcity/larp). It downloads the official release of the build you pick and checks its SHA-256, installs what it needs (VODKA's runtimes through VODKA's own script; Bandaid ships its own), applies an RT fix on NVIDIA cards (without it RTX 40 cards hang), and starts the game. The interface is in Russian for now.

**No game files are included.** You need your own dump of the game: the folder with `game_scarlett_master.exe`.

1. Download `KaraLauncher-1.2.3.zip` from [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest) and unpack it anywhere (about 6 GB free per build for it and its shader cache).
2. Run `KaraLauncher.exe` (it is unsigned: SmartScreen → More info → Run anyway).
3. Pick `game_scarlett_master.exe` in your game dump.
4. Agree to download VODKA; Bandaid installs from the «Сборка» (Build) page. You can have both and switch on the home page.
5. Press «ИГРАТЬ» (Play). The first start builds shaders for 15–20 minutes while the game waits at its menu (Bandaid about 14, VODKA about 20 minutes on a 20-thread CPU); later starts reach the world in under a minute.

The «Управление» (Controls) page sets keyboard and mouse or controller only, mouse sensitivity, invert Y, keyboard driving, and rebinds the selected build's keys (click a key, press the new one); it writes VODKA's `bindings.ini` or Bandaid's `controls.ini` in the build's folder. In game the same is live under F10 → Controls.

Updates: the launcher checks GitHub on start and, when there is a newer release, shows an «Обновить лончер» (Update launcher) button that downloads it, checks its SHA-256, replaces `KaraLauncher.exe` and restarts. When a new launcher pins a newer VODKA or Bandaid, it offers to update the build and carries the shader cache, logs and key bindings over. Going from 1.1.x to 1.2.0 needs the exe replaced by hand once.

Requirements: Windows 10/11 x64, an AVX2 CPU, an NVIDIA RTX 20-series or newer card with a recent driver. 16 GB of VRAM is not required: the «Профиль консоли» (console profile) setting picks Xbox Series X for 10 GB and more or Xbox Series S for 6–8 GB cards (VODKA's author measured 6–7.5 GB peak on an RTX 3070 8 GB at 1080p); the first run picks Series S by itself on cards under 10 GB.

## Credits and license

- [VODKA](https://github.com/skuza-oss/vodka) by skuza-oss, [Bandaid](https://github.com/dasidk/bandaid) by dasidk and [Larp](https://github.com/larpcity/larp) by larpcity, GPL-3.0. The launcher downloads their official releases and does not bundle them.
- Yellowtail font, Apache 2.0 (`assets/fonts`).
- Not affiliated with the game's developer or publisher.

Kara Launcher is licensed under the [GPL-3.0](LICENSE).