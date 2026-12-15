# SCM-4282 – Event Booking Microservices Platform

- **Student ID**: `2024281`
- **Assignment Number**: `4282`
- **Project**: `Events` – Booking / Ticket Capacity
- **GitHub Repository**: `SCM-4282`
- **Kubernetes Namespace**: `scm-4282`

## 1. Overview & Architecture
This solution implements **two independently runnable C# / ASP.NET Core microservices** operating on shared capacity state:
- **Service A (`BookingManagement.Service`)**: Owns bookings and exposes **REST** (`/api/bookings`), **SOAP 1.1 + WSDL** (`/soap/availability.svc`, `/soap/availability.svc?wsdl` via CoreWCF), and **WebSockets** (`/ws/bookings`), secured by **JWT** authentication and role-based authorization (`User` vs `Admin`).
- **Service B (`TicketCapacity.Service`)**: Owns ticket capacity (`4282-R1`, `4282-R2`, `4282-R3`) and exposes a **gRPC** server (`CapacityService`) for reading availability, reserving seats, adjusting reservations, and releasing seats atomically without duplicate releases.

Service A never modifies Service B's capacity state directly; all reads and mutations go through gRPC using the shared contract in [Protos/capacity.proto](Protos/capacity.proto) (compiled in `Shared.Config`).

## 2. Assignment Configuration
Configured in [assignment-config.json](assignment-config.json) (overridable via `ASSIGNMENT_NUMBER` / `Assignment__Number`):
- **Business Rule**: Maximum **3 seats** per booking (enforced on creation and update; failed operations leave state unchanged).
- **Initial Resources & Capacities**:
  - `4282-R1`: `4302` (`4282 + 20`)
  - `4282-R2`: `4307` (`4282 + 25`)
  - `4282-R3`: `4312` (`4282 + 30`)

## 3. Secrets & Environment Variables
Never commit secrets to Git (`appsettings.Development.json` is excluded via `.gitignore`). Supply at runtime or via Kubernetes `Secret` (`scm-4282-jwt-secret`):
- `ASSIGNMENT_NUMBER` / `Assignment__Number` (e.g. `4282`)
- `Jwt__SigningKey` (32+ char HS256 secret)
- `Jwt__Issuer` (`scm-auth-4282`)
- `Jwt__Audience` (`scm-api-4282`)
- `Grpc__CapacityServiceUrl` (e.g. `http://localhost:8081` locally or `http://capacity-service.scm-4282.svc.cluster.local:8081` in Kubernetes)

## 4. Build, Run & Test Commands
```bash
# Build and run automated xUnit tests
dotnet test EventBookingMicroservices.sln

# Run Service B (gRPC)
dotnet run --project TicketCapacity.Service --urls "http://localhost:8081"

# Run Service A (REST, SOAP, WebSocket)
dotnet run --project BookingManagement.Service --urls "http://localhost:8080"

# Run WebSocket console client
dotnet run --project Clients/WebSocketConsoleClient -- "ws://localhost:8080/ws/bookings" "4282-R1" "<JWT_TOKEN>"

# Run CI/CD automation script (or use Jenkinsfile)
export ASSIGNMENT_NUMBER=4282
export Jwt__SigningKey="<secret>"
export Jwt__Issuer="scm-auth-4282"
export Jwt__Audience="scm-api-4282"
chmod +x scripts/pipeline.sh scripts/verify-apis.sh
./scripts/pipeline.sh
```
