using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Moq;
using Notification.API.Controllers;
using Notification.API.DTOs;
using Notification.API.Hubs;
using Notification.Domain.Contracts;
using Notification.Domain.Enums;
using NotificationEntity = Notification.Domain.Entities.Notification;

namespace Notification.UnitTests.Controllers;

public class InternalNotificationsControllerTests
{
    private const string ValidApiKey = "test-internal-api-key-123";
    private readonly Mock<INotificationRepository> _repoMock = new();
    private readonly Mock<IHubContext<NotificationsHub>> _hubMock = new();
    private readonly Mock<IHubClients> _clientsMock = new();
    private readonly Mock<IClientProxy> _clientProxyMock = new();
    private readonly IConfiguration _configuration;

    public InternalNotificationsControllerTests()
    {
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApiKey:Key"] = ValidApiKey
            })
            .Build();

        _clientsMock.Setup(c => c.Group(It.IsAny<string>())).Returns(_clientProxyMock.Object);
        _hubMock.Setup(h => h.Clients).Returns(_clientsMock.Object);
    }

    private InternalNotificationsController CreateController(string? apiKeyHeader)
    {
        var controller = new InternalNotificationsController(_repoMock.Object, _hubMock.Object, _configuration);
        var httpContext = new DefaultHttpContext();
        if (apiKeyHeader != null)
        {
            httpContext.Request.Headers["X-Api-Key"] = apiKeyHeader;
        }
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }

    [Fact]
    public async Task Ingest_WithoutApiKey_ReturnsUnauthorized()
    {
        var controller = CreateController(null);
        var request = new IngestNotificationsRequest
        {
            Items = new List<NotificationIngestItem>
            {
                new() { RecipientId = Guid.NewGuid(), Type = (int)NotificationType.PostLiked, Content = "Liked" }
            }
        };

        var result = await controller.Ingest(request, CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Ingest_WithInvalidApiKey_ReturnsUnauthorized()
    {
        var controller = CreateController("wrong-key");
        var request = new IngestNotificationsRequest
        {
            Items = new List<NotificationIngestItem>
            {
                new() { RecipientId = Guid.NewGuid(), Type = (int)NotificationType.PostLiked, Content = "Liked" }
            }
        };

        var result = await controller.Ingest(request, CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Ingest_WithEmptyItems_ReturnsBadRequest()
    {
        var controller = CreateController(ValidApiKey);
        var request = new IngestNotificationsRequest { Items = new List<NotificationIngestItem>() };

        var result = await controller.Ingest(request, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Ingest_ValidStandardNotification_SavesAndBroadcastsToUserGroup()
    {
        var controller = CreateController(ValidApiKey);
        var recipientId = Guid.NewGuid();
        var request = new IngestNotificationsRequest
        {
            Items = new List<NotificationIngestItem>
            {
                new()
                {
                    RecipientId = recipientId,
                    Type = (int)NotificationType.PostCommented,
                    Content = "New comment on your post",
                    LinkUrl = "/posts/123"
                }
            }
        };

        var result = await controller.Ingest(request, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(ok.Value);
        _repoMock.Verify(r => r.AddRange(It.Is<IEnumerable<NotificationEntity>>(list => list.Count() == 1)), Times.Once);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _clientsMock.Verify(c => c.Group($"user-{recipientId}"), Times.Once);
        _clientProxyMock.Verify(p => p.SendCoreAsync("notification-received", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
        _clientsMock.Verify(c => c.Group("admins"), Times.Never);
    }

    [Fact]
    public async Task Ingest_PendingReportNotification_BroadcastsToUserAndAdminsGroup()
    {
        var controller = CreateController(ValidApiKey);
        var recipientId = Guid.NewGuid();
        var request = new IngestNotificationsRequest
        {
            Items = new List<NotificationIngestItem>
            {
                new()
                {
                    RecipientId = recipientId,
                    Type = (int)NotificationType.PendingReport,
                    Content = "New report awaiting review",
                    RelatedEntityId = Guid.NewGuid()
                }
            }
        };

        var result = await controller.Ingest(request, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        _clientsMock.Verify(c => c.Group($"user-{recipientId}"), Times.Once);
        _clientsMock.Verify(c => c.Group("admins"), Times.Once);
        _clientProxyMock.Verify(p => p.SendCoreAsync("pending-report-received", It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResolvePending_WithInvalidApiKey_ReturnsUnauthorized()
    {
        var controller = CreateController("invalid");
        var result = await controller.ResolvePending(new ResolvePendingReportRequest { ReportId = Guid.NewGuid() }, CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task ResolvePending_WithValidApiKey_MarksPendingResolvedAndReturnsOk()
    {
        var controller = CreateController(ValidApiKey);
        var reportId = Guid.NewGuid();

        var result = await controller.ResolvePending(new ResolvePendingReportRequest { ReportId = reportId }, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        _repoMock.Verify(r => r.MarkPendingReportResolvedAsync(reportId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
