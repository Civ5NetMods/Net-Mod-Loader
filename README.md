# Net Mod Loader

[**Скачать / Download Net Mod Loader v0.9.7 (EXE)**](https://github.com/Civ5NetMods/Net-Mod-Loader/releases/download/v0.9.7/NetModLoaderSetup.exe)

Закройте игру и запустите `NetModLoaderSetup.exe`. После установки откройте «Сетевые модификации» в главном меню.

Close the game and run `NetModLoaderSetup.exe`. After installation, open **Multiplayer Mods** in the main menu.

A Windows loader for Civilization V multiplayer modules. It adds a **Multiplayer Mods** menu and leaves the original game executables and GameCore intact. Requires Brave New World. [Host Guard](https://github.com/Civ5NetMods/Host-Guard) is distributed separately.

Загрузчик добавляет в главное меню Civilization V пункт **Сетевые модификации**. Первая строка показывает версию и состояние загрузчика. Здесь можно устанавливать, обновлять и удалять сетевые моды. Новые моды можно установить и активировать без перезапуска. Моды с поддержкой выгрузки можно обновлять и удалять в главном меню. Для остальных загрузчик сохраняет изменения в очереди до штатного выхода из игры. В сборке для разработки канал обновлений по умолчанию отключён.

[Установка и удаление](docs/INSTALL.ru.md) · [Настройка обновлений и подготовка выпуска](docs/UPDATES.ru.md)

[Host Guard v1.0.3 (ZIP)](https://github.com/Civ5NetMods/Host-Guard/releases/download/v1.0.3/HostGuard.zip)

## Лицензия / License

[Лицензия Civ5NetMods](LICENSE) разрешает некоммерческое использование, доработку и бесплатное распространение, включая неизменённые копии. При перепубликации укажите автора и ссылку на оригинал. Для изменённой версии добавьте пометку «Неофициальная версия» и кратко опишите изменения. Для коммерческого использования нужно отдельное письменное разрешение правообладателя.

The [Civ5NetMods license](LICENSE) permits noncommercial use, modification and free redistribution, including unchanged copies. Credit the original author and link to the project. Label modified versions as unofficial and summarize your changes. Commercial use requires separate written permission from the rights holder.

**Пример для страницы загрузки / Example credit**

> [Net Mod Loader](https://github.com/Civ5NetMods/Net-Mod-Loader) — spirit-of-wars (Civ5NetMods) · [Лицензия / License](https://github.com/Civ5NetMods/Net-Mod-Loader/blob/main/LICENSE)

## Сборка для разработчиков

Используйте Windows PowerShell 5.1, .NET Framework 4.8, Node.js 24 и LLVM с поддержкой x86 под Windows. В каталоге LLVM должны быть `clang.exe`, `llvm-dlltool.exe` и `ld.lld.exe`. Добавьте его в PATH или задайте переменную среды `CIV5_LLVM`. Для сборки сетевого обработчика нужны исходники Host Guard. Поместите оба проекта рядом или укажите корень Host Guard в переменной среды `CIV5_HOST_GUARD`. Для тестов укажите в переменной `$Game` полный путь к вашей копии Civilization V с Brave New World. Игра для тестов не запускается.

~~~powershell
git clone https://github.com/Civ5NetMods/Host-Guard.git
git clone https://github.com/Civ5NetMods/Net-Mod-Loader.git
Set-Location Net-Mod-Loader
.\installer\build.ps1 -Game $Game -Test
.\tests\TestRelease.ps1 -Game $Game
~~~

Установщик появится в **out\installer\NetModLoaderSetup-Dev.exe**. При первой сборке создаётся локальный ключ подписи модулей в Windows CNG. Чтобы использовать с этой сборкой Host Guard, соберите мод под той же учётной записью Windows с тем же ключом. Для подписи обновлений используется другой ключ.

Сборка с параметром **-Release** использует закреплённые открытые ключи, включает канал GitHub и сохраняет установщик в **out\official\installer**. Подготовка подписанного обновления и восстановление ключей описаны в [инструкции для выпуска](docs/UPDATES.ru.md).

При подготовке выпуска `StageRelease.ps1` и `StageModule.ps1 -Release` автоматически обновляют корневой `versions.json`. После загрузки EXE или ZIP в GitHub Releases опубликуйте этот файл в `main` загрузчика. Это относится и к выпускам отдельных модов.

## Структура

- **src** содержит каталог модулей, код Lua, шаблоны меню, описание изменений интерфейса и инструменты подписи.
- **installer** содержит графический установщик, клиент обновлений и настройки канала.
- **tests** проверяет установку и откат, обновления, совместимость двух копий игры и интерфейс на русском и английском языках.
- **out** создаётся при сборке. Не публикуйте эту папку целиком. В тестовых каталогах есть локальные пути и материалы из вашей установки игры.
