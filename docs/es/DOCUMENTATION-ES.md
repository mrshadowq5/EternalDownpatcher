# Guía de EternalDownpatcher

[English](../DOCUMENTATION.md) · [Русский](../ru/DOCUMENTATION-RU.md) · [Español](DOCUMENTATION-ES.md) · [Acerca del proyecto](../../README.md)

[Instalación](#start) · [Copia independiente](#separate) · [Cambiar de versión](#existing) · [Steam](#steam) · [Configuración](#settings) · [Reutilizar archivos](#reuse) · [Restaurar una copia](#support) · [Actualizaciones](#updates) · [Preguntas frecuentes](#faq)

<a id="start"></a>

## Instalación y primeros pasos

Necesitas Windows 10 u 11 (x64), [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), conexión a internet y una cuenta de Steam que tenga [DOOM Eternal](https://store.steampowered.com/app/782330/DOOM_Eternal/).

1. Abre la página de la [última versión](https://github.com/mrshadowq5/EternalDownpatcher/releases/latest). En **Assets**, descarga el archivo cuyo nombre termina en `-win-x64.zip`.
2. Extrae todo el ZIP en una carpeta aparte. Mantén juntos el ejecutable, las bibliotecas y las subcarpetas.
3. Ejecuta `EternalDownpatcher.exe`. El programa descargará DepotDownloader si lo necesita.

Para cambiar el idioma, pulsa el engranaje, abre **General → Application language**, selecciona **Español** y pulsa **OK**.

#### Elige un modo

- **Descargar todo** crea una copia independiente. Este modo se selecciona cada vez que se inicia el programa. Usa una carpeta vacía fuera de las demás instalaciones y reserva espacio para todo el juego.
- **Aplicar parche** cambia una instalación existente a una versión anterior.
- **Actualizar** cambia una instalación existente a una versión más reciente.

<a id="separate"></a>

## Descarga una copia aparte

1. Elige **Descargar todo** y la **Versión del juego** que quieras. Puedes hacerlo aunque aún no tengas el juego instalado.
2. Elige una **Carpeta de descarga** vacía para la nueva copia.
3. Si ya tienes el juego, puedes pulsar **Reutilizar archivos de…** y elegir una instalación existente. El programa copia los archivos que coincidan a la carpeta de descarga y conserva los originales.
4. Introduce tu nombre de cuenta y contraseña de Steam, pulsa **Descargar** y confirma el acceso si te lo pide Steam Guard.
5. Espera al mensaje de que la descarga ha terminado. El programa comprueba los archivos de esa versión y crea `steam_appid.txt`.
6. Deja Steam abierto con la cuenta que tiene el juego y ejecuta `DOOMEternalx64vk.exe` desde la carpeta de descarga. También puedes añadir ese ejecutable a tu biblioteca como juego ajeno a Steam.

Pulsa **Verificar y abrir carpeta** para comprobar una copia existente. El programa comprueba el tamaño y el SHA-1 de cada archivo necesario con los manifiestos locales de Steam sin iniciar sesión ni modificar archivos. Si faltan manifiestos o falla la verificación, la carpeta no se abrirá. Elige **Crear una copia independiente** para descargar el juego en otra carpeta.

Para reanudar una descarga interrumpida, elige **la misma versión y la misma carpeta**. Si el registro indica que hay un archivo inesperado, guárdalo en otro sitio o empieza la descarga en otra carpeta vacía.

<a id="existing"></a>

## Cambiar la versión de una instalación

Cierra el juego y espera a que Steam termine las actualizaciones pendientes. Reserva espacio para la descarga temporal y la copia de seguridad. El programa gestiona la carpeta temporal automáticamente.

1. Elige **Aplicar parche** o **Actualizar**. El programa modificará el juego en la carpeta indicada. Si la ruta está vacía, pulsa **Elegir carpeta…**. Para cambiar de instalación, pulsa **Cambiar carpeta…**. Selecciona la carpeta que contiene `DOOMEternalx64vk.exe`. Para crear una copia aparte, usa **Descargar todo**.
2. Selecciona la **Versión de destino** y comprueba el cambio en la parte superior, por ejemplo, de **4.1** a **1.1**. Para copiar archivos compatibles de otra instalación, pulsa **Reutilizar archivos de…**. La ruta del juego de abajo no cambiará.
3. Introduce el nombre de tu cuenta de Steam y la contraseña. Pulsa **Aplicar parche** o **Actualizar**, revisa la versión actual y la de destino y confirma.
4. Espera al mensaje de finalización. Si las copias de seguridad están activadas, el programa verifica la descarga, vuelve a comprobar la versión instalada, guarda los archivos que va a reemplazar y aplica el parche.

EternalDownpatcher siempre comprueba los archivos con los manifiestos de Steam. DepotDownloader también verifica los archivos existentes al aplicar un parche directamente en la carpeta del juego, reanudar o repetir una descarga en la misma carpeta o volver a descargar archivos dañados.

Durante una descarga o un parche, el botón principal cambia a **Cancelar**. En el tema oscuro, también se pone rojo. Si lo pulsas, espera a que el registro confirme la cancelación.

> [!WARNING]
> Si desactivas **Crear una copia de seguridad antes de aplicar el parche**, el programa modificará directamente la carpeta del juego. Si se interrumpe la operación, repítela con la misma carpeta y versión de destino y con las copias desactivadas. Una vez terminada, ya no podrás restaurar las copias anteriores de esa instalación.

<a id="steam"></a>

## Inicia sesión en Steam

Introduce el nombre de cuenta con el que inicias sesión en Steam. El nombre público de tu perfil puede ser distinto. Si Steam Guard te envía un código por correo o te da uno en el autenticador, escríbelo en la ventana que se abre. Si Steam pide que apruebes el acceso desde el móvil, hazlo en la aplicación de Steam. DepotDownloader usa una sola sesión para descargar los ocho paquetes del juego.

<a id="settings"></a>

## Configuración

Pulsa el engranaje para abrir **Configuración**. Pulsa **OK** para guardar los cambios. La configuración se guarda en `%APPDATA%\EternalDownpatcher\settings.json`.

- En **Archivos del juego** puedes configurar las [copias de seguridad](#support) y la [reutilización de archivos](#reuse). Las opciones **Crear una copia de seguridad antes de aplicar el parche** y **Reutilizar los archivos del juego instalado** están activadas de forma predeterminada.
- En **General** puedes elegir el **Idioma de la aplicación** y decidir por separado si quieres recordar la carpeta del juego y el nombre de la cuenta de Steam. Del 15 de diciembre al 7 de enero, la casilla con el copo de nieve activa o desactiva la nieve. Para cambiar el tema, pulsa el sol o la luna en la ventana principal.
- **Info** muestra la versión del programa y los enlaces a GitHub y Discord.

<a id="reuse"></a>

## Reutilización de archivos

#### Reutilizar los archivos del juego instalado

En los tres modos, **Reutilizar archivos de…** elige la primera carpeta en la que se buscarán archivos compatibles. El campo inferior indica el destino. **Descargar todo** crea una copia allí. **Aplicar parche** y **Actualizar** modifican el juego de esa carpeta. Usa carpetas separadas. Para quitar la preferencia, elige **Reutilizar archivos de… → Buscar archivos compatibles automáticamente**.

Con **Origen de archivos: Automático**, el programa compara las copias de las bibliotecas de Steam y las carpetas conocidas antes de cada operación. Empieza por la carpeta que puede aportar más datos de los que faltan para la descarga o el parche. La estimación se basa en las rutas, los tamaños y los manifiestos de Steam disponibles en el equipo. Después busca los archivos que faltan en las demás copias.

La ventana muestra la carpeta que se está comprobando. El **Registro** indica la estimación, los archivos copiados de cada carpeta y lo que queda para Steam. El programa comprueba el SHA-1 de cada archivo con el manifiesto de la versión elegida antes de aceptarlo. Para crear una copia independiente necesitas espacio para el juego completo.

#### ¿Cuántos datos puedo reutilizar?

Estas estimaciones corresponden al modo **Descargar todo** con la búsqueda en discos desactivada. La única fuente de archivos es una instalación completa de **DOOM Eternal 6.66r3.2** (compilación **25216728** de Steam).

| Versión de destino | Datos reutilizables | Porcentaje del total | Datos por descargar |
|---|---:|---:|---:|
| 1.0 | 34,07 GB | 77,19 % | 10,07 GB |
| 1.1 | 36,68 GB | 77,97 % | 10,36 GB |
| 3.1 | 54,75 GB | 96,15 % | 2,19 GB |
| 5.0 | 69,59 GB | 95,40 % | 3,36 GB |
| 6.4 | 82,58 GB | 97,30 % | 2,29 GB |

El porcentaje indica qué parte de los datos de la versión de destino ya está disponible en el disco. Steam comprime los archivos, por lo que el tamaño real de la descarga puede variar.

#### Buscar en todos los discos locales al descargar o revertir

Deja esta opción desactivada si el programa ya encuentra todas tus copias. Si guardas una instalación antigua fuera de Steam, abre **Configuración → Archivos del juego** y activa la búsqueda debajo de **Reutilizar los archivos del juego instalado**. Marca las excepciones en **Unidades que se omitirán**.

En **Descargar todo** y **Aplicar parche**, el programa revisa primero las carpetas donde encontró archivos en búsquedas anteriores. Después busca lo que falta en los discos. **Actualizar** utiliza las carpetas conocidas sin explorar todos los discos.

<a id="support"></a>

## Restaura una copia de seguridad

Cierra el juego y pulsa **Restaurar copia**. Si el programa te lo pide, elige la carpeta del juego. Después selecciona la carpeta `EternalDownpatcher_Backup_…` completa y revisa ambas rutas antes de confirmar. Si has aplicado varios parches, empieza por la copia más reciente y sigue en orden inverso.

En **Configuración → Archivos del juego** puedes activar **Eliminar copias antiguas**. Esta opción está desactivada de forma predeterminada. Tras aplicar el parche correctamente, si la cadena de restauración de esa instalación tiene al menos tres copias, se borran las dos más antiguas. Si había tres, solo podrás retroceder un paso. Las copias ajenas a esa cadena se conservan.

Guarda juntos `eternaldownpatcher-backup.json` y la subcarpeta `files`. Conserva también la carpeta `.DepotDownloader` del juego, donde se guarda el historial de los parches. La copia recupera los archivos reemplazados y quita los que añadió el parche. Las partidas guardadas y el perfil de Steam se guardan aparte. Si has modificado un archivo después del parche, EternalDownpatcher detiene la restauración e indica qué archivo es. Con copias antiguas hay menos comprobaciones. Sin el manifiesto, el programa no puede identificar los archivos añadidos por el parche.

Si un parche con copia de seguridad falla o se cancela mientras reemplaza archivos, el programa intenta recuperar los originales. Si la recuperación falla, conserva la carpeta de la copia que aparece en el mensaje de error.

<a id="updates"></a>

## Actualizaciones

#### EternalDownpatcher

Si usas **1.3.4**, sigue los [pasos de instalación](#start) para actualizar manualmente. A partir de **2.0**, el programa busca actualizaciones en GitHub al iniciarse. Cuando haya una versión estable más reciente, pulsa la **flecha verde** para descargarla e instalarla. El programa se reiniciará tras la instalación. El modo **Actualizar** solo cambia la versión del juego.

#### DepotDownloader

El programa descarga DepotDownloader de GitHub si hace falta. El catálogo del juego puede indicar una versión concreta. Si es distinta de la instalada, el programa pide confirmación incluso si se trata de una versión anterior. Pulsa **OK** para instalarla u **Omitir** para conservar la actual hasta el próximo aviso. Si la comprobación falla, puedes seguir usando la versión instalada.

<a id="faq"></a>

## Preguntas frecuentes y solución de problemas

#### La descarga ha terminado, pero el juego no arranca. ¿Qué datos envío?

Comprueba que has iniciado sesión en Steam y que ejecutas la copia correcta. Copia el registro con el icono del portapapeles, elimina los datos personales y envía las líneas relevantes al hilo **DE Downpatcher Support** en el [Discord de Modern DOOM Speedrunning](https://discord.gg/dtDa9VZ). Indica el modo, la versión del juego, la tarjeta gráfica, la versión del controlador y el mensaje de error exacto.

#### ¿Por qué está desactivada la lista de versiones en Actualizar?

Primero selecciona una instalación que el programa pueda identificar. Si ya tienes la última versión compatible, no habrá versiones más recientes que elegir.

#### ¿Por qué no se reconoce mi instalación?

Comprueba que la carpeta contiene `DOOMEternalx64vk.exe`. El programa compara el tamaño del ejecutable con el catálogo y comprueba otros archivos si hace falta. Si Steam actualizó el juego durante la descarga, vuelve a elegir la carpeta. Si la versión es desconocida o está modificada, puedes [descargar una copia aparte](#separate).

#### La descarga parece haberse detenido. ¿Qué puedo comprobar?

Lee el **Registro** y comprueba si Steam Guard espera confirmación. Revisa los datos de acceso, la conexión y el espacio disponible. Verificar o copiar archivos grandes en un disco duro mecánico puede llevar varios minutos.

#### ¿Qué hago si aparece el error «The server is not reachable»?

Este error puede aparecer cuando Denuvo no consigue conectarse a sus servidores de activación.

Asegúrate de que Steam esté en modo conectado y comprueba si el cortafuegos bloquea el acceso a Internet de `DOOMEternalx64vk.exe`. Si es necesario, permite que el ejecutable se conecte a Internet en la configuración del cortafuegos y pulsa **Retry**.

> [!NOTE]
> Este error puede aparecer incluso si todos los archivos del juego se han descargado y verificado correctamente.
