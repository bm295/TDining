using TDining.Api.Infrastructure.Realtime;
using TDining.Api.Application.DTOs;
using TDining.Api.Application.Ports.In;
using TDining.Api.Composition;
using TDining.Api.Domain.Entities;
using TDining.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using TDining.Api.Application.Common;
using TDining.Api.Infrastructure.OpenApi;
using TDining.Api.Application.UseCases;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using System.Threading.RateLimiting;
using TDining.Api.Application.Security;
using TDining.Api.Infrastructure.Security;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var databasePath = Path.Combine(builder.Environment.ContentRootPath, "tdining.db");
var connectionString = builder.Configuration.GetConnectionString("Default") ?? $"Data Source={databasePath}";

builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<StaffAuthentication>();
builder.Services.AddSingleton<IPasswordHasher<StaffLogin>, PasswordHasher<StaffLogin>>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "TDining.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    options.Events.OnValidatePrincipal = StaffAuthentication.ValidateSessionAsync;
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CanManageMenu", policy => policy.RequireRole(nameof(StaffRole.Admin), nameof(StaffRole.Manager)));
    options.AddPolicy("CanTakePayment", policy => policy.RequireRole(nameof(StaffRole.Admin), nameof(StaffRole.Manager), nameof(StaffRole.Cashier)));
    options.AddPolicy("CanViewReports", policy => policy.RequireRole(nameof(StaffRole.Admin), nameof(StaffRole.Manager)));
    options.AddPolicy("AdminOnly", policy => policy.RequireRole(nameof(StaffRole.Admin)));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("Login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("staffSession", new OpenApiSecurityScheme { Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = "TDining.Session", Description = "Staff session cookie obtained from /auth/login." });
    options.OperationFilter<ApiContractOperationFilter>();
});
builder.Services.AddSignalR();
builder.Services.Configure<JsonOptions>(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

builder.Services
    .AddTDiningApplication()
    .AddTDiningInfrastructure(connectionString);

var app = builder.Build();
app.UseExceptionHandler();
app.UseRouting();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    // Browsers cannot send this non-simple header cross-origin without an allowed CORS preflight.
    if (context.Request.Method is "POST" or "PUT" or "PATCH" or "DELETE" &&
        context.Request.Headers["X-TDining-Request"] != "1")
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "X-TDining-Request header is required." });
        return;
    }
    await next();
});
app.UseSwagger();
app.UseSwaggerUI();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<TDiningDbContext>();
    await TDiningDbSeeder.InitializeAsync(dbContext);
    await BootstrapAdmin.InitializeAsync(scope.ServiceProvider, app.Configuration);
}

app.MapHub<RestaurantHub>("/hubs/restaurant").RequireAuthorization();
var mutations = app.MapGroup("").RequireAuthorization().AddEndpointFilter<WorkspaceChangedFilter>();
var secured = app.MapGroup("").RequireAuthorization();

app.MapPost("/auth/login", async (LoginRequest request, StaffAuthentication authentication, HttpContext context, CancellationToken ct) =>
{
    var login = await authentication.AuthenticateAsync(request, ct);
    if (login is null) return Results.Unauthorized();
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, StaffAuthentication.CreatePrincipal(login));
    return Results.Ok(new { staffId = login.StaffMemberId, username = login.Username, role = login.Role.ToString() });
}).RequireRateLimiting("Login");
secured.MapGet("/auth/me", (ClaimsPrincipal user) => Results.Ok(new { staffId = user.FindFirstValue(ClaimTypes.NameIdentifier), username = user.Identity?.Name, role = user.FindFirstValue(ClaimTypes.Role) }));
secured.MapPost("/auth/logout", async (HttpContext context, CurrentUser user, StaffAuthentication authentication, CancellationToken ct) =>
    await Execute(async () => { await authentication.InvalidateSessionsAsync(user.StaffId!.Value, ct); await context.SignOutAsync(); return Results.NoContent(); }));
mutations.MapPost("/staff/{staffId:guid}/login", async (Guid staffId, CreateStaffLoginRequest request, StaffAuthentication authentication, CancellationToken ct) =>
    await Execute(async () => { var login = await authentication.CreateAsync(staffId, request, ct); return Results.Created($"/staff/{staffId}", new { staffId = login.StaffMemberId, username = login.Username, role = login.Role.ToString() }); })).RequireAuthorization("AdminOnly");

app.MapGet("/api", () => Results.Ok(new
{
    service = "T Dining API",
    architecture = "Hexagonal (Ports & Adapters)",
    seatingCapacity = "60-70 seats",
    persistence = "SQLite with transactional outbox"
}));

app.MapGet("/", () => Results.Ok(new { service = "T Dining API", frontend = "Run the Angular app from frontend/" }));
secured.MapGet("/tables", async (IRestaurantOperationsUseCases useCases, CancellationToken ct) =>
    Results.Ok(await useCases.ListTablesAsync(ct)));

mutations.MapPatch("/tables/{tableCode}/status", async (string tableCode, UpdateTableStatusRequest request, IRestaurantOperationsUseCases useCases, CancellationToken ct) =>
{
    return await Execute(async () =>
    {
        var table = await useCases.UpdateTableStatusAsync(tableCode, request.Status, ct);
        if (table is null) return Results.NotFound(new { error = "Table not found." });
        return Results.Ok(table);
    });
});

secured.MapGet("/menu", async (IRestaurantOperationsUseCases useCases, CancellationToken ct) =>
    Results.Ok(await useCases.ListMenuAsync(ct)));

secured.MapGet("/inventory", async (IRestaurantOperationsUseCases useCases, CancellationToken ct) =>
    Results.Ok(await useCases.ListInventoryAsync(ct)));

mutations.MapPost("/menu", async (CreateMenuItemCommand command, IMenuUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Created("/menu", await useCases.CreateAsync(command, ct)))).RequireAuthorization("CanManageMenu");
mutations.MapPut("/menu/{menuItemId:guid}", async (Guid menuItemId, UpdateMenuItemCommand command, IMenuUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.UpdateAsync(menuItemId, command, ct)))).RequireAuthorization("CanManageMenu");
mutations.MapPatch("/menu/{menuItemId:guid}/availability", async (Guid menuItemId, UpdateMenuAvailabilityCommand command, IMenuUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.SetAvailabilityAsync(menuItemId, command.IsAvailable, ct)))).RequireAuthorization("CanManageMenu");
mutations.MapPost("/inventory", async (CreateInventoryItemCommand command, IInventoryUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Created("/inventory", await useCases.CreateAsync(command, ct)))).RequireAuthorization("CanManageMenu");
mutations.MapPost("/inventory/{inventoryItemId:guid}/adjustments", async (Guid inventoryItemId, AdjustInventoryCommand command, IInventoryUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.AdjustAsync(inventoryItemId, command, ct)))).RequireAuthorization("CanManageMenu");

secured.MapGet("/orders", async (IOrderUseCases useCases, CancellationToken ct) => Results.Ok(await useCases.ListOrdersAsync(ct)));
secured.MapGet("/orders/{orderId:guid}/workflow", async (Guid orderId, IOrderUseCases useCases, CancellationToken ct) =>
{
    var workflow = await useCases.GetWorkflowAsync(orderId, ct);
    return workflow is null ? Results.NotFound() : Results.Ok(workflow);
});

mutations.MapPost("/orders", async (CreateOrderCommand command, IOrderUseCases useCases, CancellationToken ct) =>
{
    return await Execute(async () => Results.Created("/orders", await useCases.CreateOrderAsync(command, ct)));
});

mutations.MapPost("/orders/{orderId:guid}/items/add", async (Guid orderId, UpdateOrderItemCommand command, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.AddItemAsync(orderId, command, ct))));

mutations.MapPost("/orders/{orderId:guid}/items/remove", async (Guid orderId, UpdateOrderItemCommand command, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.RemoveItemAsync(orderId, command, ct))));

mutations.MapPost("/orders/{orderId:guid}/send-to-kitchen", async (Guid orderId, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.SendToKitchenAsync(orderId, ct))));

mutations.MapPost("/orders/{orderId:guid}/mark-served", async (Guid orderId, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.MarkServedAsync(orderId, ct))));
mutations.MapPost("/orders/{orderId:guid}/served", async (Guid orderId, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.MarkServedAsync(orderId, ct))));
mutations.MapPost("/orders/{orderId:guid}/cancel", async (Guid orderId, RestaurantWorkflowUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.CancelOrderAsync(orderId, ct))));
mutations.MapPost("/orders/{orderId:guid}/refunds", async (Guid orderId, RefundOrderCommand command, RestaurantWorkflowUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.RefundAsync(orderId, command, ct)))).RequireAuthorization("CanTakePayment");
secured.MapGet("/orders/{orderId:guid}/receipt", async (Guid orderId, ReceiptUseCases useCases, CancellationToken ct) =>
{
    var receipt = await useCases.GetAsync(orderId, ct);
    return receipt is null ? Results.NotFound() : Results.Ok(receipt);
});

mutations.MapPost("/orders/{orderId:guid}/payments", async (Guid orderId, ProcessPaymentCommand command, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.ProcessPaymentAsync(orderId, command, ct)))).RequireAuthorization("CanTakePayment");

mutations.MapPost("/orders/{orderId:guid}/close", async (Guid orderId, IOrderUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Ok(await useCases.CloseOrderAsync(orderId, ct))));

secured.MapGet("/reservations", async (IReservationUseCases useCases, CurrentUser user, CancellationToken ct) => Results.Ok((await useCases.ListReservationsAsync(ct)).Select(r => Redact(r, user))));
mutations.MapPost("/reservations", async (CreateReservationCommand command, IReservationUseCases useCases, CurrentUser user, CancellationToken ct) =>
    await Execute(async () => Results.Created("/reservations", Redact(await useCases.CreateReservationAsync(command, ct), user))));
mutations.MapPost("/reservations/{reservationId:guid}/cancel", async (Guid reservationId, RestaurantWorkflowUseCases useCases, CurrentUser user, CancellationToken ct) =>
    await Execute(async () => Results.Ok(Redact(await useCases.CancelReservationAsync(reservationId, ct), user))));
mutations.MapPost("/reservations/{reservationId:guid}/seat", async (Guid reservationId, SeatReservationCommand command, RestaurantWorkflowUseCases useCases, CurrentUser user, CancellationToken ct) =>
    await Execute(async () => { var result = await useCases.SeatAsync(reservationId, command, ct); return Results.Ok(result with { Reservation = Redact(result.Reservation, user) }); }));

secured.MapGet("/staff", async (IStaffUseCases useCases, CancellationToken ct) => Results.Ok(await useCases.ListAsync(ct)));
mutations.MapPost("/staff", async (CreateStaffMemberCommand command, IStaffUseCases useCases, CancellationToken ct) =>
    await Execute(async () => Results.Created("/staff", await useCases.CreateAsync(command, ct)))).RequireAuthorization("AdminOnly");
mutations.MapPost("/staff/{staffId:guid}/clock-in", async (Guid staffId, IStaffUseCases useCases, CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
    user.StaffId == staffId || principal.IsInRole(nameof(StaffRole.Admin)) || principal.IsInRole(nameof(StaffRole.Manager)) ? await Execute(async () => Results.Ok(await useCases.ClockInAsync(staffId, ct))) : Results.Forbid());
mutations.MapPost("/staff/{staffId:guid}/clock-out", async (Guid staffId, IStaffUseCases useCases, CurrentUser user, ClaimsPrincipal principal, CancellationToken ct) =>
    user.StaffId == staffId || principal.IsInRole(nameof(StaffRole.Admin)) || principal.IsInRole(nameof(StaffRole.Manager)) ? await Execute(async () => Results.Ok(await useCases.ClockOutAsync(staffId, ct))) : Results.Forbid());

secured.MapGet("/reports/daily/{date}", async (string date, IReportingUseCases useCases, CancellationToken ct) =>
{
    if (!DateOnly.TryParse(date, out var parsed)) return Results.BadRequest(new { error = "Date must be yyyy-MM-dd." });
    return Results.Ok(await useCases.GetDailyReportAsync(parsed, ct));
}).RequireAuthorization("CanViewReports");

await app.RunAsync();

static ReservationDto Redact(ReservationDto reservation, CurrentUser user) => user.CanViewCustomerPhones ? reservation : reservation with { PhoneNumber = null };

static async Task<IResult> Execute(Func<Task<IResult>> run)
{
    try
    {
        return await run();
    }
    catch (ValidationException ex)
    {
        return Results.ValidationProblem(ex.Errors);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest, title: "Bad Request");
    }
    catch (DbUpdateConcurrencyException)
    {
        return Results.Problem("The order or related data changed. Refresh and try again.", statusCode: StatusCodes.Status409Conflict, title: "Conflict");
    }
    catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
    {
        return Results.Problem("A conflicting record already exists. Refresh and try again.", statusCode: StatusCodes.Status409Conflict, title: "Conflict");
    }
}

public sealed record UpdateTableStatusRequest(TableStatus Status);

public partial class Program;
