# Kara Launcher

> **Проект больше не развивается.** Используйте официальный лончер [VODKA](https://github.com/skuza-oss/vodka). Репозиторий оставлен только для чтения: релизы и RT-фиксы по-прежнему можно скачать.

Лончер для [VODKA](https://github.com/skuza-oss/vodka), [Bandaid](https://github.com/dasidk/bandaid) и [Larp](https://github.com/larpcity/larp). Всё в одном окне: выбираешь порт и его версию, лончер сам скачивает официальный релиз, ставит к нему всё необходимое, на видеокартах NVIDIA накладывает RT-фикс (без него RTX 40 зависает), а дальше остаётся нажать «Играть».

> **Файлов игры здесь нет и не будет.** Нужен собственный дамп игры — папка, где лежит `game_scarlett_master.exe`.

![Главная](docs/home.png)

## Как начать

1. Скачай из [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest) одно из двух:
   - **`KaraLauncher-<версия>.msi`** — установщик. Права администратора не нужны: по умолчанию ставит в `%LocalAppData%\Programs\Kara Launcher`, папку можно выбрать. Создаёт ярлыки в «Пуске» и на рабочем столе, удаляется через «Параметры → Приложения».
   - **`KaraLauncher.exe`** — то же без установки. Положи его в отдельную папку, например `D:\Games\Kara Launcher`: всё своё лончер хранит рядом с собой. Если запустить его прямо из «Загрузок» или с рабочего стола, он сам предложит переехать.

   Под каждую сборку с кэшем шейдеров нужно около 6 ГБ (у VODKA 0.7 до 12 ГБ), поэтому выбирай диск с местом.
2. Запусти лончер. Программа без подписи, поэтому Windows может предупредить: «Подробнее» → «Выполнить в любом случае».
3. Укажи `game_scarlett_master.exe` в папке дампа игры.
4. В окне «Что поставить?» выбери порт и его версию: по умолчанию предложена свежая VODKA (около 220 МБ вместе с рантаймами). Другие порты и версии можно добавить потом на странице «Сборка», поставить несколько и переключаться между ними на главной.
5. Нажми «Играть». Первый запуск собирает шейдеры: игра в это время стоит в меню и грузит процессор (на 20-поточном процессоре — от 15 до 20 минут). Дальше до мира меньше минуты.

## Порт и версия

На странице «Сборка» выбери порт (VODKA, Bandaid, Larp) и версию: список стабильных релизов лончер берёт прямо с GitHub. По кнопке «Установить» он:

- скачивает официальный архив и сверяет его SHA-256 с опубликованным на GitHub;
- ставит рантаймы (у VODKA — её же скриптом `get-runtimes.ps1`, у Bandaid и Larp они уже в архиве);
- на NVIDIA накладывает RT-фикс (см. ниже);
- переносит раскладку клавиш и кэш шейдеров из прошлой версии того же порта (кэш копируется, прошлая версия остаётся рабочей).

Каждая версия встаёт в свою папку (`builds\Vodka-0.7.0`, `builds\Bandaid-1.0.7` …), прошлые остаются в списке на главной. Когда выходит новая версия установленного порта, у пункта «Сборка» появляется точка, а в строке состояния — подсказка. Список версий лончер обновляет при запуске и потом раз в 3 часа (в нём 12 последних стабильных релизов); без связи с GitHub он сам повторяет попытку.

| | VODKA | Bandaid | Larp |
| --- | --- | --- | --- |
| Что это | Форк Larp от skuza: плавность, стабильная видеопамять, DLSS Frame Generation через Streamline | Форк Larp от dasidk: много работы снято с процессора, больше FPS в городе | Исходный порт |
| RT-фикс Kara | Готов для 0.6.3 и 0.7.0, проверен в игре на RTX 4080 | Готов для 1.0.7, проверен в игре | Собирается лончером, если есть `dxc.exe` из Windows SDK; в игре не проверялся |

Фиксы для новых версий портов лончер берёт из своего репозитория ([`rtfix/lib`](rtfix/lib/index.tsv)): они появляются там вскоре после релиза порта, и лончер сверяет их SHA-256 по `index.tsv`. Если готового фикса ещё нет, лончер собирает его сам, когда на ПК есть Windows SDK. Если собрать нечем, сборка ставится без фикса и на NVIDIA играет со «Светом неба» (так RTX 40 не виснет), а когда фикс появится в репозитории, лончер наложит его сам: переустанавливать сборку не нужно.

## Управление

Страница «Управление» в лончере:

- **Ввод:** клавиатура и мышь (геймпад при этом тоже работает) или только геймпад.
- **Мышь:** чувствительность, инверсия по вертикали, езда с клавиатуры (W / S за рулём — газ и тормоз).
- **Клавиши выбранной сборки:** клик по клавише, потом нажми новую клавишу или кнопку мыши (Delete тоже можно назначить). Кнопка «Без клавиши» в этом окне убирает клавишу, кнопка «Сбросить клавиши» возвращает раскладку по умолчанию. В Bandaid у некоторых действий есть второе имя в `controls.ini` (например, `pause` у паузы): страница показывает клавиши обоих, а новая клавиша заменяет обе строки.
- **Схема геймпада (VODKA):** раскладка VODKA рассчитана на схему «Классическая» — она стоит в игре по умолчанию в новой игре (Пауза → Настройки → Управление). На «Стандартной» у кнопок геймпада другие действия (A — прыжок, L3 — бег, B — присесть), и с раскладкой VODKA Shift в игре прыгает, а не бежит. Справа в карточке «Клавиши» выбери ту же схему, что в игре: лончер подпишет кнопки по ней и переставит клавиши так, что Shift — бег, пробел — прыжок, Ctrl — присесть. Прежний файл остаётся как `bindings.ini.bak`, остальные клавиши не меняются. Какая схема у файла сейчас, лончер видит по нему самому.

Лончер пишет всё это в файл раскладки самой сборки: `bindings.ini` у VODKA и `controls.ini` у Bandaid, оба лежат в папке сборки. Их можно открыть кнопкой «Открыть файл раскладки» и править вручную. В игре то же самое меняется на лету: F10 → Controls, и лончер потом показывает то, что записано в файле.

## DLSS 5 (RTX 50; RTX 20–40 — с изменённой моделью)

На странице «Графика» есть «DLSS 5 · нейрорендеринг». Это неофициальная возможность: сами порты DLSS 5 не умеют, и NVIDIA для них это не поддерживает.

- **Что нужно:** включённый DLSS (не «Выкл»). Официально DLSS 5 работает на RTX 50 с драйвером NVIDIA 616.56 или новее и оригинальной моделью NVIDIA.
- **RTX 20–40:** оригинальная модель NVIDIA на них не запускается (поддержку RTX 40 NVIDIA обещает позже, без даты), DLSS 5 там работает только с изменённой моделью — это неофициально. Лончер сам узнаёт видеокарту и пишет в карточке, какая модель ей нужна, а оригинальную на RTX 20–40 импортирует только после предупреждения. FPS на RTX 40 падает сильнее, начни с «Вкл · быстрее».
- **Модели NVIDIA (`nvngx_dlssnr.dll`) в лончере нет.** Это файл NVIDIA, лончер его не скачивает и не раздаёт. Найди его сам и нажми «Импорт DLL». Если модель уже скачал RHI (`%LOCALAPPDATA%\RHI\DLSS-NR`), карточка скажет об этом, а «Импорт DLL» сразу откроет её. Лончер проверит, что это 64-битная DLL модели, и покажет, подписана ли она NVIDIA. DLL без подписи NVIDIA кто-то изменил (так делают для RTX 20–40): лончер предупредит, а решать тебе.
- **Как это работает:** при «Вкл» лончер скачивает [OptiScaler «DLSS 5 Optimised»](https://github.com/Skynizz/optiscaler-dlss5) 1.3.0 (GPL-3.0, SHA-256 сверяется) и перед запуском кладёт рядом с exe сборки четыре файла: OptiScaler как `winmm.dll` (для Larp — `dxgi.dll`), `nvngx.dll_dlssnr.dll`, модель и `OptiScaler.ini`. При «Выкл» он убирает ровно эти файлы, а `OptiScaler.ini` с твоими настройками ждёт следующего раза как `OptiScaler.ini.kara-off`. Чужие файлы (например, `winmm.dll` от другого мода) лончер не трогает: тогда DLSS 5 просто не включится, и лончер скажет почему. Если убрать свои файлы не вышло (их держит другая программа), лончер не запускает игру и тоже говорит почему.
- **Режимы:** «качество» — модель работает до апскейла DLSS каждый кадр; «быстрее» — то же через кадр.
- **В игре:** Insert — меню OptiScaler, вкладка DLSS 5; F6 — сравнить с DLSS 5 и без. DLSS 5 заметно снижает FPS.
- **Что проверено:** на RTX 4080 с подставной моделью — в VODKA 0.7.0 и Larp 1.3.0 в игре, в Larp 1.3.1 до титульного экрана. OptiScaler загружается, DLSS и генерация кадров DLSS работают как раньше, меню по Insert открывается, а модель, которая не запустилась, OptiScaler просто пропускает — без вылета и зависаний. Bandaid в игре не проверяли.
- **Сам DLSS 5 на RTX 50 мы не проверяли**, такой карты у нас нет. Если что-то не так, выключи DLSS 5 и пришли в issue `OptiScaler.log` из папки `bin` сборки.

## Обновления

- **Лончер** сам проверяет GitHub при запуске и потом раз в 3 часа. Новую версию он скачивает в фоне и сверяет SHA-256, а когда она готова, справа вверху появляется кнопка «Обновить», как в Telegram. Вопроса нет: обновление ждёт, пока ты нажмёшь. После нажатия:
  - `KaraLauncher.exe` без установки меняет сам себя и открывается уже новым меньше чем за секунду;
  - поставленный из `.msi` запускает следующий `.msi` (только полоска прогресса, без вопросов) и открывается через 3–4 секунды, а в списке программ Windows оказывается новая версия.

  В обоих случаях лончер потом сам запускается снова. Сборки, сейвы и настройки остаются на месте.
- **Какая версия у тебя** — написано в заголовке окна: «Kara Launcher 1.4.0 · VODKA 0.7.0» (с 1.4.0).
- **Сборки** — на странице «Сборка», см. выше.
- Лончеры 1.2.x и 1.3.0 тоже обновляются сами, но по-старому: сначала спрашивают. Кнопка в заголовке есть начиная с 1.3.1. С 1.1.x `KaraLauncher.exe` нужно один раз заменить вручную.

## Требования

- Windows 10 или 11, 64 бита; процессор с AVX2.
- Видеокарта NVIDIA GeForce RTX 20-й серии и новее со свежим драйвером: нужны аппаратный RT (DXR) и Shader Model 6.6. Поддержку Radeon VODKA заявляет с версии 0.7.0; мы её не проверяли. На видеокартах не от NVIDIA лончер по умолчанию выключает DLSS и его генерацию кадров.
- **Видеопамять: 16 ГБ не обязательно.** На странице «Графика» есть «Профиль консоли»:
  - **Xbox Series X** — для карт на 10 ГБ и больше;
  - **Xbox Series S** — для карт на 6–8 ГБ. Автор VODKA мерил на RTX 3070 8 ГБ с этим профилем в 1080p и DLSS «Качество»: пик видеопамяти 6–7,5 ГБ, около 33 кадров в секунду.

  При первом запуске лончер сам выбирает Series S, если у видеокарты меньше 10 ГБ.
- На RTX 20/30 своей генерации кадров DLSS нет: для VODKA лончер подключает MFG-Unlocker, как это делает сам VODKA.
- Дамп игры.

## Где что лежит

Всё остаётся в папке лончера:

| Папка или файл | Что это |
| --- | --- |
| `builds\Vodka-0.7.0\`, `builds\Bandaid-1.0.7\`, `builds\Larp-v1.3.1\` … | Сборки, их `cache\` (шейдеры), `logs\`, раскладка клавиш и `BUILD.txt` (что и откуда поставлено) |
| `data\` | Сейвы и настройки игры, общие для всех сборок |
| `Saves\Vodka-auto\`, `Saves\Bandaid-auto\` | Копия `data\` перед запуском, если с прошлой копии что-то изменилось: 10 последних и по одной за каждый из 14 последних дней |
| `rtfix\` | RT-фиксы, которые лончер достал из себя или собрал, по SHA-256 исходного шейдера |
| `downloads\` | Скачанные архивы; можно удалить |
| `dlss5\` | Модель DLSS 5, которую ты импортировал, и OptiScaler для неё |
| `game-dir.txt`, `kara-launcher.txt` | Путь к игре и настройки лончера |
| `kara-crash.log` | Появляется, только если лончер споткнулся: что случилось, для отчёта об ошибке |

Удаление программы, поставленной из `.msi`, убирает только сам лончер, его ярлыки и файлы README/LICENSE. Сборки, сейвы и кэш остаются в папке: их можно удалить вручную.

## RT-фикс

11 RT-шейдеров света и теней пересобраны так, что их лучи видят всю геометрию непрозрачной. Без этого обход непрозрачных кандидатов вешает видеокарты NVIDIA (`DXGI_ERROR_DEVICE_HUNG`). Цена: листва и стекло для этих лучей сплошные, поэтому RT-тени от них чуть плотнее. Исходники и команда сборки — в [`rtfix/`](rtfix/README.md), готовые фиксы, которые лончер несёт в себе, — в [`rtfix/lib`](rtfix/lib/index.tsv). То же исправление для Larp — [larpcity/larp#3813](https://github.com/larpcity/larp/pull/3813). Оригинальные шейдеры лончер сохраняет в `bin\shader-replace-orig`.

## Сборка из исходников

```powershell
.\build.ps1            # out\KaraLauncher.exe
.\build.ps1 -Package   # и dist\<версия>\: .msi, .exe, .zip, SHA256SUMS.txt
```

Для exe нужен только компилятор C# из .NET Framework 4, он есть в любой Windows 10/11. Для `.msi` — WiX 5: `dotnet tool install --global wix --version 5.0.2`, затем `wix extension add -g WixToolset.UI.wixext/5.0.2 WixToolset.Util.wixext/5.0.2`.

---

## English

Kara Launcher is a one-window launcher for [VODKA](https://github.com/skuza-oss/vodka), [Bandaid](https://github.com/dasidk/bandaid) and [Larp](https://github.com/larpcity/larp). Pick a port and its version: it downloads the official GitHub release and checks its SHA-256, installs what it needs (VODKA's runtimes through VODKA's own script; Bandaid and Larp ship theirs), applies an RT fix on NVIDIA cards (without it RTX 40 cards hang), carries key bindings and the shader cache over from the previous version, and starts the game. The interface is in Russian for now.

**No game files are included.** You need your own dump of the game: the folder with `game_scarlett_master.exe`.

1. From [Releases](https://github.com/alexander-zolkin/kara-launcher/releases/latest) take either `KaraLauncher-<version>.msi` (installs for your user without admin rights, into `%LocalAppData%\Programs\Kara Launcher` or a folder you pick; Start menu and desktop shortcuts) or `KaraLauncher.exe` (no install: put it in a folder of its own, it keeps everything next to itself). Plan about 6 GB per build with its shader cache (up to 12 GB for VODKA 0.7).
2. Run it (it is unsigned: SmartScreen → More info → Run anyway) and pick `game_scarlett_master.exe` in your game dump.
3. In «Что поставить?» (What to install) pick a port and its version; the newest VODKA is preselected. Other ports and versions install later from the «Сборка» (Build) page; you can have several and switch on the home page.
4. Press «ИГРАТЬ» (Play). The first start builds shaders for 15–20 minutes while the game waits at its menu; later starts reach the world in under a minute.

Ready-made RT fixes ship for VODKA 0.6.3 and 0.7.0 and Bandaid 1.0.7 (checked in game on an RTX 4080); fixes for newer port versions are fetched from the repository's `rtfix/lib` and checked against its SHA-256 index, and a build installed without one gets it automatically once it is published. For other versions the launcher builds the fix itself when the Windows SDK's `dxc.exe` is there; otherwise the build installs without it and NVIDIA cards get the sky light instead of the full RT light, which does not hang. Larp's fix is built that way and has not been checked in game.

Updates: the launcher checks GitHub on start and every 3 hours, downloads a newer release in the background and checks its SHA-256; then an «Обновить» (Update) button appears in the title bar, as in Telegram. One click: the portable exe replaces itself and reopens in under a second; an `.msi` install runs the next `.msi` (progress bar only), so Windows lists the new version. Either way builds, saves and settings stay untouched. Launchers 1.2.x and 1.3.0 update by themselves too, asking first.

The «Управление» (Controls) page sets keyboard and mouse or controller only, mouse sensitivity, invert Y, keyboard driving, and rebinds the selected build's keys; it writes VODKA's `bindings.ini` or Bandaid's `controls.ini` in the build's folder. For VODKA it also takes the game's pad scheme (Classic, which VODKA's file is made for, or Standard): the button names follow it, and choosing one puts Shift on sprint, Space on jump and Ctrl on crouch.

Requirements: Windows 10/11 x64, an AVX2 CPU, an NVIDIA RTX 20-series or newer card with a recent driver (VODKA states Radeon support from 0.7.0; not checked by us). 16 GB of VRAM is not required: the «Профиль консоли» (console profile) setting picks Xbox Series X for 10 GB and more or Xbox Series S for 6–8 GB cards; the first run picks Series S by itself on cards under 10 GB.

DLSS 5 (RTX 50; RTX 20–40 only with a modified model; unofficial): the «Графика» (Graphics) page has a DLSS 5 card. NVIDIA's model `nvngx_dlssnr.dll` is neither included nor downloaded: find it yourself and press «Импорт DLL» (Import DLL); the launcher checks it is a 64-bit model DLL and shows whether NVIDIA signed it. With DLSS 5 on, the launcher downloads [OptiScaler «DLSS 5 Optimised»](https://github.com/Skynizz/optiscaler-dlss5) 1.3.0 (GPL-3.0, SHA-256 checked) and before each start puts OptiScaler (as `winmm.dll`, or `dxgi.dll` for Larp), its forwarder, the model and `OptiScaler.ini` next to the build's exe; with DLSS 5 off it removes exactly those files and never touches files it did not put there. Needs DLSS on; officially an RTX 50 card, driver 616.56 or newer and NVIDIA's own model. NVIDIA's own model does not start on RTX 20–40, where only a modified one runs: the card says which model the GPU needs, the launcher warns before importing NVIDIA's original there, and «Импорт DLL» opens a model RHI downloaded to `%LOCALAPPDATA%\RHI\DLSS-NR`. Not checked on an RTX 50 by us.

Uninstalling the `.msi` removes the launcher, its shortcuts and README/LICENSE only; builds, saves and the cache stay in its folder.

## Credits and license

- [VODKA](https://github.com/skuza-oss/vodka) by skuza-oss, [Bandaid](https://github.com/dasidk/bandaid) by dasidk and [Larp](https://github.com/larpcity/larp) by larpcity, GPL-3.0. The launcher downloads their official releases and does not bundle them.
- [OptiScaler «DLSS 5 Optimised»](https://github.com/Skynizz/optiscaler-dlss5) by Skynizz, on top of [OptiScaler](https://github.com/optiscaler/OptiScaler) by cdozdil and the OptiScaler team and Dagherbou's DLSS 5 integration, GPL-3.0. Downloaded when DLSS 5 is turned on, not bundled. NVIDIA's DLSS 5 model is not included.
- Yellowtail font, Apache 2.0 (`assets/fonts`).
- Not affiliated with the game's developer or publisher.

Kara Launcher is licensed under the [GPL-3.0](LICENSE).
