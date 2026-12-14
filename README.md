# Nébula Lite 1.8.8 — Animación de inicio

## Animación de inicio 1.8.8

Nébula muestra una breve pantalla de bienvenida animada al iniciar: fondo oscuro con resplandor violeta, órbitas luminosas, isotipo de Nébula, aparición del nombre y una línea de progreso. Es una animación original inspirada en la presentación cinematográfica de navegadores gaming, sin reutilizar el logotipo ni los recursos de Opera GX.

La animación se dibuja con GDI+ y un temporizador WinForms; no carga recursos web, no inicializa un segundo WebView2 y no bloquea la inicialización asíncrona del navegador. Dura aproximadamente 2,4 segundos.

Para desactivarla: **Configuración → General → Animación de inicio estilo Nébula**.

# Nébula Lite 1.8.7 — Perfil de Google y diagnóstico avanzado

## Perfil de Google y registros 1.8.7

- El botón de perfil de la barra del navegador y el acceso de la página Nueva pestaña comparten la misma foto de perfil.
- Nébula detecta la imagen del avatar que Google muestra en sus páginas de cuenta/Google/YouTube cuando hay una sesión iniciada, descarga únicamente imágenes desde dominios de imagen de Google (`googleusercontent.com` o `ggpht.com`), normaliza la imagen a PNG 128×128 y la guarda en el perfil local de Nébula.
- La foto se reutiliza en ambas ubicaciones y sobrevive al reinicio. Si Google no expone una foto detectable, se mantiene la G de respaldo. En el menú del perfil existe **Actualizar foto de perfil** para abrir Google y volver a detectarla.
- No se extraen cookies, contraseñas ni tokens, y no se suplanta la API privada de Chrome Sync. La detección se limita a la imagen que ya aparece en el DOM de una página Google abierta dentro del navegador.
- El sistema de logs ahora registra niveles DEBUG/INFO/WARN/ERROR/FATAL, categorías, hora con zona horaria, eventos de inicio/cierre, navegación, WebView2, descargas, biblioteca y perfil de Google.
- El log activo rota al alcanzar 4 MiB y se conservan hasta 10 archivos archivados. Se recortan entradas extraordinariamente grandes y se redactan parámetros de URL y campos habituales de contraseñas/tokens.
- Puedes abrir la carpeta desde **Menú principal → Abrir carpeta de registros**. También está en `%APPDATA%\NebulaLite\diagnostics.log`.


Navegador para Windows x64 basado en Microsoft Edge WebView2 (motor Chromium), con perfil persistente, pestañas, barra lateral adaptable y una interfaz WinForms dibujada a medida.

## Rediseño visual 1.8.6

- Sistema visual unificado: superficies oscuras/clara más equilibradas, acento consistente, bordes suaves, tipografía Segoe UI Variable y espaciado más amplio.
- Ventana principal: cabecera de pestañas con profundidad sutil, separadores de navegación, barra de direcciones más cómoda y pestañas con estado activo más definido.
- Nueva pestaña: composición central más limpia, buscador destacado y accesos rápidos con elevación, animación y estados de interacción.
- Configuración: ventana más amplia, navegación lateral con mejor jerarquía, encabezados reforzados y tarjetas con espacio adicional.
- Biblioteca: ventana amplia, navegación lateral personalizada, buscador enfocable, contadores en cápsula, historial agrupado y paginación conservadora de 18 elementos.
- Paleta de comandos: mayor tamaño, resultados más legibles, búsqueda con contorno de acento y cabecera con luz ambiental discreta.
- Importador de Chrome: tarjetas de categorías redondeadas y corrección de aviso duplicado en la validación.
- La interfaz mantiene foco visible, áreas de interacción amplias y animaciones reducidas cuando se desactivan.


## Estabilidad 1.8.5 — Corrección de compilación

Se corrigió el campo de animaciones de `NebulaTabItem`: ahora es mutable porque el fallback de temporizador lo desactiva durante la ejecución cuando Windows no puede crear un identificador. La paginación y las protecciones de recursos de 1.8.4 se mantienen.

## Estabilidad 1.8.4 — Preferencias y biblioteca

- Corregido el fondo del selector de temas: ahora fuerza un color opaco y ya no intenta asignar transparencias no compatibles al control WinForms.
- La biblioteca muestra un máximo de 18 registros por página en historial, marcadores, descargas, contraseñas y autocompletado. La paginación evita crear cientos o miles de controles nativos al abrir una lista grande.
- El buscador y el cambio de sección reinician la paginación sin provocar una segunda reconstrucción accidental de la lista.
- Los botones de navegación usan colores opacos, evitando transparencias en controles `Button` estándar.
- Si Windows se queda sin identificadores de ventana (`Win32Exception 1158`), la biblioteca conserva la ventana abierta en modo seguro y las animaciones se desactivan de forma local en vez de interrumpir la interfaz.
- Se mantiene la compatibilidad y los datos de biblioteca existentes; esta actualización no borra historial, contraseñas, marcadores ni perfiles.

## Corrección del importador y biblioteca 1.8.3

- Corregido el error `no such table: autofill_profiles`: el importador inspecciona el esquema SQLite real antes de consultar las tablas.
- Compatible con el esquema reciente de Chromium (`addresses` + `address_type_tokens`), el esquema transitorio (`local_addresses` / `contact_info` y sus tablas de tokens) y el esquema histórico `autofill_profiles`.
- Los valores normalizados de nombre, correo, teléfono, dirección, ciudad, provincia, código postal y país se convierten a perfiles de autocompletado de Nébula.
- Habilitadas las casillas de selección del asistente cuando la categoría existe en el perfil detectado.
- Biblioteca más refinada: barra de búsqueda integrada, contador en cápsula, navegación lateral con más aire, tarjetas redondeadas con respuesta al pasar el cursor, secciones de historial por fecha y estados vacíos mejor presentados.
- Los elementos ajustan su anchura al redimensionar la ventana.

## Migración desde Google Chrome 1.8.2

- Nuevo asistente **Importar desde Chrome**, con detección de perfiles `Default`, `Profile 1`, etc. en Chrome estable, Beta y Canary.
- Importa marcadores conservando la ruta de sus carpetas, historial con fecha de visita, perfiles de autocompletado y ajustes básicos de buscador/página de inicio desde el perfil local de Chrome.
- Puede utilizar los datos que Chrome ya sincronizó y descargó localmente cuando la sincronización de Google esté activada.
- La importación procesa una copia temporal de las bases SQLite de Chrome para no modificar el perfil original. Usa `winsqlite3.dll` de Windows para leer historial y datos de autocompletado.
- Las contraseñas se transfieren aparte mediante CSV exportado desde Google Password Manager. Nébula no intenta descifrar `Login Data` ni el cifrado ligado a la aplicación de Chrome.
- No se migran automáticamente métodos de pago, extensiones, sesiones abiertas ni ajustes internos de Chrome. Los datos que no cuentan con un formato compatible deben configurarse de nuevo en Nébula.
- **No es sincronización de Chrome en tiempo real**. Google restringió las API privadas de Chrome Sync para navegadores externos; iniciar sesión con Google en una página web no concede acceso a esos datos.

### Importar datos

1. En Chrome, inicia sesión y activa la sincronización de las categorías que quieras traer. Deja que Chrome descargue los datos en este equipo.
2. En Nébula, abre Biblioteca → Google → **Importar desde Chrome**, elige el perfil y selecciona marcadores, historial y autocompletado.
3. Para contraseñas, exporta un CSV desde [Google Password Manager](https://passwords.google.com/) y usa **Importar CSV**. Nébula protege las credenciales importadas con DPAPI.
4. También se conserva la importación de historial desde el ZIP de [Google Takeout](https://takeout.google.com/settings/takeout/custom/chrome).

## Biblioteca rediseñada 1.8.2

- Ventana más amplia, mejor espaciado, jerarquía tipográfica reforzada y navegación lateral ampliada.
- Superficies y tarjetas redondeadas, panel principal de migración con llamada a la acción y notas de privacidad visibles.
- Nueva sección **Marcadores** para buscar, abrir y eliminar elementos, compartida con los marcadores existentes de Nébula.
- El asistente de migración permite seleccionar perfil y categorías; muestra los datos detectados antes de iniciar la importación.

## Rediseño de configuración 1.7.8.1

- Reorganizada la ventana de preferencias con una cabecera más compacta, navegación lateral y pie de acciones en una cuadrícula estable.
- Corregido el diseño de las tarjetas de ajustes: etiquetas de categoría separadas de los controles, anchos adaptables y alturas ajustadas al texto para evitar superposiciones y descripciones cortadas.
- La página Apariencia usa un selector segmentado para Oscuro, Claro y Sistema, además de una paleta de acentos integrada y selector HEX.
- El selector HEX ahora usa un panel desplazable y distribución adaptable en lugar de coordenadas absolutas.
- La configuración es consciente de DPI y reorganiza las tarjetas al cambiar el tamaño de la ventana.
- Los controles ComboBox reciben el estilo de dibujo una sola vez para evitar eventos de repintado duplicados.
- El color de acento actualiza los indicadores, navegación, controles y marca del encabezado en tiempo real.

## Corrección de layout 1.7.8.1

- Sustituidos los contenedores laterales y tarjetas que mezclaban `Dock=Fill`, `Dock=Left` y `Dock=Right` por cuadrículas `TableLayoutPanel` con columnas y filas explícitas.
- Separación fija y predecible entre navegación, contenido, encabezados, descripciones y controles; evita que la prioridad Z de WinForms superponga controles.
- Las tarjetas de General, Apariencia y Privacidad usan el mismo sistema de columnas; interruptores y controles quedan centrados en celdas propias.
- El editor CSS, el selector HEX, la vista previa y el pie del selector de color utilizan filas/columnas dedicadas.
- La navegación lateral distribuye sus cuatro secciones en filas explícitas y mantiene el bloque de versión en una fila independiente.
- Ajustes de altura mínima para tarjetas de tema y color para impedir que la paleta recorte sus dos filas de muestras.

## Corrección de repintado 1.7.1

- Sistema visual unificado para barra superior, navegación, pestañas, menús contextuales, configuración y página de nueva pestaña.
- Controles de navegación dibujados a medida, iconos compactos, superficies redondeadas y estados de hover/foco discretos.
- Pestañas con contenedores redondeados, favicon, indicador de pestaña activa y cierre contextual.
- Menús emergentes con paleta sincronizada al tema, separadores personalizados y selección redondeada.
- Menú contextual propio para la barra de direcciones (cortar, copiar, pegar y seleccionar todo).
- Panel de configuración reorganizado en secciones General, Apariencia, Privacidad y CSS personalizado, con tarjetas, interruptores y selector de acento integrados.
- Página de nueva pestaña con fondo ambiental, buscador, accesos rápidos y acceso a la cuenta Google.
- Barra de pestañas lateral flotante, con apertura al acercar el cursor al borde izquierdo y opción para fijarla.
- Se elimina la franja de estado inferior para dar más espacio al contenido web.
- Tema oscuro/claro/sistema y acento personalizable.

## Funciones del navegador

- Motor Chromium mediante Microsoft Edge WebView2.
- Perfil WebView2 persistente para cookies, sesiones, caché y almacenamiento web.
- Sesión de pestañas, marcadores, descargas, restauración y atajos de teclado.
- Dos modos de administración de pestañas configurables desde Configuración → General:
  - **Ahorro de RAM (opcional):** reutiliza una sola vista WebView2 para la navegación normal. Las pestañas inactivas guardan URL e historial, pero pueden recargarse al volver y perder estado temporal.
  - **Mantener todas las pestañas cargadas (predeterminado):** cada pestaña obtiene su propia vista WebView2 la primera vez que se visita. Al cambiar de pestaña, Nébula oculta la vista anterior sin navegarla ni destruir su DOM; aplicaciones como WhatsApp Web, correo y páginas con formularios conservan su sesión, estado y posición. Las vistas se crean bajo demanda para no cargar simultáneamente todas las pestañas restauradas.
  - El modo Mantener cargadas consume más RAM y puede aumentar con cada pestaña abierta. Desactivarlo libera las vistas inactivas y vuelve al modo de una sola vista.
  - En modo Mantener cargadas, los vídeos permanecen en su pestaña de fondo; el Picture-in-Picture automático al cambiar de pestaña queda reservado al modo Ahorro de RAM. El reproductor flotante manual sigue disponible.
- Mini-reproductor de vídeo con controles para pausar/reanudar, silenciar, volver a la pestaña y cerrar. La pestaña que reproduce vídeo mantiene su vista WebView2 activa mientras está separada; esto conserva la reproducción y consume memoria adicional.
- Picture-in-Picture automático al cambiar de pestaña configurable desde General.
- Zoom persistente por sitio (por ejemplo, YouTube al 80% se conserva al cerrar y volver a abrir Nébula). Usa Ctrl+rueda del ratón o los atajos de zoom de Chromium; el valor se guarda automáticamente.
- CSS personalizado para las páginas.
- Accesos de Google: Cuenta, Gmail y Drive. Es inicio de sesión web normal, no sincronización de Chrome.

## Biblioteca del navegador 1.8.0

- **Historial persistente:** guarda páginas visitadas, con búsqueda, apertura individual, eliminación por entrada y borrado completo. Atajo `Ctrl+H`.
- **Administrador de descargas:** muestra progreso, tamaño, velocidad actual y tiempo restante estimado; permite pausar/reanudar transferencias compatibles, cancelar, abrir archivos, mostrar su ubicación y limpiar la lista sin borrar los archivos descargados. Atajo `Ctrl+J`.
- **Gestor de contraseñas:** permite añadir, editar, mostrar, copiar y eliminar credenciales. Al enviar un formulario de acceso, Nébula pregunta antes de guardar o actualizar la contraseña.
- **Cifrado local:** el almacén de contraseñas y los perfiles de autocompletado están protegidos mediante Windows DPAPI y vinculados al usuario de Windows actual. No se sincronizan con la nube ni se guardan en texto plano.
- **Perfiles de autocompletado:** permite guardar nombre, correo, teléfono, dirección, ciudad, región, código postal y país. Al enfocar un campo compatible aparece una sugerencia; el usuario debe pulsarla para rellenar. Nunca sobrescribe campos con contenido.
- **Rellenado bajo demanda:** las credenciales y los datos personales no se insertan automáticamente al cargar una página. La sugerencia aparece al enfocar un campo compatible y requiere una acción del usuario. Si hay varias cuentas guardadas para un sitio, se puede elegir cuál usar.
- **Acceso:** botón de historial en la barra de navegación, menú principal y paleta `Ctrl+K`.
- Archivos locales: `history.json`, `downloads.json`, `passwords.vault` y `autofill.vault`, dentro de `%APPDATA%\NebulaLite`. Los dos archivos `.vault` están cifrados mediante DPAPI.

> Las descargas activas no se pueden reanudar después de cerrar Nébula; el historial registra la descarga como interrumpida. La reanudación se ofrece mientras la instancia de descarga siga abierta y el servidor lo permita.

## Privacidad y telemetría

- El proyecto no incorpora SDK propio de analítica.
- `build.bat` desactiva la telemetría de .NET CLI para el proceso de compilación mediante `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
- Las cookies y los datos del perfil web se almacenan localmente.

## Requisitos

- Windows 10/11 x64.
- .NET 10 SDK x64 para compilar.
- Microsoft Edge WebView2 Evergreen Runtime instalado.

## Compilar

1. Extrae el ZIP en una carpeta local.
2. Instala el .NET 10 SDK y WebView2 Evergreen Runtime.
3. Ejecuta `build.bat`.
4. Abre `publish\NebulaLite.exe`.

El script publica una aplicación x64 autocontenida. El motor WebView2 Runtime debe estar instalado en Windows.

## Datos del usuario

- Ajustes: `%APPDATA%\NebulaLite\settings.json`
- Sesión: `%APPDATA%\NebulaLite\session.json`
- Perfil WebView2, cookies y sesiones web: `%LOCALAPPDATA%\NebulaLite\WebView2`

No borres la carpeta del perfil WebView2 si deseas conservar las sesiones iniciadas.

## Referencias de diseño

El lenguaje visual toma ideas generales de Fluent 2 (jerarquía tipográfica, espaciado y tokens coherentes), Opera GX (controles compactos, menús y paneles) y Luna Browser (personalización y flujo de navegación). Nébula mantiene su propia paleta oscura/violeta.

## Modo de pestañas cargadas (1.7.6)

`KeepTabsLoaded` se guarda en `%APPDATA%\NebulaLite\settings.json`. El valor predeterminado es `true` para conservar el estado de las pestañas desde el primer uso; puede desactivarse en Configuración → General → Mantener todas las pestañas cargadas. Con la opción activada, cada `BrowserTab` retiene una instancia de `WebView2` inicializada con el mismo `CoreWebView2Environment` y el mismo perfil persistente. Las vistas inactivas se ocultan, no se destruyen ni suspenden. Las pestañas solo se materializan cuando se visitan por primera vez. Al desactivar la opción, Nébula libera las vistas inactivas y conserva la vista de la pestaña actual.

## Verificación

El ZIP de esta entrega se valida como archivo. Este entorno no dispone de Windows Forms ni del SDK de .NET para realizar una compilación real de Windows. Ejecuta `build.bat` en Windows y revisa su salida antes de usar la versión como compilación definitiva.


## Corrección de repintado 1.7.1

- Las propiedades del icono y de los colores de los botones ahora invalidan el control y su región en el padre al cambiar.
- Se fuerza el repintado de toda la superficie de cada botón, evitando restos de iconos anteriores después de cambiar de diseño o reubicar controles.
- La resolución de fondo recorre todos los ancestros, en vez de comprobar solo el padre y el abuelo.
- Se fuerza una actualización tras reparentar controles y tras cambios de tema, fondo, texto y estado habilitado.
- Se suprimen las capas de hover/pulsación del botón nativo para que solo pinte el renderizador de Nébula.

Esta corrección de código fuente necesita probarse con `build.bat` en Windows; no se ha compilado en este entorno.


## Estabilidad 1.7.2

- Captura y registro de excepciones WinForms, AppDomain y tareas no observadas.
- Diagnóstico de fallos de procesos WebView2 mediante `CoreWebView2.ProcessFailed`.
- Perfil gráfico de compatibilidad: desactiva la composición de páginas por GPU, pero deja disponible el proceso GPU para otras rutas como la decodificación de vídeo cuando el controlador lo permita.
- Registro de cierres del proceso GPU y estado de renderizadores que no responden. WebView2 recrea automáticamente el proceso GPU en los fallos recuperables; Nébula registra el evento sin forzar recargas innecesarias.
- Si el proceso principal del navegador WebView2 termina, se indica que la aplicación debe reiniciarse.
- Registro de diagnóstico: `%APPDATA%\NebulaLite\diagnostics.log`.
- Modo de compatibilidad opcional: iniciar `NebulaLite.exe --disable-gpu` para comparar estabilidad sin aceleración GPU. No es el modo predeterminado, ya que puede aumentar el uso de CPU y afectar la reproducción de vídeo.


## Gráficos y estabilidad (1.7.4)

El modo predeterminado utiliza `--disable-gpu`, que es el modo que el usuario confirmó como estable frente a los bloqueos de Windows. No se modifica esta configuración en 1.7.5. Para comparar con aceleración completa, solo con fines de diagnóstico, inicia `NebulaLite.exe --gpu-hardware`. El modo de renderizado por software puede aumentar el uso de CPU y afectar la reproducción de vídeo de alta resolución.

Si el navegador vuelve a mostrar “No responde”, conserva el registro `%APPDATA%\NebulaLite\diagnostics.log` y consulta el Historial de confiabilidad de Windows para el evento de bloqueo ocurrido a la misma hora.


## Interfaz y movimiento (1.7.5)

- Transiciones de hover en botones e iconos con temporizadores que solo se ejecutan durante la interacción.
- Feedback animado al pasar por pestañas y revelar el control de cierre.
- Apertura/cierre de la barra lateral con easing.
- Transición horizontal corta al cambiar de sección en Configuración.
- Interruptores con animación de desplazamiento.
- Entrada escalonada de los accesos rápidos de la página nueva.
- Opción **Animaciones suaves de interfaz** en Apariencia; al desactivarla se eliminan las transiciones de la interfaz y de la página de inicio.
- Las animaciones son breves y no mantienen tareas de animación en segundo plano.

### Fix de compilación 1.7.5.1

La cadena HTML/CSS de `BuildHomeHtml` utiliza ahora una cadena raw interpolada con tres signos `$` para que las llaves consecutivas de CSS no se interpreten como cierre de interpolación C#. No se altera el diseño ni el modo gráfico estable.


## Experiencia de trabajo 1.7.8.1

- Paleta de comandos estilo Spotlight, disponible con Ctrl+K. Permite buscar acciones, pestañas abiertas y marcadores, con teclado y filtro en vivo.
- Cambio rápido de pestaña con Ctrl+Tab y Ctrl+Shift+Tab.
- Menú de configuración rápida dentro del menú principal: tema, diseño horizontal/vertical, modo compacto, animaciones, retención de pestañas y barra lateral fijada.
- Menú contextual de pestañas ampliado con recarga y silenciar/activar audio por pestaña, además de duplicar, copiar dirección y cerrar pestañas.
- Se conserva el modo gráfico estable confirmado por el usuario, el zoom por sitio, el mini-reproductor y Keep Tabs Loaded.
