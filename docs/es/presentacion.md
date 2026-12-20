# Presentación del almacén de productos

Este programa es el puesto de la nave de productos. Sirve para crear los huecos, leer un código, ubicar la mercancía y llevar la ficha y el frío. El stock y los usuarios viven en [Logi Compass](https://github.com/OtherIndieProjects/logi-compass).

La campa de vehículos y el puesto de operarios son programas aparte. Los tres se encuentran en el servidor.

Las capturas son del modo prueba con `admin`. Si la nave todavía no tiene almacenes, las listas salen vacías.

## Tipo de producto

La primera vez el puesto pregunta qué va a enseñar: genéricos, alimentación, químicos o farmacia. Genéricos muestra la ficha completa. Alimentación deja fuera el número ONU. Químicos deja fuera los alérgenos. Farmacia enseña la serie. El tipo se cambia después en **Tipo de producto**.

![Tipo de producto](../presentacion/01-tipo-producto.png)

## Conexión

Se indica la dirección del servidor, el usuario y la contraseña. La báscula y la impresora de etiquetas se configuran en este puesto, porque es aquí donde se pesan y se imprimen.

![Conexión](../presentacion/02-conexion.png)

![Sesión iniciada](../presentacion/03-sesion.png)

## Módulos

| Módulo | Qué se hace ahí |
| --- | --- |
| Almacenes | Se crea la nave. Al elegir un hueco se guarda su zona: temperatura, ausencia de alérgeno, clase y cantidad máxima. Una colocación que no encaja con esa zona se rechaza. |
| Estado | Ubicar, corregir, mover y sacar. El gráfico resume el stock. |
| Etiquetas | Se imprime EAN, DUN, GS1 o QR en la impresora del puesto. |
| Ubicaciones | Mapa de la nave, zonas y ocupación. El Excel sirve para el diseño del plano. El stock se mueve desde Estado. |
| Historial | Movimientos ya hechos. |
| Registros | Consultas de la nave. |
| Usuarios | Cuentas que este puesto puede ver. |
| Empresa | Nombre y logo. |
| Ficha y frío | Temperatura, alérgenos, ONU, clase de almacenamiento o serie, según el tipo. La sonda se elige de la lista. Si una lectura sale de la banda, se abre una excursión y el stock de ese hueco pasa a calidad. |

![Almacenes y zona del hueco](../presentacion/04-Almacenes.png)

![Estado](../presentacion/05-Estado.png)

![Etiquetas](../presentacion/06-Etiquetas.png)

![Ubicaciones](../presentacion/07-Ubicaciones.png)

![Ficha y frío](../presentacion/13-Ficha y frío.png)

![Historial](../presentacion/08-Historial.png)

El manual de uso está en [`Guia-Gestion-Almacen-Productos.md`](Guia-Gestion-Almacen-Productos.md).
