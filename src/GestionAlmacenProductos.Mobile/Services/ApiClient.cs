using GestionAlmacenProductos.Shared.Dtos;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.Mobile.Services;

/// <summary>Cliente móvil sobre Logi Compass.</summary>
public sealed class ApiClient
{
    private readonly AppSettings _settings;
    private readonly LogiClient _logi;
    private readonly LogiChatHub _chatHub;
    private readonly WarehousePlacementMapper _mapper;
    private bool _chatListenerWired;

    public ApiClient(
        AppSettings settings,
        LogiClient logi,
        LogiChatHub chatHub,
        WarehousePlacementMapper mapper)
    {
        _settings = settings;
        _logi = logi;
        _chatHub = chatHub;
        _mapper = mapper;
        _logi.AccessTokenRefreshed += () =>
        {
            try
            {
                _settings.Token = _logi.AccessToken;
                _settings.RefreshToken = _logi.RefreshToken;
                if (_logi.UserId != Guid.Empty)
                    _settings.UserId = _logi.UserId.ToString("D");
                if (!string.IsNullOrWhiteSpace(_logi.DisplayName))
                    _settings.DisplayName = _logi.DisplayName;
                if (!string.IsNullOrWhiteSpace(_logi.UserName))
                    _settings.Username = _logi.UserName;
            }
            catch { /* almacenamiento seguro */ }

            _ = _chatHub.ReconnectAfterTokenRefreshAsync();
        };
    }

    public bool CanAdjustStock => _logi.CanAdjustStock;
    public bool CanPark => _logi.CanPark;
    public bool IsAdminOrGerente => _logi.IsAdminOrGerente;
    public bool CanChat => _logi.CanChat;
    public bool CanChatRead => _logi.CanChatRead;
    public bool CanChatPost => _logi.CanChatPost;
    public bool ClaimsKnown => _logi.ClaimsKnown;
    public bool IsAuthenticated => _logi.IsAuthenticated;
    /// <summary>Si true, no se muestran notificaciones locales (ChatPage en primer plano).</summary>
    public bool ChatPageVisible { get; set; }
    public LogiClient Logi => _logi;
    public LogiChatHub ChatHub => _chatHub;

    private WarehousePlacementMapper EnsureConfigured()
    {
        if (!_settings.HasHostConfigured)
            throw new InvalidOperationException("host_not_configured");
        _logi.Configure(_settings.BaseUrl);
        if (!string.IsNullOrWhiteSpace(_settings.Token)
            && Guid.TryParse(_settings.UserId, out var userId))
        {
            _logi.RestoreSession(
                _settings.BaseUrl,
                _settings.Token,
                _settings.RefreshToken,
                _settings.Username,
                userId,
                _settings.DisplayName);
        }

        return _mapper;
    }

    public async Task<bool> HealthAsync(CancellationToken ct = default)
    {
        EnsureConfigured();
        return await _logi.PingAsync(ct);
    }

    public async Task<bool> ValidateSessionAsync(CancellationToken ct = default)
    {
        EnsureConfigured();
        var ok = await _logi.ValidateSessionAsync(ct);
        if (ok)
        {
            _settings.Token = _logi.AccessToken;
            _settings.RefreshToken = _logi.RefreshToken;
            _settings.UserId = _logi.UserId.ToString("D");
            _settings.DisplayName = _logi.DisplayName;
            _settings.Username = _logi.UserName;
            await StartChatSessionAsync(ct);
        }
        return ok;
    }

    public async Task<LoginResponse> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        EnsureConfigured();
        var res = await _logi.LoginAsync(username, password, ct);
        _settings.Token = res.Token;
        _settings.RefreshToken = res.RefreshToken;
        _settings.UserId = res.UserId.ToString("D");
        _settings.DisplayName = res.DisplayName;
        _settings.Username = res.Username;
        await StartChatSessionAsync(ct);
        return res;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            EnsureConfigured();
            await _logi.LogoutServerAsync(ct);
        }
        catch { /* ignore */ }
        await StopChatSessionAsync();
        _logi.ClearSession();
        _settings.ClearSession();
    }

    public async Task StartChatSessionAsync(CancellationToken ct = default)
    {
        EnsureConfigured();
        if (!_logi.CanChatRead) return;
        WireChatNotifications();
        try
        {
            await _chatHub.StartSessionAsync(ct);
        }
        catch
        {
            /* hub opcional: REST sigue usable; LastError queda en hub */
        }
    }

    public async Task StopChatSessionAsync()
    {
        if (_chatListenerWired)
        {
            _chatHub.MessageReceived -= OnChatMessage;
            _chatListenerWired = false;
        }

        try { await _chatHub.DisconnectAsync(); } catch { /* ignore */ }
    }

    private void WireChatNotifications()
    {
        if (_chatListenerWired) return;
        _chatHub.MessageReceived += OnChatMessage;
        _chatListenerWired = true;
        ChatLocalNotifier.EnsureChannel();
    }

    private void OnChatMessage(ChatMessageDto message)
    {
        if (message.AuthorUserId == _logi.UserId) return;
        if (ChatPageVisible) return;
        MainThread.BeginInvokeOnMainThread(() =>
            ChatLocalNotifier.Show($"Chat: {message.AuthorUserName}", message.Body));
    }

    public async Task<List<WarehouseDto>> GetWarehousesAsync(CancellationToken ct = default)
    {
        var mapper = EnsureConfigured();
        return await mapper.GetWarehousesAsync(ct);
    }

    public async Task<ProductPlacementDto> PlaceProductAsync(ProductPlacementRequest req, CancellationToken ct = default)
    {
        var mapper = EnsureConfigured();
        return await mapper.PutawayAsync(req, ct);
    }

    public async Task<ProductPlacementDto> ClearSlotAsync(
        Guid warehouseId,
        int row,
        int position,
        Guid? materialId = null,
        CancellationToken ct = default)
    {
        var mapper = EnsureConfigured();
        return await mapper.ClearSlotAsync(warehouseId, row, position, materialId, ct);
    }

    public async Task<LogiLotRow> CreateLotAsync(Guid materialId, string code, CancellationToken ct = default)
    {
        EnsureConfigured();
        return await _logi.CreateLotAsync(materialId, code, ct: ct);
    }

    public async Task<LogiMaterialRow?> FindMaterialAsync(Guid materialId, CancellationToken ct = default)
    {
        EnsureConfigured();
        return await _logi.FindMaterialAsync(materialId, ct);
    }

    public async Task<ScanHit?> ScanAsync(string code, CancellationToken ct = default)
    {
        EnsureConfigured();
        return await _logi.ScanAsync(code, ct);
    }

    public async Task<List<ProductPlacementDto>> GetCurrentAsync(CancellationToken ct = default)
    {
        var mapper = EnsureConfigured();
        return await mapper.GetCurrentAsync(ct);
    }

    public async Task<List<ProductPlacementDto>> GetHistoryAsync(string? codeFilter = null, int take = 50, CancellationToken ct = default)
    {
        var mapper = EnsureConfigured();
        return await mapper.GetHistoryAsync(codeFilter, take, ct);
    }
}
