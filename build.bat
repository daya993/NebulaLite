@echo off
setlocal
cd /d "%~dp0"

rem Disable .NET CLI telemetry and first-run banners for this build process.
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
set DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
set DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true

echo ======================================
echo       NEBULA LITE 1.8.9 - BUILD x64
echo ======================================
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 10 SDK no encontrado.
  echo Instala el SDK desde: https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)
dotnet publish NebulaLite.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o "%~dp0publish"
if errorlevel 1 (
  echo.
  echo La compilacion fallo. Revisa los errores anteriores.
  pause
  exit /b 1
)
echo.
echo Compilacion lista. Abre publish\NebulaLite.exe
echo Cuenta Google y sesiones web se guardan en el perfil local de Nébula.
echo El mini-player reutiliza la vista original del video; no duplica la reproduccion.
echo El zoom se guarda por sitio en settings.json.
echo KeepTabsLoaded: activado por defecto; conserva las vistas y el estado de cada pestaña visitada; consume mas RAM.
echo Desactivalo en Configuracion ^> General para volver al modo Ahorro de RAM.
echo Animaciones ligeras y configurables: pestañas, botones, sidebar, ajustes y nueva pestaña.
echo Ctrl+Tab / Ctrl+Shift+Tab: cambiar entre pestañas.
echo Ctrl+K: paleta de comandos, pestañas abiertas y marcadores.
echo Ctrl+H: historial y biblioteca. Ctrl+J: administrador de descargas.
echo 1.8.4: biblioteca paginada (18 elementos visibles por pagina) para limitar controles nativos y evitar agotamiento de handles.
echo 1.8.5: correccion de campo readonly en el fallback de animaciones de pestañas.
echo 1.8.7: avatar de Google compartido entre la barra del navegador y la pagina nueva.
echo 1.8.7: logs por nivel/categoria, rotacion a 4 MiB, 10 archivos historicos y redaccion de datos sensibles.
echo 1.8.8: animacion de inicio original de Nebula con brillo, isotipo, wordmark y transicion de entrada.
echo 1.8.8: animacion opcional desde Configuracion ^> General; puede desactivarse para abrir directamente.
echo 1.8.9: registro como navegador de Windows para HTTP, HTTPS, HTM y HTML.
echo 1.8.9: Configuracion ^> General permite abrir Aplicaciones predeterminadas de Windows.
echo Ajustes: selector de tema con fondo opaco y fallback seguro para animaciones.
echo Asistente de Chrome: seleccion de categorias habilitada segun datos detectados.
echo Google Password Manager CSV para contrasenas; no se accede a Chrome Sync privado.
echo 1.7.8.3: desplegables y selector numerico propios, correccion de fondos negros y de maquetacion en Preferencias.
echo Diagnosticos: %APPDATA%\NebulaLite\diagnostics.log (4 MiB maximo; conserva 10 archivos rotados)
echo Perfil predeterminado: --disable-gpu (renderizado por software, modo estable confirmado).
echo Comparacion GPU completa: NebulaLite.exe --gpu-hardware
echo Modo renderizado por software: ya es el modo predeterminado.
echo Nota: tambien necesitas Microsoft Edge WebView2 Runtime.
pause
