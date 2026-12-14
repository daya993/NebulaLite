# Nébula Lite 1.8.3 — Chrome Autofill Compatibility & Library Polish

## Corrección
- Solucionado `no such table: autofill_profiles` mediante detección de esquema en `Web Data` antes de consultar datos.
- Agregado soporte para `addresses` + `address_type_tokens` de Chromium actual, esquemas transitorios `local_addresses` / `contact_info` y el esquema heredado `autofill_profiles`.
- Lee valores de campo normalizados para nombre, correo, teléfono y dirección.
- El asistente habilita las categorías disponibles; se eliminó el estado deshabilitado fijo de las casillas.

## Interfaz
- Refinada la navegación lateral, jerarquía tipográfica y espaciado de Biblioteca.
- Barra de búsqueda con icono y superficie redondeada; contador en cápsula.
- Tarjetas con bordes suaves, acento visual y hover discreto.
- Historial agrupado por hoy, ayer, semana, mes y meses anteriores.
- Estados vacíos y tamaños de las tarjetas adaptados al redimensionamiento.

## Pruebas y compatibilidad
- Validada la integridad estructural del proyecto y del paquete.
- No se ha ejecutado compilación real de WinForms en este entorno porque no hay .NET SDK disponible. Compilar en Windows con .NET 10 SDK y WebView2 Runtime.
