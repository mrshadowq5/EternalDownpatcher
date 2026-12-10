# Cómo descargar una versión anterior de DOOM Eternal

[English](../DOCUMENTATION.md) · [Русский](../ru/DOCUMENTATION-RU.md) · [Español](DOCUMENTATION-ES.md) · [Acerca del proyecto](../../README.md)

[Elegir un modo](#start) · [Descargar otra copia](#separate) · [Aplicar un parche](#existing) · [Iniciar sesión en Steam](#steam) · [Restaurar archivos y pedir ayuda](#support)

<a id="start"></a>

## Elige un modo

Si quieres probar una versión antigua y seguir jugando a la que ya tienes, elige **Descargar todo**. Tendrás otra copia en una carpeta aparte. Para cambiar la versión de una instalación existente, elige **Aplicar parche**. La primera vez se abre el modo de descarga completa. En los siguientes inicios, el programa recuerda el último modo que usaste.

Elige **Actualizar** para pasar de una instalación reconocida a una versión más reciente. El selector de carpetas muestra las instalaciones de Steam y las copias conocidas. En **Configuración → Archivos del juego**, activa **Reutilizar los archivos del juego instalado** para aprovechar los archivos que coincidan durante una actualización o descarga completa.

Necesitas conexión a internet, una cuenta de Steam que tenga DOOM Eternal y espacio para la descarga. Antes de aplicar un parche, cierra el juego, espera a que Steam termine de actualizarlo y deja espacio para la copia de seguridad.

Al arrancar, EternalDownpatcher crea la carpeta `DOWNPATCH_FILES` si hace falta. Para descargar el juego utiliza DepotDownloader y lo instala desde GitHub si todavía no lo tienes. Puedes cancelar la instalación o volver a intentarlo si falla. Cuando haya una actualización del descargador, verás las versiones, la fecha, las notas y un enlace a la publicación. Pulsa **OK** para instalarla. Con **Omitir**, o si cierras la ventana, el aviso volverá en el próximo inicio. Si estás descargando el juego, el aviso espera hasta que termine. Si falla la búsqueda de actualizaciones, puedes seguir usando el descargador instalado.

<a id="separate"></a>

## Descarga una copia aparte

1. Elige **Descargar todo** y la **Versión del juego** que quieras. Puedes hacerlo aunque aún no tengas el juego instalado.
2. Elige una **Carpeta de descarga** vacía para esa copia. Introduce tu nombre de cuenta y contraseña de Steam, pulsa **Descargar** y confirma el acceso si te lo pide Steam Guard.
3. Espera al mensaje de que la descarga ha terminado. El programa comprueba los archivos de esa versión y crea `steam_appid.txt`.
4. Deja Steam abierto con la cuenta que tiene el juego y ejecuta `DOOMEternalx64vk.exe` desde la carpeta de descarga. También puedes añadir ese ejecutable a tu biblioteca como juego ajeno a Steam.

Para reanudar una descarga interrumpida, elige **la misma versión y la misma carpeta**. Si el registro indica que hay un archivo inesperado, guárdalo en otro sitio o empieza la descarga en otra carpeta vacía.

<a id="existing"></a>

## Aplica un parche a tu instalación

1. Elige **Aplicar parche**, pulsa **Seleccionar carpeta de DOOM Eternal** y abre la carpeta que contiene `DOOMEternalx64vk.exe`. Cuando el programa reconozca la versión instalada, selecciona una anterior de la lista.
2. En **Configuración → Archivos del juego**, la opción **Crear una copia de seguridad antes de aplicar el parche** viene activada. Para el primer parche con la versión 1.3.4, elige una **Carpeta de archivos** vacía, por ejemplo `DOWNPATCH_FILES`. La carpeta del parche y la del juego deben estar separadas, sin que una contenga a la otra. Después puedes reutilizar esa carpeta para otros parches. Si el programa rechaza una carpeta antigua con archivos, elige una nueva.
3. Introduce tu nombre de cuenta y contraseña de Steam. Pulsa **Aplicar downgrade**, revisa los datos y confirma. El programa comprueba la descarga y la versión instalada, guarda los archivos que va a reemplazar y aplica el parche. Espera al mensaje de que ha terminado.

Si desactivas **Crear una copia de seguridad antes de aplicar el parche**, el descargador escribirá directamente en la carpeta del juego. Si se interrumpe, repite la operación con la misma versión y la copia de seguridad desactivada. Al terminar una actualización directa, las copias anteriores de esa instalación dejan de servir para restaurarla desde el programa.

**Validar archivos** pide a DepotDownloader una comprobación adicional que puede alargar la descarga. En una actualización directa está siempre activada. En el modo Descargar todo la casilla está desactivada. Durante una descarga o un parche, el botón principal se pone rojo y cambia a **Cancelar**. Si lo pulsas, espera a que el registro confirme la cancelación.

<a id="steam"></a>

## Inicia sesión en Steam

En ambos modos debes introducir el nombre de cuenta con el que inicias sesión en Steam. El nombre público de tu perfil puede ser distinto. Si Steam Guard te envía un código por correo o te da uno en el autenticador, escríbelo en la ventana que se abre. Si Steam pide que apruebes el acceso desde el móvil, hazlo en la aplicación de Steam. DepotDownloader usa una sola sesión para descargar los ocho paquetes del juego.

Para que aparezca tu nombre de cuenta al abrir el programa, ve a **Configuración → Archivos del juego**, marca **Recordar el nombre de la cuenta de Steam** y pulsa **OK**. Para borrarlo, desmarca la casilla y pulsa **OK** otra vez. Introduce la contraseña en cada sesión. Al actualizar desde una versión antigua, el programa elimina los campos de acceso obsoletos y conserva el idioma, el tema y la preferencia de copia de seguridad. DepotDownloader gestiona su propia sesión de Steam. Steam Guard puede volver a pedirte confirmación en otra descarga.

<a id="support"></a>

## Restaura una copia de seguridad

Cierra el juego y pulsa **Restaurar copia**. Si el programa te lo pide, elige la carpeta del juego. Después selecciona la carpeta `EternalDownpatcher_Backup_…` completa y revisa ambas rutas antes de confirmar. Si has aplicado varios parches, empieza por la copia más reciente y sigue en orden inverso.

Guarda juntos `eternaldownpatcher-backup.json` y la subcarpeta `files`. Conserva también la carpeta `.DepotDownloader` del juego, donde se guarda el historial de los parches. La copia recupera los archivos reemplazados y quita los que añadió el parche. Las partidas guardadas y el perfil de Steam se guardan aparte. Si has modificado un archivo después del parche, la versión 1.3.4 detiene la restauración e indica qué archivo es. Con copias antiguas hay menos comprobaciones. Sin el manifiesto, el programa no puede identificar los archivos añadidos por el parche.

Si un parche con copia de seguridad falla o se cancela mientras reemplaza archivos, el programa intenta recuperar los originales. Si la recuperación falla, conserva la carpeta de la copia que aparece en el mensaje de error.

### Si algo falla

- **El programa no reconoce la versión.** Comprueba que la carpeta elegida contiene `DOOMEternalx64vk.exe`. El programa busca el tamaño del ejecutable en el catálogo y comprueba otros archivos si hace falta. Puedes descargar una copia aparte si tienes una versión desconocida o modificada. Si Steam actualizó el juego durante la descarga del parche, vuelve a seleccionar la carpeta del juego.
- **La descarga se ha detenido.** Lee las últimas líneas del registro y comprueba si Steam Guard espera confirmación. Revisa los datos de acceso, la conexión y el espacio libre.
- **La descarga ha terminado, pero el juego no arranca.** Copia el registro con el icono del portapapeles. El programa oculta la contraseña y los códigos de Steam Guard que hayas introducido. En el hilo **DE Downpatcher Support**, indica la versión del juego, tu tarjeta gráfica, la versión del controlador y qué ocurre al arrancar. También puedes escribir a **mr.shadowq5** en Discord. [Discord de Modern DOOM Speedrunning](https://discord.gg/dtDa9VZ)
