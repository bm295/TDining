using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using TDining.Api.Application.DTOs;
using Microsoft.AspNetCore.Authorization;

namespace TDining.Api.Infrastructure.OpenApi;

// Centralized metadata keeps the examples aligned for endpoints sharing a response type.
public sealed class ApiContractOperationFilter : IOperationFilter
{
    private const string Order = """{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","tableCode":"T1","customerName":"Linh","status":"New","createdAtUtc":"2030-01-01T12:00:00Z","totalAmountVnd":95000,"paidAmountVnd":0,"lines":[{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","menuItemName":"Pho bo tai","quantity":1,"unitPriceVnd":95000,"lineTotalVnd":95000}]}""";
    private const string Reservation = """{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","customerName":"Linh","phoneNumber":"0900000000","guestCount":2,"bookingTimeUtc":"2030-01-01T19:00:00Z","status":"Confirmed","note":"Window"}""";
    private const string Table = """{"code":"T1","seats":2,"status":"Available"}""";
    private const string Item = """{"id":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","name":"Pho bo tai","category":"Main","priceVnd":95000,"isAvailable":true}""";
    private const string Inventory = """{"id":"11111111-1111-1111-1111-111111111111","name":"Beef broth","unit":"ml","quantity":50000}""";

    private sealed record Contract(string Summary, string Description, Type ResponseType, string ResponseExample, string? RequestExample = null, int Status = 200);
    private static readonly Dictionary<string, Contract> Contracts = new()
    {
        ["POST /auth/login"] = new("Sign in", "Authenticates a staff login and issues a session cookie.", typeof(Dictionary<string, string>), """{"staffId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","username":"linh","role":"Server"}""", """{"username":"linh","password":"your-password-here"}"""),
        ["GET /auth/me"] = new("Current session", "Returns the authenticated staff identity and role.", typeof(Dictionary<string, string>), """{"staffId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","username":"linh","role":"Server"}"""),
        ["POST /auth/logout"] = new("Sign out", "Ends the current cookie session.", typeof(object), "{}", Status: 204),
        ["POST /staff/{staffId}/login"] = new("Create staff login", "Allows an administrator to provision a role and password for a staff member.", typeof(Dictionary<string, string>), """{"staffId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","username":"linh","role":"Server"}""", """{"username":"linh","password":"your-password-here","role":"Server"}""", 201),
        ["GET /"] = new("Service information", "Returns the service name and frontend startup hint.", typeof(Dictionary<string, string>), """{"service":"T Dining API","frontend":"Run the Angular app from frontend/"}"""),
        ["GET /api"] = new("API information", "Returns the service architecture and seating capacity.", typeof(Dictionary<string, string>), """{"service":"T Dining API","architecture":"Hexagonal (Ports & Adapters)","seatingCapacity":"60-70 seats","persistence":"SQLite with transactional outbox"}"""),
        ["GET /tables"] = new("List tables", "Lists dining tables and their current statuses.", typeof(List<DiningTableDto>), $"[{Table}]"),
        ["PATCH /tables/{tableCode}/status"] = new("Update table status", "Sets the status of a table identified by code.", typeof(DiningTableDto), Table, """{"status":"Cleaning"}"""),
        ["GET /menu"] = new("List menu", "Lists menu items, prices and availability.", typeof(List<MenuItemDto>), $"[{Item}]"),
        ["GET /inventory"] = new("List inventory", "Lists inventory quantities and units.", typeof(List<InventoryItemDto>), $"[{Inventory}]"),
        ["POST /menu"] = new("Create menu item", "Creates a menu item with an optional ingredient recipe.", typeof(MenuItemDto), Item, """{"name":"Pho bo tai","category":"Main","priceVnd":95000,"isAvailable":true,"recipe":{}}""", 201),
        ["PUT /menu/{menuItemId}"] = new("Update menu item", "Replaces name, category, price and recipe.", typeof(MenuItemDto), Item, """{"name":"Pho bo tai","category":"Main","priceVnd":95000,"recipe":{}}"""),
        ["PATCH /menu/{menuItemId}/availability"] = new("Set menu availability", "Enables or disables a menu item for new order lines.", typeof(MenuItemDto), Item, """{"isAvailable":true}"""),
        ["POST /inventory"] = new("Create inventory item", "Creates an ingredient with an opening quantity.", typeof(InventoryItemDto), Inventory, """{"name":"Beef broth","unit":"ml","quantity":50000}""", 201),
        ["POST /inventory/{inventoryItemId}/adjustments"] = new("Adjust inventory", "Records a nonzero stock change and its reason.", typeof(TDining.Api.Domain.Entities.InventoryAdjustment), """{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","inventoryItemId":"11111111-1111-1111-1111-111111111111","amount":100,"reason":"Delivery","createdAtUtc":"2030-01-01T12:00:00Z"}""", """{"amount":100,"reason":"Delivery"}"""),
        ["GET /orders"] = new("List orders", "Lists orders including their lines and balances.", typeof(List<OrderDto>), $"[{Order}]"),
        ["GET /orders/{orderId}/workflow"] = new("Get order workflow", "Returns the persisted state, balance and currently available actions.", typeof(OrderWorkflowDto), """{"orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","status":"New","remainingBalanceVnd":95000,"availableActions":["cancel","add-item","remove-item","send-to-kitchen","pay"]}"""),
        ["POST /orders"] = new("Create order", "Creates an order and marks its table occupied.", typeof(OrderDto), Order, """{"tableCode":"T1","customerName":"Linh","items":[{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","quantity":1}]}""", 201),
        ["POST /orders/{orderId}/items/add"] = new("Add order item", "Adds a quantity of a menu item before payment starts.", typeof(OrderDto), Order, """{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","quantity":1}"""),
        ["POST /orders/{orderId}/items/remove"] = new("Remove order item", "Removes a quantity of a menu item before payment starts.", typeof(OrderDto), Order, """{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","quantity":1}"""),
        ["POST /orders/{orderId}/send-to-kitchen"] = new("Send order to kitchen", "Transitions a nonempty new order to Preparing.", typeof(OrderDto), Order.Replace("\"New\"", "\"Preparing\"")),
        ["POST /orders/{orderId}/mark-served"] = new("Mark order served", "Transitions a Preparing order to Served.", typeof(OrderDto), Order.Replace("\"New\"", "\"Served\"")),
        ["POST /orders/{orderId}/served"] = new("Mark order served", "Transitions a Preparing order to Served.", typeof(OrderDto), Order.Replace("\"New\"", "\"Served\"")),
        ["POST /orders/{orderId}/cancel"] = new("Cancel order", "Cancels an unpaid active order and moves its table to cleaning.", typeof(OrderDto), Order.Replace("\"New\"", "\"Cancelled\"")),
        ["POST /orders/{orderId}/refunds"] = new("Record refund", "Records a refund against a closed order's refundable balance.", typeof(TDining.Api.Domain.Entities.Refund), """{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","amountVnd":10000,"reason":"Adjustment","refundedAtUtc":"2030-01-01T12:00:00Z"}""", """{"amountVnd":10000,"reason":"Adjustment"}"""),
        ["GET /orders/{orderId}/receipt"] = new("Get receipt", "Returns printable order, payment and refund data.", typeof(TDining.Api.Domain.Entities.Receipt), """{"orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","tableCode":"T1","customerName":"Linh","createdAtUtc":"2030-01-01T12:00:00Z","status":"Closed","totalAmountVnd":95000,"paidAmountVnd":95000,"refundedAmountVnd":0,"lines":[],"payments":[],"refunds":[]}"""),
        ["POST /orders/{orderId}/payments"] = new("Record payment", "Records a payment up to the remaining balance; inventory is deducted on the first payment.", typeof(PaymentResultDto), """{"paymentId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","amountVnd":95000,"method":"Cash","paidAtUtc":"2030-01-01T12:00:00Z","remainingBalanceVnd":0}""", """{"amountVnd":95000,"method":"Cash"}"""),
        ["POST /orders/{orderId}/close"] = new("Close order", "Closes a nonempty fully paid order and moves its table to cleaning.", typeof(OrderDto), Order.Replace("\"New\"", "\"Closed\"").Replace("\"paidAmountVnd\":0", "\"paidAmountVnd\":95000")),
        ["GET /reservations"] = new("List reservations", "Lists reservations in booking-time order.", typeof(List<ReservationDto>), $"[{Reservation}]"),
        ["POST /reservations"] = new("Create reservation", "Creates a future reservation subject to the daily 70-seat capacity guard.", typeof(ReservationDto), Reservation, """{"customerName":"Linh","phoneNumber":"0900000000","guestCount":2,"bookingTimeUtc":"2030-01-01T19:00:00Z","note":"Window"}""", 201),
        ["POST /reservations/{reservationId}/cancel"] = new("Cancel reservation", "Cancels a confirmed reservation.", typeof(ReservationDto), Reservation.Replace("Confirmed", "Cancelled")),
        ["POST /reservations/{reservationId}/seat"] = new("Seat reservation", "Seats a confirmed reservation at an available table and creates an order.", typeof(SeatReservationResult), $"{{\"reservation\":{Reservation.Replace("Confirmed", "Seated")},\"order\":{Order}}}", """{"tableCode":"T1"}"""),
        ["GET /staff"] = new("List staff", "Lists staff members.", typeof(List<TDining.Api.Domain.Entities.StaffMember>), """[{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","name":"Linh"}]"""),
        ["POST /staff"] = new("Create staff member", "Creates a staff member without login credentials.", typeof(TDining.Api.Domain.Entities.StaffMember), """{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","name":"Linh"}""", """{"name":"Linh"}""", 201),
        ["POST /staff/{staffId}/clock-in"] = new("Clock in", "Starts one active shift for a staff member.", typeof(TDining.Api.Domain.Entities.StaffShift), """{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","staffMemberId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","clockedInAtUtc":"2030-01-01T12:00:00Z","clockedOutAtUtc":null}"""),
        ["POST /staff/{staffId}/clock-out"] = new("Clock out", "Ends the active shift for a staff member.", typeof(TDining.Api.Domain.Entities.StaffShift), """{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","staffMemberId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","clockedInAtUtc":"2030-01-01T12:00:00Z","clockedOutAtUtc":"2030-01-01T20:00:00Z"}"""),
        ["GET /reports/daily/{date}"] = new("Get daily report", "Summarizes orders created on the given server-local date (yyyy-MM-dd).", typeof(DailyReportDto), """{"date":"2030-01-01","totalOrders":1,"grossSalesVnd":95000,"closedOrders":0,"activeOrders":1}""")
    };

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var path = "/" + (context.ApiDescription.RelativePath ?? "").Split('?')[0];
        path = Regex.Replace(path, @":guid(?=\})", "");
        if (!Contracts.TryGetValue($"{context.ApiDescription.HttpMethod} {path}", out var contract)) return;
        operation.Summary = contract.Summary;
        operation.Description = contract.Description;
        if (context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any())
        {
            operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "staffSession" } }] = [] }];
            operation.Responses["401"] = new OpenApiResponse { Description = "Authentication required" };
            operation.Responses["403"] = new OpenApiResponse { Description = "Insufficient role" };
        }
        if (contract.Status is 201 or 204) operation.Responses.Remove("200");
        var success = new OpenApiResponse { Description = contract.Status == 201 ? "Created" : "Success" };
        if (contract.Status != 204) success.Content["application/json"] = new OpenApiMediaType
        {
            Schema = context.SchemaGenerator.GenerateSchema(contract.ResponseType, context.SchemaRepository),
            Example = ConvertExample(contract.ResponseExample)
        };
        operation.Responses[contract.Status.ToString()] = success;
        if (contract.RequestExample is not null && operation.RequestBody?.Content.TryGetValue("application/json", out var request) == true)
            request.Example = ConvertExample(contract.RequestExample);
        if (context.ApiDescription.HttpMethod is "POST" or "PUT" or "PATCH")
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter { Name = "X-TDining-Request", In = ParameterLocation.Header, Required = true, Description = "Required for browser CSRF protection; set to 1.", Schema = new OpenApiSchema { Type = "string", Default = new OpenApiString("1") } });
            var badRequest = path switch
            {
                "/orders" => """{"title":"One or more validation errors occurred.","status":400,"errors":{"tableCode":["Table code is required."]}}""",
                "/orders/{orderId}/payments" => """{"title":"One or more validation errors occurred.","status":400,"errors":{"amountVnd":["Payment amount must be greater than zero."]}}""",
                "/reservations" => """{"title":"One or more validation errors occurred.","status":400,"errors":{"guestCount":["Guest count must be between 1 and 70."]}}""",
                _ => """{"title":"Bad Request","status":400,"detail":"Order not found."}"""
            };
            if (context.ApiDescription.HttpMethod is "POST" or "PUT")
                operation.Responses["400"] = new OpenApiResponse { Description = "Invalid request or business rule failure", Content = { ["application/problem+json"] = new OpenApiMediaType { Example = ConvertExample(badRequest) } } };
            else operation.Responses["400"] = new OpenApiResponse { Description = "Malformed request body or invalid status" };
            operation.Responses["409"] = new OpenApiResponse { Description = "Concurrent update; refresh before retrying", Content = { ["application/problem+json"] = new OpenApiMediaType { Example = ConvertExample("""{"title":"Conflict","status":409,"detail":"The order or related data changed. Refresh and try again."}""") } } };
        }
        if (path is "/orders/{orderId}/workflow" or "/orders/{orderId}/receipt" or "/tables/{tableCode}/status")
        {
            var notFound = new OpenApiResponse { Description = "Resource not found" };
            if (path.StartsWith("/tables/")) notFound.Content["application/json"] = new OpenApiMediaType { Example = ConvertExample("""{"error":"Table not found."}""") };
            operation.Responses["404"] = notFound;
        }
        if (path == "/reports/daily/{date}")
            operation.Responses["400"] = new OpenApiResponse { Description = "Invalid date", Content = { ["application/json"] = new OpenApiMediaType { Example = ConvertExample("""{"error":"Date must be yyyy-MM-dd."}""") } } };
    }

    private static IOpenApiAny ConvertExample(string json) => ConvertElement(JsonDocument.Parse(json).RootElement);

    private static IOpenApiAny ConvertElement(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => ConvertObject(element),
        JsonValueKind.Array => ConvertArray(element),
        JsonValueKind.String => new OpenApiString(element.GetString()),
        JsonValueKind.Number => new OpenApiDouble(element.GetDouble()),
        JsonValueKind.True => new OpenApiBoolean(true),
        JsonValueKind.False => new OpenApiBoolean(false),
        _ => new OpenApiNull()
    };

    private static OpenApiObject ConvertObject(JsonElement element)
    {
        var result = new OpenApiObject();
        foreach (var property in element.EnumerateObject()) result.Add(property.Name, ConvertElement(property.Value));
        return result;
    }

    private static OpenApiArray ConvertArray(JsonElement element)
    {
        var result = new OpenApiArray();
        foreach (var item in element.EnumerateArray()) result.Add(ConvertElement(item));
        return result;
    }
}
