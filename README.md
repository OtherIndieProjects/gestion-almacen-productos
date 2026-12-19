# Gestión almacén de productos

Cliente de escritorio y Android para ubicar productos (EAN-13, DUN-14 y lectura GS1) en plazas de almacén.

Trabaja contra [Logi Compass](https://github.com/OtherIndieProjects/logi-compass): el servidor guarda materiales, códigos de barras, stock y auditoría. Esta aplicación es la cara del almacén de productos (mapa, ubicar, corregir, mover y sacar).

![Tipo de producto](docs/presentacion/01-tipo-producto.png)

Presentación con capturas: [`docs/es/presentacion.md`](docs/es/presentacion.md).

## Guía para novatos

- Markdown: [`docs/es/Guia-Gestion-Almacen-Productos.md`](docs/es/Guia-Gestion-Almacen-Productos.md)
- PDF: [`docs/Guia-Gestion-Almacen-Productos.pdf`](docs/Guia-Gestion-Almacen-Productos.pdf)

En el PC, el botón **(i)** explica cada pantalla y campo (qué es, para qué sirve, error típico).

## Requisitos

- Servidor **Logi Compass** en marcha (API en `http://127.0.0.1:5088` por defecto), con la migración de códigos de barras aplicada.
- Usuario con permisos de almacén / stock (`Stock.Read`; para ubicar: `Stock.Adjust` + `Stock.Transfer` + `Location.Manage`).

## Descargas

| | Archivo |
| --- | --- |
| Windows (oficina) | [`dist/pc/GestionAlmacenProductos.PC.exe`](dist/pc/GestionAlmacenProductos.PC.exe) |
| Android (campo) | [`dist/android/com.gestionalmacenproductos-Signed.apk`](dist/android/com.gestionalmacenproductos-Signed.apk) |

## Uso

1. Arranca el servidor de Logi Compass.
2. Abre el `.exe` o instala la APK.
3. Inicia sesión con tu usuario de Logi.

En el PC: **Ubicaciones** (mapa, Excel Layout/Ocupación/Plano), leer un código, ubicar cantidad, mover/sacar, historial, **Chat** (mediado por Logi, compatible con GestionAlmacenVehiculos), **Inventario** (bajo mínimo, reconcile, lotes, barcodes, conteos) e **imprimir etiquetas** (EAN/DUN/GS1/QR). El Excel importa solo diseño de zonas (nunca stock).

La primera vez el puesto pide el tipo de producto: genéricos, alimentación, químicos o farmacia. Se cambia en **Tipo de producto**. **Ficha y frío** guarda temperatura, alérgenos, ONU, clase de almacenamiento o serie, según ese tipo. En **Almacenes**, al elegir un hueco, se guarda su zona: temperatura, sin alérgeno, clase y cantidad máxima.

**Catálogo local** (`catalog.json`): limita qué almacenes/materiales ven los operarios. En PC, Admin/Gerente puede editar y **Exportar** el JSON; en Android, **Catálogo → Importar** (pegar o archivo). Sin importar, el móvil del operario verá cero almacenes. Los almacenes usan `SiteKind = Almacen` (no campas de vehículos).

API de aplicación: `WarehousePlacementMapper.PutawayAsync` / `ClearSlotAsync` (vocabulario de producto). Móvil: `ApiClient.PlaceProductAsync` → putaway; `ScanAsync` → `/rf/scan`.

Los binarios de `dist/` se generan con publish (`build-pc.ps1` / `dotnet publish …Mobile`); no hace falta que existan en el clon hasta compilar.

## Personalizar nombre y logo

Por defecto la interfaz muestra **Productos**. Para otra empresa, deja junto al `.exe` una carpeta `branding/`:

```
branding/
  branding.json
  logo.png
```

Ejemplo de `branding.json`:

```json
{
  "productName": "MiEmpresa",
  "brandDisplay": "MI EMPRESA",
  "appTitle": "MiEmpresa · Almacén",
  "tagline": "PC · Logi Compass",
  "accent": "#1C69D4",
  "accentDeep": "#0653B6",
  "logoFileName": "logo.png"
}
```

## Compilar

```powershell
.\build-pc.ps1
dotnet publish src\GestionAlmacenProductos.Mobile\GestionAlmacenProductos.Mobile.csproj `
  -c Release -f net9.0-android -p:AndroidPackageFormat=apk -o dist\android
```

Solución: `GestionAlmacenProductos.sln` (.NET 8 PC / .NET 9 Android).
