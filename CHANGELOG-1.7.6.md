# Nébula Lite 1.7.6 — Mantener pestañas cargadas

- Añadida la opción Configuración → General → Mantener todas las pestañas cargadas.
- Cada pestaña visitada puede conservar su propia vista WebView2, DOM, JavaScript, sesión de app, audio y estado.
- Las vistas se crean bajo demanda al visitar cada pestaña, evitando un pico de RAM al restaurar muchas pestañas.
- Al cambiar de pestaña, la vista anterior se oculta y se conserva; no se navega a la URL de la nueva pestaña ni se destruye la página anterior.
- Navegación, títulos, favicons, descargas y zoom por sitio se asocian con la vista y la pestaña correctas.
- El modo Mantener todas las pestañas cargadas queda como predeterminado; el modo Ahorro de RAM sigue disponible como opción para reducir consumo.
- Al desactivar Mantener todas las pestañas cargadas, se destruyen las vistas inactivas y se conserva la vista actual.
- Las vistas de fondo no se suspenden al minimizar cuando el modo de pestañas cargadas está activado.
- En el modo de pestañas cargadas, el vídeo continúa en su pestaña de fondo; el PiP automático al cambiar de pestaña se reserva al modo Ahorro de RAM. El mini-reproductor manual sigue disponible.

La compilación y el comportamiento multi-WebView deben verificarse con `build.bat` en Windows. Cada vista adicional aumenta el uso de memoria de Chromium.


## Mantenimiento de pestañas 1.7.6

- Añadido estado de navegación por pestaña para que cambiar de pestaña no vuelva a iniciar una navegación que todavía está cargando.
- El historial y la supresión de entradas repetidas se gestionan por pestaña, no con una bandera global compartida entre todas las vistas.
- El CSS personalizado se aplica a páginas de pestañas en segundo plano sin depender del estado de página de inicio de la pestaña activa.
- La opción Mantener todas las pestañas cargadas conserva las vistas WebView2 visitadas mientras Nébula permanece abierto. Al cerrar el navegador, se restauran URLs y perfil, no el estado volátil de JavaScript.

- `Mantener todas las pestañas cargadas` queda activado por defecto en instalaciones sin preferencia previa; sigue siendo desactivable desde Configuración → General.
- El estado de navegación ahora se controla por pestaña: una página que continúa cargando en segundo plano no se vuelve a navegar al seleccionarla.
- El historial suprime entradas solo para la navegación restaurada o de atrás/adelante de esa pestaña, evitando que una carga en segundo plano interfiera con el historial de otra.
