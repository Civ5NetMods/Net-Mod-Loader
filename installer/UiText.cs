using System;
using System.IO;

// The installer can change language while open. Resolve every text at display time.
static class UiText {
    static string Pick(string ru,string en){return Engine.Russian?ru:en;}
    public static string Browse {get{return Pick("Обзор…","Browse…");}}
    public static string Change {get{return Pick("Изменить","Change");}}
    public static string Version {get{return Pick("Версия ","Version ");}}
    public static string DevSuffix {get{return Pick("  ·  Тестовая сборка без каталога","  ·  Dev build without catalog");}}
    public static string Folder {get{return Pick("ПАПКА CIVILIZATION V","CIVILIZATION V FOLDER");}}
    public static string UninstallCurrent {get{return Pick("Удалить текущий","Uninstall current");}}
    public static string Cancel {get{return Pick("Отмена","Cancel");}}
    public static string Details {get{return Pick("Подробности","Details");}}
    public static string Found {get{return Pick("Игра обнаружена","Game found");}}
    public static string InstallHint {get{return Pick("Устанавливайте сетевые модификации прямо из главного меню Civilization V.","Install multiplayer mods directly from the Civilization V main menu.");}}
    public static string Install {get{return Pick("Установить","Install");}}
    public static string Installed {get{return Pick("Net Mod Loader уже установлен","Net Mod Loader is already installed");}}
    public static string Ready {get{return Pick(" готова к работе."," is ready to use.");}}
    public static string Close {get{return Pick("Закрыть","Close");}}
    public static string OfficialInstalled {get{return Pick("Установлена официальная сборка","Official build installed");}}
    public static string DevInstalled {get{return Pick("Установлена тестовая сборка","Dev build installed");}}
    public static string ReplaceHint {get{return Pick(". Этот установщик заменит сборку.",". This installer will replace the build.");}}
    public static string SwitchToDev {get{return Pick("Перейти на тестовую","Switch to dev");}}
    public static string SwitchToOfficial {get{return Pick("Перейти на официальную","Switch to official");}}
    public static string Available {get{return Pick("Доступно обновление","Update available");}}
    public static string InstalledVersion {get{return Pick("Установлена версия ","Installed version ");}}
    public static string NewVersion {get{return Pick(". Новая версия ",". New version ");}}
    public static string KeepSettings {get{return Pick(".\nМоды и настройки сохранятся.",".\nMods and settings will be kept.");}}
    public static string Update {get{return Pick("Обновить","Update");}}
    public static string RepairNeeded {get{return Pick("Требуется восстановление","Repair needed");}}
    public static string Damage {get{return Pick("Некоторые файлы загрузчика отсутствуют или изменены.\nМоды и настройки сохранятся.","Some loader files are missing or changed.\nMods and settings will be kept.");}}
    public static string Repair {get{return Pick("Восстановить","Repair");}}
    public static string ChooseFolder {get{return Pick("Укажите папку игры","Choose a game folder");}}
    public static string PathHint {get{return Pick("Нажмите «Обзор…» или вставьте путь к игре.","Browse or paste the path to the game.");}}
    public static string CloseGame {get{return Pick("Закройте Civilization V","Close Civilization V");}}
    public static string Resume {get{return Pick("Проверка продолжится автоматически.","The check will resume automatically.");}}
    public static string CheckFiles {get{return Pick("Проверяем файлы…","Checking files…");}}
    public static string NewerInstalled {get{return Pick("Установлена более новая версия","A newer version is installed");}}
    public static string Permissions {get{return Pick("Проверьте права доступа к папкам.","Check folder permissions.");}}
    public static string CheckFolder {get{return Pick("Проверьте папку игры и повторите попытку.","Check the game folder and try again.");}}
    public static string Unavailable {get{return Pick("Установка недоступна","Setup unavailable");}}
    public static string Failed {get{return Pick("Не удалось завершить операцию","Operation failed");}}
    public static string Retry {get{return Pick("Повторить","Retry");}}
    public static string UninstallTitle {get{return Pick("Удалить Net Mod Loader?","Uninstall Net Mod Loader?");}}
    public static string UninstallHint {get{return Pick("Пункт «Сетевые модификации» исчезнет из главного меню выбранной игры. Моды и их настройки останутся.","Multiplayer Mods will disappear from the selected game's main menu. Your mods and settings will be kept.");}}
    public static string ReplaceTitle {get{return Pick("Заменить сборку загрузчика?","Replace the installed build?");}}
    public static string DevHint {get{return Pick("Тестовая сборка отключит каталог и обновления с GitHub. Официальные моды перестанут работать.","The dev build disables the catalog and GitHub updates. Official mods will stop working.");}}
    public static string OfficialHint {get{return Pick("Включится каталог модов. Моды с тестовой подписью перестанут работать.","The catalog will be enabled. Mods signed with test keys will stop working.");}}
    public static string Replace {get{return Pick("Заменить","Replace");}}
    public static string Uninstalling {get{return Pick("Удаляем загрузчик…","Uninstalling…");}}
    public static string Updating {get{return Pick("Обновляем загрузчик…","Updating…");}}
    public static string Repairing {get{return Pick("Восстанавливаем загрузчик…","Repairing…");}}
    public static string Installing {get{return Pick("Устанавливаем загрузчик…","Installing…");}}
    public static string StayOpen {get{return Pick("Не закрывайте установщик.","Keep setup open.");}}
    public static string CheckState {get{return Pick("Проверьте состояние установки.","Check the installation.");}}
    public static string Removed {get{return Pick("Загрузчик удалён","Loader uninstalled");}}
    public static string Replaced {get{return Pick("Сборка заменена","Build replaced");}}
    public static string Updated {get{return Pick("Загрузчик обновлён","Loader updated");}}
    public static string Repaired {get{return Pick("Загрузчик восстановлен","Loader repaired");}}
    public static string Complete {get{return Pick("Установка завершена","Installation complete");}}
    public static string SettingsKept {get{return Pick("Ваши моды и настройки сохранены.","Your mods and settings were kept.");}}
    public static string StartGame {get{return Pick("Запустите Civilization V и выберите «Сетевые модификации» в главном меню.","Launch Civilization V and select Multiplayer Mods in the main menu.");}}
    public static string Finish {get{return Pick("Завершить","Finish");}}
    public static string DocumentsUnavailable {get{return Pick("Папка документов недоступна.","Documents folder unavailable.");}}
    public static string UseNewer {get{return Pick("Уже установлена более новая версия {0}. Используйте её установщик.","A newer version {0} is installed. Use its installer.");}}
    public static string Reparse {get{return Pick("Путь содержит ссылку или точку перенаправления. Выберите обычную папку.\n","Link or reparse point detected. Choose a regular folder.\n");}}
    public static string Size {get{return Pick("Неожиданный размер файла ","Unexpected file size ");}}
    public static string Ownership {get{return Pick("Не удалось подтвердить, что файлы принадлежат загрузчику. Проверьте папку\n","Cannot verify loader ownership. Check this folder\n");}}
    public static string LocalPath {get{return Pick("Укажите полный путь на локальном диске.","Choose a full path on a local drive.");}}
    public static string FileChanged {get{return Pick("Файл изменился во время операции\n","File changed during setup\n");}}
    public static string BackupMismatch {get{return Pick("Резервная копия не совпадает с установленными файлами.","Backup does not match installed files.");}}
    public static string Running {get{return Pick("Установщик уже работает.","Setup is already running.");}}
    public static string TestPath {get{return Pick("Путь вне тестовой папки.","Outside test fixture.");}}
    public static string CloseFirst {get{return Pick("Сначала закройте Civilization V.","Close Civilization V first.");}}
    public static string FilesChanged {get{return Pick("Файлы изменились. Повторите проверку.","Files changed. Check again.");}}
    public static string RolledBack {get{return Pick("Изменения отменены.","Changes rolled back.");}}
    public static string IncompleteRollback {get{return Pick("Неполный откат. Проверьте файлы","Incomplete rollback. Check files");}}
    public static string WriteAccess {get{return Pick("\nПроверьте права записи.","\nCheck write permissions.");}}
    public static string RemoveTimeout {get{return Pick("Игра ещё работает. Удаление отменено.","Game still running. Removal cancelled.");}}
    public static string Incompatible {get{return Pick("Интерфейс этой версии игры отличается от поддерживаемого. Проверьте файлы игры и версию загрузчика.","Unsupported game UI. Check game files and loader version.");}}
    public static string ShortPath {get{return Pick("Для этой папки нужен короткий путь Windows или путь латиницей.","This folder needs a Windows short path or an ASCII path.");}}
    public static string WrongGame {get{return Pick("Выберите папку Civilization V с дополнением Brave New World.","Select a Civilization V folder with Brave New World.");}}
    public static string Legacy {get{return Pick("Найдены старые правки Host Guard. Выберите чистую копию или сначала восстановите оригинальные файлы игры.","Legacy Host Guard changes detected. Select a clean copy or restore the original game files first.");}}
    public static string InstalledList {get{return Pick("Установлены: ","Installed: ");}}
    public static string UpdatedList {get{return Pick("Обновлены: ","Updated: ");}}
    public static string RemovedList {get{return Pick("Удалены: ","Removed: ");}}
    public static string WorkshopWarning {get{return Pick("Steam не подтвердил изменение подписки: ","Steam did not confirm the subscription change: ");}}
    public static string FailedList {get{return Pick("Не выполнено:\n","Failed:\n");}}
    public static string Restarted {get{return Pick("Игра снова запущена","Game restarted");}}
    public static string InvalidPackage {get{return Pick("Проверка пакета или папки не пройдена","Package or folder verification failed");}}
    public static string LoaderKept {get{return Pick(" оставлен из-за ошибки удаления мода"," kept because a removal failed");}}
    public static string UpdateFailed {get{return Pick("Не удалось обновить загрузчик","Loader update failed");}}
    public static string Checking {get{return Pick("Проверка  ","Checking  ");}}
    public static string Downloading {get{return Pick("Скачивание  ","Downloading  ");}}
    public static string Applying {get{return Pick("Применение  ","Applying  ");}}
    public static string Busy {get{return Pick("Установщик занят","Setup busy");}}
    public static string Wait {get{return Pick("Дождитесь завершения перед запуском игры.","Wait for completion before starting the game.");}}
    public static string Preparing {get{return Pick("Подготовка изменений…","Preparing changes…");}}
    public static string NotApplicable {get{return Pick("Установка не требует обновления.","Update not applicable.");}}
    public static string UpdateTimeout {get{return Pick("Игра ещё работает. Обновление отложено.","Game still running. Update postponed.");}}
    public static string CheckInstall {get{return Pick("Проверьте установку.","Check the installation.");}}
    public static string UpdateComplete {get{return Pick("Загрузчик обновлён. Можно снова запустить игру.","Loader updated. You can start the game again.");}}
    public static string HandoffFailed {get{return Pick("Установщик не подтвердил запуск.","Setup did not acknowledge the update.");}}
    public static string FileAccess {get{return Pick("Не удалось прочитать или записать файл. Проверьте путь, права доступа и свободное место.","Could not read or write a file. Check the path, permissions and free space.");}}
    public static string Timeout {get{return Pick("Время ожидания истекло. Повторите попытку.","The operation timed out. Try again.");}}
    public static string Network {get{return Pick("Проверьте подключение к интернету и повторите попытку.","Check your internet connection and try again.");}}
    public static string Unexpected {get{return Pick("Произошла ошибка. Повторите попытку.","Something went wrong. Please try again.");}}
    public static string ErrorCode {get{return Pick("Код ошибки ","Error code ");}}

    public static string Describe(Exception error){
        if(error is SetupProblem || error is SetupFileError)return error.Message;
        if(error is UnauthorizedAccessException)return Permissions;
        if(error is InvalidDataException || error is System.Security.Cryptography.CryptographicException)return InvalidPackage;
        if(error is System.Net.WebException)return Network;
        if(error is TimeoutException){
            if(error.Message==RemoveTimeout || error.Message==UpdateTimeout)return error.Message;
            return Timeout;
        }
        if(error is IOException)return FileAccess;
        return Unexpected;
    }
}

// Only messages produced by the localized UI can be shown verbatim.
class SetupProblem : InvalidOperationException {
    public SetupProblem(string message):base(message){}
}
sealed class SetupFileError : IOException {
    public SetupFileError(string message,Exception inner=null):base(message,inner){}
}
