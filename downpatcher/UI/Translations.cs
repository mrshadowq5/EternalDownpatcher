namespace EternalDownpatcher.WinForms;

internal static class UiText
{
    internal static string Get(string language, string key)
    {
        if (!Messages.TryGetValue(key, out var text)) return key;
        return language.ToLowerInvariant() switch
        {
            "ru" => text.Russian,
            "es" => text.Spanish,
            _ => text.English
        };
    }

    private static readonly Dictionary<string, (string English, string Russian, string Spanish)> Messages = new()
    {
        ["GameFiles"] = ("Game Files", "Файлы игры", "Archivos del juego"),
        ["BackupGameFiles"] = (
            "Back up files before patching",
            "Создавать резервную копию перед патчем",
            "Crear una copia de seguridad antes de aplicar el parche"),
        ["ReuseGameFiles"] = (
            "Reuse installed game files",
            "Использовать файлы установленной игры",
            "Reutilizar los archivos del juego instalado"),
        ["UnknownVersion"] = ("Unknown version", "Неизвестная версия", "Versión desconocida"),
        ["BrowseGameFolder"] = ("Choose another folder…", "Выбрать другую папку…", "Elegir otra carpeta…"),
        ["FoundTarget"] = (
            "Found a folder for version {0}",
            "Найдена папка версии {0}",
            "Se encontró una carpeta de la versión {0}"),
        ["OpenExisting"] = ("Open this folder", "Открыть эту папку", "Abrir esta carpeta"),
        ["CreateSeparate"] = ("Create a separate copy", "Создать отдельную копию", "Crear una copia independiente"),
        ["ChooseInstallation"] = (
            "Found {0} installations. Choose a game folder.",
            "Найдено установок: {0}. Выберите папку игры.",
            "Instalaciones encontradas: {0}. Elige una carpeta."),
        ["AvailableSources"] = (
            "{0} game folders available for reuse.",
            "Доступно папок с файлами игры: {0}.",
            "Carpetas disponibles para reutilizar archivos: {0}."),
        ["ReuseNote"] = (
            "Checks known game folders before downloading from Steam.",
            "Проверяет известные папки игры перед загрузкой из Steam.",
            "Busca en las carpetas del juego antes de descargar de Steam."),
        ["RememberGameFolder"] = ("Remember game folder", "Запоминать папку игры", "Recordar la carpeta del juego"),
        ["ExcludedDrives"] = ("Drives to skip", "Диски, которые нужно пропустить", "Unidades que se omitirán"),
        ["SearchAllLocalDrives"] = (
            "Search all local drives",
            "Искать на всех локальных дисках при загрузке и откате",
            "Buscar en todos los discos locales al descargar o revertir"),
        ["ReuseFrom"] = ("Local source: {0}", "Источник файлов: {0}", "Origen local: {0}"),
        ["CheckingOutputFolder"] = (
            "Checking the destination folder…",
            "Проверяем папку назначения…",
            "Comprobando la carpeta de destino…"),
        ["CheckingLocalFiles"] = (
            "Checking installed game files for this version…",
            "Ищем в установках файлы выбранной версии…",
            "Buscando archivos de esta versión en las instalaciones locales…"),
        ["SearchingDrive"] = (
            "Searching drive {0} for matching game files…",
            "Ищем подходящие файлы игры на диске {0}…",
            "Buscando archivos del juego en la unidad {0}…"),
        ["CheckingLocalFile"] = (
            "Checking local file ({0:P0}): {1}",
            "Проверяем локальный файл ({0:P0}): {1}",
            "Comprobando archivo local ({0:P0}): {1}"),
        ["CopyingLocalFile"] = (
            "Copying local file ({0:P0}): {1}",
            "Копируем локальный файл ({0:P0}): {1}",
            "Copiando archivo local ({0:P0}): {1}"),
        ["StartingSteamDownload"] = (
            "Starting DepotDownloader for the Steam download (up to 16 parallel chunks)…",
            "Запускаем DepotDownloader для загрузки из Steam (до 16 частей одновременно)…",
            "Iniciando DepotDownloader para la descarga de Steam (hasta 16 fragmentos en paralelo)…"),
        ["ReusedCount"] = (
            "Available locally: {0} files ({1:F2} GB).",
            "Найдено локально: {0} файлов ({1:F2} ГБ).",
            "Archivos disponibles en el disco: {0} ({1:F2} GB)."),
        ["AppUpdateTitle"] = (
            "EternalDownpatcher update",
            "Обновление EternalDownpatcher",
            "Actualización de EternalDownpatcher"),
        ["AppUpdateAvailable"] = ("Version {0} is available", "Доступна версия {0}", "Versión {0} disponible"),
        ["AppUpdateChanges"] = ("What’s new", "Что нового", "Novedades"),
        ["AppUpdateNoNotes"] = (
            "No release notes were published for this version.",
            "У этой версии нет описания изменений.",
            "No se publicaron notas para esta versión."),
        ["AppUpdateInstalled"] = ("Installed version: {0}", "Установленная версия: {0}", "Versión instalada: {0}"),
        ["AppUpdateNow"] = ("Update now", "Обновить сейчас", "Actualizar ahora"),
        ["AppUpdateInstallHint"] = (
            "Install EternalDownpatcher {0}",
            "Установить EternalDownpatcher {0}",
            "Instalar EternalDownpatcher {0}"),
        ["AppUpdateCheckHint"] = ("Check for updates", "Проверить обновления", "Buscar actualizaciones"),
        ["AppUpdateCooldown"] = (
            "Checks are available once every 5 seconds",
            "Проверять обновления можно раз в 5 секунд",
            "Puedes buscar actualizaciones cada 5 segundos"),
        ["AppUpdateChecking"] = (
            "Checking for EternalDownpatcher updates…",
            "Проверяем обновления EternalDownpatcher…",
            "Buscando actualizaciones de EternalDownpatcher…"),
        ["AppUpdateNone"] = (
            "No newer stable release is available.",
            "Новых стабильных версий нет.",
            "No hay una versión estable más reciente."),
        ["AppUpdateLater"] = ("Later", "Позже", "Más tarde"),
        ["AppUpdateDownload"] = (
            "Downloading EternalDownpatcher…",
            "Скачивание EternalDownpatcher…",
            "Descargando EternalDownpatcher…"),
        ["AppUpdateVerify"] = ("Verifying the new version…", "Проверка новой версии…", "Verificando la nueva versión…"),
        ["AppUpdateFailed"] = (
            "Could not update EternalDownpatcher: {0}",
            "Не удалось обновить EternalDownpatcher: {0}",
            "No se pudo actualizar EternalDownpatcher: {0}"),
        ["AppUpdateCheckFailed"] = (
            "Could not check for EternalDownpatcher updates: {0}",
            "Не удалось проверить обновления EternalDownpatcher: {0}",
            "No se pudieron comprobar las actualizaciones de EternalDownpatcher: {0}"),
        ["AppUpdateRateLimited"] = (
            "GitHub temporarily limited update checks. Retrying after {0:G} (local time).",
            "GitHub временно ограничил проверку обновлений. Повторим после {0:G} по местному времени.",
            "GitHub ha limitado temporalmente la comprobación de actualizaciones. Se reintentará después de {0:G} (hora local)."),
        ["AppUpdateRateLimitedAgain"] = (
            "GitHub is still limiting update checks. Check again after {0:G} (local time).",
            "GitHub всё ещё ограничивает проверку обновлений. Повторите проверку после {0:G} по местному времени.",
            "GitHub sigue limitando la comprobación. Vuelve a comprobar después de {0:G} (hora local)."),
        ["AppUpdateRestart"] = (
            "The app will restart after installing the update.",
            "После установки программа перезапустится.",
            "La aplicación se reiniciará después de instalar la actualización."),
        ["SelectGameFolder"] = ("Select game folder", "Выбрать папку DOOM Eternal", "Seleccionar carpeta de DOOM Eternal"),
        ["GameVersion"] = ("Game Version *", "Версия игры *", "Versión del juego *"),
        ["SteamUsername"] = ("Steam Account Name *", "Логин Steam *", "Nombre de cuenta Steam *"),
        ["SteamPassword"] = ("Steam Password *", "Пароль Steam *", "Contraseña de Steam *"),
        ["SettingsSaveFailed"] = (
            "Could not save the application settings.",
            "Не удалось сохранить настройки приложения.",
            "No se pudo guardar la configuración de la aplicación."),
        ["SteamGuardPrompt"] = (
            "Enter the Steam Guard code from your email or authenticator app. The code will not be saved.",
            "Введите код Steam Guard из письма или приложения-аутентификатора. Код не будет сохранён.",
            "Introduzca el código de Steam Guard del correo o de la aplicación de autenticación. El código no se guardará."),
        ["SteamGuardConfirm"] = ("Continue", "Продолжить", "Continuar"),
        ["SteamGuardCancel"] = ("Cancel", "Отмена", "Cancelar"),
        ["DownloadAllFiles"] = ("Download All Files", "Скачать все файлы", "Descargar todo"),
        ["Upgrade"] = ("Upgrade", "Обновить", "Actualizar"),
        ["NoNewerVersion"] = (
            "The selected installation is already on the latest supported version.",
            "Уже установлена последняя поддерживаемая версия.",
            "Ya está instalada la última versión compatible."),
        ["UpgradeUnknown"] = (
            "Select a game folder with a recognized version to upgrade.",
            "Для обновления выберите папку игры с известной версией.",
            "Selecciona una carpeta del juego con una versión reconocida para actualizar."),
        ["TargetMustBeNewer"] = (
            "Choose a version newer than the installed game.",
            "Выберите версию новее установленной.",
            "Elige una versión posterior a la instalada."),
        ["UpgradeTarget"] = (
            "Upgrade the selected installation from {0} to {1}?",
            "Обновить выбранную игру с {0} до {1}?",
            "¿Actualizar la instalación seleccionada de {0} a {1}?"),
        ["UpgradeDone"] = ("Game upgraded to {0}.", "Игра обновлена до {0}.", "Juego actualizado a {0}."),
        ["UpgradeEnabled"] = ("Upgrade mode enabled.", "Включён режим обновления игры.", "Modo de actualización activado."),
        ["PatchExistingMode"] = ("Downpatch", "Даунпатч игры", "Aplicar parche"),
        ["ValidateFiles"] = ("Validate files", "Проверять файлы", "Validar archivos"),
        ["CreateBackup"] = ("Create backup", "Создавать резервную копию", "Crear copia de seguridad"),
        ["SteamSigningInLabel"] = ("Signing in…", "Вход в Steam…", "Iniciando sesión…"),
        ["SteamSignedInLabel"] = ("Signed in to Steam", "Вход выполнен", "Sesión iniciada"),
        ["SteamSigningIn"] = (
            "Signing in to Steam… Confirm Steam Guard if prompted.",
            "Вход в Steam… Подтвердите вход, если Steam Guard попросит.",
            "Iniciando sesión en Steam… Confirma el acceso si Steam Guard te lo pide."),
        ["SteamAccessConfirmed"] = (
            "Steam sign-in and game access confirmed.",
            "Вход в Steam и доступ к игре подтверждены.",
            "Inicio de sesión en Steam y acceso al juego confirmados."),
        ["SteamAccessFailed"] = (
            "Could not confirm Steam sign-in and access to the game. {0}",
            "Не удалось подтвердить вход в Steam и доступ к игре. {0}",
            "No se pudo confirmar el inicio de sesión en Steam y el acceso al juego. {0}"),
        ["ManifestPlanning"] = (
            "Preparing the download file list...",
            "Подготовка списка файлов для загрузки...",
            "Preparando la lista de archivos..."),
        ["VerifyingDownload"] = (
            "Verifying downloaded files against target manifests...",
            "Проверка скачанных файлов по целевым манифестам...",
            "Verificando los archivos con los manifiestos de destino..."),
        ["VerifyDownloadFile"] = (
            "Verifying file {0}/{1}: {2}",
            "Проверка файла {0}/{1}: {2}",
            "Verificando archivo {0}/{1}: {2}"),
        ["ManifestSourceFallback"] = (
            "Could not compare the source version: {0}. The full target file set will be checked.",
            "Не удалось сравнить исходную версию: {0}. Будет проверен полный набор файлов выбранной версии.",
            "No se pudo comparar la versión de origen: {0}. Se comprobarán todos los archivos de destino."),
        ["ManifestTargetFallback"] = (
            "Could not prepare the manifest comparison: {0}. Using the full target file set.",
            "Не удалось подготовить сравнение манифестов: {0}. Используется полный набор файлов выбранной версии.",
            "No se pudo preparar la comparación: {0}. Se usarán todos los archivos de destino."),
        ["FullVersionSize"] = (
            "Target version contains {0} files ({1:F2} GB on disk).",
            "Файлов в выбранной версии — {0} ({1:F2} ГБ на диске).",
            "La versión seleccionada contiene {0} archivos ({1:F2} GB en disco)."),
        ["ManifestSelectionLog"] = (
            "Patch plan includes {0} of {1} files ({2:F2} GB on disk).",
            "Файлов выбрано для патча — {0} из {1} ({2:F2} ГБ на диске).",
            "El parche incluye {0} de {1} archivos ({2:F2} GB en disco)."),
        ["RemainingAfterReuse"] = (
            "Files left for DepotDownloader to check — {0} ({1:F2} GB on disk).",
            "Файлов для проверки через DepotDownloader осталось {0} ({1:F2} ГБ на диске).",
            "Archivos pendientes de comprobar con DepotDownloader — {0} ({1:F2} GB en disco)."),
        ["ManifestPreparationNotice"] = (
            "Matching files are kept. If the source version cannot be compared, the full target file set is used.",
            "Совпадающие файлы сохраняются. Если сравнить исходную версию не удастся, используется полный набор файлов выбранной версии.",
            "Se conservan los archivos idénticos. Si no se puede comparar el origen, se usa el conjunto completo de destino."),
        ["StandaloneDownloadConfirmation"] = (
            "This will download a full standalone copy of the selected DOOM Eternal version.\n\nIt will not modify your selected Steam install.\n\nContinue?",
            "Будет скачана полная отдельная копия выбранной версии DOOM Eternal.\n\nУстановленная в Steam игра останется без изменений.\n\nПродолжить?",
            "Se descargará una copia independiente y completa de la versión seleccionada de DOOM Eternal.\n\nLa instalación de Steam se mantendrá sin cambios.\n\n¿Continuar?"),
        ["BackupPatchConfirmation"] = (
            "This will download the required files, back up replaced originals, then apply the selected version. Continue?",
            "Будут загружены нужные файлы, сохранены заменяемые оригиналы и применена выбранная версия. Продолжить?",
            "Se descargarán los archivos necesarios, se guardarán los originales reemplazados y se aplicará la versión elegida. ¿Continuar?"),
        ["VerifiedRollbackFiles"] = (
            "Verified rollback: download/apply {0} changed files; matching files are kept.",
            "Проверенный даунпатч: загрузить и применить {0} изменённых файлов; совпадающие файлы сохраняются.",
            "Reversión verificada: descargar y aplicar {0} archivos modificados; se conservan los idénticos."),
        ["ReuseVerifiedDownload"] = (
            "Keeping the download folder. Existing selected files will be verified and reused; unrelated files will not be applied.",
            "Папка загрузки сохраняется. Нужные файлы будут проверены и использованы повторно; остальные файлы не будут применены.",
            "Se conserva la carpeta de descarga. Los archivos seleccionados se verificarán y reutilizarán; los demás no se aplicarán."),
        ["DirectReuseHint"] = (
            "Backup off: check and update the game in place.",
            "Без бэкапа: проверка и обновление в папке игры.",
            "Sin copia: comprobar y actualizar el juego directamente."),
        ["DirectGameFolder"] = (
            "Game folder (updated directly)",
            "Папка игры (обновление напрямую)",
            "Carpeta del juego (actualización directa)"),
        ["NoBackupConfirmation"] = (
            "Update this installation directly to version {0}?\n\n{1}\n\nBackup is OFF. Game files may be changed or removed during downloading. Earlier partial backups cannot safely undo this direct update. If interrupted, select the same version and start again to finish.\n\nExisting files will be checked and matching chunks reused. Continue?",
            "Обновить эту установленную игру до версии {0} напрямую?\n\n{1}\n\nБэкап ВЫКЛЮЧЕН. Файлы игры могут меняться и удаляться уже во время загрузки. Ранее созданные частичные бэкапы не позволяют безопасно отменить такое обновление. При прерывании выберите ту же версию и запустите снова для завершения.\n\nИмеющиеся файлы будут проверены, совпадающие части использованы повторно. Продолжить?",
            "¿Actualizar esta instalación directamente a la versión {0}?\n\n{1}\n\nLa copia de seguridad está DESACTIVADA. Los archivos pueden cambiar o eliminarse durante la descarga. Las copias parciales anteriores no permiten deshacer esta actualización de forma segura. Si se interrumpe, elige la misma versión y vuelve a iniciar para terminar.\n\nSe comprobarán los archivos existentes y se reutilizarán las partes coincidentes. ¿Continuar?"),
        ["DirectTargetCheck"] = (
            "All target files will be checked; missing or different data will be downloaded. The maximum download is a full game copy.",
            "Будут проверены все файлы целевой версии и скачаны недостающие или отличающиеся данные. Максимальный объём — полная копия игры.",
            "Se comprobarán todos los archivos de destino y se descargarán los datos que falten o difieran. El máximo es una copia completa del juego."),
        ["DirectUpdateLog"] = (
            "Backup is off. Updating the game directly and reusing existing data.",
            "Бэкап отключён. Обновление идёт прямо в папке игры с повторным использованием имеющихся данных.",
            "Sin copia de seguridad. Actualizando el juego directamente y reutilizando datos existentes."),
        ["DirectInterrupted"] = (
            "The direct update did not finish. Select the same target version and start again with backup off to finish it.",
            "Обновление напрямую не завершено. Выберите ту же версию и запустите снова с отключённым бэкапом для завершения.",
            "La actualización directa no terminó. Elige la misma versión y vuelve a iniciar sin copia para terminar."),
        ["PendingDirectStatus"] = (
            "Unfinished update to {0}. Resume with backup off.",
            "Прервано обновление до {0}. Продолжите без бэкапа.",
            "Actualización a {0} incompleta. Continúa sin copia."),
        ["PendingDirectError"] = (
            "Finish the interrupted update to {0} with backup off before choosing another target.",
            "Сначала завершите прерванное обновление до {0} с отключённым бэкапом.",
            "Termina la actualización interrumpida a {0} sin copia antes de elegir otro destino."),
        ["DirectExecutableMissing"] = (
            "The target executable is missing after the direct update. Run the same target again to finish.",
            "После обновления отсутствует EXE целевой версии. Запустите ту же версию снова для завершения.",
            "Falta el ejecutable de destino. Vuelve a iniciar la misma versión para terminar."),
        ["DirectExecutableMismatch"] = (
            "The executable does not match the target version. Run the same target again to finish the direct update.",
            "EXE не соответствует целевой версии. Запустите ту же версию снова для завершения обновления.",
            "El ejecutable no coincide con el destino. Vuelve a iniciar la misma versión para terminar la actualización."),
        ["BackupOptionSaveFailed"] = (
            "Could not save the backup preference. It applies for this session.",
            "Не удалось сохранить выбор бэкапа. Он действует в текущем сеансе.",
            "No se pudo guardar la opción de copia. Se aplica durante esta sesión."),
        ["OutputLog"] = ("Output Log", "Лог", "Registro"),
        ["CopyLog"] = ("Copy Log", "Копировать лог", "Copiar registro"),
        ["Browse"] = ("Browse", "Обзор", "Examinar"),
        ["RestoreBackup"] = ("Restore Backup", "Восстановить бэкап", "Restaurar copia"),
        ["OpenFolder"] = ("Open Folder", "Открыть папку", "Abrir carpeta"),
        ["Download"] = ("Download", "Скачать", "Descargar"),
        ["Downpatch"] = ("Downpatch", "Даунпатч", "Aplicar downgrade"),
        ["DownloadFolder"] = ("Download Folder", "Папка загрузки", "Carpeta de descarga"),
        ["PatchFilesFolder"] = ("Patch Files Folder", "Папка патч-файлов", "Carpeta de archivos"),
        ["RootNotSelected"] = (
            "DOOM Eternal root folder has not been selected.",
            "Папка DOOM Eternal не выбрана.",
            "No se ha seleccionado la carpeta raíz de DOOM Eternal."),
        ["DownloadAllFilesStatus"] = ("Download All Files mode", "Режим Download All Files", "Modo Download All Files"),
        ["RootSelected"] = (
            "Installed version: {0}",
            "Папка выбрана. Установленная версия: {0}",
            "Carpeta seleccionada. Versión instalada: {0}"),
        ["RequiredFieldsMissing"] = (
            "* Required fields missing",
            "* Не заполнены обязательные поля",
            "* Faltan campos obligatorios"),
        ["Ready"] = ("Ready", "Готово", "Listo"),
        ["ChooseFolder"] = ("Choose folder", "Выбрать папку", "Elegir carpeta"),
        ["RestoreHint"] = (
            "Restores the backed-up game files from before the downpatch",
            "Восстановить файлы игры из резервной копии, созданной перед даунпатчем",
            "Restaura los archivos del juego guardados antes de la reversión"),
        ["SettingsHint"] = ("Settings", "Настройки", "Ajustes"),
        ["SwitchToLightTheme"] = ("Switch to light theme", "Переключить на светлую тему", "Cambiar al tema claro"),
        ["SwitchToDarkTheme"] = ("Switch to dark theme", "Переключить на тёмную тему", "Cambiar al tema oscuro"),
        ["ShakeTree"] = ("Shake the tree", "Потрясти ёлочку", "Agitar el árbol"),
        ["CancelAction"] = ("Cancel", "Отмена", "Cancelar"),
        ["CancellingAction"] = ("Cancelling…", "Отменяется…", "Cancelando…"),
        ["InvalidDoomRootFolderShort"] = (
            "Invalid DOOM Eternal root folder.",
            "Неверная папка DOOM Eternal.",
            "Carpeta de DOOM Eternal no válida."),
        ["RootSelectedButVersionNotDetected"] = (
            "Root selected, but version was not detected.",
            "Папка выбрана, но версия не была определена.",
            "Carpeta seleccionada, pero no se detectó la versión."),
        ["OutputFolderDoesNotExist"] = (
            "Output folder does not exist.",
            "Папка вывода не существует.",
            "La carpeta de salida no existe."),
        ["InvalidDoomRootFolder"] = (
            "Selected DOOM Eternal root folder is invalid. It must contain DOOMEternalx64vk.exe.",
            "Выбранная папка DOOM Eternal неверная. В ней должен быть DOOMEternalx64vk.exe.",
            "La carpeta seleccionada de DOOM Eternal no es válida. Debe contener DOOMEternalx64vk.exe."),
        ["SelectedTargetFolderInvalid"] = (
            "Selected target folder is not a valid DOOM Eternal root folder.",
            "Выбранная целевая папка не является корректной папкой DOOM Eternal.",
            "La carpeta de destino seleccionada no es una carpeta válida de DOOM Eternal."),
        ["BackupFolderInvalid"] = (
            "Selected backup folder is empty or invalid.",
            "Выбранная папка бэкапа пустая или неверная.",
            "La carpeta de copia de seguridad seleccionada está vacía o no es válida."),
        ["RestoreBackupFailed"] = (
            "Failed to restore backup: {0}",
            "Не удалось восстановить бэкап: {0}",
            "No se pudo restaurar la copia de seguridad: {0}"),
        ["VersionsJsonNotFound"] = (
            "data\\versions.json was not found.",
            "Файл data\\versions.json не найден.",
            "No se encontró data\\versions.json."),
        ["LoadVersionsFailed"] = (
            "Failed to load versions.json: {0}",
            "Не удалось загрузить versions.json: {0}",
            "No se pudo cargar versions.json: {0}"),
        ["SelectedVersionInvalid"] = (
            "Selected version is invalid.",
            "Выбранная версия неверная.",
            "La versión seleccionada no es válida."),
        ["InvalidManifestData"] = (
            "Selected version has invalid manifest data.",
            "У выбранной версии неверные manifest-данные.",
            "La versión seleccionada tiene datos de manifest no válidos."),
        ["InstalledVersionNotDetected"] = (
            "Installed DOOM Eternal version was not detected.",
            "Установленная версия DOOM Eternal не была определена.",
            "No se detectó la versión instalada de DOOM Eternal."),
        ["UnableCompareVersions"] = (
            "Unable to compare selected and installed versions.",
            "Не удалось сравнить выбранную и установленную версии.",
            "No se pudo comparar la versión seleccionada con la versión instalada."),
        ["TargetMustBeOlder"] = (
            "Selected downpatch version must be older than the installed version.",
            "Выбранная версия для даунпатча должна быть старее установленной версии.",
            "La versión seleccionada para el downpatch debe ser más antigua que la versión instalada."),
        ["GenerateFilelistFailed"] = (
            "Failed to generate filelist: {0}",
            "Не удалось создать filelist: {0}",
            "No se pudo generar el filelist: {0}"),
        ["PatchFolderSameAsGame"] = (
            "Patch files folder and DOOM Eternal folder cannot be the same folder.",
            "Папка патч-файлов и папка DOOM Eternal не могут быть одной и той же папкой.",
            "La carpeta de archivos del parche y la carpeta de DOOM Eternal no pueden ser la misma."),
        ["DoomFolderInsidePatchFolder"] = (
            "DOOM Eternal folder cannot be inside the patch files folder.",
            "Папка DOOM Eternal не может находиться внутри папки патч-файлов.",
            "La carpeta de DOOM Eternal no puede estar dentro de la carpeta de archivos del parche."),
        ["DownloadFolderIsDoomRoot"] = (
            "Use an empty folder, the original folder for this standalone version, or a patch folder already prepared by this release.",
            "Выберите пустую папку, прежнюю папку полной загрузки этой версии или папку патчей, уже подготовленную этим выпуском.",
            "Elige una carpeta vacía, la carpeta original de esta descarga completa o una carpeta de parches ya preparada por esta versión."),
        ["DownloadFolderSameAsRoot"] = (
            "Download folder cannot be the selected DOOM Eternal root folder.",
            "Папка загрузки не может совпадать с выбранной папкой DOOM Eternal.",
            "La carpeta de descarga no puede ser la carpeta seleccionada de DOOM Eternal."),
        ["DepotDownloaderPrepareFailed"] = (
            "Failed to prepare DepotDownloader: {0}",
            "Не удалось подготовить DepotDownloader: {0}",
            "No se pudo preparar DepotDownloader: {0}"),
        ["MissingGameVersion"] = ("game version", "версия игры", "versión del juego"),
        ["MissingSteamLogin"] = ("Steam account name", "логин Steam", "nombre de la cuenta de Steam"),
        ["MissingSteamPassword"] = ("Steam password", "пароль Steam", "contraseña de Steam"),
        ["MissingDoomRoot"] = ("DOOM Eternal root folder", "папка DOOM Eternal", "carpeta de DOOM Eternal"),
        ["MissingDownloadFolder"] = ("download folder", "папка загрузки", "carpeta de descarga"),
        ["MissingPatchFolder"] = ("patch files folder", "папка патч-файлов", "carpeta de archivos del parche"),
        ["MissingPrefix"] = ("* Missing: {0}", "* Не заполнено: {0}", "* Faltan: {0}"),
        ["InvalidFolderNoExe"] = (
            "Selected folder does not contain DOOMEternalx64vk.exe.",
            "В выбранной папке нет DOOMEternalx64vk.exe.",
            "La carpeta seleccionada no contiene DOOMEternalx64vk.exe."),
        ["DetectVersionFailed"] = (
            "Unable to detect installed DOOM Eternal version from DOOMEternalx64vk.exe size.",
            "Не удалось определить установленную версию DOOM Eternal по размеру DOOMEternalx64vk.exe.",
            "No se pudo detectar la versión instalada de DOOM Eternal por el tamaño de DOOMEternalx64vk.exe."),
        ["UnknownVersionRecovery"] = (
            "This installation is not recognized. EXE size: {0} bytes. Latest supported source version: {1}.\n\nSelective downpatching cannot continue with this installation. You can download a complete older version to a separate folder. Your installed game will stay unchanged.\n\nSwitch to Download All Files?",
            "Установленная версия не распознана. Размер EXE: {0} байт. Последняя поддерживаемая исходная версия: {1}.\n\nВыборочный даунпатч этой установки недоступен. Можно скачать полную старую версию в отдельную папку. Установленная игра останется без изменений.\n\nПереключиться в режим «Скачать все файлы»?",
            "No se reconoce esta instalación. Tamaño del EXE: {0} bytes. Última versión de origen compatible: {1}.\n\nNo se puede aplicar un parche selectivo. Puede descargar una versión antigua completa en otra carpeta. La instalación actual no cambiará.\n\n¿Activar Descargar todos los archivos?"),
        ["BackupRestored"] = (
            "Backup restored successfully.",
            "Бэкап успешно восстановлен.",
            "Copia de seguridad restaurada correctamente."),
        ["RestorePreparing"] = (
            "Preparing backup restoration...",
            "Подготовка восстановления бэкапа...",
            "Preparando la restauración..."),
        ["RestoreProgress"] = (
            "Restoring backup: {0}/{1} files",
            "Восстановление бэкапа: {0}/{1} файлов",
            "Restaurando copia: {0}/{1} archivos"),
        ["RestoreCurrentFile"] = ("Restoring: {0}", "Восстанавливается: {0}", "Restaurando: {0}"),
        ["RestoreCheckingVersion"] = (
            "Files restored; checking the installed version...",
            "Файлы восстановлены, проверяется версия игры...",
            "Archivos restaurados; comprobando la versión..."),
        ["WaitForRestore"] = (
            "Backup restoration is still running. Wait for it to finish before closing the application.",
            "Восстановление бэкапа ещё идёт. Дождитесь его завершения перед закрытием программы.",
            "La restauración sigue en curso. Espere a que termine antes de cerrar la aplicación."),
        ["WaitBeforeClosing"] = (
            "Please wait for preparation or cancellation and restoration to finish, then close the application.",
            "Дождитесь завершения подготовки или отмены и восстановления файлов, затем закройте приложение.",
            "Espere a que termine la preparación o la cancelación y restauración antes de cerrar la aplicación."),
        ["LegacyBackupWarning"] = (
            "This older backup has no file-integrity or restore-order information. Use it only for the installation immediately after that downpatch. Backups without a manifest may also leave added files behind.",
            "В этом старом бэкапе нет данных для проверки целостности и порядка восстановления. Используйте его только для установки сразу после соответствующего даунпатча. Бэкапы без манифеста также могут оставлять добавленные файлы.",
            "Esta copia antigua no permite verificar la integridad ni el orden de restauración. Úsala solo sobre la instalación inmediatamente posterior a ese cambio de versión. Las copias sin manifiesto también pueden dejar archivos añadidos."),
        ["DepotFailed"] = (
            "DepotDownloader failed. Exit code: {0}",
            "DepotDownloader завершился с ошибкой. Код выхода: {0}",
            "DepotDownloader falló. Código de salida: {0}"),
        ["OutputFolderEmptyAfterDownload"] = (
            "DepotDownloader finished, but output folder is empty.",
            "DepotDownloader завершился, но папка вывода пустая.",
            "DepotDownloader terminó, pero la carpeta de salida está vacía."),
        ["DownloadedExecutableMissing"] = (
            "The selected game executable was not downloaded. The installation was not changed.",
            "Исполняемый файл выбранной версии не был скачан. Установленная игра не изменена.",
            "No se descargó el ejecutable seleccionado. La instalación no cambió."),
        ["DownloadedExecutableMismatch"] = (
            "The downloaded executable does not match the selected version. The installation was not changed.",
            "Скачанный EXE не соответствует выбранной версии. Установленная игра не изменена.",
            "El ejecutable descargado no coincide con la versión seleccionada. La instalación no cambió."),
        ["SourceVersionChanged"] = (
            "The installed version changed during the download. The patch was not applied. Select the game folder again before retrying.",
            "Установленная версия изменилась во время загрузки. Патч не применён. Перед повтором заново выберите папку игры.",
            "La versión instalada cambió durante la descarga. No se aplicó el parche. Seleccione de nuevo la carpeta del juego antes de reintentar."),
        ["DepotDownloaderMissing"] = (
            "DepotDownloader.exe is missing. Restart EternalDownpatcher to install it before opening the main window.",
            "DepotDownloader.exe отсутствует. Перезапустите EternalDownpatcher: загрузчик будет установлен до открытия главного окна.",
            "Falta DepotDownloader.exe. Reinicia EternalDownpatcher para instalarlo antes de abrir la ventana principal."),
        ["DepotSetupTitle"] = ("Preparing DepotDownloader", "Подготовка DepotDownloader", "Preparando DepotDownloader"),
        ["DepotDownloading"] = (
            "Downloading DepotDownloader from GitHub...",
            "Скачивание DepotDownloader с GitHub...",
            "Descargando DepotDownloader de GitHub..."),
        ["DepotInstalling"] = (
            "Installing DepotDownloader...",
            "Установка DepotDownloader...",
            "Instalando DepotDownloader..."),
        ["DepotCancelling"] = ("Cancelling. Please wait...", "Отмена. Подождите...", "Cancelando. Espera..."),
        ["DepotCheckingUpdates"] = (
            "Checking DepotDownloader updates on GitHub...",
            "Проверка обновлений DepotDownloader на GitHub...",
            "Buscando actualizaciones de DepotDownloader en GitHub..."),
        ["DepotUpdateCheckFailed"] = (
            "Could not check DepotDownloader updates: {0}. Keeping the installed version.",
            "Не удалось проверить обновления DepotDownloader: {0}. Используется установленная версия.",
            "No se pudieron buscar actualizaciones de DepotDownloader: {0}. Se mantiene la versión instalada."),
        ["DepotAlreadyUpdated"] = (
            "DepotDownloader is up to date.",
            "DepotDownloader обновлён до актуальной версии.",
            "DepotDownloader está actualizado."),
        ["DepotCheckTimeout"] = ("the check timed out", "время ожидания истекло", "se agotó el tiempo de espera"),
        ["DepotUpdateTitle"] = (
            "DepotDownloader update available",
            "Доступно обновление DepotDownloader",
            "Actualización de DepotDownloader disponible"),
        ["DepotUpdateDetails"] = (
            "Installed: {0}\nAvailable: {1}\nPublished: {2}",
            "Установлено: {0}\nДоступно: {1}\nДата выпуска: {2}",
            "Instalada: {0}\nDisponible: {1}\nPublicación: {2}"),
        ["DepotUnknownVersion"] = ("Unknown", "Неизвестно", "Desconocida"),
        ["DepotUpdateNoNotes"] = (
            "Release notes are unavailable here. Open the GitHub release for full details.",
            "Не удалось получить описание изменений. Полная информация доступна на странице релиза GitHub.",
            "Las notas no están disponibles aquí. Abre la versión en GitHub para ver todos los detalles."),
        ["DepotUpdateRelease"] = ("View release on GitHub", "Открыть релиз на GitHub", "Ver versión en GitHub"),
        ["DepotUpdateAction"] = (
            "OK downloads and installs this update. If you ignore it, you will be reminded at the next launch.",
            "OK скачает и установит обновление. При отказе напоминание появится при следующем запуске.",
            "OK descarga e instala la actualización. Si la omites, se recordará en el próximo inicio."),
        ["DepotUpdateIgnore"] = ("Ignore", "Пропустить", "Omitir"),
        ["DepotUpdateSuccess"] = (
            "DepotDownloader was updated successfully.",
            "DepotDownloader успешно обновлён.",
            "DepotDownloader se actualizó correctamente."),
        ["WelcomeLog"] = (
            "Welcome to EternalDownpatcher.",
            "Добро пожаловать в EternalDownpatcher.",
            "Bienvenido a EternalDownpatcher."),
        ["SelectVersionLog"] = (
            "Select a version manually.",
            "Выберите версию вручную.",
            "Selecciona una versión manualmente."),
        ["SelectRootFolderLog"] = (
            "Select DOOM Eternal root folder.",
            "Выберите папку DOOM Eternal.",
            "Selecciona la carpeta de DOOM Eternal."),
        ["WorkingFolderLog"] = ("Working folder: {0}", "Рабочая папка: {0}", "Carpeta de trabajo: {0}"),
        ["DefaultPatchFolderLog"] = (
            "Default patch files folder: {0}",
            "Папка патч-файлов по умолчанию: {0}",
            "Carpeta predeterminada de archivos del parche: {0}"),
        ["LoadedVersionsLog"] = ("Loaded versions: {0}", "Загружено версий: {0}", "Versiones cargadas: {0}"),
        ["VersionsSourceLog"] = ("Versions source: {0}", "Источник версий: {0}", "Fuente de versiones: {0}"),
        ["CheckingVersionData"] = (
            "Checking game versions on GitHub...",
            "Фоновая проверка версий игры на GitHub...",
            "Comprobando versiones del juego en GitHub en segundo plano..."),
        ["VersionDataReady"] = (
            "Game versions and filelists are up to date.",
            "Версии игры и списки файлов актуальны.",
            "Las versiones del juego y las listas de archivos están actualizadas."),
        ["VersionDataOlder"] = (
            "The cached or downloaded catalog is older than the bundled catalog. Keeping the current version list.",
            "В кэше или на GitHub найден более старый каталог. Используется текущий список версий.",
            "El catálogo en caché o descargado es anterior al incluido. Se mantiene la lista actual."),
        ["AmbiguousBuild"] = (
            "Several Steam builds share this EXE. The launcher and install metadata do not identify one build. Use Download All Files for a separate copy.",
            "Несколько сборок Steam используют этот EXE. По лаунчеру и данным установки нельзя однозначно определить сборку. Для отдельной копии выберите Download All Files.",
            "Varias compilaciones de Steam comparten este EXE. El lanzador y los metadatos no identifican una compilación. Usa Download All Files para una copia separada."),
        ["CompleteTargetDownloadWarning"] = (
            "This source build requires every file of the target version. The download may be as large as a complete game copy.",
            "Для даунпатча с этой сборки нужны все файлы целевой версии. Объём загрузки может соответствовать полной копии игры.",
            "Esta compilación requiere todos los archivos de la versión de destino. La descarga puede ocupar tanto como el juego completo."),
        ["VersionDataCancelled"] = (
            "Cancelled or timed out.",
            "Отмена или истекло время ожидания.",
            "Cancelado o se agotó el tiempo de espera."),
        ["VersionDataFallback"] = (
            "Could not update game data; keeping the local data. {0}",
            "Не удалось обновить данные игры; остаются локальные данные. {0}",
            "No se pudieron actualizar los datos del juego; se conservan los datos locales. {0}"),
        ["VersionLog"] = (
            "EternalDownpatcher version: {0}",
            "Версия EternalDownpatcher: {0}",
            "Versión de EternalDownpatcher: {0}"),
        ["DownloadFolderDoesNotExistCreate"] = (
            "Download folder does not exist.\n\nCreate it now?",
            "Папка загрузки не существует.\n\nСоздать её сейчас?",
            "La carpeta de descarga no existe.\n\n¿Crearla ahora?"),
        ["PatchFolderDoesNotExistCreate"] = (
            "Patch files folder does not exist.\n\nCreate it now?",
            "Папка патч-файлов не существует.\n\nСоздать её сейчас?",
            "La carpeta de archivos del parche no existe.\n\n¿Crearla ahora?"),
        ["CreateDownloadFolder"] = ("Create download folder", "Создать папку загрузки", "Crear carpeta de descarga"),
        ["CreatePatchFolder"] = (
            "Create patch files folder",
            "Создать папку патч-файлов",
            "Crear carpeta de archivos del parche"),

        // Settings dialog
        ["Settings"] = ("Settings", "Настройки", "Configuración"),
        ["Downpatcher"] = ("Downpatcher", "Даунпатчер", "Downpatcher"),
        ["DownpatchSettings"] = ("Installed game downpatching", "Даунпатч установленной игры", "Revertir el juego instalado"),
        ["BackupSettingsNote"] = (
            "Saves the files that Downpatch or Upgrade replaces.",
            "Сохраняет файлы, которые будут заменены при откате или обновлении игры.",
            "Guarda los archivos que se reemplazan al cambiar de versión."),
        ["Appearance"] = ("Appearance", "Оформление", "Apariencia"),
        ["Info"] = ("Info", "Инфо", "Info"),
        ["Cancel"] = ("Cancel", "Отмена", "Cancelar"),
        ["ApplicationLanguage"] = ("Application language", "Язык приложения", "Idioma de la aplicación"),
        ["SeasonalSnow"] = ("Seasonal snow", "Сезонный снег", "Nieve de temporada"),
        ["FestiveSnowDescription"] = (
            "Show falling snow from December 15 through January 7.",
            "Показывать падающий снег с 15 декабря по 7 января.",
            "Mostrar nieve del 15 de diciembre al 7 de enero."),
        ["RememberAccount"] = (
            "Remember Steam account name",
            "Запоминать логин Steam",
            "Recordar el nombre de la cuenta de Steam"),
        ["RememberAccountOnWarning"] = (
            "Remember your Steam account name on this computer? Anyone with access to settings.json can read it.",
            "Запомнить логин Steam на этом компьютере? Любой, у кого есть доступ к settings.json, сможет его прочитать.",
            "¿Quieres recordar el nombre de tu cuenta de Steam en este equipo? Cualquier persona con acceso a settings.json podrá leerlo."),
        ["DepotDownloaderVersion"] = (
            "DepotDownloader version 1.2",
            "Версия DepotDownloader: 1.2",
            "Versión de DepotDownloader: 1.2"),
        ["HelpText"] = (
            "If you run into a problem or a bug using Downpatcher, request help on MDSR Discord or ping/DM me if needed.",
            "Если у вас возникла проблема или вы столкнулись с багом, напишите в Modern DOOM Speedrunning Discord или пинганите/напишите мне в лс.",
            "Si tienes un problema con EternalDownpatcher, pide ayuda en el Discord de Modern DOOM Speedrunning)"),
        ["Contact"] = (
            "mr.shadowq5 on discord if you need me.",
            "Связаться со мной: mr.shadowq5 в Дискорде. Меня нет в МАКС.",
            "Contacto: mr.shadowq5 en Discord"),
    };
}
