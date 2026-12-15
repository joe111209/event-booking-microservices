using System.Collections.Concurrent;
using BookingManagement.Service.Models;
using BookingManagement.Service.WebSockets;
using Grpc.Core;
using TicketCapacity.Grpc;

namespace BookingManagement.Service.Services;

public sealed class BookingService(
    CapacityService.CapacityServiceClient grpcClient,
    BookingNotificationHub notificationHub,
    ILogger<BookingService> logger)
{
    private readonly ConcurrentDictionary<string, BookingRecord> _bookings = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<BookingResponse> GetAll() =>
        _bookings.Values
            .OrderByDescending(b => b.CreatedAtUtc)
            .Select(b => ToResponse(b, remainingCapacity: null))
            .ToList();

    public BookingResponse? GetById(string id) =>
        _bookings.TryGetValue(id, out var record)
            ? ToResponse(record, remainingCapacity: null)
            : null;

    public async Task<(bool Ok, int StatusCode, string Error, BookingResponse? Data)> CreateAsync(
        CreateBookingRequest request,
        CancellationToken ct = default)
    {
        if (request.Seats < 1 || request.Seats > 3)
            return (false, StatusCodes.Status400BadRequest, "Seats must be between 1 and 3.", null);

        var bookingId = $"TXN-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var reservationId = $"RES-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";

        CapacityMutationResponse grpcRes;
        try
        {
            grpcRes = await grpcClient.ReserveSeatsAsync(new ReserveSeatsRequest
            {
                ReservationId = reservationId,
                ResourceId = request.ResourceId.Trim(),
                Seats = request.Seats
            }, cancellationToken: ct);
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "gRPC ReserveSeats failed for resource {ResourceId}", request.ResourceId);
            return (false, StatusCodes.Status502BadGateway, $"Capacity service error: {ex.Status.Detail}", null);
        }

        if (!grpcRes.Success)
            return (false, StatusCodes.Status409Conflict, grpcRes.Message, null);

        var now = DateTimeOffset.UtcNow;
        var record = new BookingRecord
        {
            BookingId = bookingId,
            ReservationId = reservationId,
            ResourceId = request.ResourceId.Trim(),
            CustomerName = request.CustomerName.Trim(),
            Seats = request.Seats,
            Status = BookingStatus.Confirmed,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _bookings[record.BookingId] = record;

        await notificationHub.BroadcastAsync(new BookingNotificationMessage(
            TransactionId: record.BookingId,
            ResourceId: record.ResourceId,
            EventType: "CREATED",
            RemainingCapacity: grpcRes.RemainingCapacity), ct);

        return (true, StatusCodes.Status201Created, string.Empty, ToResponse(record, grpcRes.RemainingCapacity));
    }

    public async Task<(bool Ok, int StatusCode, string Error, BookingResponse? Data)> UpdateAsync(
        string id,
        UpdateBookingRequest request,
        CancellationToken ct = default)
    {
        if (!_bookings.TryGetValue(id, out var record))
            return (false, StatusCodes.Status404NotFound, $"Booking '{id}' not found.", null);

        if (record.Status == BookingStatus.Cancelled)
            return (false, StatusCodes.Status409Conflict, "Cannot update a cancelled booking.", null);

        var targetSeats = request.Seats ?? record.Seats;
        if (targetSeats < 1 || targetSeats > 3)
            return (false, StatusCodes.Status400BadRequest, "Seats must be between 1 and 3.", null);

        int remainingCapacity;
        if (targetSeats != record.Seats)
        {
            CapacityMutationResponse grpcRes;
            try
            {
                grpcRes = await grpcClient.AdjustReservationAsync(new AdjustReservationRequest
                {
                    ReservationId = record.ReservationId,
                    ResourceId = record.ResourceId,
                    NewSeats = targetSeats
                }, cancellationToken: ct);
            }
            catch (RpcException ex)
            {
                logger.LogWarning(ex, "gRPC AdjustReservation failed for booking {BookingId}", id);
                return (false, StatusCodes.Status502BadGateway, $"Capacity service error: {ex.Status.Detail}", null);
            }

            if (!grpcRes.Success)
                return (false, StatusCodes.Status409Conflict, grpcRes.Message, null);

            remainingCapacity = grpcRes.RemainingCapacity;
        }
        else
        {
            var avail = await grpcClient.GetAvailabilityAsync(
                new GetAvailabilityRequest { ResourceId = record.ResourceId }, cancellationToken: ct);
            remainingCapacity = avail.AvailableCapacity;
        }

        if (!string.IsNullOrWhiteSpace(request.CustomerName))
            record.CustomerName = request.CustomerName.Trim();

        record.Seats = targetSeats;
        record.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await notificationHub.BroadcastAsync(new BookingNotificationMessage(
            TransactionId: record.BookingId,
            ResourceId: record.ResourceId,
            EventType: "UPDATED",
            RemainingCapacity: remainingCapacity), ct);

        return (true, StatusCodes.Status200OK, string.Empty, ToResponse(record, remainingCapacity));
    }

    public async Task<(bool Ok, int StatusCode, string Error, BookingResponse? Data)> CancelAsync(
        string id,
        CancellationToken ct = default)
    {
        if (!_bookings.TryGetValue(id, out var record))
            return (false, StatusCodes.Status404NotFound, $"Booking '{id}' not found.", null);

        if (record.Status == BookingStatus.Cancelled)
            return (false, StatusCodes.Status409Conflict, "Booking is already cancelled.", null);

        var releaseId = $"REL-{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";

        CapacityMutationResponse grpcRes;
        try
        {
            grpcRes = await grpcClient.ReleaseReservationAsync(new ReleaseReservationRequest
            {
                ReleaseId = releaseId,
                ReservationId = record.ReservationId,
                ResourceId = record.ResourceId
            }, cancellationToken: ct);
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "gRPC ReleaseReservation failed for booking {BookingId}", id);
            return (false, StatusCodes.Status502BadGateway, $"Capacity service error: {ex.Status.Detail}", null);
        }

        if (!grpcRes.Success)
            return (false, StatusCodes.Status409Conflict, grpcRes.Message, null);

        record.Status = BookingStatus.Cancelled;
        record.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await notificationHub.BroadcastAsync(new BookingNotificationMessage(
            TransactionId: record.BookingId,
            ResourceId: record.ResourceId,
            EventType: "CANCELLED",
            RemainingCapacity: grpcRes.RemainingCapacity), ct);

        return (true, StatusCodes.Status200OK, string.Empty, ToResponse(record, grpcRes.RemainingCapacity));
    }

    private static BookingResponse ToResponse(BookingRecord r, int? remainingCapacity) =>
        new(
            r.BookingId,
            r.ReservationId,
            r.ResourceId,
            r.CustomerName,
            r.Seats,
            r.Status.ToString().ToUpperInvariant(),
            remainingCapacity ?? -1,
            r.CreatedAtUtc,
            r.UpdatedAtUtc);
}
