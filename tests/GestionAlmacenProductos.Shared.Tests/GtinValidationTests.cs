using GestionAlmacenProductos.Shared.Logi;
using Xunit;

namespace GestionAlmacenProductos.Shared.Tests;

public sealed class GtinValidationTests
{
    [Fact]
    public void ValidGtin_rejects_wrong_length_and_bad_check()
    {
        Assert.Null(WarehousePlacementMapper.ValidGtin("123", 13));
        Assert.Null(WarehousePlacementMapper.ValidGtin("", 13));
        // 13 dígitos con check digit incorrecto
        Assert.Null(WarehousePlacementMapper.ValidGtin("4006381333930", 13));
    }

    [Fact]
    public void PackQuantityForCode_uses_one_or_scanned_pack()
    {
        var ean = "4006381333931";
        var dun = "14006381333938";
        Assert.Equal(1, WarehousePlacementMapper.PackQuantityForCode(dun, ean, dun));
        Assert.Equal(1, WarehousePlacementMapper.PackQuantityForCode(ean, ean, dun));
        Assert.Equal(6, WarehousePlacementMapper.PackQuantityForCode(dun, ean, dun, 6));
        Assert.Equal(1, WarehousePlacementMapper.PackQuantityForCode("other", ean, dun, 6));
    }
}
