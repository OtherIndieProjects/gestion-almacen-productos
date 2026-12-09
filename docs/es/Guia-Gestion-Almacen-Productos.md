# Guía Gestión almacén de productos — Manual para novatos

**Fecha:** 2026-12-08 (Europe/Madrid) · Release **1.0.0**  
**Producto:** GestionAlmacenProductos (cliente PC WPF + Android)  
**Público:** quien **no** sabe logística ni códigos GS1.  
**Fuente:** `docs/es/Guia-Gestion-Almacen-Productos.md` · **PDF:** `docs/Guia-Gestion-Almacen-Productos.pdf`  
**Servidor:** Logi Compass — guía `docs/es/Guia-Logi-Compass.md` (en el repo logi-compass)

UI amigable: menú lateral, formulario de ubicar, **(i)** en cada campo y pantalla crítica.  
El stock **vive en Logi Compass**; esta app es la cara del almacén de productos (mapa + ubicar/sacar).

---

## Índice

1. [Antes de empezar](#a-antes-de-empezar)
2. [Glosario](#b-glosario)
3. [Relación con Logi Compass](#b2-relación-con-logi-compass)
4. [Pantallas una a una](#c-pantallas-una-a-una)
5. [Flujos de punta a punta](#d-flujos-de-punta-a-punta)
6. [Anexo](#e-anexo)

---

# A. Antes de empezar

## A.1 Qué es

**GestionAlmacenProductos** es la consola de almacén para artículos con código de barras (EAN, DUN, GS1…).

| Pieza | Qué hace |
| --- | --- |
| **PC (oficina)** | Login, crear almacenes, mapa, ubicar, mover ocupante, sacar, historial, registros, chat, inventario Logi, marca |
| **Android (campo)** | Login, catálogo import, leer GS1/cámara, ubicar (cantidad/lote), sacar plaza, chat |
| **Logi Compass** | Materiales, códigos, stock, auditoría, chat multi-app, aduanas, compras/ventas |

No mezcla campas de vehículos: solo sitios con tipo **Almacén**.

## A.2 Requisitos

1. Servidor **Logi Compass** en marcha (API típica `http://127.0.0.1:5088`).  
2. Migración de **códigos de barras** aplicada en Logi.  
3. Usuario con permisos de almacén / stock (y opcionales de auditoría / usuarios).

## A.3 Arranque

1. Arranque **Servidor** Logi.  
2. Abra `GestionAlmacenProductos.PC.exe` (o la APK).  
3. En **Conexión**: URL + usuario + contraseña → **Entrar**.  
4. Pulse **(i)** junto al título o a cada campo si no entiende un concepto.

## A.4 Primera vez (cero datos)

1. **Almacenes** → crear uno (nombre, filas × columnas). Se crean ubicaciones en Logi.  
2. Opcional en Logi **Maestros → Materiales → Códigos…**: asociar EAN/DUN.  
3. **Estado** → Leer código o escribir EAN/DUN → fila/puesto → **Ubicar**.  
4. Si el código no existía, se da de alta al ubicar.

## A.5 Catálogo de la app (PC → móvil)

El catálogo (`catalog.json`) es **local por dispositivo**. Los operarios solo ven almacenes/materiales incluidos.

1. En PC (Admin/Gerente): **Catálogo** → marcar almacenes/materiales → **Guardar**.  
2. **Exportar…** → guarda `catalog.json` y lo copia al portapapeles.  
3. En Android: **Catálogo** → pegar JSON o abrir el archivo → **Importar**.  
4. Sin importar, un operario en el móvil verá **cero almacenes**.

## A.6 Confirmación e idempotencia

Ubicar, liberar plaza, crear almacén, herramientas de inventario (reconciliar / borrar código / postear conteo), importar catálogo, reset de marca y logout piden **confirmación**, bloquean el botón en vuelo y muestran OK al terminar. Los movimientos de stock llevan `Idempotency-Key` por acción de negocio (retry 401 reutiliza la misma key).

## A.7 Chat entre apps

El **Chat** usa la API/hub de Logi (`/api/v1/internal/chat/*`, `/hubs/chat`). Productos y Vehículos (y otras apps) hablan entre sí vía el servidor; no hay P2P. Permisos: `Chat.Read` (ver) y `Chat.Post` (enviar/DM). Cada mensaje muestra el origen (`clientApp`: `productos` / `vehiculos`). Tras renovar el token JWT, el hub se reengancha solo.

Tras el login, la app se suscribe a **todos** los canales visibles del hub para toasts/badges; cambiar o cerrar la ventana de chat solo cambia el historial REST del canal activo (no corta las notificaciones en vivo). El hub vive en el puerto interno (`5088`), no en el portal.

## A.8 Inventario Logi (PC)

Botón **Inventario**: bajo mínimo, reconciliar stock, listar lotes, listar/borrar códigos de barras (elige el código en el combo), crear conteo cíclico y postearlo (con `Idempotency-Key`). La **alta de lotes** se hace en Logi (p.ej. recepción); esta app lista y usa el lote al ubicar.

---

# B. Glosario

| Término | En corto |
| --- | --- |
| **EAN-13 / GTIN-13** | 13 dígitos de la **unidad de consumo** (lo que suele llevar el producto suelto). |
| **DUN-14 / GTIN-14** | 14 dígitos de la **caja / unidad logística**. |
| **ITF-14** | Cómo se **imprime** el DUN-14 en barras. No es un «EAN-14» oficial. |
| **GTIN** | Familia de códigos 8–14 dígitos con dígito de control. |
| **GS1-128** | Código con datos extra: lote (AI 10), caducidad (17), cantidad (30/37)… |
| **SSCC** | Código de **bulto de expedición**. No se ubica como artículo en una plaza. |
| **Plaza / fila / puesto** | Hueco en la rejilla del almacén. |
| **Ubicar / Corregir** | Poner o ajustar cantidad en una plaza (movimiento en Logi). |
| **Sacar** | Vaciar la plaza (stock vuelve a la raíz del almacén). |
| **Mover a** | Si la plaza está ocupada por otro artículo, destino libre para el ocupante. |
| **(i)** | Botón de ayuda: qué es, para qué sirve, error típico. |

## B2. Relación con Logi Compass

| En Logi Compass | En esta app |
| --- | --- |
| Maestros / Códigos… / RF | Registro y lectura GS1 del artículo |
| Stock y ubicaciones | Mapa + ubicar / sacar |
| Auditoría | Prefijo `productos:` en motivos de movimiento |
| Tipo Campa / Nave | **No** se listan aquí |
| Tipo **Almacen** | Sí: solo estos almacenes |

---

# C. Pantallas una a una

Pulse **(i)** en el título de cada pantalla o en el campo.

| Pantalla | Para qué | Cómo empezar |
| --- | --- | --- |
| **Conexión** | URL Logi, login, permisos visibles | Probar servidor → Entrar |
| **Almacenes** | Crear rejilla Almacen (filas×columnas) | Nombre + filas + columnas → Crear |
| **Estado** | KPI, formulario ubicar/sacar, lista actual | Leer código o rellenar EAN/DUN |
| **Etiquetas** | Etiqueta global GS1 (toda la ficha) o simbología suelta; pegatina / A6-A5 / DIN A4 | Leer código → modo/estilo/orientación → tamaño → vista previa → Imprimir |
| **Mapa** | Vista visual libres/ocupados y zonas | Orientarse; el stock se mueve en Estado |
| **Historial** | Movimientos ubicar/sacar de la app | Filtrar por EAN/descripción |
| **Registros** | Aparcamientos + auditoría Logi (si permiso) | Filtrar / exportar CSV-JSON |
| **Usuarios** | Lectura de usuarios Logi | Requiere User.Read |
| **Empresa** | Marca white-label (nombre, logo, colores) | Carpeta `branding/` o editor |

## C.1 Ubicar (detalle)

1. **Almacén** del tipo Almacen.  
2. **EAN-13** y/o **DUN-14** (basta uno válido).  
3. **Descripción** (obligatoria si el código es nuevo).  
4. **Cantidad**, **fila**, **puesto**.  
5. Si sale plaza ocupada → **Mover a fila/puesto** libres.  
6. **Ubicar / Corregir**.  

Al cambiar el lote, la cantidad que se propone es la de ese lote, no la suma de la plaza. Si el EAN o el DUN ya pertenece a otro artículo, no se ubica: hay que usar el código de ese artículo o dar de alta otro código.

**Leer código:** pregunta a Logi; puede rellenar lote/caducidad en notas si viene en GS1-128.  
**SSCC:** mensaje de bulto; no use Ubicar como si fuera un EAN.

## C.2 Etiquetas (oficina)

### Modo etiqueta global (recomendado)

1. **Lea código** para resolver el material en Logi (obligatorio: hace falta el materialId).  
2. Modo **Etiqueta global (GS1)** → estilo:
   - **Pasaporte** — todo lo rellenado (nombre, código, UoM, EAN, DUN/pack, HS, origen…).
   - **Trade item** — unidad de venta.
   - **Caja / outer** — ITF-14.
   - **Unidad logística** — SSCC abajo (norma GS1).
3. Orientación **vertical** u **horizontal** (landscape: texto a la izquierda, códigos a la derecha).  
4. Tamaño (50×30 … A6/A5 GS1, 100×150, 4×6 in, DIN A4 o mm libres). La tipografía se ajusta sola; si no cabe, la app ofrece el tamaño recomendado.  
5. **Vista previa** → **Imprimir…** (Windows).  
El PNG compuesto lo genera Logi (`/materials/{id}/label.png`).

### Modo simbología suelta

1. Pegue o lea un código.  
2. Elija simbología (auto: 13→EAN-13, 14→ITF-14/DUN) y tamaño.  
3. Vista previa → Imprimir. Logi solo pinta el código (`/labels.png`); esta pantalla añade textos locales.

## C.3 Android

Misma idea en campo: EAN/DUN + fila/puesto + enviar.  
Sacar, mover ocupante, crear almacenes e **imprimir etiquetas** → **consola PC**.

---

# D. Flujos de punta a punta

## D.1 Primera ubicación con EAN-13

1. Conexión → login.  
2. Crear almacén 3×5.  
3. Estado → pegar EAN-13 válido → descripción → fila 1 puesto 1 → Ubicar.  
4. Comprobar en lista/mapa.

## D.2 Caja con DUN-14

1. Indicar DUN-14 (14 dígitos).  
2. Cantidad = unidades que deja en la plaza (p. ej. 12 si es una caja de 12 y así lo quiere).  
3. Ubicar.

## D.3 GS1-128 con lote / caducidad

1. **Leer código** con cadena `(01)…(10)LOTE(17)AAMMDD…`.  
2. Revisar notas/lote rellenados.  
3. Completar plaza → Ubicar.

## D.4 Plaza ocupada

1. Ubicar en una plaza que ya tiene otro artículo.  
2. Error → rellenar **Mover a** con plaza libre.  
3. Volver a Ubicar: el ocupante se traslada y el nuevo queda en la plaza.

## D.5 Sacar

1. Fila y puesto del artículo.  
2. Si hay un código escrito, se saca solo ese artículo. Si el código está vacío, la confirmación de toda la plaza vacía la celda.  
3. **Sacar de la plaza** → confirmar.  
4. La plaza queda libre del artículo sacado (o entera, si se confirmó toda la plaza).

## D.6 Historial y export

1. Historial: movimientos de esta app.  
2. Registros: con Audit.Verify, más eventos Logi + export.

## D.7 Imprimir etiqueta global / EAN / DUN

1. Etiquetas → **Leer código** (material Logi).  
2. Modo **Etiqueta global** → estilo Pasaporte → orientación vertical → medio 100×150 (o A6).  
3. Vista previa (debe mostrar nombre, UoM, EAN, DUN si existen) → Imprimir.  
4. Alternativa: modo simbología suelta para un solo EAN-13/ITF-14 en pegatina 50×30.

---

# E. Anexo

## E.1 Checklist día 1

- [ ] Servidor Logi en marcha  
- [ ] Login OK en Productos  
- [ ] Almacén tipo Almacen creado  
- [ ] Primera ubicación EAN o DUN  
- [ ] Probar Leer código  
- [ ] Probar plaza ocupada + Mover a  
- [ ] Probar Sacar  

## E.2 Permisos útiles (Logi)

| Acción en la app | Permiso típico en Logi |
| --- | --- |
| Crear almacén / ubicaciones | Warehouse / Location |
| Ubicar / sacar / mover | Stock |
| Ver usuarios | User.Read |
| Exportar auditoría completa | Audit.Verify |
| Marca | Gestión local (PC) |

## E.3 Errores frecuentes

| Mensaje | Qué hacer |
| --- | --- |
| Código EAN/DUN inválido | 13 o 14 dígitos con dígito de control correcto |
| Plaza ocupada | Rellenar «Mover a» con plaza libre |
| Destino ocupado | Elegir otra plaza libre |
| SSCC | No ubicar como artículo; es bulto |
| Sin sesión / 403 | Login o pedir rango/permisos en Logi |
| Servidor no responde | Arrancar Host; revisar URL/puerto |

## E.4 Fuera de alcance

Compras, ventas, picking de pedidos, facturas, Studio SAP → **Logi Compass** (guía novatos del servidor).  
Campas de vehículos → **GestionAlmacenVehiculos** (otro programa).

## E.5 Ayuda (i)

En el PC, el botón circular **i** abre un texto corto: qué es, utilidad, cuándo usarlo y error típico.  
Úselo siempre que un campo (EAN, DUN, Mover a…) no le resulte familiar.
