# Nébula Lite 1.7.8.1 — Corrección de interfaz de configuración

- Se reemplazaron layouts basados en superposición de paneles Dock por `TableLayoutPanel` con celdas explícitas.
- Se corrigieron las tarjetas de ajustes, selector de tema, paleta de acento, navegación lateral y pie de acciones.
- Se eliminaron usos de `BringToFront()` como mecanismo de composición en el cuerpo principal de configuración.
- El selector HEX y la cabecera del selector de color ahora usan cuadrículas estables para evitar controles montados.
- Se mantiene intacto el navegador principal, el modo gráfico estable, WebView2, Keep Tabs Loaded, el zoom por sitio y el mini-player.

La versión no se ha compilado en este entorno; compilar con `build.bat` en Windows para validar.
