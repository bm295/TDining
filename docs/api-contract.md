# T Dining API contract

Operational endpoints require a staff session cookie. Sign in with `POST /auth/login`; pass `X-TDining-Request: 1` on every POST, PUT, PATCH and DELETE, including authentication and SignalR HTTP requests. `GET /auth/me` returns the current staff ID, username and role; `POST /auth/logout` revokes that account's sessions and returns 204. Administrators provision credentials with `POST /staff/{staffId}/login`, passing username, password and role. See [security-and-privacy.md](security-and-privacy.md) for first-admin setup, role policies and privacy rules. Authentication failures return 401, insufficient roles return 403, and login rate limiting returns 429.

JSON properties use camelCase. Monetary values are VND numbers; identifiers are GUIDs. The interactive Swagger UI is at `/swagger`, and its OpenAPI document is `/swagger/v1/swagger.json`. The examples there include each REST operation's request and response. Dates in examples are illustrative and reservation dates must be in the future.

## Shared representations

An order (`Order`) looks like:

```json
{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","tableCode":"T1","customerName":"Linh","status":"New","createdAtUtc":"2030-01-01T12:00:00Z","totalAmountVnd":95000,"paidAmountVnd":0,"lines":[{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","menuItemName":"Pho bo tai","quantity":1,"unitPriceVnd":95000,"lineTotalVnd":95000}]}
```

A reservation (`Reservation`) looks like:

```json
{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","customerName":"Linh","phoneNumber":"0900000000","guestCount":2,"bookingTimeUtc":"2030-01-01T19:00:00Z","status":"Confirmed","note":"Window"}
```

An array response contains zero or more of the shown objects. Order status values are `New`, `Preparing`, `Served`, `Closed`, and `Cancelled`. The API currently exposes no cancellation operation. Table statuses are `Available`, `Reserved`, `Occupied`, and `Cleaning`. Payment methods are `Cash`, `Card`, and `EWallet`.

## Endpoints

| Method and path | Request | Success response |
| --- | --- | --- |
| `POST /auth/login` | `{"username":"linh","password":"your-password-here"}` | 200 `{"staffId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","username":"linh","role":"Server"}` and session cookie |
| `GET /auth/me` | None | 200 current staff ID, username and role |
| `POST /auth/logout` | None | 204 empty body; invalidates the account's active sessions |
| `GET /` | None | 200 `{"service":"T Dining API","frontend":"Run the Angular app from frontend/"}` |
| `GET /api` | None | 200 `{"service":"T Dining API","architecture":"Hexagonal (Ports & Adapters)","seatingCapacity":"60-70 seats","persistence":"SQLite with transactional outbox"}` |
| `GET /tables` | None | 200 array of `{"code":"T1","seats":2,"status":"Available"}` |
| `PATCH /tables/{tableCode}/status` | `{"status":"Cleaning"}` | 200 table object; 404 `{"error":"Table not found."}` if missing |
| `GET /menu` | None | 200 array of `{"id":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","name":"Pho bo tai","category":"Main","priceVnd":95000,"isAvailable":true}` |
| `POST /menu` | `{"name":"Tea","category":"Drinks","priceVnd":45000,"isAvailable":true,"recipe":{}}` | 201 menu object |
| `PUT /menu/{menuItemId}` | `{"name":"Tea","category":"Drinks","priceVnd":50000,"recipe":{}}` | 200 updated menu object |
| `PATCH /menu/{menuItemId}/availability` | `{"isAvailable":false}` | 200 updated menu object |
| `GET /inventory` | None | 200 array of `{"id":"11111111-1111-1111-1111-111111111111","name":"Beef broth","unit":"ml","quantity":50000}` |
| `POST /inventory` | `{"name":"Milk","unit":"ml","quantity":5000}` | 201 inventory object |
| `POST /inventory/{inventoryItemId}/adjustments` | `{"amount":100,"reason":"Delivery"}` | 200 `{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","inventoryItemId":"11111111-1111-1111-1111-111111111111","amount":100,"reason":"Delivery","createdAtUtc":"2030-01-01T12:00:00Z"}` |
| `GET /orders` | None | 200 array of `Order` |
| `GET /orders/{orderId}/workflow` | None | 200 `{"orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","status":"New","remainingBalanceVnd":95000,"availableActions":["cancel","add-item","remove-item","send-to-kitchen","pay"]}`; 404 empty body if missing |
| `POST /orders` | `{"tableCode":"T1","customerName":"Linh","items":[{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","quantity":1}]}` | 201 `Order`, with `Location: /orders` |
| `POST /orders/{orderId}/items/add` | `{"menuItemId":"d2f9b7dc-722f-4410-ad5d-24e4ca099301","quantity":1}` | 200 updated `Order` |
| `POST /orders/{orderId}/items/remove` | Same as add | 200 updated `Order` |
| `POST /orders/{orderId}/send-to-kitchen` | None | 200 `Order` with status `Preparing` |
| `POST /orders/{orderId}/mark-served` | None | 200 `Order` with status `Served` |
| `POST /orders/{orderId}/served` | None | 200 `Order` with status `Served`; alias for `mark-served` |
| `POST /orders/{orderId}/cancel` | None | 200 `Order` with status `Cancelled` |
| `POST /orders/{orderId}/refunds` | `{"amountVnd":10000,"reason":"Adjustment"}` | 200 `{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","amountVnd":10000,"reason":"Adjustment","refundedAtUtc":"2030-01-01T12:00:00Z"}` |
| `GET /orders/{orderId}/receipt` | None | 200 `{"orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","tableCode":"T1","customerName":"Linh","createdAtUtc":"2030-01-01T12:00:00Z","status":"Closed","totalAmountVnd":95000,"paidAmountVnd":95000,"refundedAmountVnd":0,"lines":[],"payments":[],"refunds":[]}`; 404 empty body if missing |
| `POST /orders/{orderId}/payments` | `{"amountVnd":95000,"method":"Cash"}` | 200 `{"paymentId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","orderId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","amountVnd":95000,"method":"Cash","paidAtUtc":"2030-01-01T12:00:00Z","remainingBalanceVnd":0}` |
| `POST /orders/{orderId}/close` | None | 200 `Order` with status `Closed` |
| `GET /reservations` | None | 200 array of `Reservation` |
| `POST /reservations` | `{"customerName":"Linh","phoneNumber":"0900000000","guestCount":2,"bookingTimeUtc":"2030-01-01T19:00:00Z","note":"Window"}` | 201 `Reservation`, with `Location: /reservations` |
| `POST /reservations/{reservationId}/cancel` | None | 200 cancelled `Reservation` |
| `POST /reservations/{reservationId}/seat` | `{"tableCode":"T3"}` | 200 `{"reservation": <Reservation>, "order": <Order>}` with status `Seated` and a new empty order |
| `GET /staff` | None | 200 array of `{"id":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","name":"Linh"}` |
| `POST /staff` | `{"name":"Linh"}` | 201 staff object |
| `POST /staff/{staffId}/login` | `{"username":"linh","password":"your-password-here","role":"Server"}` | 201 `{"staffId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","username":"linh","role":"Server"}`; admin only |
| `POST /staff/{staffId}/clock-in` | None | 200 `{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","staffMemberId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","clockedInAtUtc":"2030-01-01T12:00:00Z","clockedOutAtUtc":null}` |
| `POST /staff/{staffId}/clock-out` | None | 200 shift object with `clockedOutAtUtc` populated |
| `GET /reports/daily/{date}` | Date path parameter, for example `2030-01-01` | 200 `{"date":"2030-01-01","totalOrders":1,"grossSalesVnd":95000,"closedOrders":0,"activeOrders":1}`; invalid date: 400 `{"error":"Date must be yyyy-MM-dd."}` |

Reports group orders by the server's local calendar date. Reservation capacity counts confirmed guests on the same UTC booking date, with a limit of 70.

## Validation and errors

Order table code and customer name are required after trimming and limited to 20 and 200 characters respectively. At least one item is required, and every quantity must be positive. Payment amounts must be positive and cannot exceed the remaining balance. Reservation name and phone are required after trimming and limited to 200 and 50 characters, guest count must be 1–70 inclusive, and booking time must be in the future. A timestamp without an offset is interpreted as UTC; send an explicit `Z` offset.

Validation failures return 400 `application/problem+json`, for example:

```json
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"errors":{"tableCode":["Table code is required."],"items[0].quantity":["Quantity must be greater than zero."]}}
```

Business-rule failures, including unknown order IDs on mutation endpoints, return 400 Problem Details with a `detail` string. A concurrent order, table or inventory update returns 409 Problem Details with title `Conflict`; refresh state before retrying. Malformed JSON, invalid enum values, missing request bodies and route-constraint failures can be rejected by ASP.NET Core before application validation and may have an empty body. Unexpected failures return 500 Problem Details. Responses from the table-not-found and invalid-report-date cases are the JSON shapes shown above.

Reservation phone numbers are returned only to Admin, Manager and Server roles. Cashier and Kitchen receive `null` for `phoneNumber` in list and mutation responses. The other reservation fields, including notes, are visible to authenticated staff.

Payments are independent operations, with no idempotency key. Check the balance before retrying an uncertain payment. Order lines cannot change after payment starts; inventory is deducted on the first payment. A nonempty fully paid order may be closed from any active order status.

Menu recipes map inventory GUIDs to positive whole-number quantities; an omitted recipe replaces the recipe with an empty one. Inventory consumption uses the menu recipe in effect when the first payment is processed, including for orders created before a recipe update. Stock adjustments require a nonzero signed amount and a reason, and cannot result in negative stock. Only unpaid active orders can be cancelled; cancellation moves the table to cleaning. Refunds are recorded only for closed orders, require a reason, and cannot exceed total payments less prior refunds. They record a refund in the application; no payment provider is invoked and inventory is not automatically restored. Confirmed reservations can be cancelled or seated once, at an available table with enough seats. Seating creates an empty order; add items before sending it to the kitchen. A staff member can have at most one active shift. Staff records do not provide authentication.

## Realtime endpoint

`/hubs/restaurant` is an ASP.NET Core SignalR hub, not a JSON REST endpoint. SignalR clients negotiate at `POST /hubs/restaurant/negotiate?negotiateVersion=1` and connect using a supported transport. Successful mutations broadcast the no-argument `WorkspaceChanged` event after persistence; clients should reload their data. See the SignalR section in the README for reconnect behavior.
