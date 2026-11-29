# T Dining API and Angular frontend

This repository implements a restaurant backend for **T Dining** (target 60–70 seats) using a hexagonal architecture, SQLite persistence, and a transactional outbox. The independent Angular application in `frontend/` follows the dashboard, order, menu, and billing structure of the referenced [Cafe Management System Angular/Spring Boot frontend](https://github.com/Bahri-Adem/Cafe-Management-System-Angular-SpringBoot/tree/main/Frontend), adapted to T Dining's API and restaurant workflows.

## Architecture

```text
src/TDining.Api
  Domain/Entities, Services, Events
  Application/Ports, UseCases, DTOs
  Infrastructure/Persistence, Outbox
  Program.cs
frontend
  Angular CLI standalone application
```

The API supports orders and payments, ingredient inventory, dining tables, daily reports, and reservations with a 70-seat capacity guard. The Angular workspace provides overview, orders and checkout, floor and table status, menu, reservations, inventory, and reports.

## Run locally

Start the API:

```bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/TDining.Api/TDining.Api.csproj --urls http://localhost:5000
```

In PowerShell, set `$env:ASPNETCORE_ENVIRONMENT = 'Development'` before running the `dotnet run` command. Development mode allows a session cookie on local HTTP; production requires HTTPS.

In another terminal, start Angular:

```bash
cd frontend
npm install
npm start
```

Open `http://localhost:4200`. Angular's development proxy forwards `/api/*` calls to the .NET API on port 5000. For a production build, run `npm run build` in `frontend/` and deploy `frontend/dist/tdining/browser` independently from the API.

Before the first sign-in, configure the initial administrator as described in [security-and-privacy.md](docs/security-and-privacy.md). The app has no default password. Staff authenticate with individual credentials; operations are subject to their roles.

The database is created at `src/TDining.Api/tdining.db` the first time the API starts.
On startup, the API applies an additive SQLite schema upgrade for the restaurant operations tables and order fields when opening an older database. Back up existing databases before upgrading; this does not replace a versioned migration workflow.

## API endpoints

Open Swagger UI at `http://localhost:5000/swagger` for request and response examples. The complete contract is in [docs/api-contract.md](docs/api-contract.md).

- `GET /` and `GET /api` — service summary
- `GET /tables`
- `PATCH /tables/{tableCode}/status`
- `GET /menu`
- `POST /menu`, `PUT /menu/{menuItemId}`, `PATCH /menu/{menuItemId}/availability`
- `GET /inventory`
- `POST /inventory`, `POST /inventory/{inventoryItemId}/adjustments`
- `GET /orders`
- `GET /orders/{orderId}/workflow`
- `POST /orders`
- `POST /orders/{orderId}/items/add`
- `POST /orders/{orderId}/items/remove`
- `POST /orders/{orderId}/send-to-kitchen`
- `POST /orders/{orderId}/mark-served`
- `POST /orders/{orderId}/served`, `POST /orders/{orderId}/cancel`, `POST /orders/{orderId}/refunds`
- `GET /orders/{orderId}/receipt`
- `POST /orders/{orderId}/payments`
- `POST /orders/{orderId}/close`
- `GET /reservations`
- `POST /reservations`
- `POST /reservations/{reservationId}/cancel`, `POST /reservations/{reservationId}/seat`
- `GET /staff`, `POST /staff`, `POST /staff/{staffId}/clock-in`, `POST /staff/{staffId}/clock-out`
- `GET /reports/daily/{date}`

## Order workflow

Each order is its persisted workflow instance. The workflow endpoint returns its current status, remaining balance, and available actions; it can be queried after reconnecting or restarting the API. Kitchen transitions proceed from New to Preparing to Served. Payment can occur at any active stage, and a nonempty, fully paid order can be closed, moving its table to cleaning. Once payment starts, items cannot be changed; inventory is deducted once, on the first payment. Each payment is a separate financial operation and must not exceed the remaining balance. Do not blindly retry a payment after an uncertain response: check the order's balance first.

Order, inventory, and table updates use optimistic concurrency; a conflicting mutation returns HTTP 409 and should be retried only after refreshing state. Existing orders retain their current persisted status, including orders created before this workflow was introduced.

## Realtime updates (SignalR)

The authenticated API exposes `/hubs/restaurant`. Successful order, payment, table status, and reservation mutations broadcast `WorkspaceChanged` after persistence. Failed requests do not broadcast. Angular refreshes workspace data across open clients, coalesces events, and retries connections every five seconds, including initial connection failures. A successful connection/reconnection refreshes data to recover missed changes. Notifications are transient; they are not a durable event stream or part of the transactional outbox.

The development proxy forwards `/hubs/**` with WebSocket support. In production, route `/hubs/**` to the API without rewriting it and enable WebSocket upgrades (alongside the existing `/api` rewrite). Connected authenticated clients receive workspace invalidations. SignalR HTTP transport requests must send `X-TDining-Request: 1`.

To verify manually, open two tabs at `http://localhost:4200`, change a table status or create an order in one tab, and confirm the other updates automatically. Restart the API and confirm the clients reconnect and refresh.
