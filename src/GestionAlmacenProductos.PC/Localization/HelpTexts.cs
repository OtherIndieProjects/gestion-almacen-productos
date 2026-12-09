namespace GestionAlmacenProductos.PC.Localization;

/// <summary>Textos de ayuda (i) para novatos. Qué es, para qué sirve, cuándo usarlo, error típico.</summary>
internal static class HelpTexts
{
    public static class Keys
    {
        public const string Connection = "page.connection";
        public const string Warehouses = "page.warehouses";
        public const string Current = "page.current";
        public const string Map = "page.map";
        public const string History = "page.history";
        public const string Registros = "page.registros";
        public const string Users = "page.users";
        public const string Brand = "page.brand";

        public const string ServerUrl = "field.serverUrl";
        public const string WarehouseCreate = "field.warehouseCreate";
        public const string Ean13 = "field.ean13";
        public const string Dun14 = "field.dun14";
        public const string Quantity = "field.quantity";
        public const string Description = "field.description";
        public const string Slot = "field.slot";
        public const string MoveTo = "field.moveTo";
        public const string Notes = "field.notes";
        public const string Scan = "field.scan";
        public const string Park = "field.park";
        public const string Unpark = "field.unpark";
        public const string Labels = "page.labels";
        public const string LabelCode = "field.labelCode";
        public const string LabelFormat = "field.labelFormat";
        public const string LabelMedia = "field.labelMedia";
        public const string LabelPrint = "field.labelPrint";
        public const string LabelGlobal = "field.labelGlobal";
    }

    private static readonly Dictionary<string, (string Title, string Body)> Es = new(StringComparer.Ordinal)
    {
        [Keys.Connection] = (
            "Conexión a Logi Compass",
            "Esta app no guarda el stock sola: se conecta al servidor Logi Compass (API). " +
            "Indique la URL (p. ej. http://127.0.0.1:5088), usuario y contraseña de Logi. " +
            "Sin sesión no podrá ubicar ni sacar productos. " +
            "Error típico: URL mal escrita o servidor apagado."),

        [Keys.Warehouses] = (
            "Almacenes de productos",
            "Aquí solo aparecen sitios con tipo Almacén (no Campas de vehículos). " +
            "Al crear, se generan filas y puestos (ubicaciones) en Logi. " +
            "Es la rejilla donde ubicará EAN/DUN. " +
            "Error típico: buscar aquí un almacén tipo Campa creado para vehículos."),

        [Keys.Current] = (
            "Estado y ubicar",
            "Ve qué hay en cada plaza y ubica o saca artículos. " +
            "Use EAN-13 (unidad) o DUN-14 (caja). Si la plaza está ocupada por otro artículo, use «Mover a». " +
            "Leer código consulta Logi (/rf/scan) y rellena campos. " +
            "Error típico: ubicar sin código válido o sin plaza libre."),

        [Keys.Map] = (
            "Mapa del almacén",
            "Vista en rejilla de filas y puestos: libres u ocupados. " +
            "Sirve para orientarse visualmente; la ubicación real se confirma en Estado. " +
            "Puede colorear zonas locales (Excel de layout). " +
            "Error típico: creer que pintar el mapa mueve el stock (no lo hace)."),

        [Keys.History] = (
            "Historial",
            "Movimientos de ubicar y sacar hechos desde esta app (trazas productos: en Logi). " +
            "Útil para saber quién puso qué y cuándo. " +
            "Error típico: esperar aquí compras o ventas de Logi (eso está en el servidor)."),

        [Keys.Registros] = (
            "Registros y auditoría",
            "Combina ubicaciones de producto y, si tiene permiso Audit.Verify, eventos de Logi. " +
            "Puede exportar CSV/JSON. " +
            "Error típico: no ver maestros porque falta el permiso de auditoría."),

        [Keys.Users] = (
            "Usuarios",
            "Lista de usuarios de Logi (solo lectura). " +
            "La alta y los permisos se gestionan en Logi Compass → Cuentas. " +
            "Error típico: no ver la lista sin permiso User.Read."),

        [Keys.Brand] = (
            "Marca / empresa",
            "Nombre, colores y logo de su empresa en esta consola (white-label). " +
            "No cambia Logi ni los datos de stock. " +
            "Se guarda junto al EXE o en AppData."),

        [Keys.ServerUrl] = (
            "URL del servidor",
            "Dirección HTTP del Host de Logi Compass (API interna). " +
            "En el mismo PC suele ser http://127.0.0.1:5088. " +
            "En red use la IP del servidor y el puerto publicado. " +
            "Error típico: https o puerto de cliente Avalonia en lugar del Host."),

        [Keys.WarehouseCreate] = (
            "Crear almacén (filas × columnas)",
            "Nombre visible + número de filas y puestos. " +
            "Se crea en Logi con tipo Almacén y ubicaciones Row/Position. " +
            "Ejemplo: 5 filas × 10 columnas = 50 plazas. " +
            "Error típico: filas o columnas en 0."),

        [Keys.Ean13] = (
            "EAN-13 (unidad de consumo)",
            "Código de barras de 13 dígitos del producto (GTIN-13) con dígito de control. " +
            "Es el que suele llevar la unidad de venta al cliente. " +
            "Obligatorio si no indica DUN-14 (basta uno de los dos). " +
            "Error típico: 12 o 14 dígitos, o dígito de control incorrecto."),

        [Keys.Dun14] = (
            "DUN-14 / ITF-14 (caja logística)",
            "Código de 14 dígitos (GTIN-14) de la unidad logística (caja, agrupación). " +
            "ITF-14 es solo la simbología de barras que lo imprime; no existe un «EAN-14» oficial. " +
            "Útil cuando recibe mercancía por cajas. " +
            "Error típico: confundirlo con el EAN-13 de la unidad suelta."),

        [Keys.Quantity] = (
            "Cantidad absoluta de la plaza",
            "Es el stock que debe quedar en esa plaza, no un incremento que se suma a lo que ya hay. " +
            "Si la plaza tiene 10 y escribes 4, quedan 4 y el resto vuelve a la raíz del almacén. " +
            "Los decimales se truncan (no se redondea hacia arriba). " +
            "Si escanea un DUN con factor de caja en Logi, el servidor puede sugerir unidades; aquí confirma el número final. " +
            "Error típico: creer que el número se añade al stock actual, o dejar 0."),

        [Keys.Description] = (
            "Descripción del producto",
            "Nombre legible (modelo / descripción). " +
            "Si el código es nuevo, se usa al dar de alta el material en Logi. " +
            "Error típico: dejarlo vacío en un código desconocido."),

        [Keys.Slot] = (
            "Fila y puesto",
            "Plaza física en la rejilla del almacén (como coordenadas). " +
            "Debe existir dentro de las filas/columnas del almacén. " +
            "Error típico: puesto 0 o fuera de rango."),

        [Keys.MoveTo] = (
            "Mover a (plaza ocupada)",
            "Si la plaza destino ya tiene otro artículo, indique aquí una plaza libre. " +
            "La app traslada al ocupante y luego ubica el suyo. " +
            "Obligatorio cuando aparece el error de plaza ocupada. " +
            "Error típico: elegir otra plaza también ocupada."),

        [Keys.Notes] = (
            "Notas / lote",
            "Texto libre; si lee un GS1-128 con lote (AI 10) o caducidad (AI 17), puede rellenarse solo. " +
            "Queda en la traza del movimiento. " +
            "No sustituye al código de barras."),

        [Keys.Scan] = (
            "Leer código",
            "Consulta a Logi qué es el código (EAN, DUN, GS1-128, QR…). " +
            "Rellena EAN/DUN y puede avisar si es SSCC (bulto de expedición: no se ubica en plaza). " +
            "Si el código no existe, se dará de alta al ubicar. " +
            "Error típico: pegar un SSCC y esperar un artículo de catálogo."),

        [Keys.Park] = (
            "Ubicar / Corregir",
            "Deja en la plaza la cantidad absoluta del producto (el número sustituye al stock disponible, no se suma). " +
            "Crea movimientos en Logi con prefijo productos: para auditoría. " +
            "Error típico: plaza ocupada sin rellenar «Mover a», o esperar que la cantidad se añada a la que ya hay."),

        [Keys.Unpark] = (
            "Sacar de la plaza",
            "Vacía el puesto: el stock vuelve a la raíz del almacén en Logi. " +
            "Use fila y puesto del artículo a sacar. " +
            "Error típico: sacar una plaza ya vacía."),

        [Keys.Labels] = (
            "Etiquetas de almacén",
            "Dos modos: etiqueta global (Logi pinta toda la ficha del material, tipografía adaptada al rectángulo, vertical/horizontal) " +
            "o simbología suelta (un solo código). Estilos GS1: pasaporte, trade item, caja ITF-14 y unidad logística con SSCC. " +
            "Error típico: modo global sin haber leído un material de Logi."),

        [Keys.LabelCode] = (
            "Código a imprimir",
            "Número o cadena GS1 que irá en la etiqueta. " +
            "Use «Leer código» para rellenar desde Logi (lote, caducidad, partida…) y enlazar el materialId de la etiqueta global. " +
            "Error típico: pegar un SSCC y esperar un EAN de unidad."),

        [Keys.LabelFormat] = (
            "Simbología",
            "Solo en modo simbología suelta: auto elige según longitud (13→EAN-13, 14→ITF-14/DUN). " +
            "ITF-14 es la barras del DUN-14; no existe un EAN-14 oficial. " +
            "QR/DataMatrix sirven para Digital Link o cadenas GS1 largas."),

        [Keys.LabelMedia] = (
            "Tamaño del medio",
            "Pegatina, térmica, caja, 4×6 in, A6/A5 GS1 o DIN A4 con varias etiquetas. " +
            "En etiqueta global la tipografía se reduce para que quepa todo; si no cabe, Logi sugiere un tamaño mayor. " +
            "Error típico: plantilla A4 en un rollo térmico estrecho."),

        [Keys.LabelPrint] = (
            "Imprimir",
            "Abre el diálogo de Windows: elija impresora y bandeja. " +
            "Se respetan copias y el tamaño de la plantilla. " +
            "Error típico: cancelar el diálogo o no tener drivers instalados."),

        [Keys.LabelGlobal] = (
            "Etiqueta global",
            "Logi genera un PNG compuesto con todos los campos rellenados del material (nombre, código, UoM, EAN, DUN/pack, HS, origen…). " +
            "Elija estilo (pasaporte / trade item / caja / logística) y orientación vertical u horizontal. " +
            "Error típico: pedir tradeItem sin GTIN de unidad o casePack sin GTIN-14."),
    };

    public static (string Title, string Body) Get(string key) =>
        Es.TryGetValue(key, out var t)
            ? t
            : ("Ayuda", "No hay texto de ayuda para esta clave.");
}
