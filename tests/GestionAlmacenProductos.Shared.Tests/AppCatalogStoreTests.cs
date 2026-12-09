using GestionAlmacenProductos.Shared.Catalog;
using Xunit;

namespace GestionAlmacenProductos.Shared.Tests;

public sealed class AppCatalogStoreTests
{
    [Fact]
    public void Operario_fail_closed_when_catalog_empty()
    {
        var path = Path.Combine(Path.GetTempPath(), "gap-catalog-tests", Guid.NewGuid().ToString("N"), "catalog.json");
        var store = new AppCatalogStore(path);
        var id = Guid.NewGuid();
        var rows = new[] { new { Id = id } };

        var filtered = store.FilterWarehouses(rows, r => r.Id, adminBypass: false);
        Assert.Empty(filtered);
    }

    [Fact]
    public void Admin_bypass_sees_all_and_include_persists()
    {
        var path = Path.Combine(Path.GetTempPath(), "gap-catalog-tests", Guid.NewGuid().ToString("N"), "catalog.json");
        var store = new AppCatalogStore(path);
        var id = Guid.NewGuid();
        var rows = new[] { new { Id = id } };

        Assert.Single(store.FilterWarehouses(rows, r => r.Id, adminBypass: true));

        store.IncludeWarehouse(id);
        var reloaded = new AppCatalogStore(path);
        Assert.True(reloaded.IncludesWarehouse(id));
        Assert.Single(reloaded.FilterWarehouses(rows, r => r.Id, adminBypass: false));
    }

    [Fact]
    public void Export_import_roundtrip_preserves_ids()
    {
        var pathA = Path.Combine(Path.GetTempPath(), "gap-catalog-tests", Guid.NewGuid().ToString("N"), "a.json");
        var pathB = Path.Combine(Path.GetTempPath(), "gap-catalog-tests", Guid.NewGuid().ToString("N"), "b.json");
        var a = new AppCatalogStore(pathA);
        var wh = Guid.NewGuid();
        var mat = Guid.NewGuid();
        a.SetWarehouses([wh]);
        a.SetMaterials([mat]);

        var json = a.ExportJson();
        var b = new AppCatalogStore(pathB);
        var snap = b.ImportJson(json);

        Assert.Contains(wh, snap.WarehouseIds);
        Assert.Contains(mat, snap.MaterialIds);
        Assert.True(b.IncludesWarehouse(wh));
        Assert.True(b.IncludesMaterial(mat));
    }

    [Fact]
    public void Import_empty_json_throws()
    {
        var path = Path.Combine(Path.GetTempPath(), "gap-catalog-tests", Guid.NewGuid().ToString("N"), "catalog.json");
        var store = new AppCatalogStore(path);
        Assert.Throws<InvalidOperationException>(() => store.ImportJson("   "));
    }
}
