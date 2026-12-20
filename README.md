# Gestión almacén de productos

Programa de escritorio y Android para el almacén de productos. Sirve para crear la nave, ver el mapa de huecos, leer un código, ubicar, corregir, mover y sacar mercancía.

El stock, los materiales y las cuentas viven en [Logi Compass](https://github.com/OtherIndieProjects/logi-compass). Este programa es el puesto del almacén. No habla con la campa de vehículos ni con el puesto de operarios: los tres se encuentran en el servidor.

![Tipo de producto](docs/presentacion/01-tipo-producto.png)

La presentación con capturas está en [`docs/es/presentacion.md`](docs/es/presentacion.md). El manual para quien empieza está en [`docs/es/Guia-Gestion-Almacen-Productos.md`](docs/es/Guia-Gestion-Almacen-Productos.md) y en el [PDF](docs/Guia-Gestion-Almacen-Productos.pdf).

En el PC, el botón **(i)** explica cada pantalla: qué es, para qué sirve y el error más habitual.

## Qué hace este puesto

La primera vez pide el tipo de producto: genéricos, alimentación, químicos o farmacia. Ese tipo decide qué se ve en la ficha. Se puede cambiar después en **Tipo de producto**.

- **Almacenes.** Crea la nave. Al elegir un hueco se guarda su zona: temperatura, ausencia de alérgeno, clase y cantidad máxima.
- **Estado.** Ubicar, corregir, mover y sacar. El gráfico resume el stock.
- **Etiquetas.** Imprime EAN, DUN, GS1 y QR en la impresora de este puesto. La báscula también se configura aquí.
- **Ubicaciones.** Mapa, zonas, ocupación y Excel de diseño. El Excel cambia el plano; el stock se mueve desde Estado.
- **Ficha y frío.** Temperatura, alérgenos, número ONU, clase de almacenamiento o serie, según el tipo de producto. La sonda se elige de la lista de dispositivos. Las excursiones de temperatura aparecen con su estado.
- **Historial, registros, usuarios y empresa.** Consulta de movimientos, cuentas que este puesto puede ver, y nombre y logo.

Este puesto solo trabaja con almacenes de productos. Las campas de vehículos se gestionan en su propio programa.

## Requisitos

- Servidor Logi Compass en marcha. Por defecto, `http://127.0.0.1:5088`.
- Un usuario de Logi Compass con permiso para ver stock. Para ubicar hace falta también permiso de ajuste, traspaso y gestión de ubicaciones.

## Descargas

| | Archivo |
| --- | --- |
| Windows | [`dist/pc/GestionAlmacenProductos.PC.exe`](dist/pc/GestionAlmacenProductos.PC.exe) |
| Android | [`dist/android/com.gestionalmacenproductos-Signed.apk`](dist/android/com.gestionalmacenproductos-Signed.apk) |

Los binarios de `dist/` se generan al compilar. Un clon del repositorio puede no traerlos todavía.

## Uso

1. Arranque el servidor de Logi Compass.
2. Abra el ejecutable o instale la APK.
3. Indique la dirección del servidor, el usuario y la contraseña.

En el móvil, el operario solo ve los almacenes y materiales del catálogo que se importó en ese aparato. El catálogo se prepara en el PC, con una cuenta de administración o gerencia, y se exporta. Sin esa importación, el móvil muestra la lista vacía. El catálogo de productos no se usa en la campa de vehículos.

## Nombre y logo

Por defecto la interfaz muestra **Productos**. Para otra empresa, deje junto al ejecutable una carpeta `branding/` con `branding.json` y `logo.png`.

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

La solución es `GestionAlmacenProductos.sln`. El cliente de PC usa .NET 8 y Android usa .NET 9.
