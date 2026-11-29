using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using TDining.Api.Application.DTOs;
using TDining.Api.Domain.Entities;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TDining.Api.Infrastructure.Persistence;
using TDining.Api.Infrastructure.Security;

namespace TDining.Api.Tests.Api;

public sealed class ApiEndpointTests
{
    [Fact]
    public async Task Bootstrap_CreatesOnlyOneAdministratorFromExplicitConfiguration()
    {
        await using var factory = new TDiningApiFactory("bootstrap-admin", "bootstrap-password-123");
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-TDining-Request", "1");
        var response = await client.PostAsJsonAsync("/auth/login", new LoginRequest("bootstrap-admin", "bootstrap-password-123"));
        response.EnsureSuccessStatusCode();
        using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Admin", session.RootElement.GetProperty("role").GetString());
        using var scope = factory.Services.CreateScope();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["TDining:Bootstrap:Username"] = "other", ["TDining:Bootstrap:Password"] = "another-password-123" }).Build();
        await BootstrapAdmin.InitializeAsync(scope.ServiceProvider, configuration);
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<TDiningDbContext>().StaffLogins.CountAsync());
    }

    [Fact]
    public async Task StaffLogin_RequiresAdminAndStoresAHashedPassword()
    {
        await using var factory = new TDiningApiFactory();
        using var admin = await factory.CreateSignedInClientAsync();
        using var manager = await factory.CreateSignedInClientAsync(StaffRole.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/staff", new CreateStaffMemberCommand("Blocked"))).StatusCode);
        var created = await admin.PostAsJsonAsync("/staff", new CreateStaffMemberCommand("Cashier"));
        var staff = (await created.Content.ReadFromJsonAsync<StaffMember>())!;
        var credentials = new CreateStaffLoginRequest("cashier", "example-secret-password", StaffRole.Cashier);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/staff/{staff.Id}/login", credentials)).StatusCode);
        (await admin.PostAsJsonAsync($"/staff/{staff.Id}/login", credentials)).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
            var login = await db.StaffLogins.SingleAsync(x => x.StaffMemberId == staff.Id);
            Assert.DoesNotContain(credentials.Password, login.PasswordHash);
            Assert.NotEqual(credentials.Password, login.PasswordHash);
        }
        using var cashier = factory.CreateClient();
        cashier.DefaultRequestHeaders.Add("X-TDining-Request", "1");
        (await cashier.PostAsJsonAsync("/auth/login", new LoginRequest("CASHIER", credentials.Password))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/reports/daily/2030-01-01")).StatusCode);
        var menuId = Guid.Parse("7398a160-7b24-44ea-9f36-5a15bf54ed4d");
        var orderResponse = await admin.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "Guest", [new(menuId, 1)]));
        var order = (await orderResponse.Content.ReadFromJsonAsync<OrderDto>())!;
        (await cashier.PostAsJsonAsync($"/orders/{order.Id}/payments", new ProcessPaymentCommand(70_000, PaymentMethod.Cash))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/reports/daily/2030-01-01")).StatusCode);
        (await manager.PostAsJsonAsync("/menu", new CreateMenuItemCommand("Tea", "Drink", 1, true, []))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Authentication_EnforcesPoliciesCsrfAndLogoutRevocation()
    {
        await using var factory = new TDiningApiFactory();
        using var anonymous = factory.CreateClient();
        anonymous.DefaultRequestHeaders.Add("X-TDining-Request", "1");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "X", []))).StatusCode);
        using var server = await factory.CreateSignedInClientAsync(StaffRole.Server);
        var cookie = factory.SessionCookie;
        Assert.Equal(HttpStatusCode.Forbidden, (await server.PostAsJsonAsync("/menu", new CreateMenuItemCommand("Tea", "Drink", 1, true, []))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await server.PostAsJsonAsync($"/orders/{Guid.NewGuid()}/payments", new ProcessPaymentCommand(1, PaymentMethod.Cash))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await server.GetAsync("/reports/daily/2030-01-01")).StatusCode);
        using var csrf = factory.CreateClient();
        csrf.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.BadRequest, (await csrf.PatchAsJsonAsync("/tables/T1/status", new UpdateTableStatusRequest(TableStatus.Cleaning))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await server.PostAsync("/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await csrf.GetAsync("/orders")).StatusCode);
    }

    [Fact]
    public async Task ReservationPhones_AreHiddenFromCashierAndKitchenInEveryResponse()
    {
        await using var factory = new TDiningApiFactory();
        using var admin = await factory.CreateSignedInClientAsync();
        using var cashier = await factory.CreateSignedInClientAsync(StaffRole.Cashier);
        using var kitchen = await factory.CreateSignedInClientAsync(StaffRole.Kitchen);
        var created = await cashier.PostAsJsonAsync("/reservations", new CreateReservationCommand("Mai", "0900123456", 2, DateTime.UtcNow.AddDays(1), null));
        created.EnsureSuccessStatusCode();
        var reservation = (await created.Content.ReadFromJsonAsync<ReservationDto>())!;
        Assert.Null(reservation.PhoneNumber);
        Assert.Null((await kitchen.GetFromJsonAsync<List<ReservationDto>>("/reservations"))!.Single(x => x.Id == reservation.Id).PhoneNumber);
        Assert.Equal("0900123456", (await admin.GetFromJsonAsync<List<ReservationDto>>("/reservations"))!.Single(x => x.Id == reservation.Id).PhoneNumber);
        var seated = await cashier.PostAsJsonAsync($"/reservations/{reservation.Id}/seat", new SeatReservationCommand("T1"));
        seated.EnsureSuccessStatusCode();
        Assert.Null((await seated.Content.ReadFromJsonAsync<SeatReservationResult>())!.Reservation.PhoneNumber);
        var second = await cashier.PostAsJsonAsync("/reservations", new CreateReservationCommand("An", "0900987654", 2, DateTime.UtcNow.AddDays(1), null));
        var secondId = (await second.Content.ReadFromJsonAsync<ReservationDto>())!.Id;
        var cancelled = await cashier.PostAsync($"/reservations/{secondId}/cancel", null);
        Assert.Null((await cancelled.Content.ReadFromJsonAsync<ReservationDto>())!.PhoneNumber);
    }

    [Fact]
    public async Task Changes_CommitAuditsWithActorAndDoNotLogSensitiveValues()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        using var me = JsonDocument.Parse(await client.GetStringAsync("/auth/me"));
        var actorId = me.RootElement.GetProperty("staffId").GetGuid();
        var menuResponse = await client.PostAsJsonAsync("/menu", new CreateMenuItemCommand("Tea", "Drink", 70, true, []));
        menuResponse.EnsureSuccessStatusCode();
        var menu = (await menuResponse.Content.ReadFromJsonAsync<MenuItemDto>())!;
        var inventoryResponse = await client.PostAsJsonAsync("/inventory", new CreateInventoryItemCommand("Milk", "ml", 10));
        var ingredient = (await inventoryResponse.Content.ReadFromJsonAsync<InventoryItemDto>())!;
        (await client.PostAsJsonAsync($"/inventory/{ingredient.Id}/adjustments", new AdjustInventoryCommand(2, "Delivery"))).EnsureSuccessStatusCode();
        var reservationResponse = await client.PostAsJsonAsync("/reservations", new CreateReservationCommand("Mai", "0900123456", 2, DateTime.UtcNow.AddDays(1), null));
        var reservation = (await reservationResponse.Content.ReadFromJsonAsync<ReservationDto>())!;
        (await client.PostAsync($"/reservations/{reservation.Id}/cancel", null)).EnsureSuccessStatusCode();
        var orderResponse = await client.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "Guest", [new(menu.Id, 1)]));
        var order = (await orderResponse.Content.ReadFromJsonAsync<OrderDto>())!;
        (await client.PostAsJsonAsync($"/orders/{order.Id}/payments", new ProcessPaymentCommand(70, PaymentMethod.Cash))).EnsureSuccessStatusCode();
        (await client.PostAsync($"/orders/{order.Id}/close", null)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/orders/{order.Id}/refunds", new RefundOrderCommand(10, "Adjustment"))).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
        var logs = await db.AuditLogEntries.Where(x => x.ActorStaffId == actorId).ToListAsync();
        foreach (var type in new[] { "MenuItem", "InventoryAdjustment", "Reservation", "Payment", "Refund" }) Assert.Contains(logs, x => x.EntityType == type);
        Assert.Contains(logs, x => x.EntityType == "Reservation" && x.Action == "Cancelled");
        Assert.DoesNotContain(logs, x => x.ChangedFields.Contains("0900123456") || x.ChangedFields.Contains("test-password"));
        var before = logs.Count;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/inventory/{ingredient.Id}/adjustments", new AdjustInventoryCommand(-999, "Bad"))).StatusCode);
        Assert.Equal(before, await db.AuditLogEntries.CountAsync(x => x.ActorStaffId == actorId));
    }

    [Fact]
    public async Task MenuAndInventory_ValidateAndRecordAdjustments()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var created = await client.PostAsJsonAsync("/inventory", new CreateInventoryItemCommand("Milk", "ml", 10));
        created.EnsureSuccessStatusCode();
        var ingredient = (await created.Content.ReadFromJsonAsync<InventoryItemDto>())!;
        (await client.PostAsJsonAsync($"/inventory/{ingredient.Id}/adjustments", new AdjustInventoryCommand(5, "Delivery"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/inventory/{ingredient.Id}/adjustments", new AdjustInventoryCommand(-20, "Waste"))).StatusCode);
        Assert.Equal(15, (await client.GetFromJsonAsync<List<InventoryItemDto>>("/inventory"))!.Single(x => x.Id == ingredient.Id).Quantity);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
            var adjustment = await db.InventoryAdjustments.SingleAsync(x => x.InventoryItemId == ingredient.Id);
            Assert.Equal("Delivery", adjustment.Reason);
        }

        var menuResponse = await client.PostAsJsonAsync("/menu", new CreateMenuItemCommand("Tea", "Drinks", 100, true, new() { [ingredient.Id] = 2 }));
        menuResponse.EnsureSuccessStatusCode();
        var menu = (await menuResponse.Content.ReadFromJsonAsync<MenuItemDto>())!;
        (await client.PutAsJsonAsync($"/menu/{menu.Id}", new UpdateMenuItemCommand("Iced tea", "Drinks", 120, new() { [ingredient.Id] = 1 }))).EnsureSuccessStatusCode();
        (await client.PatchAsJsonAsync($"/menu/{menu.Id}/availability", new UpdateMenuAvailabilityCommand(false))).EnsureSuccessStatusCode();
        var menuList = await client.GetFromJsonAsync<List<MenuItemDto>>("/menu");
        Assert.Contains(menuList!, x => x.Id == menu.Id && x.Name == "Iced tea" && x.PriceVnd == 120 && !x.IsAvailable);
        var rejected = await client.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "Guest", [new(menu.Id, 1)]));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    [Fact]
    public async Task SeatingAndCancellation_EnforceStateAndCreateLinkedOrder()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var created = await client.PostAsJsonAsync("/reservations", new CreateReservationCommand("Mai", "123", 3, DateTime.UtcNow.AddDays(1), null));
        created.EnsureSuccessStatusCode();
        var reservation = (await created.Content.ReadFromJsonAsync<ReservationDto>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/reservations/{reservation.Id}/seat", new SeatReservationCommand("T1"))).StatusCode);
        var seated = await client.PostAsJsonAsync($"/reservations/{reservation.Id}/seat", new SeatReservationCommand("T3"));
        seated.EnsureSuccessStatusCode();
        var result = (await seated.Content.ReadFromJsonAsync<SeatReservationResult>())!;
        Assert.Equal("Seated", result.Reservation.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/reservations/{reservation.Id}/seat", new SeatReservationCommand("T4"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/reservations/{reservation.Id}/cancel", null)).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
            Assert.Equal(reservation.Id, (await db.Orders.SingleAsync(x => x.Id == result.Order.Id)).ReservationId);
        }
        (await client.PostAsync($"/orders/{result.Order.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Contains((await client.GetFromJsonAsync<List<DiningTableDto>>("/tables"))!, x => x.Code == "T3" && x.Status == "Cleaning");

        var second = await client.PostAsJsonAsync("/reservations", new CreateReservationCommand("An", "123", 2, DateTime.UtcNow.AddDays(1), null));
        var secondReservation = (await second.Content.ReadFromJsonAsync<ReservationDto>())!;
        (await client.PostAsync($"/reservations/{secondReservation.Id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/reservations/{secondReservation.Id}/seat", new SeatReservationCommand("T2"))).StatusCode);
    }

    [Fact]
    public async Task RefundAndReceipt_TrackPaymentsAndPreventOverRefunding()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var menuId = Guid.Parse("7398a160-7b24-44ea-9f36-5a15bf54ed4d");
        var created = await client.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "Guest", [new(menuId, 1)]));
        created.EnsureSuccessStatusCode();
        var order = (await created.Content.ReadFromJsonAsync<OrderDto>())!;
        (await client.PostAsync($"/orders/{order.Id}/send-to-kitchen", null)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/orders/{order.Id}/served", null)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/orders/{order.Id}/payments", new ProcessPaymentCommand(70_000, PaymentMethod.Cash))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/orders/{order.Id}/cancel", null)).StatusCode);
        (await client.PostAsync($"/orders/{order.Id}/close", null)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/orders/{order.Id}/refunds", new RefundOrderCommand(20_000, "Adjustment"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/orders/{order.Id}/refunds", new RefundOrderCommand(60_000, "Too much"))).StatusCode);
        using var receipt = JsonDocument.Parse(await client.GetStringAsync($"/orders/{order.Id}/receipt"));
        Assert.Equal(20_000, receipt.RootElement.GetProperty("refundedAmountVnd").GetDecimal());
        Assert.Equal(1, receipt.RootElement.GetProperty("payments").GetArrayLength());
        Assert.Equal(1, receipt.RootElement.GetProperty("refunds").GetArrayLength());
    }

    [Fact]
    public async Task StaffShifts_AllowOnlyOneActiveShift()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var created = await client.PostAsJsonAsync("/staff", new CreateStaffMemberCommand("An"));
        created.EnsureSuccessStatusCode();
        var staff = (await created.Content.ReadFromJsonAsync<StaffMember>())!;
        (await client.PostAsync($"/staff/{staff.Id}/clock-in", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/staff/{staff.Id}/clock-in", null)).StatusCode);
        (await client.PostAsync($"/staff/{staff.Id}/clock-out", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/staff/{staff.Id}/clock-out", null)).StatusCode);
        (await client.PostAsync($"/staff/{staff.Id}/clock-in", null)).EnsureSuccessStatusCode();
        Assert.Contains((await client.GetFromJsonAsync<List<StaffMember>>("/staff"))!, x => x.Id == staff.Id);
    }

    [Fact]
    public async Task InvalidCommands_ReturnFieldLevelProblemDetails()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var orderResponse = await client.PostAsJsonAsync("/orders", new { tableCode = " ", customerName = "", items = new[] { new { menuItemId = Guid.NewGuid(), quantity = 0 } } });
        Assert.Equal(HttpStatusCode.BadRequest, orderResponse.StatusCode);
        Assert.Equal("application/problem+json", orderResponse.Content.Headers.ContentType!.MediaType);
        using var orderProblem = JsonDocument.Parse(await orderResponse.Content.ReadAsStringAsync());
        Assert.True(orderProblem.RootElement.GetProperty("errors").TryGetProperty("items[0].quantity", out _));
        var reservationResponse = await client.PostAsJsonAsync("/reservations", new { customerName = "", phoneNumber = "", guestCount = 71, bookingTimeUtc = DateTime.UtcNow.AddDays(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, reservationResponse.StatusCode);
        using var reservationProblem = JsonDocument.Parse(await reservationResponse.Content.ReadAsStringAsync());
        Assert.Equal(4, reservationProblem.RootElement.GetProperty("errors").EnumerateObject().Count());
        var paymentResponse = await client.PostAsJsonAsync($"/orders/{Guid.NewGuid()}/payments", new { amountVnd = 0, method = "Cash" });
        Assert.Equal(HttpStatusCode.BadRequest, paymentResponse.StatusCode);
        using var paymentProblem = JsonDocument.Parse(await paymentResponse.Content.ReadAsStringAsync());
        Assert.True(paymentProblem.RootElement.GetProperty("errors").TryGetProperty("amountVnd", out _));
    }

    [Fact]
    public async Task OpenApi_DescribesEveryRestEndpointWithExamples()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"));
        var paths = document.RootElement.GetProperty("paths");
        var paymentMethods = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("PaymentMethod").GetProperty("enum");
        Assert.Contains(paymentMethods.EnumerateArray(), value => value.ValueKind == JsonValueKind.String && value.GetString() == "Cash");
        var operations = paths.EnumerateObject().SelectMany(path => path.Value.EnumerateObject()).ToList();
        Assert.Equal(37, operations.Count);
        foreach (var operation in operations)
        {
            var value = operation.Value;
            Assert.False(string.IsNullOrEmpty(value.GetProperty("summary").GetString()));
            Assert.False(string.IsNullOrEmpty(value.GetProperty("description").GetString()));
            var responses = value.GetProperty("responses");
            if (responses.TryGetProperty("204", out _)) continue;
            var success = responses.TryGetProperty("200", out var ok) ? ok : responses.GetProperty("201");
            Assert.True(success.GetProperty("content").GetProperty("application/json").TryGetProperty("example", out _));
            if (value.TryGetProperty("requestBody", out var body))
                Assert.True(body.GetProperty("content").GetProperty("application/json").TryGetProperty("example", out _));
        }
    }
    [Fact]
    public async Task OrderWorkflow_PersistsTransitionsAndDeductsInventoryOnlyOnceForPartialPayments()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var menuId = Guid.Parse("d2f9b7dc-722f-4410-ad5d-24e4ca099301");
        var inventoryBefore = await client.GetFromJsonAsync<List<InventoryItemDto>>("/inventory");
        var response = await client.PostAsJsonAsync("/orders", new CreateOrderCommand("T1", "Linh", [new CreateOrderLineCommand(menuId, 1)]));
        response.EnsureSuccessStatusCode();
        var order = (await response.Content.ReadFromJsonAsync<OrderDto>())!;

        var workflow = await client.GetFromJsonAsync<OrderWorkflowDto>($"/orders/{order.Id}/workflow");
        Assert.Equal("New", workflow!.Status);
        Assert.Contains("send-to-kitchen", workflow.AvailableActions);
        (await client.PostAsync($"/orders/{order.Id}/send-to-kitchen", null)).EnsureSuccessStatusCode();
        workflow = await client.GetFromJsonAsync<OrderWorkflowDto>($"/orders/{order.Id}/workflow");
        Assert.Equal("Preparing", workflow!.Status);
        Assert.Contains("mark-served", workflow.AvailableActions);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/orders/{order.Id}/send-to-kitchen", null)).StatusCode);
        (await client.PostAsync($"/orders/{order.Id}/mark-served", null)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/orders/{order.Id}/payments", new ProcessPaymentCommand(40_000, PaymentMethod.Cash))).EnsureSuccessStatusCode();
        workflow = await client.GetFromJsonAsync<OrderWorkflowDto>($"/orders/{order.Id}/workflow");
        Assert.Equal(55_000, workflow!.RemainingBalanceVnd);
        Assert.DoesNotContain("add-item", workflow.AvailableActions);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/orders/{order.Id}/items/add", new UpdateOrderItemCommand(menuId, 1))).StatusCode);
        (await client.PostAsJsonAsync($"/orders/{order.Id}/payments", new ProcessPaymentCommand(55_000, PaymentMethod.Cash))).EnsureSuccessStatusCode();
        var inventoryAfter = await client.GetFromJsonAsync<List<InventoryItemDto>>("/inventory");
        var brothId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        Assert.Equal(inventoryBefore!.Single(i => i.Id == brothId).Quantity - 400, inventoryAfter!.Single(i => i.Id == brothId).Quantity);
        (await client.PostAsync($"/orders/{order.Id}/close", null)).EnsureSuccessStatusCode();
        workflow = await client.GetFromJsonAsync<OrderWorkflowDto>($"/orders/{order.Id}/workflow");
        Assert.Equal("Closed", workflow!.Status);
        Assert.Empty(workflow.AvailableActions);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/orders/{order.Id}/close", null)).StatusCode);
    }

    [Fact]
    public async Task SuccessfulMutation_NotifiesBothConnectedClients_AfterPersistence()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        HubConnection Connect() => new HubConnectionBuilder()
            .WithUrl(new Uri(client.BaseAddress!, "/hubs/restaurant"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Headers["Cookie"] = factory.SessionCookie;
                options.Headers["X-TDining-Request"] = "1";
            }).Build();
        await using var first = Connect();
        await using var second = Connect();
        var firstChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.On("WorkspaceChanged", () => firstChanged.TrySetResult());
        second.On("WorkspaceChanged", () => secondChanged.TrySetResult());
        await first.StartAsync();
        await second.StartAsync();

        var invalid = await client.PatchAsJsonAsync("/tables/missing/status", new UpdateTableStatusRequest(TableStatus.Cleaning));
        Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        Assert.False(firstChanged.Task.IsCompleted);
        var response = await client.PatchAsJsonAsync("/tables/T1/status", new UpdateTableStatusRequest(TableStatus.Cleaning));
        response.EnsureSuccessStatusCode();
        await Task.WhenAll(firstChanged.Task, secondChanged.Task).WaitAsync(TimeSpan.FromSeconds(10));
        var tables = await client.GetFromJsonAsync<List<DiningTableResponse>>("/tables");
        Assert.Contains(tables!, table => table.Code == "T1" && table.Status == "Cleaning");
    }

    [Fact]
    public async Task GetMenu_ReturnsSeededMenu()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();

        var menu = await client.GetFromJsonAsync<List<MenuItemResponse>>("/menu");

        Assert.NotNull(menu);
        Assert.Contains(menu, item => item.Name == "Pho bo tai" && item.Category == "Main" && item.PriceVnd == 95_000m && item.IsAvailable);
        Assert.Contains(menu, item => item.Name == "Goi cuon tom thit" && item.Category == "Starter" && item.PriceVnd == 70_000m && item.IsAvailable);
        Assert.Contains(menu, item => item.Name == "Ca phe sua da" && item.Category == "Beverage" && item.PriceVnd == 45_000m && item.IsAvailable);
    }

    [Fact]
    public async Task PostOrder_WithInvalidMenuItem_ReturnsBadRequestProblemDetails()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();
        var missingMenuItemId = Guid.NewGuid();

        var response = await client.PostAsJsonAsync(
            "/orders",
            new CreateOrderCommand("T1", "Linh", [new CreateOrderLineCommand(missingMenuItemId, 1)]));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(problem);
        Assert.Equal("Bad Request", problem.Title);
        Assert.Equal(400, problem.Status);
        Assert.Equal($"Menu item '{missingMenuItemId}' does not exist.", problem.Detail);
    }

    [Fact]
    public async Task PatchTableStatus_PersistsStatusAcrossRequests()
    {
        await using var factory = new TDiningApiFactory();
        using var client = await factory.CreateSignedInClientAsync();

        var response = await client.PatchAsJsonAsync(
            "/tables/T1/status",
            new UpdateTableStatusRequest(TableStatus.Cleaning));
        var tables = await client.GetFromJsonAsync<List<DiningTableResponse>>("/tables");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(tables);
        Assert.Contains(tables, table => table.Code == "T1" && table.Status == "Cleaning");
    }

    private sealed class TDiningApiFactory(string? bootstrapUsername = null, string? bootstrapPassword = null) : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"tdining-api-tests-{Guid.NewGuid():N}.db");
        public string SessionCookie { get; private set; } = "";

        public async Task<HttpClient> CreateSignedInClientAsync(StaffRole role = StaffRole.Admin)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Add("X-TDining-Request", "1");
            var username = $"test-{Guid.NewGuid():N}";
            const string password = "test-password-1234";
            using (var scope = Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
                var staff = new StaffMember(Guid.NewGuid(), "Test staff");
                db.StaffMembers.Add(staff);
                await db.SaveChangesAsync();
                await scope.ServiceProvider.GetRequiredService<StaffAuthentication>().CreateAsync(staff.Id, new(username, password, role), CancellationToken.None);
            }
            var response = await client.PostAsJsonAsync("/auth/login", new LoginRequest(username, password));
            response.EnsureSuccessStatusCode();
            SessionCookie = response.Headers.GetValues("Set-Cookie").First().Split(';')[0];
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<TDiningDbContext>>();
                services.RemoveAll<TDiningDbContext>();
                services.AddDbContext<TDiningDbContext>(options => options.UseSqlite($"Data Source={_databasePath};Pooling=False"));
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureAppConfiguration(configurationBuilder =>
            {
                configurationBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = $"Data Source={_databasePath};Pooling=False",
                    ["TDining:Bootstrap:Username"] = bootstrapUsername,
                    ["TDining:Bootstrap:Password"] = bootstrapPassword
                });
            });

            return base.CreateHost(builder);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (File.Exists(_databasePath))
            {
                File.Delete(_databasePath);
            }
        }
    }

    private sealed record MenuItemResponse(Guid Id, string Name, string Category, decimal PriceVnd, bool IsAvailable);
    private sealed record DiningTableResponse(string Code, int Seats, string Status);
    private sealed record ProblemDetailsResponse(string? Title, int? Status, string? Detail);
}
