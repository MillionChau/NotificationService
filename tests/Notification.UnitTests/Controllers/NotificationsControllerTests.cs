using MediatR;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Notification.API.Controllers;
using Notification.Application.Common.Models;
using Notification.Application.DTOs;
using Notification.Application.Features.Notifications.Commands.MarkAllAsRead;
using Notification.Application.Features.Notifications.Commands.MarkAsRead;
using Notification.Application.Features.Notifications.Queries.GetMyNotifications;
using Notification.Application.Features.Notifications.Queries.GetUnreadCount;
using Notification.Domain.Enums;

namespace Notification.UnitTests.Controllers;

public class NotificationsControllerTests
{
    private readonly Mock<ISender> _mediatorMock = new();
    private readonly NotificationsController _controller;

    public NotificationsControllerTests()
    {
        _controller = new NotificationsController(_mediatorMock.Object);
    }

    [Fact]
    public async Task GetMy_ReturnsOkWithPagedNotifications()
    {
        var paged = PagedResponse<NotificationDto>.Create(
            new List<NotificationDto>
            {
                new() { Id = Guid.NewGuid(), Type = NotificationType.PostLiked, Content = "Liked", IsRead = false }
            },
            page: 1,
            pageSize: 20,
            totalCount: 1);
        var expected = ResponseModel<PagedResponse<NotificationDto>>.Success(paged);

        _mediatorMock
            .Setup(m => m.Send(It.Is<GetMyNotificationsQuery>(q => q.Page == 1 && q.PageSize == 20 && q.IsRead == false), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var actionResult = await _controller.GetMy(1, 20, false, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<PagedResponse<NotificationDto>>>(ok.Value);
        Assert.True(body.IsSuccess);
        Assert.Single(body.Data!.Items);
    }

    [Fact]
    public async Task GetUnreadCount_ReturnsOkWithUnreadCount()
    {
        var expected = ResponseModel<UnreadCountDto>.Success(new UnreadCountDto { UnreadCount = 5 });
        _mediatorMock
            .Setup(m => m.Send(It.IsAny<GetUnreadCountQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var actionResult = await _controller.GetUnreadCount(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<UnreadCountDto>>(ok.Value);
        Assert.Equal(5, body.Data!.UnreadCount);
    }

    [Fact]
    public async Task MarkAsRead_DispatchesCommandWithIdAndReturnsOk()
    {
        var id = Guid.NewGuid();
        var expected = ResponseModel<MarkReadResultDto>.Success(new MarkReadResultDto { Success = true, UnreadCountAfter = 2 });

        _mediatorMock
            .Setup(m => m.Send(It.Is<MarkAsReadCommand>(c => c.Id == id), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var actionResult = await _controller.MarkAsRead(id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<MarkReadResultDto>>(ok.Value);
        Assert.True(body.Data!.Success);
        Assert.Equal(2, body.Data.UnreadCountAfter);
    }

    [Fact]
    public async Task MarkAllAsRead_DispatchesCommandAndReturnsZeroUnread()
    {
        var expected = ResponseModel<MarkReadResultDto>.Success(new MarkReadResultDto { Success = true, UnreadCountAfter = 0 });
        _mediatorMock
            .Setup(m => m.Send(It.IsAny<MarkAllAsReadCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var actionResult = await _controller.MarkAllAsRead(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<MarkReadResultDto>>(ok.Value);
        Assert.True(body.Data!.Success);
        Assert.Equal(0, body.Data.UnreadCountAfter);
    }
}
