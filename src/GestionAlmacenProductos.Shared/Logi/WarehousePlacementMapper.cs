using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GestionAlmacenProductos.Shared.Catalog;
using GestionAlmacenProductos.Shared.Dtos;

namespace GestionAlmacenProductos.Shared.Logi;

public sealed record SlotCycleCountResult(decimal Before, int Counted, Guid? LotId);

/// <summary>Mapea almacenes Logi y ubicaciones de producto (putaway / sacar de plaza) para la consola Productos.</summary>
public sealed class WarehousePlacementMapper
{
    private const string OccupancySeparator = " · ";
    internal const string ParkReasonPrefix = "productos:";
    internal const string UnparkReasonPrefix = "productos-unpark:";
    private const string ClearReason = "productos-clear";
    private const string LegacyParkReasonPrefix = "kngloo:";
    private const string LegacyUnparkReasonPrefix = "kngloo-unpark:";

    private readonly LogiClient _logi;
    private readonly LocalParkHistory _history;
    private readonly AppCatalogStore _catalog;

    public WarehousePlacementMapper(
        LogiClient logi,
        string? historyPath = null,
        AppCatalogStore? catalog = null)
    {
        _logi = logi;
        _history = new LocalParkHistory(historyPath);
        _catalog = catalog ?? new AppCatalogStore();
    }

    public LogiClient Client => _logi;

    public AppCatalogStore Catalog => _catalog;

    public async Task<List<WarehouseDto>> GetWarehousesAsync(CancellationToken ct = default)
    {
        var warehouses = await _logi.ListWarehousesAsync("Almacen", ct);
        var source = warehouses
            .Where(IsOperationalAlmacen)
            .ToList();
        source = _catalog.FilterWarehouses(
            source,
            w => w.Id,
            adminBypass: _logi.IsAdminOrGerente).ToList();

        var result = new List<WarehouseDto>(source.Count);
        foreach (var wh in source)
        {
            var locations = await _logi.ListLocationsAsync(wh.Id, ct);
            var (rows, cols) = InferGrid(locations);
            result.Add(new WarehouseDto
            {
                Id = wh.Id,
                Code = wh.Code,
                Name = wh.Name,
                SiteKind = wh.SiteKind,
                Rows = rows,
                Columns = cols,
            });
        }

        return result;
    }

    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseRequest req, CancellationToken ct = default)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length < 1 || req.Rows < 1 || req.Columns < 1)
            throw new InvalidOperationException("invalid_warehouse");

        var code = MakeWarehouseCode(name);
        var created = await _logi.CreateWarehouseAsync(code, name, "Almacen", ct);
        await EnsureGridAsync(created.Id, req.Rows, req.Columns, ct);
        _catalog.IncludeWarehouse(created.Id);
        var locations = await _logi.ListLocationsAsync(created.Id, ct);
        var (rows, cols) = InferGrid(locations);
        return new WarehouseDto
        {
            Id = created.Id,
            Code = created.Code,
            Name = created.Name,
            SiteKind = created.SiteKind,
            Rows = rows,
            Columns = cols,
        };
    }

    public async Task EnsureGridAsync(Guid warehouseId, int rows, int columns, CancellationToken ct = default)
    {
        if (rows < 1 || columns < 1)
            throw new InvalidOperationException("invalid_grid");

        var locations = await _logi.ListLocationsAsync(warehouseId, ct);
        var root = FindRoot(locations);

        Guid? parentForRows = root?.Id;

        for (var r = 1; r <= rows; r++)
        {
            var rowCode = RowCode(r);
            var rowNode = locations.FirstOrDefault(l =>
                string.Equals(l.Kind, "Row", StringComparison.OrdinalIgnoreCase)
                && string.Equals(l.Code, rowCode, StringComparison.OrdinalIgnoreCase));

            if (rowNode is null)
            {
                rowNode = await _logi.CreateLocationAsync(
                    warehouseId, rowCode, $"Fila {r}", "Row", parentForRows, ct);
                locations.Add(rowNode);
            }

            for (var c = 1; c <= columns; c++)
            {
                var posCode = PositionCode(r, c);
                if (locations.Any(l =>
                        string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(l.Code, posCode, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var pos = await _logi.CreateLocationAsync(
                    warehouseId, posCode, DefaultPositionName(r, c), "Position", rowNode.Id, ct);
                locations.Add(pos);
            }
        }
    }

    public async Task<ProductPlacementDto> PutawayAsync(ProductPlacementRequest req, CancellationToken ct = default)
    {
        if (!_logi.CanPark)
            throw new InvalidOperationException("permission_denied");

        var modelDisplay = (req.Model ?? "").Trim();
        if (req.Row < 1 || req.Position < 1)
            throw new InvalidOperationException("invalid_slot");

        if (!_logi.IsAdminOrGerente && !_catalog.IncludesWarehouse(req.WarehouseId))
            throw new InvalidOperationException("warehouse_not_in_catalog");

        var warehouses = await _logi.ListWarehousesAsync("Almacen", ct);
        var warehouse = warehouses.FirstOrDefault(w => w.Id == req.WarehouseId && IsOperationalAlmacen(w))
            ?? throw new InvalidOperationException("warehouse_not_found");

        var locations = await _logi.ListLocationsAsync(req.WarehouseId, ct);
        var (maxRows, maxCols) = InferGrid(locations);
        if (maxRows < req.Row || maxCols < req.Position)
        {
            await EnsureGridAsync(req.WarehouseId, Math.Max(maxRows, req.Row), Math.Max(maxCols, req.Position), ct);
            locations = await _logi.ListLocationsAsync(req.WarehouseId, ct);
        }

        var posCode = PositionCode(req.Row, req.Position);
        var position = locations.FirstOrDefault(l =>
            string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
            && string.Equals(l.Code, posCode, StringComparison.OrdinalIgnoreCase)
            && l.IsActive)
            ?? throw new InvalidOperationException("position_not_found");

        var here = (await _logi.ListStockAsync(ct))
            .Where(s => s.WarehouseId == req.WarehouseId && s.LocationId == position.Id && s.Quantity > 0)
            .ToList();
        if (here.Any(s => !IsAvailableStock(s)))
            throw new InvalidOperationException("position_has_held_stock");

        var root = FindRoot(locations)
            ?? throw new InvalidOperationException("root_not_found");

        var ean = ValidGtin(req.Ean, 13) ?? ValidGtin(req.Bin, 13);
        var dun = ValidGtin(req.Dun, 14) ?? ValidGtin(req.Color, 14);
        if (ean is null && dun is null)
            throw new InvalidOperationException("code_invalid");
        var description = string.IsNullOrWhiteSpace(modelDisplay) ? (ean ?? dun)! : modelDisplay;
        if (req.Quantity < 1)
            throw new InvalidOperationException("qty_invalid");
        var qty = req.Quantity;
        var now = DateTime.UtcNow;
        var material = await EnsureProductAsync(ean, dun, description, ct);
        var note = req.Notes;
        if (!string.IsNullOrWhiteSpace(req.Lot))
            note = string.IsNullOrWhiteSpace(note) ? $"lote {req.Lot}" : $"{note} · lote {req.Lot}";

        var opKeys = new OpIdempotencyKeys();
        var lotId = await ResolveLotIdAsync(material.Id, req.Lot, ct);
        if (material.RequiresLot && lotId is null)
            throw new InvalidOperationException("lot_required");

        // Con lote fijado la cantidad del formulario es la meta de ESE lote, no la suma de todos.
        var current = AvailableQuantity(here, material.Id, lotId);
        // Si la raíz no cubre el alta, parar antes de mover al ocupante.
        await EnsureSlotDeltaFundedAsync(
            material.Id, req.WarehouseId, root.Id, current, qty, lotId, ct);

        var others = here.Where(s => s.MaterialId != material.Id).ToList();
        IReadOnlyList<SlotMove> relocated = [];
        LogiLocationRow? relocateDest = null;
        try
        {
            if (others.Count > 0)
            {
                if (req.MoveRow is null || req.MovePosition is null)
                    throw new InvalidOperationException("slot_occupied");
                (relocateDest, relocated) = await RelocateOccupantAsync(
                    req.WarehouseId, position, others, req.MoveRow.Value, req.MovePosition.Value, locations, opKeys, ct);
                here = (await _logi.ListStockAsync(ct))
                    .Where(s => s.WarehouseId == req.WarehouseId && s.LocationId == position.Id && s.Quantity > 0)
                    .ToList();
                if (here.Any(s => !IsAvailableStock(s)))
                    throw new InvalidOperationException("position_has_held_stock");
                current = AvailableQuantity(here, material.Id, lotId);
            }

            var parkReason = ParkReason.Serialize(
                ean ?? dun!, dun, req.Row, req.Position, _logi.UserName, now, req.Latitude, req.Longitude, note,
                qty, req.Lot);
            await SetSlotQuantityAsync(
                material.Id, req.WarehouseId, position.Id, root.Id, current, qty, parkReason, opKeys,
                lotId, ct);

            await _logi.UpdateLocationAsync(
                req.WarehouseId,
                position.Id,
                OccupancyName(ean ?? dun!, ean is not null ? dun : null),
                position.IsActive,
                ct);
        }
        catch
        {
            if (relocateDest is not null && relocated.Count > 0)
            {
                await ReverseMovesAsync(
                    req.WarehouseId, relocateDest.Id, position.Id, relocated, opKeys, ct);
            }

            throw;
        }

        var dto = new ProductPlacementDto
        {
            Id = Guid.NewGuid(),
            WarehouseId = warehouse.Id,
            WarehouseName = warehouse.Name,
            Model = string.IsNullOrWhiteSpace(material.DisplayName) ? description : material.DisplayName,
            Bin = ean ?? "",
            Color = dun,
            Row = req.Row,
            Position = req.Position,
            Quantity = qty,
            Lot = req.Lot,
            CommodityCode = material.CommodityCode,
            UserDisplayName = _logi.UserName,
            CreatedAtUtc = now,
            Latitude = req.Latitude,
            Longitude = req.Longitude,
            Notes = note,
        };
        _history.Append(dto);
        return dto;
    }

    public async Task<ProductPlacementDto> ClearSlotAsync(
        Guid warehouseId,
        int row,
        int position,
        Guid? materialId = null,
        CancellationToken ct = default)
    {
        if (!_logi.CanPark)
            throw new InvalidOperationException("permission_denied");

        if (row < 1 || position < 1)
            throw new InvalidOperationException("invalid_slot");

        var warehouses = await _logi.ListWarehousesAsync("Almacen", ct);
        var warehouse = warehouses.FirstOrDefault(w => w.Id == warehouseId && IsOperationalAlmacen(w))
            ?? throw new InvalidOperationException("warehouse_not_found");
        if (!_logi.IsAdminOrGerente && !_catalog.IncludesWarehouse(warehouseId))
            throw new InvalidOperationException("warehouse_not_in_catalog");

        var locations = await _logi.ListLocationsAsync(warehouseId, ct);
        var posCode = PositionCode(row, position);
        var pos = locations.FirstOrDefault(l =>
            string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
            && string.Equals(l.Code, posCode, StringComparison.OrdinalIgnoreCase)
            && l.IsActive)
            ?? throw new InvalidOperationException("position_not_found");

        var allAtPos = (await _logi.ListStockAsync(ct))
            .Where(s => s.WarehouseId == warehouseId && s.LocationId == pos.Id && s.Quantity > 0)
            .ToList();
        var stockAtPos = allAtPos;
        if (materialId is Guid only && only != Guid.Empty)
        {
            await EnsureMaterialIdsAllowedAsync([only], ct);
            stockAtPos = allAtPos.Where(s => s.MaterialId == only).ToList();
        }

        if (stockAtPos.Any(s => !IsAvailableStock(s)))
            throw new InvalidOperationException("position_has_held_stock");

        var root = FindRoot(locations)
            ?? throw new InvalidOperationException("root_not_found");

        await EnsureLinesAllowedAsync(stockAtPos, ct);

        var (bin, color) = ParseOccupancyName(pos.Name);
        var materials = (await _logi.ListMaterialsAsync(ct)).ToDictionary(m => m.Id);

        string model = "";
        if (stockAtPos.Count > 0 && materials.TryGetValue(stockAtPos[0].MaterialId, out var mat))
            model = !string.IsNullOrWhiteSpace(mat.DisplayName) ? mat.DisplayName : mat.Code;

        var clearing = stockAtPos.Select(s => s.MaterialId).ToHashSet();
        var othersRemain = allAtPos.Any(s => !clearing.Contains(s.MaterialId));
        var now = DateTime.UtcNow;
        var opKeys = new OpIdempotencyKeys();
        decimal moved = 0;
        var done = new List<SlotMove>();
        try
        {
            foreach (var line in stockAtPos)
            {
                var lot = line.LotId == Guid.Empty ? (Guid?)null : line.LotId;
                var unparkReason = ParkReason.SerializeUnpark(
                    bin, color, row, position, _logi.UserName, now, line.Quantity);
                await _logi.PostLocationTransferAsync(
                    line.MaterialId,
                    warehouseId,
                    pos.Id,
                    root.Id,
                    line.Quantity,
                    unparkReason,
                    lotId: lot,
                    idempotencyKey: opKeys.Next(),
                    ct: ct);
                done.Add(new SlotMove(line.MaterialId, line.Quantity, lot));
                moved += line.Quantity;
            }

            if (!othersRemain)
            {
                await _logi.UpdateLocationAsync(
                    warehouseId,
                    pos.Id,
                    DefaultPositionName(row, position),
                    pos.IsActive,
                    ct);
            }
        }
        catch
        {
            await ReverseMovesAsync(warehouseId, root.Id, pos.Id, done, opKeys, ct);
            throw;
        }

        var dto = new ProductPlacementDto
        {
            Id = Guid.NewGuid(),
            WarehouseId = warehouse.Id,
            WarehouseName = warehouse.Name,
            Model = model,
            Bin = bin,
            Color = color,
            Row = row,
            Position = position,
            Quantity = moved,
            UserDisplayName = _logi.UserName,
            CreatedAtUtc = now,
            Notes = "unpark",
        };
        _history.Append(dto);
        return dto;
    }

    /// <summary>
    /// Recuento en una plaza: deja la cantidad contada de ese material (y lote, si se indica).
    /// El delta entra o sale por la raíz. No publica Opening.
    /// </summary>
    public async Task<SlotCycleCountResult> CycleCountSlotAsync(
        Guid warehouseId,
        Guid materialId,
        int row,
        int position,
        int counted,
        string? lotCode,
        CancellationToken ct = default)
    {
        if (!_logi.HasPermission(LogiPermissions.StockTransfer))
            throw new InvalidOperationException("permission_denied");
        if (row < 1 || position < 1)
            throw new InvalidOperationException("invalid_slot");
        if (counted < 0)
            throw new InvalidOperationException("qty_invalid");
        if (!_logi.IsAdminOrGerente && !_catalog.IncludesWarehouse(warehouseId))
            throw new InvalidOperationException("warehouse_not_in_catalog");

        var warehouses = await _logi.ListWarehousesAsync("Almacen", ct);
        if (!warehouses.Any(w => w.Id == warehouseId && IsOperationalAlmacen(w)))
            throw new InvalidOperationException("warehouse_not_found");

        await EnsureMaterialIdsAllowedAsync([materialId], ct);
        var material = (await _logi.ListMaterialsAsync(ct)).FirstOrDefault(m => m.Id == materialId)
            ?? throw new InvalidOperationException("material_not_in_catalog");
        var lotId = await ResolveLotIdAsync(material.Id, lotCode, ct);
        if (material.RequiresLot && lotId is null)
            throw new InvalidOperationException("lot_required");

        var locations = await _logi.ListLocationsAsync(warehouseId, ct);
        var posCode = PositionCode(row, position);
        var pos = locations.FirstOrDefault(l =>
            string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
            && string.Equals(l.Code, posCode, StringComparison.OrdinalIgnoreCase)
            && l.IsActive)
            ?? throw new InvalidOperationException("position_not_found");
        var root = FindRoot(locations)
            ?? throw new InvalidOperationException("root_not_found");

        var here = (await _logi.ListStockAsync(ct))
            .Where(s => s.WarehouseId == warehouseId && s.LocationId == pos.Id && s.Quantity > 0)
            .ToList();
        var mine = here.Where(s => s.MaterialId == materialId).ToList();
        if (mine.Any(s => !IsAvailableStock(s)))
            throw new InvalidOperationException("position_has_held_stock");

        var current = AvailableQuantity(mine, materialId, lotId);
        var opKeys = new OpIdempotencyKeys();
        await SetSlotQuantityAsync(
            materialId,
            warehouseId,
            pos.Id,
            root.Id,
            current,
            counted,
            "productos-count",
            opKeys,
            lotId,
            ct);
        return new SlotCycleCountResult(current, counted, lotId);
    }

    public async Task<List<ProductPlacementDto>> GetCurrentAsync(CancellationToken ct = default)
    {
        var warehouseList = (await _logi.ListWarehousesAsync("Almacen", ct))
            .Where(IsOperationalAlmacen)
            .ToList();
        var materialList = (await _logi.ListMaterialsAsync(ct))
            .Where(m => m.IsActive)
            .ToList();
        if (!_logi.IsAdminOrGerente)
        {
            warehouseList = _catalog.FilterWarehouses(warehouseList, w => w.Id, adminBypass: false).ToList();
            materialList = _catalog.FilterMaterials(materialList, m => m.Id, adminBypass: false).ToList();
        }

        var warehouses = warehouseList.ToDictionary(w => w.Id);
        var materials = materialList.ToDictionary(m => m.Id);
        var stock = await _logi.ListStockAsync(ct);
        var parkEvents = await LoadParkEventsAsync(500, ct);
        var locationCache = new Dictionary<Guid, List<LogiLocationRow>>();
        var lotCodes = new Dictionary<Guid, Dictionary<Guid, string>>();
        var staged = new List<(ProductPlacementDto Dto, Guid MaterialId, bool Available, string? Lot)>();

        foreach (var line in stock.Where(s => s.Quantity > 0 && s.LocationId is not null))
        {
            if (!warehouses.TryGetValue(line.WarehouseId, out var warehouse))
                continue;
            if (!materials.TryGetValue(line.MaterialId, out var material))
                continue;

            if (!locationCache.TryGetValue(line.WarehouseId, out var locs))
            {
                locs = await _logi.ListLocationsAsync(line.WarehouseId, ct);
                locationCache[line.WarehouseId] = locs;
            }

            var position = locs.FirstOrDefault(l =>
                l.Id == line.LocationId
                && l.IsActive
                && string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase));
            if (position is null)
                continue;

            var (row, col) = ParseSlot(position.Code);
            if (row < 1 || col < 1)
                continue;

            var available = IsAvailableStock(line);
            var (locBin, locColor) = ParseOccupancyName(position.Name);
            var code = (material.Code ?? "").Trim();
            var ownsName = code.Length == 0
                || string.Equals(locBin, code, StringComparison.OrdinalIgnoreCase)
                || NameStartsWithBin(position.Name, code);
            var model = (!string.IsNullOrWhiteSpace(material.DisplayName)
                ? material.DisplayName
                : material.Code) ?? "";

            var ev = parkEvents.FirstOrDefault(e =>
                e.WarehouseId == line.WarehouseId
                && e.MaterialId == line.MaterialId
                && e.Payload.R == row
                && e.Payload.P == col
                && !e.IsUnpark);

            var bin = (ownsName || code.Length == 0
                ? (string.IsNullOrWhiteSpace(locBin) ? (ev?.Payload.B ?? code) : locBin)
                : code) ?? "";
            var color = ownsName ? (locColor ?? ev?.Payload.C) : ev?.Payload.C;
            var lot = await LotCodeAsync(line.MaterialId, line.LotId, lotCodes, ct);

            staged.Add((new ProductPlacementDto
            {
                Id = line.LocationId!.Value,
                WarehouseId = warehouse.Id,
                WarehouseName = warehouse.Name,
                Model = model,
                Bin = bin,
                Color = color,
                Row = row,
                Position = col,
                Quantity = available ? line.Quantity : 0,
                HasHeldStock = !available,
                CommodityCode = material.CommodityCode,
                UserDisplayName = ev?.Payload.U ?? "",
                CreatedAtUtc = ev?.PostedUtc ?? default,
                Latitude = ev?.Payload.Lat,
                Longitude = ev?.Payload.Lon,
                Notes = ev?.Payload.N,
                Lot = lot,
            }, line.MaterialId, available, lot));
        }

        // Una fila por material y celda. Los lotes del mismo material se suman y
        // sus códigos se muestran juntos ("A,B"). Materiales distintos no se mezclan.
        return staged
            .GroupBy(v => (v.Dto.WarehouseId, v.Dto.Row, v.Dto.Position, v.MaterialId))
            .Select(g =>
            {
                var availableRows = g.Where(x => x.Available).ToList();
                var sample = (availableRows.Count > 0 ? availableRows : g.ToList())
                    .OrderByDescending(x => x.Dto.Quantity)
                    .First();
                var dto = sample.Dto;
                var lotSnapshots = availableRows
                    .Select(x => (Lot: x.Lot, Qty: x.Dto.Quantity))
                    .ToList();
                dto.LotQuantities = lotSnapshots
                    .Where(x => !string.IsNullOrWhiteSpace(x.Lot))
                    .GroupBy(x => x.Lot!, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        lg => lg.Key,
                        lg => lg.Sum(x => x.Qty),
                        StringComparer.OrdinalIgnoreCase);
                dto.Quantity = lotSnapshots.Sum(x => x.Qty);
                dto.HasHeldStock = g.Any(x => !x.Available);
                dto.Lot = JoinLotCodes(g.Select(x => x.Lot));
                return dto;
            })
            .Where(v => v.Quantity > 0 || v.HasHeldStock)
            .OrderBy(v => v.WarehouseName)
            .ThenBy(v => v.Row)
            .ThenBy(v => v.Position)
            .ThenBy(v => v.Bin)
            .ToList();
    }

    /// <summary>Historial de aparcamientos y, si hay permiso, auditoría de Logi.</summary>
    public async Task<(List<ActivityLogEntryDto> Entries, bool AuditLimited)> GetActivityLogAsync(
        string? filter = null,
        string? kindFilter = null,
        int take = 300,
        CancellationToken ct = default)
    {
        take = take is < 1 or > 1000 ? 300 : take;
        var entries = new List<ActivityLogEntryDto>();
        var users = new Dictionary<Guid, UserDto>();
        if (_logi.CanReadUsers)
        {
            try
            {
                users = (await _logi.GetUsersAsync(ct)).ToDictionary(u => u.Id);
            }
            catch (InvalidOperationException ex) when (
                string.Equals(ex.Message, "permission_denied", StringComparison.OrdinalIgnoreCase))
            {
            }
        }

        var (warehouses, materials) = await LoadScopedMastersAsync(ct);

        foreach (var ev in await LoadParkEventsAsync(Math.Max(take, 200), ct))
        {
            if (!warehouses.ContainsKey(ev.WarehouseId) || !materials.ContainsKey(ev.MaterialId))
                continue;
            materials.TryGetValue(ev.MaterialId, out var mat);
            warehouses.TryGetValue(ev.WarehouseId, out var wh);
            var model = mat is null
                ? ""
                : (!string.IsNullOrWhiteSpace(mat.DisplayName) ? mat.DisplayName : mat.Code);
            var kind = ev.IsUnpark ? "unpark" : "park";
            var bin = ev.Payload.B ?? "";
            var detail = $"{model} · F{ev.Payload.R}-P{ev.Payload.P}"
                + (string.IsNullOrWhiteSpace(ev.Payload.C) ? "" : $" · {ev.Payload.C}");
            entries.Add(new ActivityLogEntryDto
            {
                Utc = ev.PostedUtc,
                UserDisplayName = ev.Payload.U ?? "",
                Kind = kind,
                Detail = detail,
                WarehouseName = wh?.Name,
                Bin = bin,
                Source = "stock",
            });
        }

        var auditLimited = false;
        try
        {
            var audit = await _logi.ListAuditEntriesAsync(
                pageSize: Math.Min(take, 500),
                page: 1,
                includePayloads: true,
                ct: ct);
            foreach (var a in audit.Items)
            {
                var mapped = MapAuditEntry(a, users);
                if (mapped is null) continue;
                entries.Add(mapped);
            }
        }
        catch (InvalidOperationException ex) when (
            string.Equals(ex.Message, "permission_denied", StringComparison.OrdinalIgnoreCase))
        {
            auditLimited = true;
        }

        IEnumerable<ActivityLogEntryDto> q = entries;
        if (!string.IsNullOrWhiteSpace(kindFilter)
            && !string.Equals(kindFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            var k = kindFilter.Trim();
            q = q.Where(e => string.Equals(e.Kind, k, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(filter))
        {
            var f = filter.Trim();
            q = q.Where(e =>
                e.Detail.Contains(f, StringComparison.OrdinalIgnoreCase)
                || e.UserDisplayName.Contains(f, StringComparison.OrdinalIgnoreCase)
                || (e.Bin?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false)
                || (e.WarehouseName?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false)
                || e.Kind.Contains(f, StringComparison.OrdinalIgnoreCase));
        }

        return (q.OrderByDescending(e => e.Utc).Take(take).ToList(), auditLimited);
    }

    private static ActivityLogEntryDto? MapAuditEntry(
        LogiAuditEntryRow a,
        IReadOnlyDictionary<Guid, UserDto> users)
    {
        var table = (a.TableName ?? "").Trim();
        string kind;
        string label;
        if (string.Equals(table, "auth_sessions", StringComparison.OrdinalIgnoreCase))
        {
            kind = string.Equals(a.Action, "LOGIN", StringComparison.OrdinalIgnoreCase) ? "login"
                : string.Equals(a.Action, "LOGOUT", StringComparison.OrdinalIgnoreCase) ? "logout"
                : "auth";
            label = a.Action;
        }
        else if (string.Equals(table, "warehouses", StringComparison.OrdinalIgnoreCase))
        {
            kind = "warehouse";
            label = $"{a.Action} warehouse";
        }
        else if (string.Equals(table, "location_nodes", StringComparison.OrdinalIgnoreCase))
        {
            kind = "location";
            label = $"{a.Action} location";
        }
        else if (string.Equals(table, "materials", StringComparison.OrdinalIgnoreCase))
        {
            kind = "material";
            label = $"{a.Action} material";
        }
        else if (string.Equals(table, "units", StringComparison.OrdinalIgnoreCase)
                 || table.StartsWith("unit", StringComparison.OrdinalIgnoreCase))
        {
            kind = "audit";
            label = $"{a.Action} {table}";
        }
        else
        {
            if (table.Contains("stock", StringComparison.OrdinalIgnoreCase)
                || table.Contains("refresh", StringComparison.OrdinalIgnoreCase)
                || table.Contains("idempotency", StringComparison.OrdinalIgnoreCase))
                return null;
            kind = "audit";
            label = $"{a.Action} {table}";
        }

        var userName = !string.IsNullOrWhiteSpace(a.UserName)
            ? a.UserName!.Trim()
            : "";
        if (string.IsNullOrWhiteSpace(userName) && a.UserId is Guid uid && users.TryGetValue(uid, out var u))
            userName = string.IsNullOrWhiteSpace(u.DisplayName) ? u.Username : u.DisplayName;
        else if (string.IsNullOrWhiteSpace(userName) && a.UserId is Guid id)
            userName = id.ToString("D")[..8];

        var detail = $"{label} · {a.RecordId}";
        var payloadSnippet = ClipJsonSnippet(a.NewJson) ?? ClipJsonSnippet(a.OldJson);
        if (!string.IsNullOrWhiteSpace(payloadSnippet))
            detail += $" · {payloadSnippet}";
        if (!string.IsNullOrWhiteSpace(a.Ip))
            detail += $" · IP {a.Ip}";

        return new ActivityLogEntryDto
        {
            Utc = a.Utc.UtcDateTime,
            UserDisplayName = userName,
            Kind = kind,
            Detail = detail,
            Source = "audit",
        };
    }

    private static string? ClipJsonSnippet(string? json, int max = 120)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var t = json.Trim().Replace('\r', ' ').Replace('\n', ' ');
        while (t.Contains("  ", StringComparison.Ordinal))
            t = t.Replace("  ", " ", StringComparison.Ordinal);
        if (t.Length <= max) return t;
        return t[..max] + "…";
    }

    public async Task<List<ProductPlacementDto>> GetHistoryAsync(string? binFilter = null, int take = 300, CancellationToken ct = default)
    {
        take = take is < 1 or > 1000 ? 300 : take;
        var (warehouses, materials) = await LoadScopedMastersAsync(ct);
        var events = await LoadParkEventsAsync(Math.Max(take, 200), ct);
        if (events.Count == 0)
            return _history.List(binFilter, take);
        var result = new List<ProductPlacementDto>();

        foreach (var ev in events)
        {
            if (!warehouses.ContainsKey(ev.WarehouseId) || !materials.ContainsKey(ev.MaterialId))
                continue;
            materials.TryGetValue(ev.MaterialId, out var mat);
            warehouses.TryGetValue(ev.WarehouseId, out var wh);
            var model = mat is null
                ? ""
                : (!string.IsNullOrWhiteSpace(mat.DisplayName) ? mat.DisplayName : mat.Code);
            var bin = ev.Payload.B ?? "";
            var color = ev.Payload.C;

            if (!string.IsNullOrWhiteSpace(binFilter))
            {
                var f = binFilter.Trim();
                if (bin.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0
                    && model.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
            }

            result.Add(new ProductPlacementDto
            {
                Id = ev.MovementId,
                WarehouseId = ev.WarehouseId,
                WarehouseName = wh?.Name ?? ev.WarehouseId.ToString("D"),
                Model = model,
                Bin = bin,
                Color = color,
                Row = ev.Payload.R,
                Position = ev.Payload.P,
                UserDisplayName = ev.Payload.U ?? "",
                CreatedAtUtc = ev.PostedUtc,
                Latitude = ev.Payload.Lat,
                Longitude = ev.Payload.Lon,
                Notes = ev.IsUnpark ? "unpark" : ev.Payload.N,
                Quantity = ev.Payload.Q ?? Math.Abs(ev.SignedQuantity),
                Lot = string.IsNullOrWhiteSpace(ev.Payload.L) ? null : ev.Payload.L,
            });
        }

        return result
            .OrderByDescending(v => v.CreatedAtUtc)
            .Take(take)
            .ToList();
    }

    private async Task<List<ParkEvent>> LoadParkEventsAsync(int limit, CancellationToken ct)
    {
        var movements = await _logi.ListMovementsAsync(Math.Clamp(limit, 50, 1000), ct);
        var list = new List<ParkEvent>();
        foreach (var mv in movements.OrderByDescending(m => m.PostedUtc))
        {
            var reason = mv.Reason ?? "";
            var unparkPrefix = MatchPrefix(reason, UnparkReasonPrefix, LegacyUnparkReasonPrefix);
            var parkPrefix = unparkPrefix is null
                ? MatchPrefix(reason, ParkReasonPrefix, LegacyParkReasonPrefix)
                : null;
            var isUnpark = unparkPrefix is not null;
            var isPark = parkPrefix is not null;
            if (!isPark && !isUnpark)
                continue;

            // Keep quantity cuts (negative park-prefixed legs) in history.
            var usedPrefix = isUnpark ? unparkPrefix! : parkPrefix!;
            var json = reason[usedPrefix.Length..];
            var payload = ParkReason.Parse(json);
            list.Add(new ParkEvent(
                mv.Id,
                mv.MaterialId,
                mv.WarehouseId,
                mv.PostedUtc.UtcDateTime,
                payload,
                isUnpark,
                mv.SignedQuantity));
        }

        return list;
    }

    private static string? MatchPrefix(string reason, params string[] prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (reason.StartsWith(prefix, StringComparison.Ordinal))
                return prefix;
        }
        return null;
    }

    private async Task FreePositionAsync(
        Guid warehouseId,
        LogiLocationRow position,
        Guid rootId,
        List<LogiLocationRow> locations,
        OpIdempotencyKeys opKeys,
        CancellationToken ct)
    {
        var stock = (await _logi.ListStockAsync(ct))
            .Where(s =>
                s.WarehouseId == warehouseId
                && s.LocationId == position.Id
                && s.Quantity > 0)
            .ToList();

        foreach (var line in stock)
        {
            await _logi.PostLocationTransferAsync(
                line.MaterialId,
                warehouseId,
                position.Id,
                rootId,
                line.Quantity,
                ClearReason,
                lotId: line.LotId,
                idempotencyKey: opKeys.Next(),
                ct: ct);
        }

        var (row, col) = ParseSlot(position.Code);
        if (row < 1 || col < 1)
            return;

        var updated = await _logi.UpdateLocationAsync(
            warehouseId,
            position.Id,
            DefaultPositionName(row, col),
            position.IsActive,
            ct);
        var idx = locations.FindIndex(l => l.Id == position.Id);
        if (idx >= 0)
            locations[idx] = updated;
        else
            position.Name = updated.Name;
    }

    private async Task FreeBinElsewhereAsync(
        Guid warehouseId,
        string bin,
        Guid keepPositionId,
        Guid rootId,
        List<LogiLocationRow> locations,
        OpIdempotencyKeys opKeys,
        CancellationToken ct)
    {
        var matches = locations
            .Where(l =>
                l.Id != keepPositionId
                && string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
                && NameStartsWithBin(l.Name, bin))
            .ToList();

        foreach (var pos in matches)
            await FreePositionAsync(warehouseId, pos, rootId, locations, opKeys, ct);
    }

    private async Task<LogiMaterialRow> EnsureProductAsync(
        string? ean, string? dun, string description, CancellationToken ct)
    {
        var primary = ean ?? dun ?? throw new InvalidOperationException("code_invalid");
        var hit = await _logi.ScanAsync(primary, ct);
        var primaryPack = PackQuantityForCode(primary, ean, dun, PackFromScan(hit));
        LogiMaterialRow material;
        if (hit?.ResolvedId is Guid id && !string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
        {
            material = (await _logi.ListMaterialsAsync(ct)).First(m => m.Id == id);
            if (!_logi.IsAdminOrGerente && !_catalog.IncludesMaterial(material.Id))
                throw new InvalidOperationException("material_not_in_catalog");
            if (_logi.IsAdminOrGerente)
                _catalog.IncludeMaterial(material.Id);
        }
        else
        {
            if (!_logi.IsAdminOrGerente && !_logi.CanManageMaterial)
                throw new InvalidOperationException("material_not_in_catalog");

            var unitId = await ResolveUnitIdAsync(ct);
            material = await _logi.CreateMaterialAsync(primary, description, unitId, ean is null ? null : dun, ct);
            await _logi.AddBarcodeAsync(material.Id, primary, primaryPack, ct);
            _catalog.IncludeMaterial(material.Id);
        }

        foreach (var extra in new[] { ean, dun })
        {
            if (string.IsNullOrWhiteSpace(extra) || string.Equals(extra, primary, StringComparison.Ordinal))
                continue;
            var other = await _logi.ScanAsync(extra, ct);
            if (other?.ResolvedId is Guid otherId
                && otherId != material.Id
                && !string.Equals(other.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("barcode_in_use");
            if (other?.ResolvedId == material.Id)
                continue;
            await _logi.AddBarcodeAsync(material.Id, extra, PackQuantityForCode(extra, ean, dun, PackFromScan(other)), ct);
        }

        return material;
    }

    public static int PackQuantityForCode(string code, string? ean, string? dun, int? scannedPack = null)
    {
        if (scannedPack is > 0
            && (string.Equals(code, ean, StringComparison.Ordinal)
                || string.Equals(code, dun, StringComparison.Ordinal)))
            return scannedPack.Value;
        return 1;
    }

    private static int? PackFromScan(ScanHit? hit) =>
        hit?.BaseUnits is int units && units > 0 ? units : null;

    /// <summary>
    /// Con lote fijado, la base del formulario es solo ese lote.
    /// Sin lote, la cantidad ya agregada del material (no la suma de otros SKU).
    /// </summary>
    public static decimal QuantityOfLot(
        decimal materialQuantity,
        IReadOnlyDictionary<string, decimal>? lotQuantities,
        string? lotCode)
    {
        if (string.IsNullOrWhiteSpace(lotCode))
            return materialQuantity;
        if (lotQuantities is not null && lotQuantities.TryGetValue(lotCode.Trim(), out var qty))
            return qty;
        return 0m;
    }

    /// <summary>Copia EAN y, si el escaneo trae DUN, el GTIN-14 al campo de caja.</summary>
    public static void CopyScanCodes(ScanHit hit, Action<string> setEan, Action<string> setDun)
    {
        if (!string.IsNullOrWhiteSpace(hit.Gtin))
        {
            if (hit.Gtin.Length == 14)
                setDun(hit.Gtin.Trim());
            else
                setEan(hit.Gtin.Trim());
        }

        if (!string.IsNullOrWhiteSpace(hit.Gtin14))
            setDun(hit.Gtin14.Trim());
    }

    /// <summary>No pisa la cantidad del formulario con un pack de 1. Solo si el escaneo trae más de una unidad.</summary>
    public static int? QuantityFromScan(decimal? scannedQuantity, int? baseUnits)
    {
        if (scannedQuantity is decimal scanned && scanned > 1)
            return decimal.ToInt32(decimal.Ceiling(scanned));
        if (baseUnits is int units && units > 1)
            return units;
        return null;
    }

    private async Task<(LogiLocationRow Dest, IReadOnlyList<SlotMove> Moves)> RelocateOccupantAsync(
        Guid warehouseId,
        LogiLocationRow source,
        List<LogiStockRow> lines,
        int destRow,
        int destCol,
        List<LogiLocationRow> locations,
        OpIdempotencyKeys opKeys,
        CancellationToken ct)
    {
        var destCode = PositionCode(destRow, destCol);
        var dest = locations.FirstOrDefault(l =>
            string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase)
            && string.Equals(l.Code, destCode, StringComparison.OrdinalIgnoreCase)
            && l.IsActive)
            ?? throw new InvalidOperationException("position_not_found");
        if (dest.Id == source.Id)
            throw new InvalidOperationException("invalid_slot");
        var stock = await _logi.ListStockAsync(ct);
        if (stock.Any(s => s.LocationId == dest.Id && s.Quantity > 0))
            throw new InvalidOperationException("dest_occupied");

        await EnsureLinesAllowedAsync(lines, ct);

        var done = new List<SlotMove>();
        try
        {
            foreach (var line in lines)
            {
                var lot = line.LotId == Guid.Empty ? (Guid?)null : line.LotId;
                await _logi.PostLocationTransferAsync(
                    line.MaterialId,
                    warehouseId,
                    source.Id,
                    dest.Id,
                    line.Quantity,
                    "productos-mover",
                    lotId: lot,
                    idempotencyKey: opKeys.Next(),
                    ct: ct);
                done.Add(new SlotMove(line.MaterialId, line.Quantity, lot));
            }

            await _logi.UpdateLocationAsync(warehouseId, dest.Id, source.Name, dest.IsActive, ct);
            var (row, col) = ParseSlot(source.Code);
            await _logi.UpdateLocationAsync(warehouseId, source.Id, DefaultPositionName(row, col), source.IsActive, ct);
            return (dest, done);
        }
        catch
        {
            await ReverseMovesAsync(warehouseId, dest.Id, source.Id, done, opKeys, ct);
            throw;
        }
    }

    /// <summary>Si el alta no cabe en la raíz, no se mueve al ocupante.</summary>
    private async Task EnsureSlotDeltaFundedAsync(
        Guid materialId,
        Guid warehouseId,
        Guid rootId,
        decimal current,
        int target,
        Guid? lotId,
        CancellationToken ct)
    {
        var delta = target - current;
        if (delta <= 0)
            return;

        var stock = await _logi.ListStockAsync(ct);
        var rootQty = AvailableQuantity(
            stock.Where(s => s.WarehouseId == warehouseId && s.LocationId == rootId),
            materialId,
            lotId);
        if (rootQty < delta)
            throw new InvalidOperationException("stock_sync_failed");
    }

    private async Task EnsureMaterialIdsAllowedAsync(IEnumerable<Guid> materialIds, CancellationToken ct)
    {
        var ids = materialIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return;

        var known = (await _logi.ListMaterialsAsync(ct)).ToDictionary(m => m.Id);
        foreach (var id in ids)
        {
            if (!known.ContainsKey(id))
                throw new InvalidOperationException("material_not_in_catalog");
            if (!_logi.IsAdminOrGerente && !_catalog.IncludesMaterial(id))
                throw new InvalidOperationException("material_not_in_catalog");
        }
    }

    private async Task EnsureLinesAllowedAsync(IEnumerable<LogiStockRow> lines, CancellationToken ct)
    {
        var list = lines.ToList();
        await EnsureMaterialIdsAllowedAsync(list.Select(l => l.MaterialId), ct);
        if (list.Count == 0)
            return;

        var known = (await _logi.ListMaterialsAsync(ct)).ToDictionary(m => m.Id);
        foreach (var line in list)
        {
            if (known.TryGetValue(line.MaterialId, out var mat)
                && mat.RequiresLot
                && line.LotId == Guid.Empty)
                throw new InvalidOperationException("lot_required");
        }
    }

    private async Task ReverseMovesAsync(
        Guid warehouseId,
        Guid fromLocationId,
        Guid toLocationId,
        IReadOnlyList<SlotMove> moves,
        OpIdempotencyKeys opKeys,
        CancellationToken ct)
    {
        for (var i = moves.Count - 1; i >= 0; i--)
        {
            var move = moves[i];
            try
            {
                await _logi.PostLocationTransferAsync(
                    move.MaterialId,
                    warehouseId,
                    fromLocationId,
                    toLocationId,
                    move.Quantity,
                    "productos-mover-revert",
                    lotId: move.LotId,
                    idempotencyKey: opKeys.Next(),
                    ct: ct);
            }
            catch (InvalidOperationException)
            {
                // El error original sigue siendo el que ve el operario.
            }
        }
    }

    private sealed record SlotMove(Guid MaterialId, decimal Quantity, Guid? LotId);

    /// <summary>
    /// Cantidad disponible de referencia. Con lote fijado cuenta solo ese lote;
    /// sin lote, la suma de todos los lotes del material.
    /// </summary>
    private static decimal AvailableQuantity(IEnumerable<LogiStockRow> lines, Guid materialId, Guid? lotId)
    {
        var available = lines.Where(s =>
            s.MaterialId == materialId && s.Quantity > 0 && IsAvailableStock(s));
        if (lotId is Guid pinned && pinned != Guid.Empty)
            available = available.Where(s => s.LotId == pinned);
        return available.Sum(s => s.Quantity);
    }

    private async Task<string?> LotCodeAsync(
        Guid materialId,
        Guid lotId,
        Dictionary<Guid, Dictionary<Guid, string>> cache,
        CancellationToken ct)
    {
        if (lotId == Guid.Empty)
            return null;
        if (!cache.TryGetValue(materialId, out var byId))
        {
            byId = new Dictionary<Guid, string>();
            try
            {
                foreach (var lot in await _logi.ListLotsAsync(materialId, ct))
                {
                    var code = (lot.Code ?? "").Trim();
                    if (code.Length > 0)
                        byId[lot.Id] = code;
                }
            }
            catch (InvalidOperationException)
            {
            }

            cache[materialId] = byId;
        }

        return byId.TryGetValue(lotId, out var found) ? found : null;
    }

    private static string? JoinLotCodes(IEnumerable<string?> codes)
    {
        var lots = codes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return lots.Count == 0 ? null : string.Join(",", lots);
    }

    private async Task<Guid?> ResolveLotIdAsync(Guid materialId, string? lotCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(lotCode))
            return null;
        var code = lotCode.Trim();
        var lots = await _logi.ListLotsAsync(materialId, ct);
        var lot = lots.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
        if (lot is null)
            throw new InvalidOperationException("lot_not_found");
        return lot.Id;
    }

    private async Task SetSlotQuantityAsync(
        Guid materialId, Guid warehouseId, Guid positionId, Guid rootId,
        decimal current, int target, string reason, OpIdempotencyKeys opKeys,
        Guid? lotId, CancellationToken ct)
    {
        if (lotId is Guid pinned && pinned != Guid.Empty)
        {
            var atPos = (await _logi.ListStockAsync(ct)).Where(s =>
                s.WarehouseId == warehouseId && s.LocationId == positionId);
            current = AvailableQuantity(atPos, materialId, pinned);
        }

        var delta = target - current;
        if (delta == 0)
            return;
        if (delta < 0)
        {
            var remaining = -delta;
            var atPos = (await _logi.ListStockAsync(ct))
                .Where(s =>
                    s.MaterialId == materialId
                    && s.WarehouseId == warehouseId
                    && s.LocationId == positionId
                    && s.Quantity > 0
                    && IsAvailableStock(s)
                    && (lotId is null || s.LotId == lotId.Value))
                .ToList();
            if (lotId is null)
                atPos = await OrderByFefoAsync(atPos, materialId, ct);
            foreach (var line in atPos)
            {
                if (remaining <= 0) break;
                var qty = Math.Min(line.Quantity, remaining);
                await _logi.PostLocationTransferAsync(
                    materialId,
                    warehouseId,
                    positionId,
                    rootId,
                    qty,
                    reason,
                    lotId: lotId ?? line.LotId,
                    idempotencyKey: opKeys.Next(),
                    ct: ct);
                remaining -= qty;
            }

            if (remaining > 0)
                throw new InvalidOperationException(lotId is null ? "stock_sync_failed" : "lot_stock_insufficient");
            return;
        }

        var stock = await _logi.ListStockAsync(ct);
        var rootLines = stock
            .Where(s =>
                s.MaterialId == materialId
                && s.WarehouseId == warehouseId
                && s.LocationId == rootId
                && s.Quantity > 0
                && IsAvailableStock(s)
                && (lotId is null || s.LotId == lotId.Value))
            .ToList();
        if (lotId is null)
            rootLines = await OrderByFefoAsync(rootLines, materialId, ct);
        var remainingUp = delta;
        foreach (var line in rootLines)
        {
            if (remainingUp <= 0) break;
            var qty = Math.Min(line.Quantity, remainingUp);
            await _logi.PostPutawayAsync(
                materialId,
                warehouseId,
                positionId,
                qty,
                reason,
                lotId: lotId ?? line.LotId,
                idempotencyKey: opKeys.Next(),
                ct: ct);
            remainingUp -= qty;
        }

        if (remainingUp > 0)
            throw new InvalidOperationException("stock_sync_failed");
    }

    /// <summary>Normaliza y valida GTIN de longitud fija (8/12/13/14) con dígito de control.</summary>
    public static string? ValidGtin(string? value, int length)
    {
        var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
        return digits.Length == length && Gs1Check(digits) ? digits : null;
    }

    private static bool Gs1Check(string digits)
    {
        var sum = 0;
        var timesThree = true;
        for (var i = digits.Length - 2; i >= 0; i--)
        {
            sum += (digits[i] - '0') * (timesThree ? 3 : 1);
            timesThree = !timesThree;
        }

        return digits[^1] - '0' == (10 - (sum % 10)) % 10;
    }

    private async Task<Guid> ResolveUnitIdAsync(CancellationToken ct)
    {
        await _logi.EnsureDefaultUnitsAsync(ct);
        var units = await _logi.ListUnitsAsync(ct);
        var unit = units.FirstOrDefault(u =>
            string.Equals(u.Code, "UN", StringComparison.OrdinalIgnoreCase)
            || string.Equals(u.Code, "EA", StringComparison.OrdinalIgnoreCase)
            || string.Equals(u.Code, "UDS", StringComparison.OrdinalIgnoreCase))
            ?? units.FirstOrDefault()
            ?? throw new InvalidOperationException("no_units");
        return unit.Id;
    }

    private async Task<(Dictionary<Guid, LogiWarehouseRow> Warehouses, Dictionary<Guid, LogiMaterialRow> Materials)> LoadScopedMastersAsync(
        CancellationToken ct)
    {
        var warehouseList = (await _logi.ListWarehousesAsync("Almacen", ct))
            .Where(IsOperationalAlmacen)
            .ToList();
        var materialList = (await _logi.ListMaterialsAsync(ct))
            .Where(m => m.IsActive)
            .ToList();
        warehouseList = _catalog.FilterWarehouses(warehouseList, w => w.Id, _logi.IsAdminOrGerente).ToList();
        materialList = _catalog.FilterMaterials(materialList, m => m.Id, _logi.IsAdminOrGerente).ToList();
        return (warehouseList.ToDictionary(w => w.Id), materialList.ToDictionary(m => m.Id));
    }

    private static bool IsAvailableStock(LogiStockRow line) =>
        string.Equals(line.Status, "Available", StringComparison.OrdinalIgnoreCase);

    private async Task<List<LogiStockRow>> OrderByFefoAsync(
        List<LogiStockRow> lines,
        Guid materialId,
        CancellationToken ct)
    {
        if (lines.Count <= 1)
            return lines;

        List<LogiLotRow> lots;
        try
        {
            lots = await _logi.ListLotsAsync(materialId, ct);
        }
        catch (InvalidOperationException)
        {
            return lines.OrderBy(s => s.LotId).ToList();
        }

        if (!lots.Any(l => l.ExpiryDate is not null))
            return lines.OrderBy(s => s.LotId).ToList();

        var expiry = new Dictionary<Guid, DateOnly?>();
        foreach (var lot in lots)
            expiry[lot.Id] = lot.ExpiryDate;

        return lines
            .OrderBy(s => expiry.TryGetValue(s.LotId, out var exp) && exp is DateOnly d ? d : DateOnly.MaxValue)
            .ThenBy(s => s.LotId)
            .ToList();
    }

    public static bool IsOperationalAlmacen(LogiWarehouseRow w)
    {
        if (!w.IsActive) return false;
        if (!string.Equals(w.SiteKind, "Almacen", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(w.LifecycleStatus)
            && !string.Equals(w.LifecycleStatus, "Active", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    internal static (int Rows, int Columns) InferGrid(IReadOnlyList<LogiLocationRow> locations)
    {
        var rows = locations.Count(l =>
            l.IsActive && string.Equals(l.Kind, "Row", StringComparison.OrdinalIgnoreCase));
        if (rows == 0) return (0, 0);

        var cols = locations
            .Where(l => l.IsActive && string.Equals(l.Kind, "Position", StringComparison.OrdinalIgnoreCase))
            .GroupBy(l => l.ParentId)
            .Select(g => g.Count())
            .DefaultIfEmpty(0)
            .Max();
        return (rows, cols);
    }

    internal static string RowCode(int row) =>
        $"R{row.ToString("D3", CultureInfo.InvariantCulture)}";

    internal static string PositionCode(int row, int col) =>
        $"{RowCode(row)}-P{col.ToString("D3", CultureInfo.InvariantCulture)}";

    internal static string DefaultPositionName(int row, int col) =>
        $"Fila {row} Puesto {col}";

    internal static string OccupancyName(string bin, string? color)
    {
        const int max = 150;
        var b = (bin ?? "").Trim();
        if (string.IsNullOrWhiteSpace(color))
            return b.Length <= max ? b : b[..max];

        var c = color.Trim();
        if (b.Length + OccupancySeparator.Length + c.Length <= max)
            return b + OccupancySeparator + c;

        var colorBudget = Math.Min(c.Length, 40);
        var binBudget = max - OccupancySeparator.Length - colorBudget;
        if (binBudget < 1)
            return b.Length <= max ? b : b[..max];
        if (b.Length > binBudget)
            b = b[..binBudget];
        var colorRoom = max - b.Length - OccupancySeparator.Length;
        if (colorRoom <= 0)
            return b;
        if (c.Length > colorRoom)
            c = c[..colorRoom];
        return b + OccupancySeparator + c;
    }

    internal static (string Bin, string? Color) ParseOccupancyName(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0)
            return ("", null);

        if (n.StartsWith("Fila ", StringComparison.OrdinalIgnoreCase))
            return ("", null);

        var sep = n.IndexOf(OccupancySeparator, StringComparison.Ordinal);
        if (sep < 0)
            return (n, null);

        var bin = n[..sep].Trim();
        var color = n[(sep + OccupancySeparator.Length)..].Trim();
        return (bin, string.IsNullOrWhiteSpace(color) ? null : color);
    }

    internal static bool NameStartsWithBin(string? name, string bin)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0 || string.IsNullOrWhiteSpace(bin))
            return false;
        if (n.Equals(bin, StringComparison.OrdinalIgnoreCase))
            return true;
        return n.StartsWith(bin + OccupancySeparator, StringComparison.OrdinalIgnoreCase);
    }

    internal static (int Row, int Col) ParseSlot(string code)
    {
        var m = Regex.Match(code ?? "", @"^R(\d+)-P(\d+)$", RegexOptions.IgnoreCase);
        if (!m.Success) return (0, 0);
        return (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    public static LogiLocationRow? FindRoot(IReadOnlyList<LogiLocationRow> locations)
    {
        var activeRoot = locations.FirstOrDefault(l =>
            l.IsActive && string.Equals(l.Kind, "Root", StringComparison.OrdinalIgnoreCase));
        if (activeRoot is not null)
            return activeRoot;

        var activeDefault = locations.FirstOrDefault(l =>
            l.IsActive && string.Equals(l.Code, "DEFAULT", StringComparison.OrdinalIgnoreCase));
        if (activeDefault is not null)
            return activeDefault;

        return locations.FirstOrDefault(l => string.Equals(l.Kind, "Root", StringComparison.OrdinalIgnoreCase))
            ?? locations.FirstOrDefault(l => string.Equals(l.Code, "DEFAULT", StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeModel(string? model)
    {
        var s = (model ?? "").Trim();
        if (s.Length == 0) return "";
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            if (char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.')
                sb.Append(ch);
            if (sb.Length >= 40) break;
        }
        return sb.ToString();
    }

    private static string MakeWarehouseCode(string name)
    {
        var sb = new StringBuilder();
        foreach (var ch in name.ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            if (sb.Length >= 12) break;
        }

        if (sb.Length < 2)
            sb.Append(Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
        return sb.ToString();
    }

    private sealed record ParkEvent(
        Guid MovementId,
        Guid MaterialId,
        Guid WarehouseId,
        DateTime PostedUtc,
        ParkReason Payload,
        bool IsUnpark,
        decimal SignedQuantity);
}

internal sealed class ParkReason
{
    public string? B { get; set; }
    public string? C { get; set; }
    public int R { get; set; }
    public int P { get; set; }
    public string? U { get; set; }
    public string? Ts { get; set; }
    public double? Lat { get; set; }
    public double? Lon { get; set; }
    public string? N { get; set; }
    public decimal? Q { get; set; }
    public string? L { get; set; }

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static string Serialize(
        string bin,
        string? color,
        int row,
        int col,
        string? user,
        DateTime utc,
        double? lat,
        double? lon,
        string? notes,
        decimal? qty = null,
        string? lot = null)
    {
        string Clip(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            var t = value.Trim();
            return t.Length <= max ? t : t[..max];
        }

        for (var noteMax = 80; noteMax >= 0; noteMax -= 20)
        {
            var lotMax = noteMax == 0 ? 12 : 40;
            var payload = new ParkReason
            {
                B = Clip(bin, 40),
                C = string.IsNullOrWhiteSpace(color) ? null : Clip(color, 30),
                R = row,
                P = col,
                U = string.IsNullOrWhiteSpace(user) ? null : Clip(user, 40),
                Ts = utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                Lat = lat,
                Lon = lon,
                N = string.IsNullOrWhiteSpace(notes) ? null : Clip(notes, noteMax),
                Q = qty is > 0 ? qty : null,
                L = string.IsNullOrWhiteSpace(lot) ? null : Clip(lot, lotMax),
            };
            var body = JsonSerializer.Serialize(payload, WriteOpts);
            var full = WarehousePlacementMapper.ParkReasonPrefix + body;
            if (full.Length <= 500)
                return full;
        }

        var minimal = WarehousePlacementMapper.ParkReasonPrefix + JsonSerializer.Serialize(new ParkReason
        {
            B = Clip(bin, 20),
            R = row,
            P = col,
            U = string.IsNullOrWhiteSpace(user) ? null : Clip(user, 20),
            Ts = utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            Q = qty is > 0 ? qty : null,
            L = string.IsNullOrWhiteSpace(lot) ? null : Clip(lot, 16),
        }, WriteOpts);
        return minimal.Length <= 500 ? minimal : minimal[..500];
    }

    public static string SerializeUnpark(
        string bin,
        string? color,
        int row,
        int col,
        string? user,
        DateTime utc,
        decimal? qty = null)
    {
        var body = JsonSerializer.Serialize(new ParkReason
        {
            B = string.IsNullOrWhiteSpace(bin) ? null : bin.Trim(),
            C = string.IsNullOrWhiteSpace(color) ? null : color.Trim(),
            R = row,
            P = col,
            U = string.IsNullOrWhiteSpace(user) ? null : user.Trim(),
            Ts = utc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
            N = "unpark",
            Q = qty is > 0 ? qty : null,
        }, WriteOpts);
        var full = WarehousePlacementMapper.UnparkReasonPrefix + body;
        return full.Length <= 500 ? full : full[..500];
    }

    public static ParkReason Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ParkReason();
        try
        {
            return JsonSerializer.Deserialize<ParkReason>(json, ReadOpts) ?? new ParkReason();
        }
        catch
        {
            return new ParkReason();
        }
    }
}

/// <summary>Caché local opcional del historial de aparcamientos.</summary>
/// <summary>Keys Idempotency-Key únicas por POST dentro de una acción de negocio.</summary>
public sealed class OpIdempotencyKeys
{
    private readonly string _op = Guid.NewGuid().ToString("N");
    private int _seq;

    public string Next() => $"{_op}-{Interlocked.Increment(ref _seq):000}";
}

public sealed class LocalParkHistory
{
    private readonly string _path;
    private readonly object _gate = new();

    public LocalParkHistory(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GestionAlmacenProductos",
            "park-history.json");
    }

    public void Append(ProductPlacementDto dto)
    {
        lock (_gate)
        {
            var list = LoadUnlocked();
            list.Insert(0, dto);
            if (list.Count > 2000) list = list.Take(2000).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = false }));
        }
    }

    public List<ProductPlacementDto> List(string? binFilter, int take)
    {
        lock (_gate)
        {
            IEnumerable<ProductPlacementDto> q = LoadUnlocked();
            if (!string.IsNullOrWhiteSpace(binFilter))
            {
                var f = binFilter.Trim();
                q = q.Where(v =>
                    v.Bin.Contains(f, StringComparison.OrdinalIgnoreCase)
                    || v.Model.Contains(f, StringComparison.OrdinalIgnoreCase));
            }

            return q.Take(take).ToList();
        }
    }

    private List<ProductPlacementDto> LoadUnlocked()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return JsonSerializer.Deserialize<List<ProductPlacementDto>>(File.ReadAllText(_path)) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
