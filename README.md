# Nébula Lite

**Versión de código fuente: 1.8.8 — Startup Animation**  
Navegador experimental para Windows x64 basado en WinForms y Microsoft Edge WebView2.

## Características documentadas
- Navegación por pestañas y perfil persistente.
- Biblioteca con historial, marcadores, descargas, contraseñas y autocompletado.
- Importación local compatible desde perfiles de Google Chrome.
- Importación de contraseñas mediante CSV de Google Password Manager.
- Interfaz personalizada y animación de inicio opcional.
- Diagnósticos con niveles, rotación y redacción de datos sensibles.

## Requisitos de desarrollo
- Windows 10/11 x64.
- .NET SDK 10.
- Microsoft Edge WebView2 Runtime.

## Compilar
En PowerShell, desde la carpeta que contiene `NebulaLite.csproj`:

```powershell
dotnet restore
dotnet build .\NebulaLite.csproj -c Release
```

Para publicar una carpeta autocontenida:

```powershell
dotnet publish .\NebulaLite.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
```

## Privacidad
No publiques perfiles del navegador, bases de datos personales, cookies, contraseñas exportadas ni archivos de configuración locales. Los CSV de contraseñas contienen secretos en texto legible.

## Estado de publicación
Este repositorio se está inicializando. El código fuente completo de la versión 1.8.8 debe añadirse desde el archivo fuente distribuido con el proyecto; no se debe considerar este README como una publicación del código completo.

## Licencia
No se ha especificado todavía una licencia. Hasta que el autor añada una, se aplican los derechos de autor reservados por defecto.
