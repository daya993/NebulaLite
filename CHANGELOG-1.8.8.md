# Nébula Lite 1.8.8 — Animación de inicio

## Nueva pantalla de bienvenida
- Añadida una animación de inicio original de Nébula con fondo oscuro, resplandor violeta, partículas sutiles y órbitas animadas.
- El isotipo aparece con una escala elástica, seguido del nombre NÉBULA y el lema TU ESPACIO · TU NAVEGADOR.
- Línea de progreso y fundido de salida para dar paso a la ventana principal.
- Implementada con GDI+ y Timer de WinForms, sin recursos remotos ni segundo WebView2.
- El navegador inicia su carga asíncrona detrás de la pantalla; la animación no espera al motor para empezar.
- Opción para activar/desactivar desde Configuración → General. Activada por defecto para instalaciones nuevas.
- Si la animación falla al mostrarse, Nébula registra una advertencia y muestra el navegador normalmente.

## Compatibilidad
- Conserva los ajustes existentes: `ShowStartupAnimation` se agrega con valor predeterminado `true` cuando no existe en `settings.json`.
- Los datos de perfil, contraseñas, marcadores, historial y sesiones no se modifican.
