using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GestionAlmacenProductos.Shared.Catalog;
using GestionAlmacenProductos.Shared.Dtos;
using GestionAlmacenProductos.Shared.Logi;
using Xunit;

namespace GestionAlmacenProductos.Shared.Tests;

public sealed class LotDeltaTests
{
    private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
    private static readonly Guid WarehouseId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid RootId = Guid.Parse("10000000-0000-0000-0000-000000000010");
    private static readonly Guid RowId = Guid.Parse("10000000-0000-0000-0000-000000000011");
    private static readonly Guid PosId = Guid.Parse("10000000-0000-0000-0000-000000000012");
    private static readonly Guid Pos2Id = Guid.Parse("10000000-0000-0000-0000-000000000013");
    private static readonly Guid MaterialA = Guid.Parse("20000000-0000-0000-0000-00000000000a");
    private static readonly Guid MaterialB = Guid.Parse("20000000-0000-0000-0000-00000000000b");
    private static readonly Guid LotA = Guid.Parse("30000000-0000-0000-0000-00000000000a");
    private static readonly Guid LotB = Guid.Parse("30000000-0000-0000-0000-00000000000b");
    private static readonly Guid LotC = Guid.Parse("30000000-0000-0000-0000-00000000000c");
    private static readonly Guid LotD = Guid.Parse("30000000-0000-0000-0000-00000000000d");
    private const string Ean = "4006381333931";

    [Fact]
    public async Task Putaway_pinned_lot_deltas_against_that_lot_not_the_sum()
    {
        using var session = await OpenAsync(ParkStock());

        await session.Mapper.PutawayAsync(Park(7, "A"));
        var put = Assert.Single(session.Handler.Bodies("/stock/putaway"));
        Assert.Equal(3m, put.GetProperty("quantity").GetDecimal());
        Assert.Equal(LotA, put.GetProperty("lotId").GetGuid());
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
        Assert.Empty(session.Handler.Bodies("/stock/adjustments"));

        session.Handler.Calls.Clear();
        await session.Mapper.PutawayAsync(Park(2, "A"));
        Assert.Empty(session.Handler.Bodies("/stock/putaway"));
        var down = Assert.Single(session.Handler.Bodies("/stock/location-transfers"));
        Assert.Equal(2m, down.GetProperty("quantity").GetDecimal());
        Assert.Equal(LotA, down.GetProperty("lotId").GetGuid());
        Assert.Empty(session.Handler.Bodies("/stock/adjustments"));
    }

    [Fact]
    public async Task Putaway_without_lot_deltas_against_material_total()
    {
        using var session = await OpenAsync(ParkStock());
        await session.Mapper.PutawayAsync(Park(12, null));

        var posted = session.Handler.Bodies("/stock/putaway").Sum(b => b.GetProperty("quantity").GetDecimal());
        Assert.Equal(2m, posted);
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
        Assert.Empty(session.Handler.Bodies("/stock/adjustments"));
    }

    [Fact]
    public async Task GetCurrent_shows_joined_lot_codes_and_keeps_materials_apart()
    {
        var stock = new List<object>
        {
            Stock(MaterialA, PosId, LotA, 4, "Available"),
            Stock(MaterialA, PosId, LotB, 6, "Available"),
            Stock(MaterialA, PosId, LotA, 2, "Quarantine"),
            Stock(MaterialB, PosId, LotC, 3, "Available"),
        };
        using var session = await OpenAsync(stock, twoMaterials: true);

        var rows = await session.Mapper.GetCurrentAsync();
        Assert.Equal(2, rows.Count);

        var alpha = Assert.Single(rows, r => r.Bin == "MAT-A");
        Assert.Equal(10m, alpha.Quantity);
        Assert.Equal("A,B", alpha.Lot);
        Assert.Equal(4m, alpha.LotQuantities["A"]);
        Assert.Equal(6m, alpha.LotQuantities["B"]);
        Assert.True(alpha.HasHeldStock);

        var beta = Assert.Single(rows, r => r.Bin == "MAT-B");
        Assert.Equal(3m, beta.Quantity);
        Assert.Equal("C", beta.Lot);
        Assert.False(beta.HasHeldStock);
    }

    [Fact]
    public void FindRoot_prefers_active_root_then_default()
    {
        var inactive = new LogiLocationRow { Id = Guid.NewGuid(), Kind = "Root", Code = "OLD", IsActive = false };
        var def = new LogiLocationRow { Id = Guid.NewGuid(), Kind = "Zone", Code = "DEFAULT", IsActive = true };
        var active = new LogiLocationRow { Id = Guid.NewGuid(), Kind = "Root", Code = "LIVE", IsActive = true };
        Assert.Equal(active.Id, WarehousePlacementMapper.FindRoot([inactive, def, active])!.Id);
        Assert.Equal(def.Id, WarehousePlacementMapper.FindRoot([inactive, def])!.Id);
    }

    [Fact]
    public async Task Putaway_requires_lot_stops_before_any_post()
    {
        using var session = await OpenAsync(ParkStock(), requiresLot: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Mapper.PutawayAsync(Park(4, null)));
        Assert.Equal("lot_required", ex.Message);
        Assert.Empty(session.Handler.Bodies("/stock/putaway"));
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
        Assert.Empty(session.Handler.Bodies("/stock/adjustments"));
    }

    [Fact]
    public async Task Putaway_does_not_relocate_when_root_cannot_fund()
    {
        var stock = new List<object> { Stock(MaterialB, PosId, LotC, 3, "Available") };
        using var session = await OpenAsync(stock, twoMaterials: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Mapper.PutawayAsync(ParkMove(1, null)));
        Assert.Equal("stock_sync_failed", ex.Message);
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
        Assert.Empty(session.Handler.Bodies("/stock/putaway"));
    }

    [Fact]
    public async Task Relocate_reverses_partial_transfer()
    {
        var stock = new List<object>
        {
            Stock(MaterialA, RootId, LotA, 10, "Available"),
            Stock(MaterialB, PosId, LotC, 2, "Available"),
            Stock(MaterialB, PosId, LotD, 1, "Available"),
        };
        using var session = await OpenAsync(stock, twoMaterials: true, failTransferOn: 2);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Mapper.PutawayAsync(ParkMove(1, null)));
        Assert.Equal("location_transfer_failed", ex.Message);
        var transfers = session.Handler.Bodies("/stock/location-transfers");
        Assert.Equal(3, transfers.Count);
        Assert.Equal(PosId, transfers[0].GetProperty("sourceLocationId").GetGuid());
        Assert.Equal(Pos2Id, transfers[0].GetProperty("destinationLocationId").GetGuid());
        Assert.Equal(Pos2Id, transfers[2].GetProperty("sourceLocationId").GetGuid());
        Assert.Equal(PosId, transfers[2].GetProperty("destinationLocationId").GetGuid());
        Assert.Equal(transfers[0].GetProperty("lotId").GetGuid(), transfers[2].GetProperty("lotId").GetGuid());
        Assert.Empty(session.Handler.Bodies("/stock/putaway"));
    }

    [Fact]
    public async Task Relocate_catalog_fail_closed_before_transfer()
    {
        var stock = new List<object>
        {
            Stock(MaterialA, RootId, LotA, 10, "Available"),
            Stock(MaterialB, PosId, LotC, 2, "Available"),
        };
        using var session = await OpenAsync(stock, twoMaterials: true, admin: false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Mapper.PutawayAsync(ParkMove(1, null)));
        Assert.Equal("material_not_in_catalog", ex.Message);
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
    }

    [Fact]
    public async Task ClearSlot_only_clears_the_requested_material()
    {
        var stock = new List<object>
        {
            Stock(MaterialA, PosId, LotA, 4, "Available"),
            Stock(MaterialB, PosId, LotC, 3, "Available"),
        };
        using var session = await OpenAsync(stock, twoMaterials: true);
        await session.Mapper.ClearSlotAsync(WarehouseId, 1, 1, MaterialA);
        var transfers = session.Handler.Bodies("/stock/location-transfers");
        Assert.NotEmpty(transfers);
        Assert.All(transfers, b => Assert.Equal(MaterialA, b.GetProperty("materialId").GetGuid()));
    }

    [Fact]
    public async Task ClearSlot_catalog_fail_closed_before_transfer()
    {
        var stock = new List<object>
        {
            Stock(MaterialA, PosId, LotA, 4, "Available"),
            Stock(MaterialB, PosId, LotC, 3, "Available"),
        };
        using var session = await OpenAsync(stock, twoMaterials: true, admin: false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Mapper.ClearSlotAsync(WarehouseId, 1, 1));
        Assert.Equal("material_not_in_catalog", ex.Message);
        Assert.Empty(session.Handler.Bodies("/stock/location-transfers"));
    }

    [Fact]
    public async Task CycleCount_slot_deltas_lot_without_opening()
    {
        using var session = await OpenAsync(ParkStock());
        var result = await session.Mapper.CycleCountSlotAsync(WarehouseId, MaterialA, 1, 1, 7, "A");
        Assert.Equal(4m, result.Before);
        var put = Assert.Single(session.Handler.Bodies("/stock/putaway"));
        Assert.Equal(3m, put.GetProperty("quantity").GetDecimal());
        Assert.Equal(LotA, put.GetProperty("lotId").GetGuid());
        Assert.Empty(session.Handler.Bodies("/stock/adjustments"));
        Assert.Empty(session.Handler.Bodies("/stock/counts"));
    }

    [Fact]
    public async Task CreateLot_without_endpoint_is_explicit()
    {
        using var session = await OpenAsync(ParkStock());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => session.Client.CreateLotAsync(MaterialA, "NEW"));
        Assert.Equal("lot_create_unsupported", ex.Message);
    }

    private static ProductPlacementRequest Park(int qty, string? lot) => new()
    {
        WarehouseId = WarehouseId,
        Model = "Cafe",
        Ean = Ean,
        Quantity = qty,
        Row = 1,
        Position = 1,
        Lot = lot,
    };

    private static ProductPlacementRequest ParkMove(int qty, string? lot)
    {
        var req = Park(qty, lot);
        req.MoveRow = 1;
        req.MovePosition = 2;
        return req;
    }

    private static List<object> ParkStock() =>
    [
        Stock(MaterialA, PosId, LotA, 4, "Available"),
        Stock(MaterialA, PosId, LotB, 6, "Available"),
        Stock(MaterialA, RootId, LotA, 30, "Available"),
        Stock(MaterialA, RootId, LotB, 30, "Available"),
    ];

    private static object Stock(Guid materialId, Guid locationId, Guid lotId, decimal qty, string status) => new
    {
        materialId,
        warehouseId = WarehouseId,
        quantity = qty,
        locationId,
        lotId,
        status,
    };

    private static async Task<Session> OpenAsync(
        List<object> stock,
        bool twoMaterials = false,
        bool requiresLot = false,
        bool admin = true,
        int failTransferOn = 0)
    {
        var handler = new RecordingHandler(stock, twoMaterials, requiresLot, admin, failTransferOn);
        var client = new LogiClient(new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) });
        var history = Path.Combine(Path.GetTempPath(), "productos-lot-" + Guid.NewGuid().ToString("N") + ".json");
        string? catalogPath = null;
        AppCatalogStore? catalog = null;
        if (!admin)
        {
            catalogPath = Path.Combine(Path.GetTempPath(), "productos-cat-" + Guid.NewGuid().ToString("N") + ".json");
            catalog = new AppCatalogStore(catalogPath);
            catalog.IncludeWarehouse(WarehouseId);
            catalog.IncludeMaterial(MaterialA);
        }

        var mapper = new WarehousePlacementMapper(client, history, catalog);
        client.RestoreSession("http://127.0.0.1:5999", "token", "refresh", "op", UserId, "op");
        Assert.True(await client.ValidateSessionAsync());
        return new Session(client, mapper, handler, history, catalogPath);
    }

    private sealed class Session : IDisposable
    {
        public Session(LogiClient client, WarehousePlacementMapper mapper, RecordingHandler handler, string history, string? catalogPath)
        {
            Client = client;
            Mapper = mapper;
            Handler = handler;
            History = history;
            CatalogPath = catalogPath;
        }

        public LogiClient Client { get; }
        public WarehousePlacementMapper Mapper { get; }
        public RecordingHandler Handler { get; }
        public string History { get; }
        public string? CatalogPath { get; }

        public void Dispose()
        {
            Client.Dispose();
            try { if (File.Exists(History)) File.Delete(History); } catch { /* temp */ }
            try { if (CatalogPath is not null && File.Exists(CatalogPath)) File.Delete(CatalogPath); } catch { /* temp */ }
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly List<object> _stock;
        private readonly bool _twoMaterials;
        private readonly bool _requiresLot;
        private readonly bool _admin;
        private readonly int _failTransferOn;
        private int _transferPosts;

        public RecordingHandler(List<object> stock, bool twoMaterials, bool requiresLot = false, bool admin = true, int failTransferOn = 0)
        {
            _stock = stock;
            _twoMaterials = twoMaterials;
            _requiresLot = requiresLot;
            _admin = admin;
            _failTransferOn = failTransferOn;
        }

        public List<(string Method, string Path, string Body)> Calls { get; } = [];

        public List<JsonElement> Bodies(string pathPart) =>
            Calls.Where(c => c.Path.Contains(pathPart, StringComparison.OrdinalIgnoreCase) && c.Body.Length > 0)
                .Select(c => JsonDocument.Parse(c.Body).RootElement.Clone())
                .ToList();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request.Method.Method, path, body));

            if (path.EndsWith("/me", StringComparison.Ordinal))
                return JsonOk(new
                {
                    id = UserId,
                    userName = "op",
                    roles = _admin ? new[] { "Admin" } : new[] { "Operario" },
                    permissions = new[]
                    {
                        "Stock.Adjust", "Stock.Transfer", "Location.Manage",
                        "Stock.Read", "Material.Manage", "Warehouse.Manage",
                    },
                });

            if (path.Equals("/api/v1/internal/warehouses", StringComparison.OrdinalIgnoreCase))
                return JsonOk(new[]
                {
                    new { id = WarehouseId, code = "N1", name = "Nave", siteKind = "Almacen", isActive = true, lifecycleStatus = "Active" },
                });

            if (path.Contains("/locations", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
                return JsonOk(Locations());

            if (request.Method == HttpMethod.Put && path.Contains("/locations/", StringComparison.Ordinal))
                return JsonOk(new { id = PosId, warehouseId = WarehouseId, code = "R001-P001", name = "Fila 1 Puesto 1", kind = "Position", isActive = true });

            if (path.Equals("/api/v1/internal/stock", StringComparison.OrdinalIgnoreCase))
                return JsonOk(_stock);

            if (path.StartsWith("/api/v1/internal/stock/movements", StringComparison.OrdinalIgnoreCase))
                return JsonOk(Array.Empty<object>());

            if (path.Equals("/api/v1/internal/materials", StringComparison.OrdinalIgnoreCase))
                return JsonOk(Materials());

            if (path.Contains("/lots", StringComparison.Ordinal))
            {
                if (request.Method == HttpMethod.Post)
                {
                    return new HttpResponseMessage(HttpStatusCode.NotFound)
                    {
                        Content = new StringContent("miss", Encoding.UTF8, "text/plain"),
                    };
                }

                return JsonOk(Lots());
            }

            if (path.EndsWith("/rf/scan", StringComparison.Ordinal))
                return JsonOk(new { code = Ean, kind = "GTIN", resolvedId = MaterialA, gtin = Ean });

            if (request.Method == HttpMethod.Post && path.Contains("/location-transfers", StringComparison.Ordinal))
            {
                _transferPosts++;
                if (_failTransferOn > 0 && _transferPosts == _failTransferOn)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent("location_transfer_failed", Encoding.UTF8, "text/plain"),
                    };
                }

                return JsonOk(new { });
            }

            if (path.Contains("/stock/putaway", StringComparison.Ordinal))
                return JsonOk(new { });

            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("miss", Encoding.UTF8, "text/plain"),
            };
        }

        private static object[] Locations() =>
        [
            new { id = RootId, warehouseId = WarehouseId, code = "DEFAULT", name = "Root", kind = "Root", isActive = true },
            new { id = RowId, warehouseId = WarehouseId, parentId = RootId, code = "R001", name = "Fila 1", kind = "Row", isActive = true },
            new { id = PosId, warehouseId = WarehouseId, parentId = RowId, code = "R001-P001", name = "Fila 1 Puesto 1", kind = "Position", isActive = true },
            new { id = Pos2Id, warehouseId = WarehouseId, parentId = RowId, code = "R001-P002", name = "Fila 1 Puesto 2", kind = "Position", isActive = true },
        ];

        private object[] Materials()
        {
            var rows = new List<object>
            {
                new { id = MaterialA, code = _twoMaterials ? "MAT-A" : Ean, displayName = "Alpha", isActive = true, requiresLot = _requiresLot },
            };
            if (_twoMaterials)
                rows.Add(new { id = MaterialB, code = "MAT-B", displayName = "Beta", isActive = true });
            return rows.ToArray();
        }

        private static object[] Lots() =>
        [
            new { id = LotA, materialId = MaterialA, code = "A" },
            new { id = LotB, materialId = MaterialA, code = "B" },
            new { id = LotC, materialId = MaterialB, code = "C" },
        ];

        private static HttpResponseMessage JsonOk(object payload)
        {
            var json = JsonSerializer.Serialize(payload, Json);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }
    }
}
