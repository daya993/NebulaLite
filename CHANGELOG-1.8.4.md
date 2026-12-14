# Nébula Lite 1.8.4 — Stability Fix

## Correcciones

- Preferencias: el selector de temas fuerza colores opacos y evita la excepción de WinForms por asignación de fondo transparente.
- Biblioteca: historial, marcadores, descargas, contraseñas y perfiles de autocompletado se muestran en páginas de 30 elementos para limitar el número de controles y handles nativos simultáneos.
- El cambio de sección y el buscador ya no disparan una reconstrucción duplicada del listado.
- Los botones de navegación usan fondos opacos compatibles con WinForms.
- Se agregó un fallback para el error de Windows 1158 al crear identificadores de ventana: la biblioteca muestra un estado seguro y las animaciones afectadas se desactivan sin cerrar la ventana.
- Las tarjetas anteriores se siguen creando y eliminando de manera explícita; los datos persistidos no se modifican.

## Diagnóstico

El registro del usuario mostraba dos problemas independientes: una excepción `ArgumentException` al construir `ThemeSelectorControl` y errores `Win32Exception (1158)` al añadir muchas tarjetas a `BrowserLibraryForm.RenderItems`. El modo gráfico por software de WebView2 era solo un mensaje informativo, no el origen de estos errores.

La validación de este paquete incluye revisión estática y comprobación del ZIP/XML. Este entorno no dispone del SDK de .NET para ejecutar una compilación real de WinForms.
