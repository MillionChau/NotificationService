using AutoMapper;
using Moq;
using Notification.Application.Common.Exceptions;
using Notification.Application.Common.Interfaces;
using Notification.Application.Common.Mappings;
using Notification.Application.Features.Notifications.Commands.MarkAllAsRead;
using Notification.Application.Features.Notifications.Commands.MarkAsRead;
using Notification.Application.Features.Notifications.Queries.GetMyNotifications;
using Notification.Domain.Contracts;
using Notification.Domain.Enums;
using NotificationEntity = Notification.Domain.Entities.Notification;

namespace Notification.UnitTests.Features.Notifications;

public class NotificationHandlersTests
{
    private readonly Mock<INotificationRepository> _repoMock = new();
    private readonly Mock<ICurrentUserService> _currentUserMock = new();
    private readonly IMapper _mapper;

    public NotificationHandlersTests()
    {
        var config = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfile>());
        _mapper = config.CreateMapper();
    }

    [Fact]
    public async Task GetMyNotifications_WhenUnauthenticated_ReturnsError()
    {
        _currentUserMock.Setup(u => u.UserId).Returns((Guid?)null);
        var handler = new GetMyNotificationsQueryHandler(_repoMock.Object, _currentUserMock.Object, _mapper);

        var result = await handler.Handle(new GetMyNotificationsQuery(1, 20, null), CancellationToken.None);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task GetMyNotifications_WhenAuthenticated_ReturnsMappedPagedItems()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(u => u.UserId).Returns(userId);
        var items = new List<NotificationEntity>
        {
            new() { Id = Guid.NewGuid(), RecipientId = userId, Type = NotificationType.PostLiked, Content = "Test", IsRead = false }
        };
        _repoMock.Setup(r => r.GetByRecipientAsync(userId, 1, 20, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((items, 1));

        var handler = new GetMyNotificationsQueryHandler(_repoMock.Object, _currentUserMock.Object, _mapper);
        var result = await handler.Handle(new GetMyNotificationsQuery(1, 20, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Data!.Items);
        Assert.Equal("Test", result.Data.Items[0].Content);
    }

    [Fact]
    public async Task MarkAsRead_WhenNotificationNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(u => u.UserId).Returns(userId);
        _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((NotificationEntity?)null);

        var handler = new MarkAsReadCommandHandler(_repoMock.Object, _currentUserMock.Object);

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(new MarkAsReadCommand(Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task MarkAsRead_WhenOwnedByAnotherUser_ThrowsForbiddenException()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var notifId = Guid.NewGuid();
        _currentUserMock.Setup(u => u.UserId).Returns(userId);
        _repoMock.Setup(r => r.GetByIdAsync(notifId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NotificationEntity { Id = notifId, RecipientId = otherUserId, IsRead = false });

        var handler = new MarkAsReadCommandHandler(_repoMock.Object, _currentUserMock.Object);

        await Assert.ThrowsAsync<ForbiddenException>(() => handler.Handle(new MarkAsReadCommand(notifId), CancellationToken.None));
    }

    [Fact]
    public async Task MarkAsRead_WhenOwner_MarksReadAndReturnsRemainingUnreadCount()
    {
        var userId = Guid.NewGuid();
        var notifId = Guid.NewGuid();
        var entity = new NotificationEntity { Id = notifId, RecipientId = userId, IsRead = false };
        _currentUserMock.Setup(u => u.UserId).Returns(userId);
        _repoMock.Setup(r => r.GetByIdAsync(notifId, It.IsAny<CancellationToken>())).ReturnsAsync(entity);
        _repoMock.Setup(r => r.CountUnreadAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(3);

        var handler = new MarkAsReadCommandHandler(_repoMock.Object, _currentUserMock.Object);
        var result = await handler.Handle(new MarkAsReadCommand(notifId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(entity.IsRead);
        Assert.NotNull(entity.ReadAt);
        Assert.Equal(3, result.Data!.UnreadCountAfter);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task MarkAllAsRead_MarksAllUnreadAndReturnsZero()
    {
        var userId = Guid.NewGuid();
        var unread = new List<NotificationEntity>
        {
            new() { Id = Guid.NewGuid(), RecipientId = userId, IsRead = false },
            new() { Id = Guid.NewGuid(), RecipientId = userId, IsRead = false }
        };
        _currentUserMock.Setup(u => u.UserId).Returns(userId);
        _repoMock.Setup(r => r.GetUnreadByRecipientAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(unread);

        var handler = new MarkAllAsReadCommandHandler(_repoMock.Object, _currentUserMock.Object);
        var result = await handler.Handle(new MarkAllAsReadCommand(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.All(unread, n => Assert.True(n.IsRead));
        Assert.Equal(0, result.Data!.UnreadCountAfter);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
