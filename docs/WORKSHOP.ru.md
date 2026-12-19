# Мастерская Steam для Civilization V

Сценарии в `workshop` работают с существующими закрытыми публикациями Net Mod Loader (3858250019) и Host Guard (3858250185). Они не создают новые страницы и не открывают публичный доступ. Описания хранятся в `Description.bbcode`, обложки — в `Cover.svg` и `Cover.png` в папке `workshop` каждого проекта. Для обложки используется PNG размером менее 1 МиБ.

## Упаковка

Сначала подготовьте [подписанные выпуски](../docs/UPDATES.ru.md). В локальных папках выпусков должны быть EXE и ZIP, совпадающие с текущим `versions.json`. Из корня Net Mod Loader выполните в Windows PowerShell 5.1 x64 следующие команды.

~~~powershell
$GuardRoot = (Resolve-Path '..\Host-Guard').Path
$Build = .\workshop\Package.ps1 -GuardRoot $GuardRoot
~~~

Если у вас другое имя соседней папки, укажите его в первой команде. Нужен системный `tar.exe` с поддержкой записи 7-Zip. Сценарий проверяет каталог и оба файла, собирает архивы в отдельной папке внутри `out\workshop\publication`, распаковывает их и сверяет содержимое. Версия мастерской остаётся равной 1. Не заменяйте подписанные файлы внутри пакетов. Сохраните путь `$Build` и напечатанные хеши до проверки результата в Steam.

## Проверка и отправка

Закройте игру. Откройте Steam под аккаунтом владельца с включённым Steam Cloud. Путь `$Game` должен указывать на папку игры с `LaunchPad\steam_api64.dll`. Утилита использует Steamworks из этой папки. Игра не запускается.

~~~powershell
.\workshop\Workshop.ps1 -Game $Game -Action status
~~~

Статус проверяет владельца, видимость и имена пакетов. Копии текущих файлов и метаданных сохраняются в `out\workshop\publication\steam\snapshots`. В строке SHA256 каждого мода первый хеш относится к его текущему архиву, второй — к обложке. Задайте их в `$Old` и `$OldCover`, а хеш из шага упаковки в `$New`. Все три значения должны относиться к одному и тому же моду.

~~~powershell
$params = @{
    Game = $Game
    Item = '3858250019'
    Build = $Build
    PackageHash = $New
    PreviousHash = $Old
    PreviousCoverHash = $OldCover
}
.\workshop\Workshop.ps1 @params -Action verify
.\workshop\Workshop.ps1 @params -Action update-private
~~~

Для Host Guard используйте ID `3858250185` и его собственные хеши. Команда `verify` только проверяет входные данные. Команда `update-private` меняет архив, обложку, описание и теги, затем повторно скачивает оба файла для сверки. Если соединение прервётся после отправки, сначала проверьте `status`.

## Галерея и зависимость

~~~powershell
.\workshop\Workshop.ps1 -Game $Game -Action gallery -Item 3858250185
.\workshop\Workshop.ps1 -Game $Game -Action require-loader -Item 3858250185
.\workshop\Workshop.ps1 -Game $Game -Action add-previews -Item 3858250185 -Build $Screens
~~~

Команда `require-loader` добавляет Net Mod Loader в список обязательных модов Host Guard. Для пустой галереи укажите в `$Screens` отдельную папку с отобранными PNG размером менее 1 МиБ каждый. Сценарий загрузит их по имени файла. Проверьте ники и идентификаторы до отправки. Скриншоты хранятся за пределами Git.

Перед открытием доступа проверьте обе страницы и установку с нуля через мастерскую. Зависимость Host Guard сама по себе не запускает установщик.
