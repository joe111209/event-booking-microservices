using System.ComponentModel.DataAnnotations;

namespace BookingManagement.Service.Models;

public enum BookingStatus
{
    Confirmed,
    Cancelled
}

public sealed class BookingRecord
{
    public required string BookingId { get; init; }
    public required string ReservationId { get; init; }
    public required string ResourceId { get; set; }
    public required string CustomerName { get; set; }
    public int Seats { get; set; }
    public BookingStatus Status { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class CreateBookingRequest
{
    [Required]
    public string ResourceId { get; set; } = string.Empty;

    [Required, StringLength(120, MinimumLength = 2)]
    public string CustomerName { get; set; } = string.Empty;

    [Range(1, 3, ErrorMessage = "A booking can reserve at most 3 seats.")]
    public int Seats { get; set; }
}

public sealed class UpdateBookingRequest
{
    [StringLength(120, MinimumLength = 2)]
    public string? CustomerName { get; set; }

    [Range(1, 3, ErrorMessage = "A booking can reserve at most 3 seats.")]
    public int? Seats { get; set; }
}

public sealed record BookingResponse(
    string BookingId,
    string ReservationId,
    string ResourceId,
    string CustomerName,
    int Seats,
    string Status,
    int RemainingCapacity,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
