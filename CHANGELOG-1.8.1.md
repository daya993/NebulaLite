# Nébula Lite 1.8.1 — Puente con Google

## Google Password Manager
- Nueva sección Google dentro de Biblioteca.
- Importación de CSV con columnas `url`, `username` y `password`; las credenciales se guardan usando el almacén cifrado DPAPI.
- Exportación del almacén de Nébula a CSV compatible con Google Password Manager. Si hay más de 3000 credenciales, genera archivos por partes para respetar el límite de importación de Google. La interfaz advierte que los archivos contienen contraseñas sin cifrar y recuerda eliminarlos después de la importación.
- Accesos directos a Google Password Manager y a sus instrucciones de administración.

## Historial de Google Chrome
- Importación de `Chrome/BrowserHistory.json` y `My Activity/Chrome/MyActivity.json` desde ZIP de Google Takeout o desde JSON extraído.
- Se preservan los tiempos de visita exportados y se omiten las entradas duplicadas.
- Accesos directos a Mi Actividad y a la exportación de Chrome en Google Takeout.

## Limitación de sincronización
- No se presenta como sincronización en tiempo real: Google no ofrece una API pública para que navegadores de terceros lean o escriban directamente los datos de Google Password Manager y el historial de Chrome. La transferencia requiere exportar e importar los archivos desde la cuenta de Google.
