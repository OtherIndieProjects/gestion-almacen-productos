using GestionAlmacenProductos.Shared.Dtos;
using GestionAlmacenProductos.Shared.Logi;
using Xunit;

namespace GestionAlmacenProductos.Shared.Tests;

public sealed class ChatPermissionTests
{
    [Fact]
    public void Chat_permission_constants_match_logi_contract()
    {
        Assert.Equal("Chat.Read", LogiPermissions.ChatRead);
        Assert.Equal("Chat.Post", LogiPermissions.ChatPost);
        Assert.Equal("/hubs/chat", LogiApiPaths.ChatHub);
        Assert.Equal("/api/v1/internal/chat/channels", LogiApiPaths.ChatChannels);
    }

    [Fact]
    public void Channel_list_label_includes_unread()
    {
        var c = new ChatChannelDto { Title = "Global", UnreadCount = 3 };
        Assert.Equal("Global (3)", c.ListLabel);
        c.UnreadCount = 0;
        Assert.Equal("Global", c.ListLabel);
    }
}
