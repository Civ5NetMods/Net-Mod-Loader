# Net Mod Loader

## Русский

Net Mod Loader добавляет в главное меню Civilization V раздел **«Сетевые модификации»**. Здесь можно устанавливать и обновлять моды для сетевой игры, выпущенные Civ5NetMods.

По умолчанию Civilization V не поддерживает моды в сетевой игре. Net Mod Loader позволяет использовать их, не изменяя и не подменяя оригинальные файлы игры. Поэтому Civilization V можно обновлять как обычно.

Совместимость со сторонними модами не проверялась.

Требуются Windows и Steam-версия Civilization V с Brave New World. Сетевые моды устанавливаются отдельно.

Используйте оригинальный файл игры `CvGameCore_Expansion2.dll`. Если другой мод изменил или заменил этот файл, некоторые сетевые моды могут работать некорректно.

### Установка

#### Через мастерскую Steam

**Этот способ подходит для первой установки. Одной подписки недостаточно — установщик нужно запустить вручную.**

1. Подпишитесь на [Net Mod Loader в мастерской Steam](https://steamcommunity.com/sharedfiles/filedetails/?id=3858250019).
2. Запустите Civilization V и откройте **«Модификации»** в главном меню.
3. Дождитесь, пока игра скачает и распакует пакет Net Mod Loader. Закройте игру.
4. Откройте папку `Net Mod Loader (v 1)` в «Документах». Обычно она находится по пути `C:\Users\<имя пользователя>\Documents\My Games\Sid Meier's Civilization 5\MODS\Net Mod Loader (v 1)`.
5. Запустите из этой папки `NetModLoaderSetup.exe`. Проверьте путь к игре, нажмите **«Установить»**, затем **«Завершить»**.
6. Снова запустите игру. В главном меню появится пункт **«Сетевые модификации»**.

После перезапуска Net Mod Loader и установленные сетевые моды Civ5NetMods исчезнут из раздела **«Модификации»**. Это нормально. Управлять ими теперь можно в разделе **«Сетевые модификации»**.

#### Через GitHub

1. Закройте Civilization V. Скачайте и запустите [NetModLoaderSetup.exe](https://github.com/Civ5NetMods/Net-Mod-Loader/releases/latest/download/NetModLoaderSetup.exe).
2. Проверьте путь к игре. Если установлено несколько копий, выберите нужную.
3. Нажмите **«Установить»**, затем **«Завершить»**.
4. Запустите игру и откройте **«Сетевые модификации»** в главном меню.

### Возможности

- Установка, включение, отключение и удаление сетевых модов.
- Просмотр состояния каждого мода и количества доступных обновлений.
- Обновление модов и самого Net Mod Loader из игры.
- Активация нескольких модов за один раз без перезапуска игры.
- Применение отложенных изменений при выходе из игры.

[Руководство по управлению модами и устранению неполадок](docs/GUIDE.ru.md) · [Лицензия](LICENSE)

Для разработчиков — [сборка первого мода](docs/ADDONS.ru.md), [общие нативные подписки](docs/HOOKS.ru.md) и [совместимость](docs/COMPATIBILITY.ru.md).

## English

Net Mod Loader adds **Multiplayer Mods** to the Civilization V main menu. From there, you can install and update multiplayer mods released by Civ5NetMods.

Civilization V doesn’t support mods in multiplayer by default. Net Mod Loader enables them without modifying or replacing any of the original game files, so you can update Civilization V as usual.

Compatibility with third-party mods hasn’t been tested.

You'll need Windows and the Steam version of Civilization V with the Brave New World expansion. Multiplayer mods are installed separately.

Use the original `CvGameCore_Expansion2.dll` file that comes with the game. If another mod has changed or replaced this file, some multiplayer mods may not work correctly.

### Installation

#### Steam Workshop

**Use this method for your first installation. After subscribing, you’ll need to run the installer manually.**

1. Subscribe to [Net Mod Loader on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3858250019).
2. Start Civilization V and open **Mods** from the main menu.
3. Wait for the game to download and unpack Net Mod Loader, then close the game.
4. Open the `Net Mod Loader (v 1)` folder under Documents. The usual path is `C:\Users\<username>\Documents\My Games\Sid Meier's Civilization 5\MODS\Net Mod Loader (v 1)`.
5. Run `NetModLoaderSetup.exe` from that folder. Check the game folder, click **Install**, then **Finish**.
6. Start the game again. You’ll see **Multiplayer Mods** in the main menu.

After you restart the game, Net Mod Loader and installed Civ5NetMods multiplayer mods will disappear from **Mods**. This is normal. You can now manage them under **Multiplayer Mods**.

#### GitHub

1. Close Civilization V. Download and run [NetModLoaderSetup.exe](https://github.com/Civ5NetMods/Net-Mod-Loader/releases/latest/download/NetModLoaderSetup.exe).
2. Check the game folder. If you have multiple copies of the game, select the one you want to use.
3. Click **Install**, then **Finish**.
4. Start the game and open **Multiplayer Mods** from the main menu.

### Features

- Install, enable, disable and remove multiplayer mods.
- Check each mod’s status and see how many updates are available.
- Update mods and Net Mod Loader from within the game.
- Activate several mods at once without restarting the game.
- Apply queued changes when you exit the game.

[Guide to managing mods and troubleshooting](docs/GUIDE.en.md) · [License](LICENSE)

Developer guides in Russian cover [building your first mod](docs/ADDONS.ru.md), [sharing native hooks](docs/HOOKS.ru.md) and [compatibility](docs/COMPATIBILITY.ru.md).
