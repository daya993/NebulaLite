# Nébula Lite 1.7.3

## Compatibilidad gráfica
- El modo predeterminado desactiva únicamente la composición de páginas por GPU (`--disable-gpu-compositing`) para reducir la exposición a fallos del compositor en controladores antiguos/inestables.
- Se mantiene la posibilidad de que WebView2 use rutas aceleradas no relacionadas con el compositor, incluida la decodificación de vídeo, si el runtime y el controlador lo admiten.
- `--gpu-hardware` fuerza la ruta de composición normal para pruebas comparativas.
- `--disable-gpu` sigue disponible como fallback completo de software.

## Zoom por sitio
- Se guarda un porcentaje por host en `%APPDATA%\NebulaLite\settings.json`.
- El zoom se registra al cambiarlo desde los controles de Chromium (por ejemplo Ctrl+rueda o Ctrl++/Ctrl+-).
- Al navegar, recargar, cambiar de pestaña o reiniciar, se vuelve a aplicar el zoom del sitio.
- Los valores se limitan a 50–200%; el zoom general es el valor predeterminado para hosts nuevos.
- El mini-player ya no fuerza el zoom a 100%, evitando sobrescribir la preferencia de la página.

## Nota de validación
El paquete fuente fue revisado estáticamente y el proyecto XML fue validado. La compilación WinForms debe confirmarse en Windows con `build.bat`.


## 1.7.4 — Stability hotfix
- Make the already user-verified `--disable-gpu` full software fallback the default graphics mode.
- Keep full hardware acceleration available only as an explicit `--gpu-hardware` diagnostic option.
- Remove the intermediate `--disable-gpu-compositing` default that did not prevent hangs on the target PC.
