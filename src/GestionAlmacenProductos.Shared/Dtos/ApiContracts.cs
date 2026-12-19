namespace GestionAlmacenProductos.Shared.Dtos;

public sealed class LoginResponse
{
    public string Token { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
    public string Username { get; set; } = "";
}

public sealed class WarehouseDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Rows { get; set; }
    public int Columns { get; set; }
    public string SiteKind { get; set; } = "";
}

public sealed class CreateWarehouseRequest
{
    public string Name { get; set; } = "";
    public int Rows { get; set; }
    public int Columns { get; set; }
}

public sealed class ProductPlacementRequest
{
    public Guid WarehouseId { get; set; }
    public string Model { get; set; } = "";
    public string Bin { get; set; } = "";
    public string? Color { get; set; }
    public int Row { get; set; }
    public int Position { get; set; }
    public string? Notes { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Ean { get; set; }
    public string? Dun { get; set; }
    public int Quantity { get; set; } = 1;
    public string? Lot { get; set; }
    public int? MoveRow { get; set; }
    public int? MovePosition { get; set; }
}

public sealed class ProductPlacementDto
{
    public Guid Id { get; set; }
    public Guid WarehouseId { get; set; }
    public string WarehouseName { get; set; } = "";
    public string Model { get; set; } = "";
    public string Bin { get; set; } = "";
    public string? Color { get; set; }
    public int Row { get; set; }
    public int Position { get; set; }
    public string UserDisplayName { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Notes { get; set; }
    public string? StockWarning { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>La plaza tiene stock no disponible (retenido) de este material.</summary>
    public bool HasHeldStock { get; set; }
    public string? Lot { get; set; }
    /// <summary>Cantidad disponible de este material en la plaza, por código de lote. No mezcla otros materiales.</summary>
    public Dictionary<string, decimal> LotQuantities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? CommodityCode { get; set; }
}

public sealed class ActivityLogEntryDto
{
    public DateTime Utc { get; set; }
    public string UserDisplayName { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public string? WarehouseName { get; set; }
    public string? Bin { get; set; }
    public string Source { get; set; } = "";
}

public sealed class UserDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool IsActive { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = [];
}

/// <summary>Rutas de la API interna de Logi Compass.</summary>
public static class LogiApiPaths
{
    public const string Ping = "/api/v1/internal/ping";
    /// <summary>Probe anónimo (sin JWT). Preferir para “probar servidor” / auto-login.</summary>
    public const string HealthLive = "/health/live";
    public const string Login = "/api/v1/internal/auth/login";
    public const string Refresh = "/api/v1/internal/auth/refresh";
    public const string Logout = "/api/v1/internal/auth/logout";
    public const string Me = "/api/v1/internal/me";
    public const string Users = "/api/v1/internal/users";
    public const string Warehouses = "/api/v1/internal/warehouses";
    public const string Units = "/api/v1/internal/units";
    public const string UnitsEnsureDefaults = "/api/v1/internal/units/ensure-defaults";
    public const string Materials = "/api/v1/internal/materials";
    public const string Stock = "/api/v1/internal/stock";
    public const string StockMovements = "/api/v1/internal/stock/movements";
    public const string StockPutaway = "/api/v1/internal/stock/putaway";
    public const string StockLocationTransfers = "/api/v1/internal/stock/location-transfers";
    public const string StockAdjustments = "/api/v1/internal/stock/adjustments/post";
    public const string StockBelowMinimum = "/api/v1/internal/stock/below-minimum";
    public const string StockReconcile = "/api/v1/internal/stock/reconcile";
    public const string StockCounts = "/api/v1/internal/stock/counts";
    public const string AuditEntries = "/api/v1/internal/audit/entries";
    public const string AuditEntriesExport = "/api/v1/internal/audit/entries/export";
    public const string RfScan = "/api/v1/internal/rf/scan";
    public const string LabelsPng = "/api/v1/internal/labels.png";

    public static string MaterialLabelPng(Guid materialId) =>
        $"/api/v1/internal/materials/{materialId:D}/label.png";

    public static string MaterialLabelJson(Guid materialId) =>
        $"/api/v1/internal/materials/{materialId:D}/label.json";

    public static string MaterialBarcodes(Guid materialId) =>
        $"/api/v1/internal/materials/{materialId:D}/barcodes";

    public static string MaterialBarcodeById(Guid materialId, Guid barcodeId) =>
        $"/api/v1/internal/materials/{materialId:D}/barcodes/{barcodeId:D}";

    public static string MaterialLots(Guid materialId) =>
        $"/api/v1/internal/materials/{materialId:D}/lots";

    public static string StockCountPost(Guid inventoryCountId) =>
        $"/api/v1/internal/stock/counts/{inventoryCountId:D}/post";

    public static string WarehouseLocations(Guid warehouseId) =>
        $"/api/v1/internal/warehouses/{warehouseId:D}/locations";

    public static string WarehouseLocationById(Guid warehouseId, Guid locationId) =>
        $"/api/v1/internal/warehouses/{warehouseId:D}/locations/{locationId:D}";

    public static string MaterialById(Guid materialId) =>
        $"/api/v1/internal/materials/{materialId:D}";

    public const string ChatChannels = "/api/v1/internal/chat/channels";
    public const string ChatDirect = "/api/v1/internal/chat/direct";
    public const string FloorPresence = "/api/v1/internal/floor/presence";
    public const string ChatHub = "/hubs/chat";
    public const string OperationsHub = "/hubs/operations";

    public static string ChatMessages(Guid channelId) =>
        $"/api/v1/internal/chat/channels/{channelId:D}/messages";

    public static string ChatRead(Guid channelId) =>
        $"/api/v1/internal/chat/channels/{channelId:D}/read";
}

public sealed class FloorPresenceDto
{
    public Guid UserId { get; set; }
    public string Department { get; set; } = "";
    public string ClientApp { get; set; } = "";
    public DateTimeOffset SeenUtc { get; set; }
}

public sealed class ChatChannelDto
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? LastMessageUtc { get; set; }
    public int UnreadCount { get; set; }

    /// <summary>Etiqueta de lista con contador de no leídos del servidor.</summary>
    public string ListLabel => UnreadCount > 0 ? $"{Title} ({UnreadCount})" : Title;
}

public sealed class ChatMessageDto
{
    public Guid Id { get; set; }
    public Guid ChannelId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string AuthorUserName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public string? ClientApp { get; set; }
}
