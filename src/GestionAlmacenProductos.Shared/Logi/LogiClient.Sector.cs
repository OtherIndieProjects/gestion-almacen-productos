using System.Net.Http.Json;
using System.Text.Json;

namespace GestionAlmacenProductos.Shared.Logi;

public sealed class DevicePick
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Label => string.IsNullOrWhiteSpace(Code) ? Id.ToString("D") : $"{Code} ({Kind})";
}

public sealed class ExcursionPick
{
    public DateTimeOffset StartedUtc { get; set; }
    public decimal MinCelsius { get; set; }
    public decimal MaxCelsius { get; set; }
    public string Status { get; set; } = "";
    public string Started => StartedUtc.ToLocalTime().ToString("g");
    public string Min => MinCelsius.ToString("0.0");
    public string Max => MaxCelsius.ToString("0.0");
}

public sealed partial class LogiClient
{
    public async Task<JsonElement> GetHandlingAsync(Guid materialId, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(HttpMethod.Get, $"/api/v1/internal/materials/{materialId:D}/handling", null, ct);
        await EnsureSuccess(res, "handling_failed", ct);
        return await res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
    }

    public async Task SaveHandlingAsync(Guid materialId, object body, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(HttpMethod.Put, $"/api/v1/internal/materials/{materialId:D}/handling", body, ct);
        await EnsureSuccess(res, "handling_failed", ct);
    }

    public async Task SaveLocationHandlingAsync(Guid locationId, object body, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(HttpMethod.Put, $"/api/v1/internal/locations/{locationId:D}/handling", body, ct);
        await EnsureSuccess(res, "location_handling_failed", ct);
    }

    public async Task<Guid> BindSensorAsync(Guid deviceId, Guid locationId, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(
            HttpMethod.Post,
            "/api/v1/internal/cold-chain/sensors",
            new { deviceId, locationId, silentAfterMinutes = 30 },
            ct);
        await EnsureSuccess(res, "sensor_failed", ct);
        using var doc = System.Text.Json.JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    public async Task AddReadingAsync(Guid sensorId, decimal celsius, decimal? humidity, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(
            HttpMethod.Post,
            "/api/v1/internal/cold-chain/readings",
            new { sensorId, celsius, humidity },
            ct);
        await EnsureSuccess(res, "reading_failed", ct);
    }

    public async Task<List<DevicePick>> ListDevicesAsync(string ownerApp, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(HttpMethod.Get, $"/api/v1/internal/devices?ownerApp={Uri.EscapeDataString(ownerApp)}", null, ct);
        await EnsureSuccess(res, "devices_failed", ct);
        return await res.Content.ReadFromJsonAsync<List<DevicePick>>(JsonOptions, ct) ?? [];
    }

    public async Task<List<ExcursionPick>> ListOpenExcursionsAsync(CancellationToken ct = default)
    {
        var res = await SendAuthAsync(HttpMethod.Get, "/api/v1/internal/cold-chain/excursions?openOnly=true", null, ct);
        await EnsureSuccess(res, "excursions_failed", ct);
        return await res.Content.ReadFromJsonAsync<List<ExcursionPick>>(JsonOptions, ct) ?? [];
    }

    public async Task SetSerialAsync(Guid materialId, string code, string status, CancellationToken ct = default)
    {
        var res = await SendAuthAsync(
            HttpMethod.Post,
            "/api/v1/internal/serials",
            new { materialId, code, status },
            ct);
        await EnsureSuccess(res, "serial_failed", ct);
    }
}
