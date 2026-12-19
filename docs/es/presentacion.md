# Presentación del almacén de productos

Consola de escritorio y Android para ubicar producto en la nave. El stock y los usuarios viven en [Logi Compass](https://github.com/OtherIndieProjects/logi-compass).

Las capturas son del modo prueba con `admin`. Si la nave todavía no tiene almacenes, las listas salen vacías.

## Tipo de producto

La primera vez el puesto pide qué enseña: genéricos, alimentación, químicos o farmacia. Se cambia después en **Tipo de producto**. Genéricos muestra la ficha completa. Alimentación no enseña ONU. Químicos no enseña alérgenos.

![Tipo de producto](../presentacion/01-tipo-producto.png)

## Conexión

URL del servidor, usuario y contraseña. La báscula y la impresora de etiquetas se configuran en este puesto.

![Conexión](../presentacion/02-conexion.png)

![Sesión iniciada](../presentacion/03-sesion.png)

## Módulos

| Módulo | Qué hace |
| --- | --- |
| Almacenes | Crea la nave y, al elegir un hueco, guarda su zona: temperatura, sin alérgeno, clase y cantidad máxima. |
| Estado | Ubicar, corregir, mover y sacar. El gráfico resume el stock. |
| Etiquetas | Imprime EAN, DUN, GS1 y QR en la impresora del puesto. |
| Ubicaciones | Mapa de la nave, zonas, ocupación y Excel de diseño. El Excel no mueve stock. |
| Historial | Movimientos ya hechos. |
| Registros | Consultas de la nave. |
| Usuarios | Cuentas que este puesto puede ver. |
| Empresa | Nombre y logo. |
| Ficha y frío | Temperatura, alérgenos, ONU, clase de almacenamiento o serie, según el tipo. La sonda se elige de la lista. Las excursiones salen con su estado. |

![Almacenes y zona del hueco](../presentacion/04-Almacenes.png)

![Estado](../presentacion/05-Estado.png)

![Etiquetas](../presentacion/06-Etiquetas.png)

![Ubicaciones](../presentacion/07-Ubicaciones.png)

![Ficha y frío](../presentacion/13-Ficha y frío.png)

![Historial](../presentacion/08-Historial.png)
