using MediatR;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Notification.API.Controllers;
using Notification.Application.Common.Models;
using Notification.Application.DTOs;
using Notification.Application.Features.Notifications.Queries.GetPendingCountForAdmin;
using Notification.Application.Features.Notifications.Queries.GetPendingForAdmin;

namespace Notification.UnitTests.Controllers;

public class AdminNotificationsControllerTests
{
    private readonly Mock<ISender> _mediatorMock = new();
    private readonly AdminNotificationsController _controller;

    public AdminNotificationsControllerTests()
    {
        _controller = new AdminNotificationsController(_mediatorMock.Object);
    }

    [Fact]
    public async Task GetPendingReports_ReturnsOkWithPagedPendingReports()
    {
        var paged = PagedResponse<PendingReportDto>.Create(
            new List<PendingReportDto>
            {
                new() { ReportId = Guid.NewGuid(), PostId = Guid.NewGuid(), Content = "Spam report" }
            },
            page: 1,
            pageSize: 10,
            totalCount: 1);

        _mediatorMock
            .Setup(m => m.Send(It.Is<GetPendingForAdminQuery>(q => q.Page == 1 && q.PageSize == 10), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResponseModel<PagedResponse<PendingReportDto>>.Success(paged));

        var actionResult = await _controller.GetPendingReports(1, 10, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<PagedResponse<PendingReportDto>>>(ok.Value);
        Assert.True(body.IsSuccess);
        Assert.Single(body.Data!.Items);
    }

    [Fact]
    public async Task GetPendingCount_ReturnsOkWithPendingReportCount()
    {
        var now = DateTime.UtcNow;
        var expected = ResponseModel<PendingReportCountDto>.Success(new PendingReportCountDto
        {
            PendingCount = 3,
            OldestPendingAt = now
        });

        _mediatorMock
            .Setup(m => m.Send(It.IsAny<GetPendingCountForAdminQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var actionResult = await _controller.GetPendingCount(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ResponseModel<PendingReportCountDto>>(ok.Value);
        Assert.Equal(3, body.Data!.PendingCount);
        Assert.Equal(now, body.Data.OldestPendingAt);
    }
}
