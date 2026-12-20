# Guía del almacén de productos

Manual para quien empieza y todavía no conoce los códigos de barras ni el programa.

Este programa es el puesto de la nave de productos. Sirve para crear los huecos, leer un código, ubicar, mover y sacar mercancía, y llevar la ficha y el frío. El stock vive en Logi Compass. La campa de vehículos y el puesto de operarios son otros programas.

En el PC, el botón **(i)** explica cada pantalla.

## Antes de empezar

1. Arranque el servidor de Logi Compass. En el mismo PC, la dirección habitual es `http://127.0.0.1:5088`.
2. Abra el programa del PC o la aplicación Android.
3. Escriba la dirección, el usuario y la contraseña, y entre.

La cuenta necesita permiso para ver stock. Para ubicar hace falta también permiso de ajuste, traspaso y ubicaciones.

## Tipo de producto

La primera vez el puesto pregunta qué va a enseñar:

- **Genéricos.** Ficha completa.
- **Alimentación.** Temperatura y alérgenos. Sin número ONU.
- **Químicos.** Temperatura, ONU y clase de almacenamiento. Sin alérgenos.
- **Farmacia.** Serie y los datos de ese tipo.

Se cambia después en **Tipo de producto**.

## Primera vez, sin datos

1. En **Almacenes**, cree uno con nombre, filas y columnas. Los huecos se crean en Logi Compass.
2. Si el material ya existe, en Logi Compass puede asociarle el EAN o el DUN. Si el código es nuevo, el puesto lo da de alta al ubicar.
3. En **Estado**, lea o escriba el código, indique fila y puesto, y ubique.
4. En **Almacenes**, elija un hueco y guarde su zona si ese hueco tiene temperatura, alérgeno, clase o cantidad máxima.

## Pantallas

| Pantalla | Para qué sirve |
| --- | --- |
| Conexión | Dirección del servidor, usuario y contraseña. Aquí se configuran la báscula y la impresora. |
| Almacenes | Crear la nave y guardar la zona de cada hueco. |
| Estado | Ubicar, corregir, mover y sacar. El gráfico resume el stock. |
| Etiquetas | Imprimir EAN, DUN, GS1 o QR. |
| Ubicaciones | Mapa de libres y ocupados. El stock se mueve en Estado. |
| Historial | Movimientos de este puesto. |
| Registros | Consultas y, con permiso, el registro de Logi Compass. |
| Usuarios | Cuentas que este puesto puede ver. |
| Empresa | Nombre y logo. |
| Ficha y frío | Temperatura, alérgenos, ONU, clase o serie, según el tipo. La sonda se elige de la lista. Las excursiones salen con su estado. |

## Ubicar

1. Elija un almacén de productos.
2. Indique el EAN, el DUN o lea el código. Basta uno válido.
3. Si el código es nuevo, escriba la descripción.
4. Indique cantidad, fila y puesto.
5. Si la plaza está ocupada por otro artículo, indique a qué plaza libre se mueve el que estaba.
6. Confirme.

Al cambiar el lote, la cantidad que se propone es la de ese lote. Si el código ya pertenece a otro artículo, no se ubica con ese código.

Un SSCC es un bulto de expedición. No se ubica como si fuera el artículo.

## Sacar y mover

Si hay un código escrito, se saca solo ese artículo. Si el código está vacío, la confirmación vacía la plaza. Si la plaza está ocupada y hay que dejar otro artículo, primero se mueve el que estaba a una plaza libre.

## Etiquetas

En el PC, lea el código para encontrar el material. Puede imprimir la etiqueta completa del artículo o solo el código. Elija tamaño y orientación, mire la vista previa e imprima. La impresora es la de este puesto.

## Ficha y frío

La ficha guarda lo que ese tipo de producto necesita. La sonda se elige entre los dispositivos dados de alta. Si una lectura sale de la banda de temperatura, se abre una excursión. El stock de ese hueco pasa a calidad hasta que se libera, se da por dañado o se bloquea.

## Móvil

En el campo se lee el código, se indica fila y puesto, y se envía. Crear almacenes, imprimir y configurar la báscula se hace en el PC.

El operario del móvil solo ve los almacenes y materiales del catálogo importado en ese aparato. El catálogo se prepara en el PC, se exporta y se importa en Android. Sin esa importación, la lista sale vacía. Ese fichero no se usa en la campa de vehículos.

## Códigos

| Código | Qué es |
| --- | --- |
| EAN-13 | La unidad que se vende suelta. |
| DUN-14 | La caja. |
| Código con lote | Puede traer lote, caducidad o cantidad. |
| SSCC | El bulto de expedición. |

## Si algo no cuadra

| Qué ve | Qué hacer |
| --- | --- |
| Código no válido | El EAN tiene 13 dígitos y el DUN 14, con el dígito de control correcto. |
| Plaza ocupada | Indique una plaza libre para el artículo que ya estaba. |
| El servidor no responde | Arranque Logi Compass y revise la dirección y el puerto 5088. |
| El móvil no muestra almacenes | Importe el catálogo en ese aparato. |
| No puede ubicar | Pida a administración los permisos de stock y ubicaciones. |

## Qué no se hace aquí

Compras, ventas, preparación de pedidos y facturas se llevan en Logi Compass. Las campas se llevan en el programa de vehículos. El trabajo de recepción y expedición de la nave se lleva en el puesto de operarios.
