# Nébula Lite 1.8.2 — Chrome Migration & Library Refresh

## Importar desde Chrome
- Detecta perfiles locales de Chrome estable, Beta y Canary.
- Importa marcadores (conserva rutas de carpetas), historial, perfiles de autocompletado y ajustes básicos de buscador/página de inicio con selección de categorías.
- Conserva las fechas originales del historial, omite entradas duplicadas y combina marcadores sin duplicar URL.
- Lee copias temporales de las bases SQLite para no modificar el perfil original.
- La sincronización de Google debe estar activada en Chrome y los datos deben haberse descargado localmente.
- Contraseñas: transferencia mediante CSV de Google Password Manager. Nébula no intenta descifrar la base `Login Data` protegida por Chrome.
- Métodos de pago, extensiones, sesiones y parte de los ajustes internos no se migran.

## Biblioteca
- Rediseño de la ventana con más espacio, jerarquía visual mejorada, tarjetas redondeadas y un panel principal de importación.
- Nueva sección Marcadores integrada con los marcadores existentes del navegador.
- Nuevo asistente para elegir perfil y categorías antes de importar.

## Compatibilidad
- Actualización de versión a 1.8.2.
- El importador SQLite usa `winsqlite3.dll` de Windows 10/11; no añade dependencias NuGet.
- No se ha probado una compilación real en este entorno; compilar en Windows con .NET 10 SDK y WebView2 Runtime.
