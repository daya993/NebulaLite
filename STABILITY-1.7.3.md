# Nébula Lite 1.7.2 — Stability and diagnostics

- Added global WinForms, AppDomain and unobserved-task exception logging.
- Added WebView2 `ProcessFailed` diagnostics. GPU process exits are recorded while WebView2 performs its automatic recovery; renderer exits trigger a reload of the active main view; repeated renderer-unresponsive events are exposed in the status text without automatically destroying the current media session.
- Added optional `--disable-gpu` startup switch for compatibility testing. Hardware acceleration remains enabled by default.
- Reduced sidebar hover timer frequency from 40 Hz to 20 Hz.

Diagnostics are written to `%APPDATA%\NebulaLite\diagnostics.log`.

To test the software-rendering compatibility path, close Nébula and run `NebulaLite.exe --disable-gpu`. This is a diagnostic comparison, not the recommended default for video playback.


## Compatibilidad GPU y zoom persistente (1.7.3)

- El modo de inicio normal aplica `--disable-gpu-compositing`: evita la composición de páginas por GPU que estaba asociada a los cierres, pero no desactiva globalmente el proceso GPU. La decodificación de vídeo acelerada puede continuar disponible según el controlador y el runtime.
- `--gpu-hardware` permite comparar con la ruta GPU completa; `--disable-gpu` conserva el fallback completo de software.
- Se añade zoom por host en `settings.json`, aplicado al finalizar cada navegación y guardado cuando el usuario cambia el zoom con los controles nativos de WebView2 (Ctrl+rueda, Ctrl++/Ctrl+-).
- Los zooms se almacenan entre 50% y 200%. El ajuste general es el valor predeterminado para sitios sin una preferencia guardada.
- Los flags de Chromium/WebView2 se usan aquí como mitigación/diagnóstico de compatibilidad; Microsoft advierte que no son una interfaz estable para producción y pueden cambiar entre versiones del Runtime.


## Stability hotfix 1.7.4

- Default graphics mode changed to full software rendering (`--disable-gpu`) because the user confirmed that this mode stopped the intermittent Windows “Not responding” hang.
- The intermediate `--disable-gpu-compositing` mode is no longer used by default because it did not resolve the issue on the target PC.
- Full hardware acceleration remains opt-in with `--gpu-hardware` for controlled diagnostics only.
- Software rendering can increase CPU usage and may reduce high-resolution/high-frame-rate video performance.
- If the window still becomes unresponsive in the default mode, collect `%APPDATA%\NebulaLite\diagnostics.log` and the Windows Reliability Monitor technical details for the same timestamp.
