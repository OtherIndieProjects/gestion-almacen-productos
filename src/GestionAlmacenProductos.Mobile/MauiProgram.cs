using GestionAlmacenProductos.Mobile.Services;
using GestionAlmacenProductos.Shared.Catalog;
using GestionAlmacenProductos.Shared.Logi;
using ZXing.Net.Maui.Controls;

namespace GestionAlmacenProductos.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBarcodeReader();

        builder.Services.AddSingleton<AppSettings>();
        builder.Services.AddSingleton<LocService>();
        builder.Services.AddSingleton<BrandService>();
        builder.Services.AddSingleton<LogiClient>();
        builder.Services.AddSingleton<LogiChatHub>();
        builder.Services.AddSingleton(sp =>
            new AppCatalogStore(Path.Combine(FileSystem.AppDataDirectory, "catalog.json")));
        builder.Services.AddSingleton(sp =>
            new WarehousePlacementMapper(
                sp.GetRequiredService<LogiClient>(),
                Path.Combine(FileSystem.AppDataDirectory, "park-history.json"),
                sp.GetRequiredService<AppCatalogStore>()));
        builder.Services.AddSingleton<ApiClient>();
        builder.Services.AddTransient<Pages.LoginPage>();
        builder.Services.AddTransient<Pages.MainPage>();
        builder.Services.AddTransient<Pages.ChatPage>();
        builder.Services.AddTransient<Pages.CatalogImportPage>();

        return builder.Build();
    }
}
